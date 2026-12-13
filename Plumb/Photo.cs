using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Plumb;

// Use premultiplied samples throughout so transparent PNG edges stay free of dark fringes.
public sealed record Photo(int Width, int Height, uint[] Pixels)
{
    public static Photo Open(string path)
    {
        using var stream=File.OpenRead(path);
        var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnDemand);
        var frame=decoder.Frames[0];
        // Apply camera orientation before measuring lines. The exported pixels are already upright.
        int orientation=1;
        try
        {
            if (frame.Metadata is BitmapMetadata meta)
                orientation=Convert.ToInt32(meta.GetQuery("/app1/ifd/{ushort=274}") ??
                                            meta.GetQuery("/ifd/{ushort=274}") ?? 1);
        }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException or System.Runtime.InteropServices.COMException)
        { /* Optional metadata can be absent or malformed on otherwise valid pictures. */ }
        var photo=Read(frame);
        return photo.Orient(orientation);
    }

    public static Photo Read(BitmapSource source)
    {
        int w=source.PixelWidth,h=source.PixelHeight;
        if ((long)w*h>160_000_000) throw new ArgumentException("Choose a photo of 160 megapixels or less.");
        if(source.Format!=PixelFormats.Pbgra32)
            source=new FormatConvertedBitmap(source,PixelFormats.Pbgra32,null,0);
        uint[] pixels=new uint[w*h];
        source.CopyPixels(pixels,w*4,0);
        return new(w,h,pixels);
    }

    public Photo Orient(int o)
    {
        if(o is <2 or >8) return this;
        int w=o>=5 ? Height : Width, h=o>=5 ? Width : Height;
        uint[] result=new uint[w*h];
        // Mirrored orientations also occur in selfies and scanned TIFF files.
        for(int y=0;y<Height;y++)
        for(int x=0;x<Width;x++)
        {
            int u=o is 2 or 3 or 7 or 8 ? Width-1-x : x;
            int v=o is 3 or 4 or 6 or 7 ? Height-1-y : y;
            result[o>=5 ? u*w+v : v*w+u]=Pixels[y*Width+x];
        }
        return new(w,h,result);
    }

    public BitmapSource Bitmap()
    {
        var b=BitmapSource.Create(Width,Height,96,96,PixelFormats.Pbgra32,null,Pixels,Width*4);
        b.Freeze();
        return b;
    }

    // Map destination pixel centers back to the original. Row parallelism keeps the UI responsive.
    public Photo Warp(Map inverse,int w,int h,bool quality=false,CancellationToken cancel=default)
    {
        uint[] result=new uint[checked(w*h)];
        var options=new ParallelOptions { CancellationToken=cancel, MaxDegreeOfParallelism=Math.Max(1,Environment.ProcessorCount-1) };
        Parallel.For(0,h,options,y=>
        {
            double u=inverse.A*.5+inverse.B*(y+.5)+inverse.C;
            double v=inverse.D*.5+inverse.E*(y+.5)+inverse.F;
            double z=inverse.G*.5+inverse.H*(y+.5)+inverse.I;
            for(int x=0;x<w;x++,u+=inverse.A,v+=inverse.D,z+=inverse.G)
            {
                if(z<=0) continue;
                double sx=u/z, sy=v/z;
                if(sx<0 || sy<0 || sx>=Width || sy>=Height) continue;
                sx=Math.Max(0,sx-.5); sy=Math.Max(0,sy-.5);
                int i=(int)sx, j=(int)sy;
                result[y*w+x]=quality ? Cubic(i,j,sx-i,sy-j) : Linear(i,j,sx-i,sy-j);
            }
        });
        return new(w,h,result);
    }

    // Packed two-channel interpolation reduces CPU cost while panning and moving sliders.
    static uint Mix(uint a,uint b,uint k)
    {
        const uint mask=0x00ff00ff;
        uint rb=(((a&mask)*(256-k)+(b&mask)*k+0x800080)>>8)&mask;
        uint ag=((((a>>8)&mask)*(256-k)+((b>>8)&mask)*k+0x800080)>>8)&mask;
        return rb|(ag<<8);
    }
    uint Linear(int x,int y,double dx,double dy)
    {
        int a=y*Width+x, b=a+(x+1<Width?1:0), d=y+1<Height?Width:0;
        uint k=(uint)(dx*256);
        return Mix(Mix(Pixels[a],Pixels[b],k),Mix(Pixels[a+d],Pixels[b+d],k),(uint)(dy*256));
    }

    // Catmull-Rom interpolation retains fine detail when exporting and clamps at image edges.
    static void Kernel(Span<double> k,double t)
    {
        k[0]=-.5*t*(1-t)*(1-t); k[1]=1+t*t*(1.5*t-2.5);
        k[2]=t*(.5+t*(2-1.5*t)); k[3]=-.5*t*t*(1-t);
    }
    uint Cubic(int x,int y,double dx,double dy)
    {
        Span<double> kx=stackalloc double[4], ky=stackalloc double[4];
        Kernel(kx,dx); Kernel(ky,dy);
        double b=0,g=0,r=0,a=0;
        for(int j=0;j<4;j++)
        {
            int row=Math.Clamp(y+j-1,0,Height-1)*Width;
            for(int i=0;i<4;i++)
            {
                double k=kx[i]*ky[j];
                uint p=Pixels[row+Math.Clamp(x+i-1,0,Width-1)];
                b+=k*(p&255);g+=k*((p>>8)&255);r+=k*((p>>16)&255);a+=k*(p>>24);
            }
        }
        uint alpha=(uint)Math.Clamp(a+.5,0,255);
        return alpha<<24 | (uint)Math.Clamp(r+.5,0,alpha)<<16 |
               (uint)Math.Clamp(g+.5,0,alpha)<<8 | (uint)Math.Clamp(b+.5,0,alpha);
    }

    public void Save(string path,Map forward,string? original=null)
    {
        // Encode into a sibling temporary file first so failures never truncate an existing copy.
        if(original!=null && string.Equals(Path.GetFullPath(path),Path.GetFullPath(original),StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a different file name to keep the original safe.");
        BitmapEncoder encoder=Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg"=>new JpegBitmapEncoder { QualityLevel=96 },
            ".png"=>new PngBitmapEncoder(),
            ".bmp"=>new BmpBitmapEncoder(),
            ".tif" or ".tiff"=>new TiffBitmapEncoder { Compression=TiffCompressOption.Zip },
            _=>throw new IOException("Use a JPEG, PNG, BMP or TIFF extension.")
        };
        var output=Warp(forward.Inverse,Width,Height,true);
        // Composite unsupported alpha on white only for the two opaque formats.
        bool opaque=encoder is JpegBitmapEncoder or BmpBitmapEncoder;
        if(opaque)
            for(int i=0;i<output.Pixels.Length;i++)
                output.Pixels[i]+=(255-(output.Pixels[i]>>24))*0x01010101u;
        BitmapSource bitmap=new FormatConvertedBitmap(output.Bitmap(),opaque?PixelFormats.Bgr24:PixelFormats.Bgra32,null,0);
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        string temp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,Path.GetRandomFileName());
        try
        {
            using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write)) encoder.Save(file);
            File.Move(temp,path,true);
        }
        finally { if(File.Exists(temp)) File.Delete(temp); }
    }
}
