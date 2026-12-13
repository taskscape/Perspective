using System.Windows;
using System.IO;
using Plumb;

static class Program
{
    static int checks;
    static void Check(bool success,string label)
    {
        if(!success)throw new Exception(label);
        checks++;
    }

    [STAThread]
    static void Main(string[] args)
    {
        // Cover every possible two-, three- and four-guide combination on a calibrated chart.
        Point Project(int x,int y)=>PracticeScene.Distortion.At(new(x,y));
        Guide[] guides=[new(Project(355,264),Project(355,1020),true),
                        new(Project(1445,1020),Project(1445,264),true),
                        new(Project(435,310),Project(1300,310),false),
                        new(Project(1300,914),Project(435,914),false)];
        double worst=0;
        for(int mask=0;mask<16;mask++)
        {
            Guide[] lines=guides.Where((_,i)=>(mask&(1<<i))!=0).ToArray();
            var map=Map.Build(Edit.Empty with{Lines=lines},1800,1200);
            foreach(var l in lines)
            {
                var a=map.At(l.A);var b=map.At(l.B);
                var error=lines.Length<2?(a-l.A).Length:Math.Abs(l.Vertical?a.X-b.X:a.Y-b.Y);
                worst=Math.Max(worst,error);
                Check(error<1e-8,"alignment "+mask);
                Check((map.Inverse.At(a)-l.A).Length<1e-8,"inverse "+mask);
            }
            // With auto-crop, the full output rectangle must lie on the source plane.
            foreach(int x in new[]{0,1800})
            foreach(int y in new[]{0,1200})
            {
                var p=map.Inverse.At(new(x,y));
                Check(p.X>=-1e-6&&p.Y>=-1e-6&&p.X<=1800.000001&&p.Y<=1200.000001,"crop "+mask);
            }
        }
        Console.WriteLine($"Worst alignment error: {worst:E2} pixels");
        // Check the portrait path, sensitivity to a single moved endpoint and slider composition.
        var portrait=guides.Select(l=>new Guide(new(l.A.Y,l.A.X),new(l.B.Y,l.B.X),!l.Vertical)).ToArray();
        var upright=Map.Build(Edit.Empty with{Lines=portrait},1200,1800);
        foreach(var line in portrait)
        {
            var delta=upright.At(line.A)-upright.At(line.B);
            Check(Math.Abs(line.Vertical?delta.X:delta.Y)<1e-8,"portrait");
        }
        var revised=(Guide[])portrait.Clone();
        revised[0]=revised[0] with{B=revised[0].B+new Vector(0,1)};
        var changed=Map.Build(Edit.Empty with{Lines=revised},1200,1800);
        Check((changed.At(revised[0].A)-upright.At(revised[0].A)).Length>1e-5,"one pixel nudge");
        for(int i=0;i<8;i++)
        {
            var state=Edit.Empty with{Lines=portrait};
            state.Values[i]+=i==0?-20:5;
            var map=Map.Build(state,1200,1800);
            var probe=new Point(231,745);
            Check((map.At(probe)-upright.At(probe)).Length>0.01,"adjustment "+i);
            Check((map.Inverse.At(map.At(probe))-probe).Length<1e-8,"adjustment inverse "+i);
        }
        try {Map.Build(Edit.Empty with{Lines=[guides[0],guides[0]]},1800,1200);Check(false,"duplicate accepted");}
        catch(ArgumentException){checks++;}
        // Ensure all eight rotation and reflection variants retain each pixel.
        var tiny=new Photo(2,3,[1,2,3,4,5,6]);
        for(int i=1;i<=8;i++)
            Check(tiny.Orient(i).Orient(i==6?8:i==8?6:i).Pixels.SequenceEqual(tiny.Pixels),"orientation "+i);
        var chart=PracticeScene.Create();
        Check(chart.Warp(Map.Unit,1800,1200,true).Pixels.SequenceEqual(chart.Pixels),"identity warp");
        var correction=Map.Build(Edit.Empty with{Lines=guides},1800,1200);
        var output=args.Length==0?Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString()):args[0];
        Directory.CreateDirectory(output);
        foreach(string ext in new[]{"png","tif","bmp","jpg"})
        {
            var name=Path.Combine(output,"test."+ext);
            chart.Save(name,correction);
            var read=Photo.Open(name);
            Check(read.Width==1800&&read.Height==1200,ext+" size");
            Check(read.Pixels.All(p=>p>>24==255),ext+" coverage");
            Check(read.Pixels.Distinct().Count()>50,ext+" content");
            Console.WriteLine($"Export and decode passed for {ext}");
            if(args.Length==0)File.Delete(name);
        }
        var alpha=new Photo(2,1,[0x80800000,0]);
        var file=Path.Combine(output,"alpha.png");
        alpha.Save(file,Map.Unit);
        Check(Photo.Open(file).Pixels.SequenceEqual(alpha.Pixels),"transparency");
        try{chart.Save(file,correction,file);Check(false,"overwrote source");}
        catch(IOException){checks++;}
        if(args.Length==0){File.Delete(file);Directory.Delete(output);}
        Console.WriteLine($"Passed {checks} checks");
    }
}
