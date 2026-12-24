using System;
using System.Collections.Generic;
using System.ComponentModel;

internal interface ICover {
    int Sam();
    int Lid();
    int Flex();
    bool Valid();
    void Notify(bool laptop);
}

// Only the monitoring thread can bind or dispose the driver. Crossing a device
// boundary always returns false at least once, even on an immediate replacement.
internal sealed class Physical : ICover, IDisposable {
    uint node;
    FlexPosture port;
    public bool Valid() {
        uint current=Hardware.Node();
        if(port!=null) {
            if(node==current) return true;
            Dispose();
            return false;
        }
        if(current==0) return false;
        var candidate=new FlexPosture();
        try {
            if(!candidate.HasCover(true) || Hardware.Node()!=current) return false;
            node=current;
            port=candidate;
            return true;
        } finally {if(port!=candidate) candidate.Dispose();}
    }
    public int Sam() {return port.Position(false);}
    public int Lid() {return port.Lid();}
    public int Flex() {return port.Position(true);}
    public void Notify(bool laptop) {
        // Never open a replacement device as a side effect of sending.
        if(port==null || Hardware.Node()!=node) throw new Win32Exception(1167);
        port.Notify(laptop);
    }
    public void Dispose() {
        if(port!=null) port.Dispose();
        port=null;
        node=0;
    }
}

internal enum Phase { Waiting, Checking, Running, Done }

// One session spans folds and reattachments. A reported block revokes both
// permission to send 03 and ownership of an earlier change, including on exit.
internal sealed class Session {
    enum Pose { Missing, Blocked, Moving, Open, Book, Corrected }
    const int Laptop=3, Book=6;
    const int CheckMs=1800, GapMs=500, WindowMs=8000, MaxRequests=4, MaxReadMs=550;
    readonly ICover device;
    readonly Func<long> time;
    readonly Func<bool> cancelled;
    readonly Queue<long> requests=new Queue<long>();
    long sentAt=-1, lastTick=-1, burstUntil=-1;
    bool ownsChange;
    internal bool WaitForOpen {get;private set;}
    internal bool WaitingForKeyboard {get;private set;}
    internal Phase Stage=Phase.Waiting;
    internal string Reason="";
    internal bool RestoreUncertain;
    internal string Note {
        get {return WaitingForKeyboard?"Waiting for keyboard":WaitForOpen?"Return to laptop mode":"";}
    }
    internal int Interval {
        get {
            if(WaitingForKeyboard) return 550;
            if(time()<burstUntil) return 10;
            if(Stage==Phase.Checking) return 50;
            return 100;
        }
    }
    internal void Hint() {
        // Windows only wakes the reader. A mode notification cannot authorize a write.
        if(Stage!=Phase.Done) burstUntil=time()+250;
    }
    internal Session(ICover cover, Func<long> clock, Func<bool> stop,bool restoring=false) {
        WaitForOpen=restoring;
        device=cover;
        time=clock;
        cancelled=stop;
    }

    static bool Allowed(int value) {return value==Laptop || value==Book;}
    static Pose Block(int value) {return value==1?Pose.Missing:Pose.Blocked;}

    // The lid and tablet reports are two views of the same controller. A
    // disagreement means a transition, not an independent vote to override it.
    Pose Read() {
        if(!device.Valid()) return Pose.Missing;
        int tablet=device.Sam();
        if(!Allowed(tablet)) return Block(tablet);
        int keyboard=device.Flex();
        if(!Allowed(keyboard)) return Block(keyboard);
        int lid=device.Lid();
        if(!Allowed(lid)) return Block(lid);
        if(tablet!=lid) return Pose.Moving;
        if(tablet==Laptop) return keyboard==Laptop?Pose.Open:Pose.Moving;
        return keyboard==Book?Pose.Book:Pose.Corrected;
    }
    void Pause(bool disconnected) {
        // A 01 report may precede Windows removing the node. Drop the
        // handle even if Windows reuses that node on the next attachment.
        if(disconnected) {
            var physical=device as Physical;
            if(physical!=null) physical.Dispose();
        }
        ownsChange=false;
        WaitForOpen=true;
        WaitingForKeyboard=disconnected;
        Stage=Phase.Waiting;
    }

