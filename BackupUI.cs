// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Security.Cryptography;
using Microsoft.Win32;

partial class MainApp {
#if !PORTABLE
    void TestTransfer(){
        var root=Directory.CreateDirectory(Path.Combine("out",Guid.NewGuid().ToString("N"))).FullName;
        var dest=Path.Combine(root,"destination");
        var pass="synthetic test 🔒 123";
        try{
            var dialog=TransferPanel(root);
            dialog.Measure(new Size(570,690));dialog.Arrange(new Rect(0,0,570,690));
            Check(dialog.Content is ScrollViewer);dialog.Close();
            var archive=Path.Combine(root,"test.bsmbackup");
            var file=Path.Combine(root,"favorites.txt");
            File.WriteAllLines(file,new[]{"profile|GitHub|PLA Basic|Blue","Local-11000000"});
            var data=Reader.Fixture(17,false);
            var secret=Enumerable.Repeat((byte)17,192).ToArray();
            using(var scan=new SpoolRead(null,data,secret,"11000000",Catalog.Demo())){
                new Library(Path.Combine(root,"Library")).Save(scan);
                var dir=Directory.CreateDirectory(Path.Combine(root,"Recovery",Guid.NewGuid().ToString("N"))).FullName;
                var raw=Reader.Fixture(18,true).Concat(Enumerable.Repeat((byte)255,192)).Concat(data).Concat(secret).ToArray();
                File.WriteAllBytes(Path.Combine(dir,"recovery.spool"),ProtectedData.Protect(raw,null,DataProtectionScope.CurrentUser));
                var stamp=DateTime.UtcNow.ToString("o")+" ";
                File.WriteAllLines(Path.Combine(dir,"state.log"),new[]{"Backup verified","Restore pending"}
                    .Concat(Enumerable.Range(0,16).Select(i=>"Sector "+i+" verified")).Concat(new[]{"Complete"}).Select(s=>stamp+s));
            }
            using(var src=Transfer.Capture(root)){
                Check(src.Scans.Count==1&&src.Jobs.Count==1&&src.Stars.Count==2);
                src.Save(archive,pass);
                try{src.Save(archive,pass);Check(false);}catch(Transfer.Problem){}
            }
            try{using(var bad=Transfer.Load(archive,"unrelated test password"))Check(false);}catch(CryptographicException){}
            var bytes=File.ReadAllBytes(archive);bytes[44]^=1;File.WriteAllBytes(archive+".bad",bytes);
            try{using(var bad=Transfer.Load(archive+".bad",pass))Check(false);}catch(CryptographicException){}
            Directory.CreateDirectory(dest);
            File.WriteAllText(Path.Combine(dest,"favorites.txt"),"GitHub-12345678");
            using(var incoming=Transfer.Load(archive,pass))
            using(var old=Transfer.Capture(dest)){
                // Simulate a destination collision after a scan has been installed.
                var blocked=Path.Combine(Directory.CreateDirectory(Path.Combine(dest,"ImportedHistory")).FullName,incoming.Jobs.Keys.Single());
                File.WriteAllText(blocked,"collision");
                try{incoming.Merge(dest,old,pass);Check(false);}catch(IOException){}
                Check(File.ReadAllText(blocked)=="collision"&&!new Library(Path.Combine(dest,"Library")).Contains("11000000"));
                File.Delete(blocked);
                var safety=incoming.Merge(dest,old,pass);
                using(var saved=Transfer.Load(safety,pass))Check(saved.Stars.SetEquals(old.Stars)&&saved.Scans.Count==0);
                using(var after=Transfer.Capture(dest)){
                    Check(after.Scans.Count==1&&after.Jobs.Count==1&&after.Stars.Count==3);
                    Check(incoming.Merge(dest,after,pass)==null);
                    after.Scans.Values.First()[80]^=1;
                    try{incoming.Preview(after);Check(false);}catch(Transfer.Problem){}
                    after.Scans.Values.First()[80]^=1;after.Jobs.Values.First()[1]^=1;
                    try{incoming.Preview(after);Check(false);}catch(Transfer.Problem){}
                }
                Check(!Directory.Exists(Path.Combine(dest,"Recovery")));
                var proof=Reader.ReuseEvidence(Path.Combine(dest,"Recovery"),Catalog.Demo(),
                    Reader.Fixture(17,false),Enumerable.Repeat((byte)17,192).ToArray(),"11000000");
                Check(proof.UsesImport && proof.Imported && proof.Generation==1);
                Check(Reader.History(Path.Combine(dest,"ImportedHistory"),Catalog.Demo()).Single().Complete);
                var imported=Reader.History(Path.Combine(dest,"ImportedHistory"),Catalog.Demo(),Reader.Fixture(17,false),Enumerable.Repeat((byte)17,192).ToArray());
                var noLocal=new System.Collections.Generic.List<Reader.Record>();
                var report=CompareHistory("11000000",noLocal,imported);
                Check(report.Contains("Imported · Data and permissions match")&&report.Contains("Local · No record"));
                var changed=Reader.Fixture(17,false);changed[80]^=1;
                var different=Reader.History(Path.Combine(dest,"ImportedHistory"),Catalog.Demo(),changed,Enumerable.Repeat((byte)17,192).ToArray());
                Check(CompareHistory("11000000",noLocal,different).Contains("Scan differs"));
                noLocal.Add(new Reader.Record{Complete=true,Uid="11000000",After="different"});
                Check(CompareHistory("11000000",noLocal,imported).Contains("Conflicting histories"));
                imported.Add(new Reader.Record());
                imported.Add(new Reader.Record{Complete=true,Prior="11000000",Uid="22000000",At=imported[0].At.AddMinutes(2)});
                report=CompareHistory("11000000",null,imported);
                Check(report.Contains("History unavailable")&&report.Contains("incomplete")&&report.Contains("Reset or rewritten"));
                using(var scan=new Library(Path.Combine(dest,"Library")).Open("11000000",Catalog.Demo()))
                    Check(scan.Profile.UID=="11000000");
            }
            Transfer.Enable(dest,archive,pass);
            var today=DateTime.Today;
            Check(Transfer.Daily(dest,today));
            Check(Transfer.Reminder(dest).Contains("Last backup"));
            Check(!Transfer.Daily(dest,today));
            var auto=Directory.GetDirectories(root,"SpoolManager-Auto-*").Single();
            var daily=Directory.GetFiles(auto,"*.bsmbackup").Single();
            for(int i=1;i<5;i++)File.Copy(daily,Path.Combine(auto,"Daily-2000010"+i+"-"+Guid.NewGuid().ToString("N")+".bsmbackup"));
            Check(Transfer.Daily(dest,today.AddDays(1)));
            Check(Directory.GetFiles(auto,"*.bsmbackup").Length==5);
            Directory.Move(auto,auto+"-offline");
            try{Transfer.Daily(dest,today.AddDays(2));Check(false);}catch(DirectoryNotFoundException){}
            Check(!Directory.Exists(auto));
        }finally{Directory.Delete(root,true);}
    }
#endif
    static string TransferError(Exception ex){
        if(ex is Transfer.Problem)return ex.Message;
        if(ex is CryptographicException)return "Could not unlock the backup or a local record. Check the password, file integrity and Windows account.";
        if(ex is InvalidDataException || ex is ArgumentException)return "Unsupported, oversized or invalid data. Check the backup version and local records.";
        return "The operation could not finish. Check file access, free space and whether another copy is open.";
    }
    static PasswordBox PasswordField(StackPanel panel,string label){
        panel.Children.Add(Copy(label));
        var box=new PasswordBox{MaxLength=256,Padding=new Thickness(9),Margin=new Thickness(0,3,0,8)};
        System.Windows.Automation.AutomationProperties.SetName(box,label);
        panel.Children.Add(box);return box;
    }
    static Button BackupButton(string label,bool primary){
        return new Button{Content=label,Padding=new Thickness(16,10,16,10),Margin=new Thickness(0,0,10,0),
            Background=primary?Brushes.DarkSlateGray:Brushes.Honeydew,Foreground=primary?Brushes.White:Brushes.DarkSlateGray};
    }
    Window TransferPanel(string root){
        var dialog=new Window{Owner=window.IsVisible?window:null,Title="Backup & Restore",Width=570,
            Height=Math.Min(690,SystemParameters.WorkArea.Height-30),MinWidth=390,MinHeight=320,
            Background=Brushes.White,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var panel=new StackPanel{Margin=new Thickness(24)};
        dialog.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        panel.Children.Add(Copy("Backup & Restore",24));
        var count=Copy("Checking saved records…");
        panel.Children.Add(count);
        panel.Children.Add(Copy("Transfer favorites, saved library scans and programming history. Only import your own backups. Restored jobs are used during target inspection. Session-only imports, the public catalog and reader settings stay on this PC. Sync the catalog separately."));
        panel.Children.Add(Copy("Use a unique passphrase of at least 12 characters. Keep it safe. Forgotten passwords cannot be recovered."));
        var pass=PasswordField(panel,"Backup password");
        var again=PasswordField(panel,"Repeat password for creation only");
        var daily=new CheckBox{Content="Enable daily backup when creating a backup",Margin=new Thickness(0,8,0,2)};
        panel.Children.Add(daily);
        panel.Children.Add(Copy("Optional • On close, keep five daily backups in a new folder beside the file on a fixed drive. Windows protects the saved password for this account.",13));
        var disable=BackupButton("Turn off daily backups",false);
        disable.HorizontalAlignment=HorizontalAlignment.Left;
        panel.Children.Add(disable);
        Action plan=delegate{
            bool active=File.Exists(Transfer.Schedule(root));
            disable.Visibility=active?Visibility.Visible:Visibility.Collapsed;
            daily.Visibility=active?Visibility.Collapsed:Visibility.Visible;
            daily.IsChecked=false;
        };
        plan();
        var buttons=new WrapPanel{Margin=new Thickness(0,12,0,6)};
        var create=BackupButton("Create backup…",true);
        var restore=BackupButton("Restore backup…",false);
        var close=BackupButton("Close",false);close.IsCancel=true;
        buttons.Children.Add(create);buttons.Children.Add(restore);buttons.Children.Add(close);
        panel.Children.Add(buttons);
        var status=Copy("Close other copies of the app first. Only restore files you trust.");
        status.Foreground=Brushes.DarkSlateGray;panel.Children.Add(status);
        disable.Click+=delegate{
            try{
                File.Delete(Transfer.Schedule(root));
                plan();status.Text="Daily backup disabled. Previously saved backups remain in place.";
            }catch{status.Text="Could not remove the daily backup settings.";}
        };
        bool busy=false;
        Action<bool> working=value=>{
            busy=value;buttons.IsEnabled=pass.IsEnabled=again.IsEnabled=daily.IsEnabled=disable.IsEnabled=!value;
        };
        dialog.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){e.Cancel=busy;};
        dialog.Loaded+=async delegate{
            working(true);
            try{
                count.Text=await Task.Run(()=>{using(var data=Transfer.Capture(root))return data.Summary()+"\n"+Transfer.Reminder(root);});
            }catch(Exception ex){count.Text=TransferError(ex);create.IsEnabled=restore.IsEnabled=false;}
            finally{working(false);}
        };
        RoutedEventHandler run=async (sender,ev)=>{
            bool saving=sender==create;
            string password=pass.Password;
            if(password.Length<12 || string.IsNullOrWhiteSpace(password)){status.Text="Enter a password of at least 12 characters.";return;}
            if(saving && password!=again.Password){status.Text="The passwords do not match.";return;}
            FileDialog picker=saving?(FileDialog)new SaveFileDialog{FileName="Spool-Manager-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"),OverwritePrompt=false}:
                new OpenFileDialog{CheckFileExists=true};
            picker.Filter="Spool Manager backup (*.bsmbackup)|*.bsmbackup";
            picker.DefaultExt=".bsmbackup";picker.AddExtension=true;picker.DereferenceLinks=false;
            if(picker.ShowDialog(dialog)!=true)return;
            var path=picker.FileName;
            working(true);pass.Clear();again.Clear();
            status.Text=saving?"Encrypting and verifying…":"Checking password and backup contents…";
            try{
                using(var before=await Task.Run(()=>Transfer.Capture(root))){
                    if(saving){
                        await Task.Run(()=>before.Save(path,password));
                        Transfer.MarkSaved(root);
                        count.Text=before.Summary()+"\n"+Transfer.Reminder(root);
                        status.Text="Backup verified. "+Path.GetFileName(path);
                        string extra="";
                        if(daily.IsChecked==true){
                            try{
                                Transfer.Enable(root,path,password);plan();
                                extra="\n\nDaily backups enabled on this PC.";
                            }catch{extra="\n\nDaily backup could not be enabled. Choose a writable fixed drive for daily backups.";}
                        }
                        MessageBox.Show(dialog,count.Text+"\n\n"+path+extra,"Backup verified");
                        return;
                    }
                    using(var incoming=await Task.Run(()=>Transfer.Load(path,password))){
                        var preview=incoming.Preview(before);
                        var prompt=incoming.Created.ToLocalTime().ToString("g")+"   •   Catalog "+incoming.Revision.Substring(0,8)+"\n"+
                            incoming.Summary()+"\n\n"+preview+
                            "\n\nExisting records stay in place. Restored records will be considered during inspection. Only merge your own trusted backup."+
                            "\n\nBefore changes, a local safety backup will be saved using this same password. Merge now?";
                        if(MessageBox.Show(dialog,prompt,"Review restore",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes){
                            status.Text="Canceled. No changes made.";return;
                        }
                        status.Text="Saving safety backup and merging…";
                        var safety=await Task.Run(()=>incoming.Merge(root,before,password));
                        if(safety==null){status.Text="All records are already present. No changes made.";return;}
                        stars=new System.Collections.Generic.HashSet<string>(before.Stars.Concat(incoming.Stars));
                        foreach(var uid in incoming.Scans.Keys.Except(before.Scans.Keys)){
                            items.RemoveAll(x=>x.Origin=="Local" && x.UID==uid);
                            using(var scan=localLibrary.Open(uid,items))items.Add(scan.Profile);
                        }
                        Reload();
                        Status("Backup restored. See Programming history for imported jobs.");
                        MessageBox.Show(dialog,"Restore complete.\n\n"+preview+"\n\nPre-restore backup\n"+safety,"Backup & Restore");
                        working(false);dialog.Close();
                    }
                }
            }catch(Exception ex){
                status.Text=TransferError(ex);
                MessageBox.Show(dialog,status.Text,"Backup & Restore",MessageBoxButton.OK,MessageBoxImage.Warning);
            }finally{working(false);}
        };
        create.Click+=run;restore.Click+=run;
        return dialog;
    }
    void ShowTransfer(object sender,RoutedEventArgs ev){
        if(readerJob!=null||syncing||!Find<Button>("LoadScan").IsEnabled){Status("Wait for the current operation to finish.");return;}
        TransferPanel(Path.GetDirectoryName(cache)).ShowDialog();
    }
}
