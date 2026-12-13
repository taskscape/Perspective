using Microsoft.Win32;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Plumb;

public partial class MainWindow : Window
{
    readonly Stack<Edit> undo=new(),redo=new();
    readonly List<(Slider input,TextBlock label)> settings=[];
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(4)};
    string? path;
    bool syncing,working;
    Edit saved=Edit.Empty;
    Edit? beforeSlider;
    Edit State=>CanvasView.Current;
    bool LoadedPhoto=>CanvasView.ImageData!=null;

    public MainWindow()
    {
        InitializeComponent();
        // Keep document edits separate from display choices such as zoom and grid visibility.
        CanvasView.Changed+=Commit;
        CanvasView.SelectionChanged+=UpdateSelection;
        CanvasView.ViewChanged+=UpdateView;
        CanvasView.Message+=Notify;
        timer.Tick+=(_,_)=>{timer.Stop(); Toast.Visibility=Visibility.Collapsed;};
        MakeSliders();
        UpdateAll();
    }
    void Ready(object sender,RoutedEventArgs e)
    {
        var args=Environment.GetCommandLineArgs();
        if(args.Length>1 && File.Exists(args[1])) LoadPath(args[1]);
    }
    void Notify(string text)
    {
        timer.Stop();Status.Text=text;Toast.Visibility=Visibility.Visible;
        if(!working)timer.Start();
    }
    void Busy(bool on,string text="")
    {
        working=on;Host.IsEnabled=!on;Mouse.OverrideCursor=on?Cursors.Wait:null;
        if(on)Notify(text);else Toast.Visibility=Visibility.Collapsed;
    }
    // Confirm only when edits could be lost. An already exported state may be closed directly.
    bool CanReplace()=>!LoadedPhoto || State==saved ||
        MessageBox.Show(this,"Discard the changes made since the last open or export?","Unsaved edits",
        MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    void ClosingApp(object? sender,CancelEventArgs e)=>e.Cancel=working||!CanReplace();
    void Open(object? sender,RoutedEventArgs? e)
    {
        OpenFileDialog dialog=new(){Title="Open photo",Filter="Photos|*.jpg;*.jpeg;*.png;*.tif;*.tiff;*.bmp|All files|*.*"};
        if(dialog.ShowDialog(this)==true)LoadPath(dialog.FileName);
    }
    void DropFile(object sender,DragEventArgs e)
    {
        if(!working && e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length>0)LoadPath(files[0]);
    }
    async void LoadPath(string file)
    {
        if(working||!CanReplace())return;
        Busy(true,"Opening photo…");
        try { var photo=await Task.Run(()=>Photo.Open(file)); LoadPhoto(photo,file); }
        catch(Exception ex){MessageBox.Show(this,ex.Message,"Could not open photo",MessageBoxButton.OK,MessageBoxImage.Warning);}
        finally {Busy(false);CanvasView.Focus();}
    }
    void Practice(object sender,RoutedEventArgs e)=>LoadPhoto(PracticeScene.Create(),null);
    void LoadPhoto(Photo photo,string? file)
    {
        path=file;undo.Clear();redo.Clear();
        Welcome.Visibility=Visibility.Collapsed;Side.Visibility=Visibility.Visible;
        FileName.Text=file==null?"Practice • The Meridian":Path.GetFileName(file);
        Dimensions.Text=$"{photo.Width} × {photo.Height} px";
        Footer.Text="Scroll to zoom   ·   Space + drag to pan";
        GuideCheck.IsChecked=CanvasView.Guides=true;
        CanvasView.Load(photo);saved=State;
        UpdateAll();CanvasView.Focus();
    }
    async void Export(object? sender,RoutedEventArgs? e)
    {
        if(working || CanvasView.ImageData is not Photo photo)return;
        // Match the source extension by default and always offer a new name.
        var ext=Path.GetExtension(path)?.ToLowerInvariant();
        SaveFileDialog dialog=new(){
            Title="Export corrected copy",FileName=(path==null?"Meridian":Path.GetFileNameWithoutExtension(path))+"-corrected",
            Filter="JPEG photo|*.jpg;*.jpeg|PNG image|*.png|TIFF image|*.tif;*.tiff|Bitmap|*.bmp",
            FilterIndex=ext switch{".png"=>2,".tif" or ".tiff"=>3,".bmp"=>4,null=>2,_=>1},
            AddExtension=true,OverwritePrompt=true
        };
        if(path!=null)dialog.InitialDirectory=Path.GetDirectoryName(Path.GetFullPath(path));
        if(dialog.ShowDialog(this)!=true)return;
        string target=dialog.FileName;
        var transform=CanvasView.Correction;
        Busy(true,"Rendering the full-resolution copy…");
        try
        {
            await Task.Run(()=>photo.Save(target,transform,path));
            saved=State; Busy(false);Notify("Exported  "+Path.GetFileName(target));
        }
        catch(Exception ex){Busy(false);MessageBox.Show(this,ex.Message,"Export failed",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }

    // Reject invalid geometry before writing history, leaving the last usable edit on screen.
    void Commit(Edit next)
    {
        var old=State;
        try {CanvasView.Apply(next);}
        catch(ArgumentException ex){Notify(ex.Message);UpdateAll();return;}
        undo.Push(old);redo.Clear();UpdateAll();
        // Keep repeated endpoint nudges clear of notifications covering the image.
        if(next.Lines.Length>=2 && next.Lines.Length>old.Lines.Length && CanvasView.Original)
            Notify("Editing the original. Choose Corrected to see the result.");
    }
    void Travel(Stack<Edit> from,Stack<Edit> to)
    {
        if(from.Count==0 || CanvasView.BusyDrawing)return;
        to.Push(State);CanvasView.Apply(from.Pop());UpdateAll();
    }
    void Undo(object? sender,RoutedEventArgs? e)=>Travel(undo,redo);
    void Redo(object? sender,RoutedEventArgs? e)=>Travel(redo,undo);
    void Reset(object sender,RoutedEventArgs e){Commit(Edit.Empty);CanvasView.SetOriginal(false);CanvasView.Fit();}
    void Clear(object sender,RoutedEventArgs e)=>Commit(State with{Lines=[]});
    void Options(object? sender,RoutedEventArgs? e)
    {
        CanvasView.Guides=GuideCheck.IsChecked==true;CanvasView.GridLines=GridCheck.IsChecked==true;
        CanvasView.Loupe=Magnify.IsChecked==true;
        if(State.Fill!=(Fill.IsChecked==true))Commit(State with{Fill=Fill.IsChecked==true});
        CanvasView.InvalidateVisual();UpdateSelection();CanvasView.Focus();
    }
    void Switch(object sender,RoutedEventArgs e){CanvasView.SetOriginal(sender==Source);CanvasView.Focus();}
    void FitView(object? sender,RoutedEventArgs? e)=>CanvasView.Fit();
    void Actual(object? sender,RoutedEventArgs? e)=>CanvasView.Zoom(100/CanvasView.Percent);
    void Bigger(object sender,RoutedEventArgs e)=>CanvasView.Zoom(1.25);
    void Smaller(object sender,RoutedEventArgs e)=>CanvasView.Zoom(.8);
    void Highlight(Button b,bool picked)=>b.Style=picked?(Style)FindResource("Primary"):(Style)FindResource(typeof(Button));
    void UpdateView()
    {
        ZoomLabel.Text=$"{CanvasView.Percent:0.#}%";
        Highlight(Source,CanvasView.Original);Highlight(Result,!CanvasView.Original);
    }
    void UpdateAll()
    {
        syncing=true;
        UndoBtn.IsEnabled=undo.Count>0;RedoBtn.IsEnabled=redo.Count>0;
        ExportBtn.IsEnabled=LoadedPhoto;ResetBtn.IsEnabled=LoadedPhoto && (undo.Count>0 || State.Lines.Length>0);
        ZoomBar.Visibility=Compare.Visibility=LoadedPhoto?Visibility.Visible:Visibility.Collapsed;
        Fill.IsChecked=State.Fill;ClearBtn.IsEnabled=State.Lines.Length>0;
        int v=State.Lines.Count(l=>l.Vertical);
        VerticalCount.Text=$"Vertical   {v}/2";HorizontalCount.Text=$"Horizontal   {State.Lines.Length-v}/2";
        for(int i=0;i<settings.Count;i++){settings[i].input.Value=State.Values[i];SetLabel(i);}
        syncing=false;UpdateSelection();UpdateView();
    }
    void PickEnd(object sender,RoutedEventArgs e)
    {
        CanvasView.Reveal(sender==First?0:1);CanvasView.Focus();
    }

    // List every guide so overlapping or off-frame handles can still be selected and removed.
    void UpdateSelection()
    {
        int count=State.Lines.Length,selected=CanvasView.Selected;
        Hint.Text=!CanvasView.Guides?"Turn on Show guides to edit the dots.":count switch
        {
            0=>path==null?"Drag along the left and right sides of the building. Trace each slanted edge.":"Drag along two edges that should be vertical or horizontal.",
            1=>"Draw a second guide to correct the photo. Shift + drag to start at a shared corner.",
            _=>"Drag either dot to refine a guide. Drag the middle to move the line."
        };
        Rows.Children.Clear();
        for(int i=0;i<count;i++)
        {
            int index=i;
            bool vertical=State.Lines[i].Vertical;
            int number=State.Lines.Take(i+1).Count(l=>l.Vertical==vertical);
            DockPanel row=new(){Margin=new Thickness(0,2,0,2)};
            Button remove=new(){Content="×",FontSize=17,ToolTip="Remove guide",Style=(Style)FindResource("Quiet"),Padding=new Thickness(10,2,10,2)};
            remove.Click+=(_,_)=>{CanvasView.Select(index,0);CanvasView.Remove();CanvasView.Focus();};
            DockPanel.SetDock(remove,Dock.Right);row.Children.Add(remove);
            Button choose=new(){Content=(vertical?"│   Vertical ":"─   Horizontal ")+number,Padding=new Thickness(8,5,8,5)};
            Highlight(choose,i==selected);
            choose.Click+=(_,_)=>{GuideCheck.IsChecked=CanvasView.Guides=true;CanvasView.Select(index,0);CanvasView.Focus();};
            row.Children.Add(choose);Rows.Children.Add(row);
        }
        DotTools.Visibility=selected>=0 && selected<count && CanvasView.Guides?Visibility.Visible:Visibility.Collapsed;
        Highlight(First,CanvasView.End==0);Highlight(Last,CanvasView.End==1);
    }

    void ToggleFine(object sender,RoutedEventArgs e)
    {
        bool expand=!Sliders.IsVisible;
        Sliders.Visibility=expand?Visibility.Visible:Visibility.Collapsed;
        Fine.Content=expand?"−   Fine adjustments":"＋   Fine adjustments";
    }
    void SetLabel(int i)=>settings[i].label.Text=settings[i].input.Value.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture);
    void MakeSliders()
    {
        // Treat each drag as one undo step. Double clicking the label restores its neutral value.
        (string title,double low,double high,double step)[] specs=[
            ("Guide strength",0,100,1),("Vertical",-100,100,1),("Horizontal",-100,100,1),
            ("Rotate (°)",-45,45,.1),("Aspect",-100,100,1),("Scale (%)",50,200,1),
            ("Offset X (%)",-50,50,.1),("Offset Y (%)",-50,50,.1)];
        foreach(var (title,low,high,step) in specs)
        {
            int i=settings.Count;
            Grid row=new();
            TextBlock caption=new(){Text=title,ToolTip="Double-click to reset",Cursor=Cursors.Hand};
            TextBlock value=new(){HorizontalAlignment=HorizontalAlignment.Right,Foreground=(Brush)FindResource("Accent")};
            row.Children.Add(caption);row.Children.Add(value);Sliders.Children.Add(row);
            Slider input=new(){Minimum=low,Maximum=high,TickFrequency=step,IsSnapToTickEnabled=true,SmallChange=step,
                IsMoveToPointEnabled=true,Margin=new Thickness(0,3,0,12),Foreground=(Brush)FindResource("Accent")};
            settings.Add((input,value));Sliders.Children.Add(input);
            caption.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2)input.Value=Edit.Empty.Values[i];};
            input.PreviewMouseLeftButtonDown+=(_,_)=>beforeSlider=State;
            input.ValueChanged+=(_,_)=>
            {
                if(syncing || !LoadedPhoto)return;
                double[] values=[..State.Values];values[i]=input.Value;SetLabel(i);
                var next=State with{Values=values};
                if(beforeSlider==null)Commit(next);
                else try{CanvasView.Apply(next);}catch(ArgumentException ex){Notify(ex.Message);}
            };
            input.AddHandler(Mouse.PreviewMouseUpEvent,new MouseButtonEventHandler((_,_)=>FinishSlider()),true);
            input.LostMouseCapture+=(_,_)=>FinishSlider();
        }
    }
    void FinishSlider()
    {
        if(beforeSlider==null)return;
        if(beforeSlider!=State){undo.Push(beforeSlider);redo.Clear();}
        beforeSlider=null;UpdateAll();
    }

    // Global shortcuts stay available after clicking an endpoint selector or toolbar button.
    void KeyPressed(object sender,KeyEventArgs e)
    {
        if(working)return;
        bool ctrl=Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool shift=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        if(e.Key==Key.Escape){CanvasView.Cancel();e.Handled=true;return;}
        if(CanvasView.BusyDrawing || beforeSlider!=null)return;
        if(ctrl && e.Key==Key.O){Open(null,null);e.Handled=true;return;}
        if(!LoadedPhoto)return;
        if(ctrl)
        {
            switch(e.Key)
            {
                case Key.S:Export(null,null);break;
                case Key.Z:if(shift)Redo(null,null);else Undo(null,null);break;
                case Key.Y:Redo(null,null);break;
                case Key.D0:FitView(null,null);break;
                case Key.D1:Actual(null,null);break;
                default:return;
            }
        }
        else
        {
            if(Keyboard.FocusedElement is Slider && e.Key is Key.Left or Key.Up or Key.Right or Key.Down)return;
            double n=shift?10:1;
            switch(e.Key)
            {
                case Key.V:GuideCheck.IsChecked=!GuideCheck.IsChecked;Options(null,null);break;
                case Key.G:GridCheck.IsChecked=!GridCheck.IsChecked;Options(null,null);break;
                case Key.L:Magnify.IsChecked=!Magnify.IsChecked;Options(null,null);break;
                case Key.OemBackslash:case Key.Oem5:CanvasView.SetOriginal(!CanvasView.Original);break;
                case Key.Delete:if(CanvasView.Guides) CanvasView.Remove();break;
                case Key.Left:CanvasView.Nudge(new(-n,0));break;
                case Key.Right:CanvasView.Nudge(new(n,0));break;
                case Key.Up:CanvasView.Nudge(new(0,-n));break;
                case Key.Down:CanvasView.Nudge(new(0,n));break;
                case Key.Space:CanvasView.Focus();break;
                default:return;
            }
        }
        e.Handled=true;
    }
}
