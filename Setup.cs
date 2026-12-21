// Copyright (C) 2026 AI Infused Anarchy
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

[assembly: AssemblyCompany("AI Infused Anarchy")]
[assembly: AssemblyCopyright("Copyright © 2026 AI Infused Anarchy")]
[assembly: AssemblyTitle("RFID Spool Manager for Bambu")]
[assembly: AssemblyProduct("RFID Spool Manager for Bambu")]
[assembly: AssemblyVersion("0.1.0.14")]
[assembly: AssemblyFileVersion("0.1.0.14")]
[assembly: AssemblyInformationalVersion("0.1.0-beta.14")]

partial class Reader {
    static string Config {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BambuSpoolManager","reader.txt");}}
    static string configured;
    internal static string Root {
        get{
            if(configured!=null)return configured;
            if(!File.Exists(Config))throw new Failure("Select proxmark3.exe in Reader setup first.");
            if(new FileInfo(Config).Length>4096)throw new Failure("Invalid reader settings. Open Reader setup.");
            return LocalFolder(File.ReadAllText(Config));
        }
    }
    static string LocalFolder(string path){
        if(string.IsNullOrWhiteSpace(path)||path.Length<3||path[1]!=':'||path[2]!='\\'||
            path.IndexOfAny(new[]{';','\r','\n','"'})>=0||path.IndexOf(':',2)>=0)
            throw new Failure("Choose a local client folder.");
        var full=Path.GetFullPath(path);
        var drive=new DriveInfo(Path.GetPathRoot(full));
        if(drive.DriveType!=DriveType.Fixed && drive.DriveType!=DriveType.Removable)
            throw new Failure("Choose a trusted local drive.");
        return full;
    }
    internal static string ValidateClient(string location){
        string dir=LocalFolder(location);
        string exe=Path.Combine(dir,"proxmark3.exe");
        if(!File.Exists(exe)||!Directory.Exists(Path.Combine(dir,"libs")))
            throw new Failure("Open Reader setup and select proxmark3.exe in its full client folder, including libs.");
        if((File.GetAttributes(exe)&FileAttributes.ReparsePoint)!=0)
            throw new Failure("Select the actual client executable.");
        using(var sha=SHA256.Create())
        using(var input=File.OpenRead(exe)){
            if(input.Length!=7323963 || BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")!=Hash)
                throw new Failure("Unsupported client. This beta requires the tested Windows Iceman build "+Version+". No changes were made.");
        }
        return exe;
    }
    public static void Configure(string exe){
        if(!string.Equals(Path.GetFileName(exe),"proxmark3.exe",StringComparison.OrdinalIgnoreCase))
            throw new Failure("Choose proxmark3.exe.");
        var dir=Path.GetDirectoryName(ValidateClient(Path.GetDirectoryName(exe)));
        Directory.CreateDirectory(Path.GetDirectoryName(Config));
        var temp=Config+"."+Guid.NewGuid().ToString("N");
        File.WriteAllText(temp,dir);
        if(File.Exists(Config))File.Replace(temp,Config,null);else File.Move(temp,Config);
        configured=dir;
    }
}
partial class MainApp {
    const string UncheckedReader="No USB check this session. Select Check reader to verify the port and firmware.";
    string lastReaderCheck=UncheckedReader;
    static void ReaderField(StackPanel panel,string title,TextBlock value){
        panel.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,
            Foreground=System.Windows.Media.Brushes.DarkSlateGray,Margin=new Thickness(0,16,0,4)});
        value.TextWrapping=TextWrapping.Wrap;
        panel.Children.Add(value);
    }
    Window ReaderPanel(bool sample){
        var dialog=new Window{Owner=window.IsVisible?window:null,Title="Reader setup",Width=590,
            Height=Math.Min(560,SystemParameters.WorkArea.Height-30),MinWidth=390,MinHeight=290,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=System.Windows.Media.Brushes.White,
            FontSize=14};
        var layout=new DockPanel{Margin=new Thickness(22)};
        dialog.Content=layout;
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};
        DockPanel.SetDock(buttons,Dock.Bottom);layout.Children.Add(buttons);
        var body=new StackPanel();
        layout.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        body.Children.Add(new TextBlock{Text="Reader setup",FontSize=24,FontWeight=FontWeights.SemiBold});
        body.Children.Add(new TextBlock{Text=ScanBuild+"   •   "+AppVersion,Foreground=System.Windows.Media.Brushes.DimGray});
        var path=new TextBlock();var valid=new TextBlock();var usb=new TextBlock();
        ReaderField(body,"Configured executable",path);
        ReaderField(body,"Client validation",valid);
        ReaderField(body,"Last USB check",usb);
        ReaderField(body,"This Windows account",new TextBlock{Text="Reader settings and programming history stay on this PC. Copying the app does not transfer them. Check reader runs a read-only hardware check without scanning a tag."});
        Action refresh=delegate{
            usb.Text=lastReaderCheck;
            path.Text="No readable configuration";
            valid.Foreground=System.Windows.Media.Brushes.SaddleBrown;
            try{
                if(sample)throw new Reader.Failure("Select proxmark3.exe in Reader setup first.");
                var dir=Reader.Root;
                path.Text=Path.Combine(dir,"proxmark3.exe");
                Reader.ValidateClient(dir);
                valid.Text="Executable matches Iceman "+Reader.Version+". The libs folder is present.";
                valid.Foreground=System.Windows.Media.Brushes.DarkGreen;
            }catch(Reader.Failure ex){valid.Text=ex.Message;}
            catch{valid.Text="Cannot read the settings or client file. Check local folder access.";}
        };
        var choose=new Button{Content="Choose client…"};
        var check=new Button{Content="Check reader"};
        var close=new Button{Content="Close",IsCancel=true};
        foreach(var b in new[]{choose,check,close}){
            b.Padding=new Thickness(14,8,14,8);b.Margin=new Thickness(4);buttons.Children.Add(b);
        }
        choose.Click+=delegate{ChooseClient(dialog);refresh();};
        check.Click+=async delegate{
            if(readerJob!=null){readerJob.Cancel();return;}
            choose.IsEnabled=close.IsEnabled=false;check.Content="Cancel check";usb.Text="Checking USB…";
            try{await RunReaderCheck();}
            finally{choose.IsEnabled=close.IsEnabled=true;check.Content="Check reader";refresh();}
        };
        dialog.Closing+=delegate(object s,System.ComponentModel.CancelEventArgs e){
            if(readerJob!=null){readerJob.Cancel();e.Cancel=true;}
        };
        refresh();
        return dialog;
    }
    void SetupReader(object sender,RoutedEventArgs ev){
        if(readerJob!=null){Status("Wait for the reader job to finish.");return;}
        ReaderPanel(false).ShowDialog();
    }
    void ChooseClient(Window owner){
        try{
            var prompt=new OpenFileDialog{Title="Reader setup   /   Choose a trusted Iceman installation",Filter="Iceman client|proxmark3.exe",DereferenceLinks=false};
            if(prompt.ShowDialog(owner)!=true)return;
            Reader.Configure(prompt.FileName);
            lastReaderCheck=UncheckedReader;
            Find<TextBlock>("ReaderState").Text="Reader unchecked";
            Find<TextBlock>("ReaderState").ToolTip=null;
            Status("Client file matched. Select Check reader to check USB and firmware.");
        }catch(Reader.Failure ex){MessageBox.Show(owner,ex.Message,"Reader setup");}
        catch{MessageBox.Show(owner,"Could not validate the client or save settings. Check local folder access.","Reader setup");}
    }
}


