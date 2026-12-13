using System.Windows;

namespace Plumb;

// Store all guide endpoints in the unwarped image. Subsequent edits never bake in a preview.
public readonly record struct Guide(Point A, Point B, bool Vertical);
public record Edit(Guide[] Lines, double[] Values, bool Fill)
{
    public static Edit Empty => new([], [100, 0, 0, 0, 0, 100, 0, 0], true);
}

// Homogeneous coordinates allow one inverse lookup per pixel even after several adjustments.
public readonly record struct Map(double A, double B, double C, double D, double E, double F, double G, double H, double I)
{
    public static Map Unit => new(1,0,0, 0,1,0, 0,0,1);
    public static Map Scale(double x, double y) => new(x,0,0, 0,y,0, 0,0,1);
    public static Map Shift(double x, double y) => new(1,0,x, 0,1,y, 0,0,1);
    public double W(Point p) => G*p.X + H*p.Y + I;
    public Point At(Point p) => new((A*p.X+B*p.Y+C)/W(p), (D*p.X+E*p.Y+F)/W(p));

    // The adjugate differs from the inverse only by a homogeneous scale, which cancels on division.
    public Map Inverse => new(E*I-F*H,C*H-B*I,B*F-C*E, F*G-D*I,A*I-C*G,C*D-A*F, D*H-E*G,B*G-A*H,A*E-B*D);
    public static Map operator *(Map m, Map n) => new(
        m.A*n.A+m.B*n.D+m.C*n.G, m.A*n.B+m.B*n.E+m.C*n.H, m.A*n.C+m.B*n.F+m.C*n.I,
        m.D*n.A+m.E*n.D+m.F*n.G, m.D*n.B+m.E*n.E+m.F*n.H, m.D*n.C+m.E*n.F+m.F*n.I,
        m.G*n.A+m.H*n.D+m.I*n.G, m.G*n.B+m.H*n.E+m.I*n.H, m.G*n.C+m.H*n.F+m.I*n.I);

    // In centered pixel units, a vertical line x = m*y+b must have constant
    // (x+a*y)/(1+p*x+q*y). Equating coefficients gives a = b*(q-a*p)-m.
    // Two guides determine q-a*p even if the vanishing point is at infinity.
    static (double tilt, double skew) Solve(Guide[] guides, bool vertical)
    {
        (double slope, double intercept) Equation(Guide l)
        {
            Vector v = l.B-l.A;
            double m = vertical ? v.X/v.Y : v.Y/v.X;
            if (!double.IsFinite(m) || Math.Abs(m)>3)
                throw new ArgumentException("Move the ends closer to the intended direction.");
            return (m, vertical ? l.A.X-m*l.A.Y : l.A.Y-m*l.A.X);
        }
        if (guides.Length == 0) return (0,0);
        var (m,b) = Equation(guides[0]);
        if (guides.Length == 1) return (0,-m);
        var (n,c) = Equation(guides[1]);
        if (Math.Abs(b-c)<0.008)
            throw new ArgumentException("Place the two guides on separate edges, farther apart.");
        double tilt = (m-n)/(b-c);
        return (tilt,b*tilt-m);
    }

    public static Map Build(Edit edit, int width, int height)
    {
        // Use the same unit on both axes to preserve angles on portrait and landscape photos.
        double size = Math.Max(width,height)/2.0, x = width/(2*size), y = height/(2*size);
        Map center = Scale(1/size,1/size)*Shift(-width/2.0,-height/2.0);
        Map uncenter = Shift(width/2.0,height/2.0)*Scale(size,size);
        Map guided = Unit;
        var t = edit.Values;
        if (edit.Lines.Length >= 2)
        {
            var lines = edit.Lines.Select(l=>new Guide(center.At(l.A),center.At(l.B),l.Vertical)).ToArray();
            var vertical = lines.Where(l=>l.Vertical).ToArray();
            var horizontal = lines.Where(l=>!l.Vertical).ToArray();
            var (vTilt,a) = Solve(vertical,true);
            var (hTilt,b) = Solve(horizontal,false);
            // Without a perpendicular reference, keep the center locally orthogonal.
            if (vertical.Length==0) a=-b;
            if (horizontal.Length==0) b=-a;
            // Both guide families share the same denominator. Recover its coefficients
            // together or a small residual tilt remains on scenes with roll and keystone.
            double q=(vTilt+a*hTilt)/(1-a*b), p=(hTilt+b*vTilt)/(1-a*b);
            double k=t[0]/100;
            guided = new(1,k*a,0, k*b,1,0, k*p,k*q,1);
            if (1-a*b<0.08 || Math.Abs(p)*x+Math.Abs(q)*y>=0.985)
                throw new ArgumentException("These edges converge inside the frame. Try lines farther apart.");
            double norm=1/Math.Sqrt(1-k*k*a*b);
            guided=Scale(norm,norm)*guided;
        }
        // Keep manual adjustments independent so clearing the guides preserves framing choices.
        double r=t[3]*Math.PI/180, c=Math.Cos(r), s=Math.Sin(r);
        Map rotate=new(c,-s,0,s,c,0,0,0,1);
        Map tilt=new(1,0,0,0,1,0,t[2]*.0045,t[1]*.0045,1);
        double aspect=Math.Pow(2,t[4]/200);
        Map m=Scale(aspect,1/aspect)*rotate*tilt*guided;
        if (Math.Abs(m.G)*x+Math.Abs(m.H)*y>=.99)
            throw new ArgumentException("Reduce the perspective adjustment to keep the image in view.");

        // Fit a centered crop inside all four transformed edges. Check each inverse corner
        // inequality analytically so auto-fill never needs repeated trial renders.
        double zoom=1;
        if (edit.Fill)
        {
            Map inv=m.Inverse;
            foreach(double u in new[]{-x,x})
            foreach(double v in new[]{-y,y})
            {
                double bound=Math.Max(Math.Abs(inv.A*u+inv.B*v)/x,Math.Abs(inv.D*u+inv.E*v)/y);
                zoom=Math.Max(zoom,(bound-inv.G*u-inv.H*v)/inv.I);
            }
        }
        zoom*=t[5]/100;
        return uncenter*Shift(t[6]*x/50,t[7]*y/50)*Scale(zoom,zoom)*m*center;
    }
}
