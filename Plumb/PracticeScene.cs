using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Plumb;

public static class PracticeScene
{
    // A purpose-built architectural test chart supplies long verticals and level courses.
    // Its known distortion doubles as a reproducible test case without bundling private photos.
    public static Map Distortion=>Map.Shift(900,600)*new Map(1,.025,0,-.045,1,0,.000045,-.00024,1)*Map.Shift(-900,-600);
    public static Photo Create()
    {
        DrawingVisual scene=new();
        using(var dc=scene.RenderOpen())
        {
            static Color C(string value)=>(Color)ColorConverter.ConvertFromString("#"+value);
            static Brush Ink(string value)=>new SolidColorBrush(C(value));
            void Box(int x,int y,int width,int height,string color)=>dc.DrawRectangle(Ink(color),null,new(x,y,width,height));
            // Draw beyond the frame so perspective never exposes a blank edge.
            dc.PushTransform(new TranslateTransform(600,600));
            dc.DrawRectangle(new LinearGradientBrush(C("347B9E"),C("F3D0A1"),90),null,new(-600,-600,3000,2400));
            dc.DrawEllipse(Ink("FFDF95"),null,new Point(345,241),130,130);
            Box(-600,875,3000,925,"B56450");Box(-600,890,3000,910,"E89C73");
            for(int i=-5;i<19;i++){Box(i*130,945,70,130,"23535D");Box(i*130,945,70,14,"133842");}
            Box(355,264,1090,1290,"FFF1CD");Box(355,282,1090,1270,"EFBE8C");
            Box(554,175,692,1270,"FFF1CD");Box(554,191,692,1280,"F4D6AB");
            Box(670,108,460,1260,"FFF1CD");Box(670,124,460,1240,"F8E3BA");
            Box(685,134,430,138,"C76446");
            dc.DrawText(new FormattedText("MERIDIAN",CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                new Typeface("Georgia"),70,Ink("FFF1CD"),1){TextAlignment=TextAlignment.Center},new(900,158));
            Box(355,295,1090,31,"C16648");Box(355,291,1090,14,"FFF1CD");
            for(int row=0;row<4;row++)
            {
                int y=350+row*220;
                for(int col=0;col<6;col++)
                {
                    int x=399+col*174;
                    Box(x-8,y-8,146,176,"FFE5B5");Box(x,y,130,160,"153846");
                    Box(x+8,y+12,114,148,"235565");Box(x+8,y+48,114,112,"397887");
                    Box(x+61,y,8,160,"183C4A");Box(x,y+47,130,6,"183C4A");
                    Box(x-11,y+158,152,15,"BA6148");Box(x-11,y+158,152,6,"FFF1CD");
                }
                Box(355,y+184,1090,18,"CD7953");Box(355,y+179,1090,11,"FFF1CD");
            }
            dc.Pop();
        }
        var image=new RenderTargetBitmap(3000,2400,96,96,PixelFormats.Pbgra32);
        image.Render(scene);
        var source=Photo.Read(image);
        // WPF glyph smoothing can leave alpha 254 on the opaque sign. Normalize the
        // chart alone so the coverage test can detect even a single missing edge pixel.
        for(int i=0;i<source.Pixels.Length;i++) source.Pixels[i]|=0xFF000000;
        return source.Warp(Map.Shift(600,600)*Distortion.Inverse,1800,1200,true);
    }
}
