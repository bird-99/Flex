using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

internal static class Hardware {
    const string EnumKey = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Enum\";
    const string Cover = @"HID\Target_KIP&Category_HID&Col01";

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern uint CM_Locate_DevNodeW(out uint node, string id, uint flags);
    [DllImport("cfgmgr32.dll")]
    static extern uint CM_Get_DevNode_Status(out uint state, out uint problem, uint node, uint flags);

    public static uint Node() {
        // A disconnected device leaves registry entries behind. Require a
        // started wired keyboard node and ignore Bluetooth and touchpad nodes.
        using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + Cover)) {
            if (k == null) return 0;
            foreach (string suffix in k.GetSubKeyNames()) {
                string id = Cover + "\\" + suffix;
                string[] ids = Registry.GetValue(EnumKey + id, "HardwareID", null) as string[];
                if (ids == null || !Array.Exists(ids, x =>
                    x.Equals(@"HID\VID_045E&PID_0C8B&Col01&UP:0001_U:0006", StringComparison.OrdinalIgnoreCase) ||
                    x.Equals(@"HID\VID_045E&PID_0C8E&Col01&UP:0001_U:0006", StringComparison.OrdinalIgnoreCase))) continue;
                uint dev, status, code;
                if (CM_Locate_DevNodeW(out dev, id, 0) == 0 &&
                    CM_Get_DevNode_Status(out status, out code, dev, 0) == 0 &&
                    (status & 8) != 0 && code == 0) return dev;
            }
        }
        return 0;
    }
}
