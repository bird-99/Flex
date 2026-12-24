using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// The ordinary Startup app remains the only logon trigger. The optional
// on-demand task runs one fixed application, in this account's desktop only.
internal static class AutoAccess {
    internal const string Approved = "--approved";
    internal const string RemoveOption = "--remove-access";
    internal const string SetupOption = "--setup";
    const string Owner = "bird-99.Flex.Interactive.v1";
    static readonly SecurityIdentifier Admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null);
    static readonly SecurityIdentifier SystemAccount = new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null);
    static SecurityIdentifier Account {
        get { using(var identity=WindowsIdentity.GetCurrent()) return identity.User; }
    }
    internal static string Sid {get {return Account.Value;}}
    static string Name {get {return "Flex - Keyboard access - "+Sid;}}
    static string Root {
        get {
            string folder=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            if(!Path.IsPathRooted(folder)) throw new IOException("Program Files is unavailable.");
            return Path.Combine(folder,"Flex-"+Sid);
        }
    }
    static string Image {get {return Path.Combine(Root,"Flex.exe");}}
    static bool Same(string a,string b) {return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    internal static bool ProtectedLaunch {
        get {return Same(Application.ExecutablePath,Image);}
    }

    // Only administrators and Windows may modify the executable, its folder
    // or the task. This account needs read and execute access in a normal tray.
    internal static DirectorySecurity FolderPolicy(SecurityIdentifier user) {
        var acl=new DirectorySecurity();
        acl.SetAccessRuleProtection(true,false);
        acl.SetOwner(Admins);
        var children=InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        foreach(var id in new[]{Admins,SystemAccount})
            acl.AddAccessRule(new FileSystemAccessRule(id,FileSystemRights.FullControl,
                children,PropagationFlags.None,AccessControlType.Allow));
        acl.AddAccessRule(new FileSystemAccessRule(user,FileSystemRights.ReadAndExecute,
            children,PropagationFlags.None,AccessControlType.Allow));
        return acl;
    }
    internal static bool ProtectedAcl(FileSystemSecurity acl) {
        if(!Admins.Equals(acl.GetOwner(typeof(SecurityIdentifier)))) return false;
        foreach(FileSystemAccessRule rule in acl.GetAccessRules(true,true,typeof(SecurityIdentifier))) {
            if(rule.AccessControlType!=AccessControlType.Allow) continue;
            if(Admins.Equals(rule.IdentityReference) || SystemAccount.Equals(rule.IdentityReference)) continue;
            const FileSystemRights read=FileSystemRights.ReadAndExecute | FileSystemRights.Synchronize;
            if((rule.FileSystemRights & ~read)!=0) return false;
        }
        return true;
    }
    static bool Retired(string path) {
        Guid id;
        return Path.GetExtension(path)==".retired" &&
            Guid.TryParseExact(Path.GetFileNameWithoutExtension(path),"N",out id);
    }
    static void CheckFolder() {
        var dir=new DirectoryInfo(Root);
        if(!dir.Exists || (dir.Attributes & FileAttributes.ReparsePoint)!=0 ||
           !ProtectedAcl(dir.GetAccessControl())) throw new IOException("Unexpected installation folder.");
        foreach(var entry in dir.GetFileSystemInfos()) {
            var file=entry as FileInfo;
            if(file==null || (!Same(file.FullName,Image) && !Retired(file.Name)) ||
               (file.Attributes & FileAttributes.ReparsePoint)!=0 || !ProtectedAcl(file.GetAccessControl()))
                throw new IOException("Unexpected files or permissions in the installation folder.");
        }
    }
    static string Hash(string path) {
        using(var file=File.OpenRead(path))
        using(var hash=SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(file));
    }
    static void CopyApprovedImage() {
        Directory.CreateDirectory(Root,FolderPolicy(Account));
        CheckFolder();
        string source=Application.ExecutablePath;
        string digest=Hash(source);
        if(File.Exists(Image) && Hash(Image)==digest) return;
        // Never overwrite in place. Validate the new copy before replacing
        // an existing installation. No executable path is supplied by the tray.
        string tmp=Path.Combine(Root,Guid.NewGuid().ToString("N")+".tmp");
        try {
            using(var src=File.OpenRead(source))
            using(var dst=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                src.CopyTo(dst);
            var acl=File.GetAccessControl(tmp);
            acl.SetOwner(Admins);
            File.SetAccessControl(tmp,acl);
            if(!ProtectedAcl(File.GetAccessControl(tmp)) || Hash(tmp)!=digest)
                throw new IOException("The protected copy could not be verified.");
            if(File.Exists(Image)) File.Replace(tmp,Image,null);
            else File.Move(tmp,Image);
        } finally {if(File.Exists(tmp)) File.Delete(tmp);}
        CheckFolder();
        if(Hash(Image)!=digest) throw new IOException("The installed version does not match.");
    }

    static dynamic Service() {
        dynamic service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
        service.Connect();
        return service;
    }
    static dynamic Find(dynamic folder) {
        dynamic task;
        try {task=folder.GetTask(Name);}
        catch(FileNotFoundException) {return null;}
        catch(COMException error) {
            if(error.ErrorCode==unchecked((int)0x80070002)) return null;
            throw;
        }
        if(!Matches(task.Definition) || !ProtectedTask((string)task.GetSecurityDescriptor(5))) throw new InvalidOperationException("Another task uses this name.");
        return task;
    }
    internal static bool Matches(dynamic definition) {
        if((string)definition.RegistrationInfo.Source!=Owner ||
           (int)definition.Triggers.Count!=0 || (int)definition.Actions.Count!=1 ||
           (int)definition.Principal.LogonType!=3 || (int)definition.Principal.RunLevel!=1) return false;
        string user=(string)definition.Principal.UserId;
        if(!Same(user,Sid) && !Account.Equals(new NTAccount(user).Translate(typeof(SecurityIdentifier)))) return false;
        dynamic action=definition.Actions[1];
        return (int)action.Type==0 && Same((string)action.Path,Image) &&
            Same((string)action.WorkingDirectory,Root) && (string)action.Arguments==Approved;
    }
    internal static void Configure(dynamic spec) {
        spec.RegistrationInfo.Source=Owner;
        spec.RegistrationInfo.Description="Flex keyboard access for this user. Managed from the Flex tray menu.";
        spec.Principal.UserId=Sid;
        spec.Principal.LogonType=3; // Interactive token. No account password is stored.
        spec.Principal.RunLevel=1;
        spec.Settings.Enabled=true;
        spec.Settings.Hidden=false;
        spec.Settings.AllowDemandStart=true;
        spec.Settings.ExecutionTimeLimit="PT0S";
        spec.Settings.MultipleInstances=2;
        spec.Settings.DisallowStartIfOnBatteries=false;
        spec.Settings.StopIfGoingOnBatteries=false;
        dynamic action=spec.Actions.Create(0);
        action.Path=Image;
        action.WorkingDirectory=Root;
        action.Arguments=Approved;
    }
    internal static string TaskPolicy {
        get {return "O:BAG:BAD:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;GRGX;;;"+Sid+")";}
    }
    internal static bool ProtectedTask(string policy) {
        var acl=new RawSecurityDescriptor(policy);
        if(acl.DiscretionaryAcl==null || !Admins.Equals(acl.Owner)) return false;
        foreach(GenericAce entry in acl.DiscretionaryAcl) {
            var rule=entry as CommonAce;
            if(rule==null || rule.AceQualifier!=AceQualifier.AccessAllowed) return false;
            if(Admins.Equals(rule.SecurityIdentifier) || SystemAccount.Equals(rule.SecurityIdentifier)) continue;
            // Windows can return either generic rights or their expanded form.
            const uint readExecute=0xA0000000U | (uint)FileSystemRights.ReadAndExecute |
                (uint)FileSystemRights.Synchronize;
            if(!Account.Equals(rule.SecurityIdentifier) || ((uint)rule.AccessMask & ~readExecute)!=0)
                return false;
        }
        return true;
    }
    internal static void Install() {
        if(!Startup.IsAdministrator()) throw new UnauthorizedAccessException();
        dynamic service=Service();
        dynamic folder=service.GetFolder(@"\");
        bool update=Find(folder)!=null;
        dynamic task=service.NewTask(0);
        Configure(task);
        CopyApprovedImage();
        // Keep a protected DACL on updates. Do not let the scheduler add
        // an extra write grant for the interactive principal.
        folder.RegisterTaskDefinition(Name,task,(update?4:2)|16,Sid,null,3,TaskPolicy);
        if(!Available()) throw new IOException("Windows could not verify automatic access.");
    }
    internal static bool Installed() {
        try {return Find(Service().GetFolder(@"\"))!=null;}
        catch {return false;}
    }
    static dynamic Current() {
        CheckFolder();
        if(!File.Exists(Image) || Hash(Image)!=Hash(Application.ExecutablePath)) return null;
        dynamic task=Find(Service().GetFolder(@"\"));
        if(task==null || !(bool)task.Enabled) return null;
        return task;
    }
    internal static bool Available() {
        try {return Current()!=null;}
        catch {return false;}
    }
    // A running image can be locked until logoff. Remove access immediately
    // and let Windows reclaim only that exact protected file after a reboot.
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool MoveFileEx(string from,string to,int flags);
    internal static void Remove() {
        if(!Startup.IsAdministrator()) throw new UnauthorizedAccessException();
        dynamic folder=Service().GetFolder(@"\");
        if(Find(folder)!=null) folder.DeleteTask(Name,0);
        if(!Directory.Exists(Root)) return;
        CheckFolder();
        if(ProtectedLaunch) {
            // A reinstall before the next reboot must not lose the new Flex.exe.
            string old=Path.Combine(Root,Guid.NewGuid().ToString("N")+".retired");
            if(!MoveFileEx(Image,old,0) || !MoveFileEx(old,null,4))
                throw new IOException("Automatic access is off. Remove the protected copy after quitting Flex.");
            MoveFileEx(Root,null,4); // Windows removes the folder only when empty.
        } else {
            if(File.Exists(Image)) File.Delete(Image);
            if(Directory.GetFileSystemEntries(Root).Length==0) Directory.Delete(Root,false);
        }
    }

    // A task without a waiting tray exits immediately. Only two booleans
    // cross the hand-off. Neither side accepts a path or a command to execute.
    static string Signal(string name) {return @"Local\Flex."+Sid+"."+name;}
    internal static bool Start(bool restoring) {
        try {
            dynamic task=Current();
            if(task==null) return false;
            return HandOff(restoring,delegate {task.Run(null);},5000);
        } catch {return false;}
    }
    internal static bool HandOff(bool restoring,Action run,int timeout) {
        bool newRequest,newReady;
        using(var request=new EventWaitHandle(restoring,EventResetMode.ManualReset,Signal("Restore"),out newRequest))
        using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,Signal("Ready"),out newReady)) {
            if(!newRequest || !newReady) return false;
            run();
            return ready.WaitOne(timeout);
        }
    }
    internal static Launch Accept() {
        if(!Startup.IsAdministrator() || !ProtectedLaunch) return Launch.Invalid;
        try {
            CheckFolder();
            return ReadRequest();
        } catch {return Launch.Invalid;}
    }
    internal static Launch ReadRequest() {
        try {
            using(var request=EventWaitHandle.OpenExisting(Signal("Restore")))
            using(var ready=EventWaitHandle.OpenExisting(Signal("Ready"))) {
                Launch mode=request.WaitOne(0)?Launch.Resume:Launch.Enable;
                ready.Set();
                return mode;
            }
        } catch {return Launch.Invalid;}
    }
}