    // Consume every observation, including the last read before or after a
    // request. A single observed 01/02/04/05 blocks subsequent 06 readings.
    bool Observe(Pose pose) {
        if(pose==Pose.Blocked || pose==Pose.Missing) {
            Pause(pose==Pose.Missing);
            return false;
        }
        WaitingForKeyboard=false;
        if(pose==Pose.Open) {
            ownsChange=false;
            Stage=Phase.Waiting;
            return false;
        }
        if(WaitForOpen || pose==Pose.Moving) return false;
        return true;
    }
    Pose Confirm(long start) {
        Pose next=Read();
        if(!device.Valid()) return Pose.Missing;
        if(next==Pose.Missing || next==Pose.Blocked) return next;
        return time()-start>MaxReadMs?Pose.Moving:next;
    }
    void CheckReply(Pose pose) {
        if(time()-sentAt>=CheckMs) {Finish("Keyboard did not confirm the change");return;}
        if(pose==Pose.Corrected) Stage=Phase.Running;
    }
    void Send(long start) {
        if(sentAt>=0 && time()-sentAt<GapMs) return;

        // Verify the live posture immediately, without a dwell or another timer tick.
        Pose next=Confirm(start);
        if(!Observe(next) || next!=Pose.Book) return;
        if(cancelled()) {Stop();return;}
        long now=time();
        while(requests.Count>0 && now-requests.Peek()>=WindowMs) requests.Dequeue();
        if(requests.Count>=MaxRequests) {Finish("Keyboard keeps switching off");return;}
        sentAt=now;
        requests.Enqueue(now);

        // A notification can reach the keyboard even if the driver then fails.
        // On exit we restore only after fresh checks of this same connection.
        ownsChange=true;
        Stage=Phase.Checking;
        device.Notify(true);
        Pose reply=Read();
        bool check=Observe(reply);
        if(cancelled()) {Stop();return;}
        if(check) CheckReply(reply);
    }

    internal void Tick() {
        if(Stage==Phase.Done) return;
        try {
            if(cancelled()) {Stop();return;}
            long start=time();
            if(lastTick>=0 && start-lastTick>5000) {Finish("Monitoring interrupted");return;}
            lastTick=start;
            Pose pose=Read();
            bool usable=Observe(pose);
            if(cancelled()) {Stop();return;}

            // A forced keyboard 03 with the tablet still at 06 is not proof
            // of opening. After any block require a fresh, matching open pair.
            if(WaitForOpen && pose==Pose.Open) {
                Pose again=Confirm(start);
                Observe(again);
                if(again==Pose.Open) WaitForOpen=false;
                return;
            }
            if(!usable) return;
            if(Stage==Phase.Checking) {CheckReply(pose);return;}
            if(pose==Pose.Book) Send(start);
        } catch(Exception error) {
            // Unplugging can race an in-flight read. Forget that driver handle
            // and wait for an open keyboard instead of writing to its successor.
            var win=error as Win32Exception;
            bool lost=win!=null && (win.NativeErrorCode==1167 || win.NativeErrorCode==6 ||
                win.NativeErrorCode==433);
            if(!lost) {
                try {lost=!device.Valid();} catch {lost=false;}
            }
            if(lost) Pause(true);
            else Finish(Describe(error));
        }
    }

    internal static string Describe(Exception e) {
        Win32Exception w=e as Win32Exception;
        if(w!=null) return "Windows error "+w.NativeErrorCode;
        if(e is TimeoutException) return "Driver not responding";
        if(e is InvalidOperationException) return e.Message;
        return "Reading interrupted";
    }
    internal void Stop() {Finish("");}
    void Finish(string reason) {
        if(Stage==Phase.Done) return;
        Stage=Phase.Done;
        Reason=reason;
        if(!ownsChange || WaitForOpen) return;
        ownsChange=false;
        try {
            long start=time();
            Pose pose=Read();
            if(pose==Pose.Open || pose==Pose.Book || pose==Pose.Blocked || pose==Pose.Missing) return;
            if(pose!=Pose.Corrected || Confirm(start)!=Pose.Corrected)
                throw new InvalidOperationException();
            device.Notify(false);
            Pose restored=Read();
            if(restored!=Pose.Book && restored!=Pose.Open) throw new InvalidOperationException();
        } catch {
            RestoreUncertain=true;
            Reason="Reset unconfirmed. Turn upright.";
        }
    }
}
