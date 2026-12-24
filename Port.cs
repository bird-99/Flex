using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Threading;

// All tablet requests are reads. The only notification targets the attached Flex.
internal sealed class FlexPosture : IDisposable {
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
    static extern uint CM_Get_Device_Interface_ListW(ref Guid c, string id, [Out] char[] list, uint count, uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle h, uint ioctl, IntPtr input, uint inputSize, IntPtr output,
        uint outputSize, out uint returned, ref NativeOverlapped op);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool GetOverlappedResult(SafeFileHandle h, ref NativeOverlapped op, out uint returned, bool wait);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool CancelIoEx(SafeFileHandle h, ref NativeOverlapped op);

    readonly SafeFileHandle h;
    public FlexPosture() {
        // Match the Surface hub interface so other models can try the same protocol.
        Guid cls = new Guid("99bbc337-05d6-4819-b648-39589febb93e");
        var paths = new char[2048];
        if (CM_Get_Device_Interface_ListW(ref cls,null,paths,(uint)paths.Length,0) != 0)
            throw new InvalidOperationException("Surface hub unavailable.");
        var ids = new string(paths).Split(new char[]{'\0'},StringSplitOptions.RemoveEmptyEntries);
        if (ids.Length!=1 || !ids[0].StartsWith(@"\\?\ACPI#MSHW0084#",StringComparison.OrdinalIgnoreCase)
            || !ids[0].EndsWith("#"+cls.ToString("B"),StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unexpected Surface interface.");

        // Requests and replies share one overlapped driver handle.
        h = CreateFileW(ids[0],0xC0000000,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero);
        if (h.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(),"Could not open the Surface hub.");
    }

    internal enum Query { Sources, Cover, Lid, FlexSources, FlexCover }
    internal static byte[] Packet(Query query) {
        switch (query) {
            case Query.Lid: return new byte[] {0x0e,1,0,1,0x1d,0,0};
            case Query.Sources: case Query.FlexSources:
            case Query.Cover: case Query.FlexCover: break;
            default: throw new ArgumentOutOfRangeException("query");
        }
        bool flex = query==Query.FlexSources || query==Query.FlexCover;
        bool value = query==Query.Cover || query==Query.FlexCover;

        // Source zero takes four bytes. Derive the length from the buffer
        // so the declared length cannot get out of sync with the request.
        byte[] bytes = new byte[7 + (value ? 4 : 0)];
        bytes[0] = 0x26;
        bytes[1] = (byte)(flex ? 2 : 1);
        bytes[3] = 1;
        bytes[4] = (byte)(value ? 2 : 1);
        bytes[5] = checked((byte)(bytes.Length-7));
        return bytes;
    }
    private byte[] Read(Query query) {
        return Transfer(Packet(query),true);
    }
    internal static byte[] Notification(bool laptop) {
        // On target 1 this ID reads the lid. Target 2 accepts one posture
        // byte and returns no payload. Verify it with a separate read.
        return new byte[]{0x0E,2,0,0,0x1D,1,0,(byte)(laptop ? 3 : 6)};
    }
    internal void Notify(bool laptop) { Transfer(Notification(laptop),false); }
    private byte[] Transfer(byte[] data, bool reply) {
        using (var done = new ManualResetEvent(false)) {
            var op = new NativeOverlapped { EventHandle=done.SafeWaitHandle.DangerousGetHandle() };
            IntPtr mem=Marshal.AllocHGlobal(65535+data.Length);
            try {
                var outPtr=IntPtr.Add(mem,data.Length);
                Marshal.Copy(data,0,mem,data.Length);
                uint got;
                if (!DeviceIoControl(h,0x04001C48,mem,(uint)data.Length,outPtr,65535,out got,ref op)) {
                    int err=Marshal.GetLastWin32Error();
                    if(err!=997) throw new Win32Exception(err);

                    // Cancellation is asynchronous. Let the driver finish before
                    // releasing either the event handle or the native buffer.
                    if(!done.WaitOne(2000)){
                        CancelIoEx(h,ref op);
                        GetOverlappedResult(h,ref op,out got,true);
                        throw new TimeoutException("Surface request timed out.");
                    }
                    if(!GetOverlappedResult(h,ref op,out got,false)) throw new Win32Exception(Marshal.GetLastWin32Error());
                }

                if(!reply) return null;
                if(got<1 || got>24) throw new InvalidOperationException("Unexpected reply size "+got);
                var result=new byte[got];
                Marshal.Copy(outPtr,result,0,result.Length);
                return result;
            } finally { Marshal.FreeHGlobal(mem); }
        }
    }

    internal static bool SourceZero(byte[] packet) {
        if (packet == null || packet.Length<8 || packet.Length>24 || packet.Length%4!=0 ||
            BitConverter.ToUInt32(packet,0) != packet.Length/4-1) return false;
        int seen = 0;
        for(int i=4; i<packet.Length; i+=4) {
            uint id=BitConverter.ToUInt32(packet,i);
            if(id>4 || (seen & (1 << (int)id))!=0) return false;
            seen|=1<<(int)id;
        }
        return (seen&1)!=0;
    }
    public bool HasCover(bool flex) { return SourceZero(Read(flex ? Query.FlexSources : Query.Sources)); }
    internal static int Decode(byte[] packet, bool kip) {
        if(packet==null || (kip ? packet.Length!=1 && packet.Length!=2 : packet.Length!=4))
            throw new InvalidOperationException("Invalid reply format");
        for(int i=1;i<packet.Length;i++) if(packet[i]!=0) throw new InvalidOperationException("Unknown posture");
        if(packet[0]<1 || packet[0]>6) throw new InvalidOperationException("Invalid posture");
        return packet[0];
    }
    public int Position(bool flex) { return Decode(Read(flex ? Query.FlexCover : Query.Cover),false); }
    public int Lid() { return Decode(Read(Query.Lid),true); }
    public void Dispose(){h.Dispose();}
}
