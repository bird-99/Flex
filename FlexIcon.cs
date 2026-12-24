using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// The slash distinguishes the off state without relying on color.
internal static class FlexIcon {
    internal static readonly Color Green=Color.FromArgb(0,116,100);
    internal static readonly Color Gray=Color.FromArgb(79,92,109);

    internal static void Pill(Graphics g,Brush brush,RectangleF r,float radius) {
        float d=radius*2;
        using(var path=new GraphicsPath()) {
            path.AddArc(r.Left,r.Top,d,d,180,90);
            path.AddArc(r.Right-d,r.Top,d,d,270,90);
            path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
            path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
            path.CloseFigure();
            g.FillPath(brush,path);
        }
    }
    internal static void Draw(Graphics g,float x,float y,float side,bool on) {
        GraphicsState saved=g.Save();
        g.TranslateTransform(x,y);
        g.ScaleTransform(side/32f,side/32f);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        Color bg=on?Green:Gray;
        using(var fill=new SolidBrush(bg))
        using(var white=new Pen(Color.White,2.1f))
        using(var gap=new Pen(bg,5)) {
            Pill(g,fill,new RectangleF(0,0,32,32),8);
            for(int j=0;j<2;j++) for(int i=0;i<5;i++)
                Pill(g,Brushes.White,new RectangleF(5.5f+i*4.5f,8+j*5,3,3),0.7f);
            Pill(g,Brushes.White,new RectangleF(8,19,16,3),1.2f);
            if(!on) {
                gap.StartCap=gap.EndCap=white.StartCap=white.EndCap=LineCap.Round;
                g.DrawLine(gap,6,6,26,26);
                g.DrawLine(white,6,6,26,26);
            }
        }
        g.Restore(saved);
    }
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
    internal static Icon Make(bool on,int size) {
        using(var image=new Bitmap(size,size,PixelFormat.Format32bppArgb)) {
            using(var g=Graphics.FromImage(image)) Draw(g,0,0,size,on);
            IntPtr h=image.GetHicon();
            try { using(var icon=Icon.FromHandle(h)) return (Icon)icon.Clone(); }
            finally { DestroyIcon(h); }
        }
    }
#if BUILD_ICON
    // Only the build helper has this entry point. Keep the .ico beside it in obj.
    static void Main() {
        string path=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Flex.ico");
        using(var file=System.IO.File.Create(path))
        using(var icon=Make(true,48)) icon.Save(file);
    }
#endif
}
