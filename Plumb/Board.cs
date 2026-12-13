using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Plumb;

// The photo and overlay share a coordinate system, but only the photo is ever exported.
public sealed class Board : FrameworkElement
{
    public Photo? ImageData {get; private set;}
    public Edit Current {get; private set;}=Edit.Empty;
    public Map Correction {get; private set;}=Map.Unit;
    public bool Original {get; private set;}
    public bool Guides=true, GridLines, Loupe=true;
    public int Selected=-1, End=1;
    public event Action<string>? Message;
    public event Action<Edit>? Changed;
    public event Action? SelectionChanged, ViewChanged;
    public bool BusyDrawing=>gesture!=Gesture.None;
    enum Gesture {None,New,Point,Move,Pan}
    Gesture gesture;
    Point pointer,start;
    Vector pan,initialPan;
    Guide draft;
    // Let keyboard edits show the same precision view without requiring mouse movement.
    readonly DispatcherTimer keyLoupe=new(){Interval=TimeSpan.FromMilliseconds(1150)};
    double zoom=1;
    BitmapSource? tile;
    Rect tileRect;
    CancellationTokenSource? active;
    static readonly Brush Green=Paint("#70F0B0"),Pink=Paint("#FF87DE"),Mint=Paint("#74E2CE");
    static readonly Brush Checker=MakeChecker();
    static Brush Paint(string hex)
    {
        var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze(); return b;
    }
    // Checkerboard distinguishes real dark pixels from missing image areas with fill disabled.
    static Brush MakeChecker()
    {
        DrawingGroup d=new();
        using(var dc=d.Open())
        {
            dc.DrawRectangle(Paint("#34383E"),null,new Rect(0,0,20,20));
            foreach(int i in new[]{0,10}) dc.DrawRectangle(Paint("#44494F"),null,new Rect(i,i,10,10));
        }
        DrawingBrush b=new(d){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,20,20)};
        b.Freeze();return b;
    }

    public Board()
    {
        ClipToBounds=true; Focusable=true; Cursor=Cursors.Cross;
        SizeChanged+=(_,_)=>Refresh();
        keyLoupe.Tick+=(_,_)=>{keyLoupe.Stop();InvalidateVisual();};
        LostMouseCapture+=(_,_)=>Cancel();
        MouseLeave+=(_,_)=>InvalidateVisual();
    }

    public void Load(Photo photo)
    {
        Cancel(); ImageData=photo; Original=false; Selected=-1; Current=Edit.Empty;
        Correction=Map.Unit; tile=null; Fit();
    }

    // Undo snapshots consist only of immutable guide positions and settings, regardless of photo size.
    public void Apply(Edit state)
    {
        if(ImageData==null) return;
        var next=Map.Build(state,ImageData.Width,ImageData.Height);
        Current=state; Correction=next;
        if(Selected>=Current.Lines.Length) Selected=Current.Lines.Length-1;
        Refresh();
    }
    public void SetOriginal(bool original)
    {
        Cancel(); Original=original; Refresh();
    }
    double FitScale=>ImageData==null?1:Math.Max(.00001,Math.Min((ActualWidth-52)/ImageData.Width,(ActualHeight-52)/ImageData.Height));
    double Scale=>zoom*FitScale;
    double Dpi=>VisualTreeHelper.GetDpi(this).DpiScaleX;
    public double Percent=>Scale*Dpi*100;
    Point Center=>new(ActualWidth/2,ActualHeight/2);
    Rect Frame=>new(Center+pan-new Vector(ImageData!.Width*Scale/2,ImageData.Height*Scale/2),
                     new Size(ImageData.Width*Scale,ImageData.Height*Scale));
    Map Screen=>Map.Shift(Frame.Left,Frame.Top)*Map.Scale(Scale,Scale)*(Original?Map.Unit:Correction);
    public void Fit(){zoom=1;pan=new();Refresh();}
    public void Zoom(double factor,Point? around=null)
    {
        if(BusyDrawing || ImageData==null) return;
        double next=Math.Clamp(zoom*factor,1,Math.Max(32,4/(FitScale*Dpi)));
        // Keep the intended endpoint under the cursor when zooming in to refine it.
        Vector delta=(around??Center)-Center;
        pan=delta+(pan-delta)*(next/zoom);
        zoom=next;
        Refresh();
    }
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        Zoom(Math.Pow(1.2,e.Delta/120.0),e.GetPosition(this)); e.Handled=true;
    }

    // Render only the visible tile, cancelling stale work when another edit arrives.
    async void Refresh()
    {
        active?.Cancel(); InvalidateVisual();
        if(ImageData is not Photo photo || ActualWidth<=52 || ActualHeight<=52) return;
        double dx=Math.Max(0,(photo.Width*Scale-ActualWidth+52)/2);
        double dy=Math.Max(0,(photo.Height*Scale-ActualHeight+52)/2);
        pan=new(Math.Clamp(pan.X,-dx,dx),Math.Clamp(pan.Y,-dy,dy));
        ViewChanged?.Invoke();
        var area=Rect.Intersect(Frame,new Rect(RenderSize));
        if(area.IsEmpty || area.Width<=0 || area.Height<=0) return;
        int w=Math.Max(1,(int)Math.Round(area.Width*Dpi)),h=Math.Max(1,(int)Math.Round(area.Height*Dpi));
        Map inverse=Screen.Inverse*Map.Shift(area.Left,area.Top)*Map.Scale(area.Width/w,area.Height/h);
        using var request=new CancellationTokenSource();
        active=request;
        try
        {
            var next=await Task.Run(()=>photo.Warp(inverse,w,h,false,request.Token).Bitmap());
            if(!request.IsCancellationRequested){tile=next;tileRect=area;InvalidateVisual();}
        }
        catch(OperationCanceledException) { /* A newer tile supersedes this one. */ }
        catch(Exception ex){Message?.Invoke(ex.Message);}
        finally { if(active==request) active=null; }
    }

    // Give dots priority over lines and use a generous invisible target, even on high DPI screens.
    (int line,int end) Hit(Point p)
    {
        if(!Guides || ImageData==null) return (-1,-1);
        var map=Screen;
        (int line,int end) best=(-1,-1);
        double min=13;
        for(int i=0;i<Current.Lines.Length;i++)
        {
            var l=Current.Lines[i];
            for(int j=0;j<2;j++)
            {
                double d=(p-map.At(j==0?l.A:l.B)).Length;
                // At a shared corner the user's side-panel selection breaks a tie.
                if(d<min || (i==Selected && d<13 && Math.Abs(d-min)<.5)){best=(i,j);min=d;}
            }
        }
        if(best.line>=0) return best;
        for(int i=0;i<Current.Lines.Length;i++)
        {
            var l=Current.Lines[i];
            Point a=map.At(l.A),b=map.At(l.B);
            Vector v=b-a;
            if((p-(a+Math.Clamp((p-a)*v/v.LengthSquared,0,1)*v)).Length<5) return (i,-1);
        }
        return (-1,-1);
    }
    Point Limit(Point p)=>new(Math.Clamp(p.X,0,ImageData!.Width),Math.Clamp(p.Y,0,ImageData.Height));
    public void Select(int line,int end)
    {
        Selected=line;End=end;SelectionChanged?.Invoke();InvalidateVisual();
    }
    public void Reveal(int end)
    {
        if(Selected<0) return;
        Select(Selected,end);
        var l=Current.Lines[Selected];
        var pt=end==0?l.A:l.B;
        // Switching to the source keeps cropped handles reachable without altering export settings.
        if(!Frame.Contains(Screen.At(pt))) Original=true;
        pan+=Center-Screen.At(pt);Refresh();FlashLoupe();
    }
    void FlashLoupe(){keyLoupe.Stop();keyLoupe.Start();InvalidateVisual();}
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if(ImageData==null || BusyDrawing) return;
        keyLoupe.Stop();Focus(); start=pointer=e.GetPosition(this);
        if(e.ChangedButton==MouseButton.Middle || Keyboard.IsKeyDown(Key.Space))
        { gesture=Gesture.Pan; initialPan=pan; Cursor=Cursors.Hand; }
        else if(e.ChangedButton==MouseButton.Left && Guides)
        {
            var hit=Hit(start);
            // Shift lets users trace two edges that begin at the same physical corner.
            if(hit.line>=0 && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                Select(hit.line,Math.Max(0,hit.end)); draft=Current.Lines[Selected];
                gesture=hit.end==-1?Gesture.Move:Gesture.Point;
            }
            else
            {
                if(!Frame.Contains(start)) return;
                Point p=Screen.Inverse.At(start);
                if(!double.IsFinite(p.X+p.Y) || (p-Limit(p)).Length>.001)
                {Message?.Invoke("Start on the photo or switch to Original.");return;}
                Select(-1,1);
                if(Current.Lines.Length==4){Message?.Invoke("Four guides placed. Drag a dot to refine one.");return;}
                gesture=Gesture.New; draft=new(p,p,false);
            }
        }
        else return;
        CaptureMouse();InvalidateVisual();e.Handled=true;
    }

    // Freeze the displayed correction during a drag. A dot follows the pointer exactly until release.
    void UpdateDrag(Point p)
    {
        keyLoupe.Stop();pointer=p;
        if(gesture==Gesture.Pan){pan=initialPan+(p-start); Refresh();return;}
        if(gesture==Gesture.None)
        {
            var hit=Hit(p);
            Cursor=hit.line>=0 ? (hit.end>=0?Cursors.Hand:Cursors.SizeAll) : Guides?Cursors.Cross:Cursors.Arrow;
        }
        else
        {
            Map m=Screen, inverse=m.Inverse;
            Point Source(Point at)=>inverse.W(at)>0 ? Limit(inverse.At(at)) : Limit(inverse.At(start));
            if(gesture==Gesture.New)
                draft=new(draft.A,Source(p),Math.Abs(p.Y-start.Y)>Math.Abs(p.X-start.X));
            else
            {
                var old=Current.Lines[Selected];
                Vector delta=p-start;
                draft=old with {
                    A=gesture==Gesture.Move||End==0 ? Source(m.At(old.A)+delta) : old.A,
                    B=gesture==Gesture.Move||End==1 ? Source(m.At(old.B)+delta) : old.B
                };
            }
        }
        InvalidateVisual();
    }
    protected override void OnMouseMove(MouseEventArgs e)=>UpdateDrag(e.GetPosition(this));
    public void Cancel()
    {
        gesture=Gesture.None;
        if(IsMouseCaptured) ReleaseMouseCapture();
        InvalidateVisual();
    }
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if(!BusyDrawing) return;
        UpdateDrag(e.GetPosition(this));
        var op=gesture; Cancel();
        if(op==Gesture.Pan || (pointer-start).Length<.3) return;
        if((Screen.At(draft.A)-Screen.At(draft.B)).Length<10)
        { Message?.Invoke("Draw a longer guide for a precise correction.");return; }
        if(op==Gesture.New)
        {
            if(Current.Lines.Count(l=>l.Vertical==draft.Vertical)>=2)
            { Message?.Invoke("Two guides already follow this direction. Move an existing dot.");return; }
            Selected=Current.Lines.Length;End=1;
            Changed?.Invoke(Current with {Lines=[..Current.Lines,draft]});
            if(Selected>=Current.Lines.Length) Selected=-1;
            SelectionChanged?.Invoke();
        }
        else Replace(draft);
    }
    void Replace(Guide line)
    {
        Guide[] copy=[..Current.Lines];copy[Selected]=line;
        Changed?.Invoke(Current with{Lines=copy});
    }
    public void Nudge(Vector d)
    {
        if(Selected<0 || BusyDrawing || !Guides) return;
        // A key press is exactly one source pixel, independent of the current magnification.
        var l=Current.Lines[Selected];
        var n=End==0?l with{A=Limit(l.A+d)}:l with{B=Limit(l.B+d)};
        if((n.A-n.B).Length>=1){Replace(n);FlashLoupe();}
    }
    public void Remove()
    {
        if(Selected<0 || BusyDrawing) return;
        Changed?.Invoke(Current with{Lines=Current.Lines.Where((_,i)=>i!=Selected).ToArray()});
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
        if(ImageData==null || ActualWidth<52 || ActualHeight<52) return;
        var frame=Frame;
        dc.DrawRectangle(Checker,null,Rect.Intersect(frame,new Rect(RenderSize)));
        if(tile!=null) dc.DrawImage(tile,tileRect);
        if(GridLines)
        {
            // Light and dark strokes remain legible on both bright and shadowed areas.
            foreach(var pen in new[]{new Pen(Paint("#55000000"),2),new Pen(Paint("#88FFFFFF"),.8)})
            for(int i=1;i<8;i++)
            {
                double u=frame.Left+frame.Width*i/8,v=frame.Top+frame.Height*i/8;
                dc.DrawLine(pen,new(u,frame.Top),new(u,frame.Bottom));
                dc.DrawLine(pen,new(frame.Left,v),new(frame.Right,v));
            }
        }
        if(!Guides)return;
        var map=Screen;
        var hit=Hit(pointer);
        for(int i=0;i<Current.Lines.Length;i++)
            DrawLine(dc,map,i==Selected && gesture is Gesture.Move or Gesture.Point?draft:Current.Lines[i],i,hit);
        if(gesture==Gesture.New) DrawLine(dc,map,draft,-1,hit);
        if(!Loupe)return;
        if(keyLoupe.IsEnabled && Selected>=0 && Selected<Current.Lines.Length)
        {
            var line=Current.Lines[Selected];
            DrawLoupe(dc,map.At(End==0?line.A:line.B),line);
        }
        else if(gesture is Gesture.Point or Gesture.New || (IsMouseOver && gesture==Gesture.None && hit.end>=0))
        {
            var line=gesture==Gesture.None ? Current.Lines[hit.line] : draft;
            int end=gesture==Gesture.None ? hit.end:End;
            DrawLoupe(dc,map.At(end==0?line.A:line.B),line);
        }
    }

    void DrawLine(DrawingContext dc,Map map,Guide l,int i,(int line,int end) hover)
    {
        Point a=map.At(l.A),b=map.At(l.B);
        if((a-b).Length<.01)return;
        Brush color=l.Vertical?Pink:Green;
        if(i==Selected || i==hover.line)
        {
            Vector v=b-a;v.Normalize();v*=Frame.Width+Frame.Height;
            dc.PushClip(new RectangleGeometry(Frame));
            dc.DrawLine(new Pen(Paint("#BDFFFFFF"),1){DashStyle=DashStyles.Dash},a-v,b+v);
            dc.Pop();
        }
        dc.DrawLine(new Pen(Paint("#B0000000"),3.4),a,b);
        dc.DrawLine(new Pen(color,1.9){DashStyle=new DashStyle([5,2],0)},a,b);
        for(int j=0;j<2;j++)
        {
            Point pt=j==0?a:b;
            bool chosen=i==Selected&&j==End;
            double radius=chosen || (hover.line==i && hover.end==j)?7:5;
            if(chosen) dc.DrawEllipse(null,new Pen(color,1.5),pt,10,10);
            dc.DrawEllipse(Brushes.Black,new Pen(Brushes.Black,3),pt,radius,radius);
            dc.DrawEllipse(chosen?color:Paint("#DB1C2126"),new Pen(Brushes.White,1.6),pt,radius,radius);
        }
    }

    // Sample the original directly, including subpixel detail missing from a fitted preview.
    void DrawLoupe(DrawingContext dc,Point pt,Guide line)
    {
        // Off-screen handles can be retrieved with the A/B buttons instead of floating a detached lens.
        if(!new Rect(RenderSize).Contains(pt))return;
        const int n=156;
        Point center=new(pt.X+(pt.X+201<ActualWidth?111:-111),Math.Clamp(pt.Y,85,Math.Max(85,ActualHeight-85)));
        var box=new Rect(center.X-n/2,center.Y-n/2,n,n);
        var inv=Screen.Inverse*Map.Shift(pt.X,pt.Y)*Map.Scale(.25,.25)*Map.Shift(-n/2,-n/2);
        var crop=ImageData!.Warp(inv,n,n).Bitmap();
        dc.DrawRoundedRectangle(Brushes.Black,new Pen(Brushes.Black,6),box,7,7);
        dc.PushClip(new RectangleGeometry(box,7,7));dc.DrawImage(crop,box);
        Vector v=Screen.At(line.B)-Screen.At(line.A);
        if(v.Length>0)
        {
            v.Normalize();v*=120;
            dc.DrawLine(new Pen(line.Vertical?Pink:Green,1.5),center-v,center+v);
        }
        dc.DrawEllipse(null,new Pen(Brushes.Black,3),center,5,5);
        dc.DrawEllipse(null,new Pen(Brushes.White,1.4),center,5,5);
        dc.Pop();dc.DrawRoundedRectangle(null,new Pen(Mint,1.5),box,7,7);
    }
}
