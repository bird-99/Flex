using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class Placement {
    [StructLayout(LayoutKind.Sequential)] struct Rect {public int L,T,R,B;}
    [StructLayout(LayoutKind.Sequential)] struct Bar {
        public uint Size;
        public IntPtr Handle;
        public uint Callback,Edge;
        public Rect Bounds;
        public IntPtr Data;
    }
    [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint message,ref Bar data);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Rect bounds);

    internal static int BottomBar(Rectangle b) {
        Bar info=new Bar {Size=(uint)Marshal.SizeOf(typeof(Bar)),Edge=3,
            Bounds=new Rect{L=b.Left,T=b.Top,R=b.Right,B=b.Bottom}};

        // Even when hidden, the taskbar window retains its full height.
        IntPtr shelf=SHAppBarMessage(11,ref info);
        Rect r;
        if(shelf!=IntPtr.Zero && GetWindowRect(shelf,out r) && r.B>r.T && r.B-r.T<b.Height/3)
            return r.B-r.T;

        if(SHAppBarMessage(5,ref info)!=IntPtr.Zero && info.Edge==3) {
            r=info.Bounds;
            if(r.B==b.Bottom && r.L>=b.Left && r.R<=b.Right && r.B>r.T && r.B-r.T<b.Height/3)
                return r.B-r.T;
        }
        return 0;
    }
    internal static Point Anchor(Rectangle b,Rectangle work,Size window,double scale,int bar) {
        int pad=(int)Math.Ceiling(10*scale);

        // WorkingArea may already exclude a fixed taskbar.
        int reserved=bar;
        if(reserved<=0 && b.Bottom-work.Bottom<=3*scale) reserved=(int)Math.Ceiling(64*scale);
        int bottom=Math.Min(work.Bottom,b.Bottom-reserved);
        return new Point(Math.Max(work.Left,work.Right-window.Width-pad),
            Math.Max(work.Top,bottom-window.Height-pad));
    }
}

// A panel opened from the tray may never receive MouseLeave. Start the
// countdown on open and ignore pointer movement outside the panel.
internal sealed class Dismiss {
    const int Delay=2000;
    long due=-1;
    Point last;
    bool inside;
    internal void Reset(){due=-1;}
    internal void Arm(long now,Rectangle panel,Point pointer) {
        due=now+Delay;
        last=pointer;
        inside=panel.Contains(pointer);
    }
    internal bool ShouldHide(long now,Rectangle panel,Point pointer) {
        if(due<0) return false;
        bool here=panel.Contains(pointer);
        if(here!=inside || (here && pointer!=last)) due=now+Delay;
        last=pointer;
        inside=here;
        return now>=due;
    }
}
