using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// A native button preserves keyboard navigation and a screen reader label.
internal sealed class FlexSwitch : Button {
    internal const int W=282,H=103;
    internal bool On {get;private set;}
    internal bool Stopping {get;private set;}
    internal string Note {get;private set;}
    internal const string Normal="Turn off before folding the keyboard.";
    internal const string Idle="Press Ctrl + Enter to turn on.";
    internal FlexSwitch() {
        DoubleBuffered=true;
        FlatStyle=FlatStyle.Flat;
        FlatAppearance.BorderSize=0;
        Cursor=Cursors.Hand;
        AccessibleRole=AccessibleRole.PushButton;
        Set(false,false,"");
    }
    internal void Set(bool on,bool stopping,string message) {
        On=on; Stopping=stopping;
        Note=String.IsNullOrEmpty(message)?(on?Normal:Idle):message;
        Text=stopping?"Stopping…":on?"On":"Off";
        AccessibleName="Flex. "+Text+". "+(on?"Turn off":"Turn on");
        AccessibleDescription=Note;
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e) {
        Graphics g=e.Graphics;
        bool hc=SystemInformation.HighContrast;
        Color ink=hc?SystemColors.WindowText:Color.FromArgb(20,34,48);
        Color muted=hc?ink:Color.FromArgb(79,92,108);
        Color active=hc?SystemColors.Highlight:FlexIcon.Green;
        Color bg=hc?SystemColors.Window:Color.FromArgb(250,251,253);
        float s=Width/(float)W;
        g.Clear(bg);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        FlexIcon.Draw(g,16*s,17*s,38*s,On);
        var track=new RectangleF(216*s,22*s,50*s,28*s);
        using(var brush=new SolidBrush(On ? active : hc?SystemColors.WindowText:Color.FromArgb(116,128,144))) {
            FlexIcon.Pill(g,brush,track,14*s);
        }
        using(var brush=new SolidBrush(hc?SystemColors.Window:Color.White))
            g.FillEllipse(brush,(On?242:220)*s,26*s,20*s,20*s);
        TextLine(g,"Flex",66,10,142,26,19,true,ink);
        TextLine(g,Text,66,35,142,21,14,false,On?active:muted);
        using(var divider=new Pen(hc?ink:Color.FromArgb(224,230,236)))
            g.DrawLine(divider,16*s,68*s,266*s,68*s);
        TextLine(g,Note,16,70,250,30,12,false,Note==Normal||Note==Idle||hc ? muted : Color.FromArgb(150,53,33));
        if(Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(g,new Rectangle(5,5,Width-10,Height-10),ink,bg);
    }
    void TextLine(Graphics g,string value,int x,int y,int w,int h,int size,bool bold,Color color) {
        float scale=Width/(float)W;
        using(var font=new Font("Segoe UI",size*scale,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel)) {
            var r=new Rectangle((int)(x*scale),(int)(y*scale),(int)(w*scale),(int)(h*scale));
            TextRenderer.DrawText(g,value,font,r,color,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|
                TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
        }
    }
}
