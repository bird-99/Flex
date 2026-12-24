using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Windows.Forms;
using Microsoft.Win32;

internal static class Preference {
    internal const string Key=@"HKEY_CURRENT_USER\Software\SurfaceFlex\FlexTray";

    // Quit, shutdown, and a disconnected keyboard are not preference changes.
    internal static bool Decode(object value) {return value is int && (int)value==1;}
    internal static bool Read() {
        try {return Decode(Registry.GetValue(Key,"Enabled",0));}
        catch {return false;}
    }
    internal static bool Write(bool active) {
        try {
            Registry.SetValue(Key,"Enabled",active?1:0,RegistryValueKind.DWord);
            return true;
        } catch {return false;}
    }
}

internal enum Launch { Manual, SignIn, Enable, Resume, Invalid }
internal enum Registration { Keep, Write, Conflict }

internal static class Startup {
    const string Run=@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name="Flex";
    const string Previous="StartupCommand";

    internal static Launch Parse(string[] args) {
        if(args.Length==0) return Launch.Manual;
        if(args.Length!=1) return Launch.Invalid;
        switch(args[0]) {
            case "--session": return Launch.SignIn;
            case "--enable": return Launch.Enable;
            case "--resume": return Launch.Resume;
            default: return Launch.Invalid;
        }
    }

    internal static string Command(string exe) {
        if(!Path.IsPathRooted(exe) || exe.IndexOf('"')>=0 ||
            !Path.GetFileName(exe).Equals("Flex.exe",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Expected a full path to Flex.exe.");
        string command="\""+exe+"\" --session";
        if(command.Length>=260) throw new ArgumentException("Startup path too long.");
        return command;
    }

    internal static Registration Plan(string requested,object existing,object previous) {
        var same=StringComparer.OrdinalIgnoreCase;
        if(existing is string && same.Equals(requested,(string)existing)) return Registration.Keep;
        // Never displace another program named Flex. A disabled entry is left
        // alone. Task Manager owns the enabled flag, even after an update.
        if(existing!=null && (!(existing is string) || !(previous is string) ||
            !same.Equals((string)existing,(string)previous))) return Registration.Conflict;
        if(existing==null && previous is string && same.Equals((string)previous,requested))
            return Registration.Keep;
        return Registration.Write;
    }

    // Only a manual launch can set up sign-in. Never rewrite a Run entry
    // while Windows is processing it or when a user only toggles the switch.
    internal static bool Register(string path) {
        try {
            string cmd=Command(path);
            Registration plan=Plan(cmd,Registry.GetValue(Run,Name,null),
                Registry.GetValue(Preference.Key,Previous,null));
            if(plan==Registration.Conflict) return false;
            if(plan==Registration.Write) {
                Registry.SetValue(Run,Name,cmd,RegistryValueKind.String);
                Registry.SetValue(Preference.Key,Previous,cmd,RegistryValueKind.String);
            }
            return true;
        } catch {return false;}
    }
    internal static bool IsAdministrator() {
        using(var user=WindowsIdentity.GetCurrent())
            return new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
    }

    static bool Elevate(string arguments) {
        try {
            string file=Application.ExecutablePath;
            var info=new ProcessStartInfo(file,arguments) {
                Verb="runas",UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(file)
            };
            using(var child=Process.Start(info)) return child!=null;
        } catch {return false;}
    }

    // Only the interactive setup path can ask for approval. A disabled,
    // missing or outdated installation stays off at sign-in.
    internal static bool RequestAccess(bool restoring,bool interactive) {
        if(AutoAccess.Start(restoring)) return true;
        if(!interactive) return false;
        string mode=restoring?"--resume":"--enable";
        DialogResult answer=MessageBox.Show(
            "Let Flex access your keyboard automatically at sign-in?\n\n"+
            "Yes: install a protected copy in Program Files and a visible Windows task for this account. "+
            "Windows will ask for administrator approval. You can remove access from the tray menu.\n\n"+
            "No: approve access for this session only.\nCancel: leave Flex off.",
            "Flex",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
        if(answer==DialogResult.Cancel) return false;
        return Elevate(answer==DialogResult.Yes ? AutoAccess.SetupOption+" "+AutoAccess.Sid+" "+mode : mode);
    }

    internal static bool RemoveAccess() {
        if(MessageBox.Show("Remove automatic keyboard access and quit Flex?\n\n"+
            "This removes the Windows task. You can still manage startup in Task Manager.",
            "Flex",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK) return false;
        if(!IsAdministrator()) return Elevate(AutoAccess.RemoveOption+" "+AutoAccess.Sid);
        return FinishRemoval();
    }
    internal static bool FinishRemoval() {
        try {
            AutoAccess.Remove();
            Preference.Write(false);
            return true;
        } catch(Exception error) {
            MessageBox.Show("Could not finish removing access.\n"+error.Message,"Flex");
            return false;
        }
    }
}
