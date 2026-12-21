// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

sealed partial class Transfer {
    internal static void MarkSaved(string root){
        try{
            Directory.CreateDirectory(root);Regular(root);
            string stamp=Path.Combine(root,"last-backup");
            if(!Exists(stamp))NewFile(stamp,new byte[0]);
            File.SetLastWriteTimeUtc(stamp,DateTime.UtcNow);
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidDataException){}
    }
    internal static string Reminder(string root){
        try{
            var stamp=Path.Combine(root,"last-backup");
            if(!Exists(stamp))return "No backup recorded on this PC.";
            var when=File.GetLastWriteTimeUtc(stamp);
            return "Last backup on this PC · "+when.ToLocalTime().ToString("g")+
                (when<DateTime.UtcNow.AddDays(-30)?"   •   A new backup is due.":"");
        }catch{return "Last backup date unavailable.";}
    }
    internal static string Schedule(string root){return Path.Combine(root,"daily.dat");}
    static string Marker(string dir){return Path.Combine(dir,"manager.id");}
    static void SavePlan(string root,string dir,string password,string marker,DateTime day){
        var plain=Utf.GetBytes(string.Join("\n",dir,password,marker,day.Date.Ticks.ToString()));
        var file=Schedule(root);var tmp=file+Guid.NewGuid().ToString("N")+".tmp";
        try{
            Seal(tmp,plain);
            if(Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
        }finally{Wipe(plain);if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal static void Enable(string root,string file,string password){
        Require(password.IndexOfAny(new[]{'\r','\n'})<0);
        var parent=Path.GetDirectoryName(Path.GetFullPath(file));
        Require(parent.Length>=3 && parent[1]==':' && (new DriveInfo(Path.GetPathRoot(parent))).DriveType==DriveType.Fixed);
        Directory.CreateDirectory(root);Regular(root);Regular(parent);
        var dir=Folder(parent,"SpoolManager-Auto-"+Guid.NewGuid().ToString("N").Substring(0,8));
        var marker=Guid.NewGuid().ToString("N");
        NewFile(Marker(dir),Utf.GetBytes(marker));
        SavePlan(root,dir,password,marker,DateTime.MinValue);
    }
    internal static bool Daily(string root,DateTime day){
        Regular(root);
        var raw=ProtectedData.Unprotect(Read(Schedule(root),8192),null,DataProtectionScope.CurrentUser);
        string[] parts;
        try{parts=Utf.GetString(raw).Split('\n');}finally{Wipe(raw);}
        Require(parts.Length==4);
        if(parts[3]==day.Date.Ticks.ToString())return false;
        var dir=parts[0];
        Require(dir.Length>=3 && dir[1]==':' && new DriveInfo(Path.GetPathRoot(dir)).DriveType==DriveType.Fixed);
        if(!Directory.Exists(dir))throw new DirectoryNotFoundException();
        Regular(dir);
        Require(Utf.GetString(Read(Marker(dir),64))==parts[2]);
        var files=Directory.EnumerateFiles(dir,"Daily-*.bsmbackup").Take(6).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        Require(files.Length<=5);
        string target=Path.Combine(dir,"Daily-"+day.ToString("yyyyMMdd")+"-"+Guid.NewGuid().ToString("N")+".bsmbackup");
        using(var snapshot=Capture(root)){
            if(snapshot.Stars.Count+snapshot.Jobs.Count+snapshot.Scans.Count==0)return false;
            if(files.Length==5){
                // Rotate only a recognized, authenticated backup in this dedicated folder.
                var oldest=files[0];
                Require(System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(oldest),@"\ADaily-[0-9]{8}-[0-9a-f]{32}\.bsmbackup\z"));
                using(var previous=Load(oldest,parts[1])){}
                snapshot.Save(target,parts[1]);
                File.Delete(oldest);
            }else snapshot.Save(target,parts[1]);
        }
        MarkSaved(root);
        SavePlan(root,dir,parts[1],parts[2],day);
        return true;
    }
}

partial class MainApp {
    bool finishingBackup,readyToClose;
    async void BackupOnClose(object sender,System.ComponentModel.CancelEventArgs e){
        if(readyToClose||e.Cancel)return;
        if(finishingBackup){e.Cancel=true;return;}
        var root=Path.GetDirectoryName(cache);
        if(!File.Exists(Transfer.Schedule(root)))return;
        e.Cancel=true;finishingBackup=true;
        window.IsEnabled=false;Status("Checking daily backup…");
        await Task.Yield();
        try{await Task.Run(()=>Transfer.Daily(root,DateTime.Now));}
        catch(DirectoryNotFoundException){
            MessageBox.Show(window,"Daily backup skipped because the original folder is unavailable. Restore that folder or choose a new destination in Backup & Restore.","Backup & Restore",MessageBoxButton.OK,MessageBoxImage.Warning);
        }
        catch{
            MessageBox.Show(window,"Daily backup could not finish. Check the backup folder and disk space. You can make a manual backup or turn off daily backups in Backup & Restore.","Backup & Restore",MessageBoxButton.OK,MessageBoxImage.Warning);
        }
        readyToClose=true;window.IsEnabled=true;window.Close();
    }
}
