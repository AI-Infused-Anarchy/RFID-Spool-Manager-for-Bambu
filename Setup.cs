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
[assembly: AssemblyVersion("0.1.0.8")]
[assembly: AssemblyFileVersion("0.1.0.8")]
[assembly: AssemblyInformationalVersion("0.1.0-beta.8")]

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
    void SetupReader(object sender,RoutedEventArgs ev){
        if(readerJob!=null){Status("Wait for the reader job to finish.");return;}
        try{
            var prompt=new OpenFileDialog{Title="Reader setup   /   Choose a trusted Iceman installation",Filter="Iceman client|proxmark3.exe",DereferenceLinks=false};
            if(prompt.ShowDialog(window)!=true)return;
            Reader.Configure(prompt.FileName);
            Find<TextBlock>("ReaderState").Text="Reader unchecked";
            Find<TextBlock>("ReaderState").ToolTip=null;
            Status("Client file matched. Select Connect reader to check USB and firmware.");
        }catch(Reader.Failure ex){MessageBox.Show(window,ex.Message,"Reader setup");}
        catch{MessageBox.Show(window,"Could not validate the client or save settings. Check local folder access.","Reader setup");}
    }
}


