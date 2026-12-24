using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Flex")]
[assembly: System.Reflection.AssemblyProduct("Flex")]
[assembly: System.Reflection.AssemblyCompany("bird-99")]
[assembly: System.Reflection.AssemblyCopyright("Copyright © 2026 bird-99")]
[assembly: System.Reflection.AssemblyVersion("0.1.0.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("0.1.0-beta.5")]

internal sealed class FlexWindow : Form {
    readonly FlexSwitch button=new FlexSwitch();
    readonly NotifyIcon tray=new NotifyIcon();
    readonly ContextMenuStrip menu=new ContextMenuStrip();
    readonly Icon off,on;
    readonly System.Windows.Forms.Timer hideLater=new System.Windows.Forms.Timer{Interval=50};
    readonly System.Windows.Forms.Timer wake=new System.Windows.Forms.Timer{Interval=1500};
    readonly Dismiss dismiss=new Dismiss();
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly Func<bool,bool> requestAccess;
    bool wanted;
    readonly Func<bool,bool> save;
    readonly ManualResetEvent stop=new ManualResetEvent(false);
    readonly AutoResetEvent posture=new AutoResetEvent(false);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    int laptop=GetSystemMetrics(0x2003);
    readonly Func<ICover> open;
    readonly ToolStripMenuItem toggle;
    bool running,closing,ready;
    volatile bool sessionBlocked,powerBlocked;
    RegisteredWaitHandle showAgain;
    internal FlexSwitch Switch {get{return button;}}

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);

    internal FlexWindow(Func<ICover> hardware, Func<bool,bool> store=null, Func<bool,bool> elevate=null) {
        requestAccess=elevate;
        open=hardware;
        save=store ?? Preference.Write;
        Text="Flex";
        ShowInTaskbar=false;
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;
        float dpi;
        using(var g=Graphics.FromHwnd(IntPtr.Zero)) dpi=g.DpiX/96f;
        ClientSize=new Size((int)Math.Round(FlexSwitch.W*dpi),(int)Math.Round(FlexSwitch.H*dpi));
        off=FlexIcon.Make(false,32); on=FlexIcon.Make(true,32);
        Icon=on;
        button.Dock=DockStyle.Fill;
        Controls.Add(button);
        button.Click+=delegate {Toggle();};
        toggle=new ToolStripMenuItem("Turn on",null,delegate {Toggle();});
        menu.Items.Add(toggle);
        menu.Items.Add("Open",null,delegate {Reveal();});
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Quit",null,delegate {Quit();});
        tray.ContextMenuStrip=menu;
        tray.MouseClick+=delegate(object sender,MouseEventArgs e) {
            if(e.Button==MouseButtons.Left) Reveal();
        };
        hideLater.Tick+=delegate {
            if(dismiss.ShouldHide(clock.ElapsedMilliseconds,Bounds,Cursor.Position)) HidePanel();
        };
        Deactivate+=delegate {if(ready && !closing) Delay();};
        wake.Tick+=delegate {
            if(closing || !wanted || sessionBlocked || powerBlocked) {wake.Stop();return;}
            if(!running) { wake.Stop();Start(true); }
        };
        SetState(false,false,"");
        Place();
    }
    internal void ShowRemovalOption() {
        menu.Items.Insert(2,new ToolStripMenuItem("Remove automatic access…",null,delegate {
            if(!closing && Startup.RemoveAccess()) Quit();
        }));
    }
    void Place() {
        var screen=Screen.FromPoint(Cursor.Position);
        Location=Placement.Anchor(screen.Bounds,screen.WorkingArea,Size,Width/(double)FlexSwitch.W,
            Placement.BottomBar(screen.Bounds));
    }
    // A second launch only reveals the current window.
    internal void StartTray(EventWaitHandle reopen) {
        showAgain=ThreadPool.RegisterWaitForSingleObject(reopen,
            delegate(object sender,bool expired) { Post(Reveal); },null,Timeout.Infinite,false);
        SystemEvents.SessionSwitch+=SessionChanged;
        SystemEvents.PowerModeChanged+=PowerChanged;
        tray.Visible=true;
        ready=true;
    }
    internal void BeginLaunch(Launch launch,bool saved) {
        if(launch==Launch.Enable) Start(false);
        else if(launch==Launch.Resume || saved) Start(true);
    }
    protected override void OnHandleCreated(EventArgs e) {
        base.OnHandleCreated(e);
        int rounded=2;
        DwmSetWindowAttribute(Handle,33,ref rounded,sizeof(int));
    }
    protected override void WndProc(ref Message message) {
        const int WmSettingChange=0x001A, ConvertibleSlateMode=0x2003;
        // Read a documented metric instead of trusting a message pointer.
        // This is a wake-up hint, never permission to enable the keyboard.
        if(message.Msg==WmSettingChange && !closing) {
            int current=GetSystemMetrics(ConvertibleSlateMode);
            if(current!=laptop) {
                laptop=current;
                if(running) posture.Set();
            }
        }
        base.WndProc(ref message);
    }
    internal void Reveal() {
        if(closing || IsDisposed) return;
        hideLater.Stop();dismiss.Reset();
        Place();
        Show();
        Activate();
        button.Focus();
        Delay();
    }
    void Delay() {
        if(!Visible || closing) return;
        dismiss.Arm(clock.ElapsedMilliseconds,Bounds,Cursor.Position);
        hideLater.Start();
    }
    void HidePanel() {hideLater.Stop();dismiss.Reset();Hide();}
    protected override bool ProcessCmdKey(ref Message msg,Keys keys) {
        if(keys==Keys.Escape) { HidePanel();return true; }
        if(keys==Keys.Enter || keys==(Keys.Control|Keys.Enter)) {
            if((msg.LParam.ToInt64() & (1L<<30))==0) Toggle();
            return true;
        }
        return base.ProcessCmdKey(ref msg,keys);
    }

    void SessionChanged(object sender,SessionSwitchEventArgs e) {
        sessionBlocked=e.Reason==SessionSwitchReason.SessionLock ||
            e.Reason==SessionSwitchReason.ConsoleDisconnect || e.Reason==SessionSwitchReason.RemoteDisconnect;
        stop.Set();
        if(!sessionBlocked) Post(ResumeLater);
    }
    void PowerChanged(object sender,PowerModeChangedEventArgs e) {
        if(e.Mode==PowerModes.StatusChange) return;
        powerBlocked=e.Mode==PowerModes.Suspend;
        stop.Set();
        if(!powerBlocked) Post(ResumeLater);
    }
    void ResumeLater() {
        if(ready && !closing && wanted && !powerBlocked && !sessionBlocked) wake.Start();
    }
    void SetState(bool enabled,bool stopping,string message) {
        button.Set(enabled,stopping,message);
        toggle.Enabled=!stopping;
        toggle.Text=enabled?"Turn off":"Turn on";
        tray.Icon=enabled?on:off;
        string tip="Flex · "+button.Text+(message.Length==0?"":" · "+message);
        tray.Text=tip.Length<=63?tip:tip.Substring(0,62)+"…";
    }
    void Toggle() {
        if(closing || button.Stopping) return;
        hideLater.Stop();
        dismiss.Reset();
        wake.Stop();
        if(running) {
            wanted=false;
            stop.Set();
            SetState(true,true,"");
            if(ready && !save(false)) MessageBox.Show("Could not save your preference.","Flex");
            return;
        }
        Start(false);
    }
    void Start(bool restoring) {
        if(running || closing || sessionBlocked || powerBlocked) return;
        if(requestAccess!=null) {
            // Hand the single session to the approved instance. A declined
            // prompt keeps the tray usable and is never retried in a loop.
            if(requestAccess(restoring)) {Quit();return;}
            wanted=false;
            SetState(false,false,restoring?"Turn on to approve access":"Administrator access required");
            if(Visible) Delay();
            return;
        }
        posture.Reset();
        stop.Reset();
        if(sessionBlocked || powerBlocked) {stop.Set();return;}
        running=true;
        wanted=true;
        SetState(true,false,"");
        if(!restoring) Delay();
        new Thread(()=>Work(restoring)){Name="Flex",IsBackground=false}.Start();
    }
    void Post(Action notify) {
        try {
            if(!IsDisposed && IsHandleCreated) BeginInvoke(notify);
        } catch(InvalidOperationException) { /* Windows already closed the window. */ }
    }
    void Work(bool restoring) {
        string reason="";
        ICover cover=null;
        try {
            cover=open();
            var timer=Stopwatch.StartNew();
            var session=new Session(cover,()=>timer.ElapsedMilliseconds,()=>stop.WaitOne(0),restoring);

            // WaitAny favors cancellation when both signals arrive together.
            var signals=new WaitHandle[]{stop,posture};
            bool first=true;
            string previousNote=null;
            try {
                while(session.Stage!=Phase.Done) {
                    session.Tick();
                    if(session.Stage==Phase.Done) break;
                    string note=session.Note;
                    if(first || note!=previousNote) {
                        bool initial=first;
                        first=false;
                        previousNote=note;
                        Post(delegate {
                            if(!running || button.Stopping || closing || !wanted) return;
                            if(initial && !restoring && ready && !save(true))
                                SetState(true,false,"Could not save your preference");
                            else SetState(true,false,note);
                        });
                    }
                    int which=WaitHandle.WaitAny(signals,session.Interval);
                    if(which==0) break;
                    if(which==1) session.Hint();
                }
            } finally {
                // Try to restore posture before the last driver handle closes.
                session.Stop();
                reason=session.Reason;
            }
        } catch(Exception error) {reason=Session.Describe(error);}
        finally {
            var disposable=cover as IDisposable;
            if(disposable!=null) disposable.Dispose();
            Post(delegate {Completed(reason);});
        }
    }
    void Completed(string reason) {
        running=false;
        hideLater.Stop();
        SetState(false,false,reason);
        if(closing) {Close();return;}
        if(Visible) Delay();
    }
    internal void Quit() {
        closing=true;
        hideLater.Stop();
        if(!running) {Close();return;}
        stop.Set();
        SetState(true,true,"");
    }
    protected override void OnFormClosing(FormClosingEventArgs e) {
        // Alt+F4 hides the panel. Quit waits for the worker to stop.
        if(e.CloseReason==CloseReason.UserClosing && (!closing || running)) {
            e.Cancel=true;
            HidePanel();
        } else {
            closing=true;
            stop.Set();
        }
        base.OnFormClosing(e);
    }
    protected override void Dispose(bool disposing) {
        if(disposing && !IsDisposed) {
            if(ready) {
                SystemEvents.SessionSwitch-=SessionChanged;
                SystemEvents.PowerModeChanged-=PowerChanged;
                showAgain.Unregister(null);
                ready=false;
            }
            stop.Set();
            hideLater.Dispose();wake.Dispose();
            tray.Visible=false;
            tray.Dispose();
            menu.Dispose();
            off.Dispose();on.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal static class Program {
    [STAThread] static int Main(string[] args) {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool admin=Startup.IsAdministrator();
        bool setup=args.Length==3 && args[0]==AutoAccess.SetupOption;
        bool remove=args.Length==2 && args[0]==AutoAccess.RemoveOption;
        // A standard account may supply a different administrator's credentials.
        // Never install a task for that other account or write its preferences.
        if((setup || remove) && (!admin || args[1]!=AutoAccess.Sid)) {
            MessageBox.Show("Automatic access needs an administrator account. Use the same Windows account for setup.","Flex");
            return 5;
        }
        if(remove) return Startup.FinishRemoval()?0:1;
        Launch mode=setup?Startup.Parse(new[]{args[2]}):Startup.Parse(args);
        if(args.Length==1 && args[0]==AutoAccess.Approved) mode=AutoAccess.Accept();
        bool takeover=mode==Launch.Enable || mode==Launch.Resume;
        if(mode==Launch.Invalid || (setup && !takeover)) return 2;
        if(takeover && !admin) return 5;

        try {
            // The approved child waits for the old tray to release its gate.
            // Older versions use this same name, so they cannot write in parallel.
            using(var gate=new Mutex(false,@"Local\SurfaceFlexDirect2079")) {
                bool taken;
                try {taken=gate.WaitOne(takeover?12000:0);}
                catch(AbandonedMutexException) {taken=true;}
                if(!taken) {
                    if(mode==Launch.Manual) {
                        EventWaitHandle other;
                        if(EventWaitHandle.TryOpenExisting(@"Local\SurfaceFlexTrayShow",out other)) {
                            using(other) other.Set();
                        } else MessageBox.Show("Quit the other copy of Flex first.","Flex");
                    }
                    return 0;
                }
                try {
                    if(mode==Launch.Manual && !Startup.Register(Application.ExecutablePath))
                        MessageBox.Show("Flex can run, but Windows sign-in could not be set up.","Flex");
                    if(setup) {
                        try {AutoAccess.Install();}
                        catch(Exception error) {
                            MessageBox.Show("Automatic access could not be set up. Flex will run for this session only.\n"+
                                error.Message,"Flex");
                        }
                    }
                    Func<bool,bool> elevation=null;
                    if(!admin) elevation=restoring=>Startup.RequestAccess(restoring,mode!=Launch.SignIn || !restoring);
                    using(var again=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\SurfaceFlexTrayShow"))
                    using(var window=new FlexWindow(()=>new Physical(),null,elevation))
                    using(var loop=new ApplicationContext()) {
                        IntPtr handle=window.Handle;
                        if(AutoAccess.Installed()) window.ShowRemovalOption();
                        window.StartTray(again);
                        window.FormClosed+=delegate {loop.ExitThread();};
                        if(mode==Launch.Manual) window.Reveal();
                        window.BeginInvoke((Action)delegate {window.BeginLaunch(mode,Preference.Read());});
                        Application.Run(loop);
                    }
                } finally {gate.ReleaseMutex();}
            }
        } catch(UnauthorizedAccessException) {
            if(mode==Launch.Manual) MessageBox.Show("Open Flex from the system tray.","Flex");
            return 5;
        }
        return 0;
    }
}
