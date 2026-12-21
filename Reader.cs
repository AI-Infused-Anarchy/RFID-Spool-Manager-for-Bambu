// Copyright (C) 2026 AI Infused Anarchy
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Security.Cryptography;

partial class Reader {

    const string Hash="4F76BE1B17DE9CE4DD7EA350C1D130055BFF3D479DCA595FC3B412B25D1E51A4";
    public const string Version="v4.21611-636-gda509461b-suspect";
    public class Failure:Exception { public Failure(string reason):base(reason){} }
    static string SelectPort(string[] ports){
        if(ports.Length!=1)throw new Failure(ports.Length==0?"No Proxmark3 found. Check USB and retry.":"Multiple readers detected. Connect only one.");
        if(!Regex.IsMatch(ports[0],@"\ACOM[1-9][0-9]{0,3}\z"))throw new Failure("Invalid serial port.");
        return ports[0];
    }
    static string Discover(){
        using(var search=new ManagementObjectSearcher("SELECT Name,DeviceID FROM Win32_PnPEntity WHERE PNPClass='Ports' AND ConfigManagerErrorCode=0")){
            search.Options.Timeout=TimeSpan.FromSeconds(5);
            using(var result=search.Get()){
                return SelectPort(result.Cast<ManagementObject>()
                    .Where(x=>((string)x["DeviceID"]).StartsWith(@"USB\VID_9AC4&PID_4B8F\",StringComparison.OrdinalIgnoreCase))
                    .Select(x=>Regex.Match((string)x["Name"],@"\((COM[0-9]+)\)$").Groups[1].Value).ToArray());
            }
        }
    }
    static string Run(string port,CancellationToken cancel,Step step=Step.Version,string folder=null,string uid=null){
        cancel.ThrowIfCancellationRequested();

        string root=Root;
        string exe=ValidateClient(root);
        string args;
        if(step==Step.Derive){
            if(!Regex.IsMatch(uid,@"\A[0-9A-F]{8}\z"))throw new Failure("Invalid spool UID.");
            args="--incognito -c \"hf mf keygen -u "+uid+" -d -k 4\"";
        }else if(step==Step.Batch)args="--incognito -p "+SelectPort(new[]{port})+" -f -s spool.cmd";
        else args=port==null?"--incognito --version":"--incognito -p "+SelectPort(new[]{port})+" -f -c \""+Command(step)+"\"";
        string system=Environment.GetFolderPath(Environment.SpecialFolder.System);
        var start=new ProcessStartInfo(exe,args){WorkingDirectory=folder??root,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true};
        var env=start.EnvironmentVariables;
        env["HOME"]=folder??root;env["MSYSTEM"]="MINGW64";
        env["QT_PLUGIN_PATH"]=env["QT_QPA_PLATFORM_PLUGIN_PATH"]=Path.Combine(root,"libs");
        env["PATH"]=root+@"\libs;"+root+@"\libs\shell;"+system+";"+Path.GetDirectoryName(system);
        using(var proc=new Process{StartInfo=start}){
            var output=new StringBuilder();
            bool overflow=false;
            DataReceivedEventHandler collect=(sender,e)=>{
                if(e.Data==null)return;
                lock(output){
                    if(output.Length+e.Data.Length>65536)overflow=true;
                    else output.AppendLine(e.Data);
                }
            };
            proc.OutputDataReceived+=collect;proc.ErrorDataReceived+=collect;
            cancel.ThrowIfCancellationRequested();
            proc.Start();
            try{
                proc.StandardInput.Close();proc.BeginOutputReadLine();proc.BeginErrorReadLine();
                var timer=Stopwatch.StartNew();
                while(!proc.WaitForExit(80)){
                    cancel.ThrowIfCancellationRequested();
                    if(timer.ElapsedMilliseconds>(step==Step.Restore?180000:step==Step.Dump||step==Step.Snapshot||step==Step.Verify||step==Step.Batch?60000:15000)){
                        throw new Failure("Reader time limit exceeded. Check the USB connection.");
                    }
                    lock(output)if(overflow)throw new Failure("Unexpected client output.");
                }
                proc.WaitForExit();
                cancel.ThrowIfCancellationRequested();
                if(overflow)throw new Failure("Iceman response exceeded the output limit.");
                if(proc.ExitCode!=0){
                    var response=Regex.Replace(output.ToString(),@"\x1B\[[0-9;]*[a-zA-Z]","");
                    if(step==Step.Identify)Identify(response,proc.ExitCode);
                    if((step==Step.Spool||step==Step.Dump)&&Regex.IsMatch(response,@"(?i)\bUID with length\b"))
                        throw new Failure("Iceman did not receive the required tag identifier on recheck.");
                    throw new ClientExit(proc.ExitCode,response);
                }
                return Regex.Replace(output.ToString(),@"\x1B\[[0-9;]*[a-zA-Z]","");
            }finally{if(!proc.HasExited){proc.Kill();proc.WaitForExit(1500);}}
        }
    }
    public static string Connect(CancellationToken token){return CheckHardware(token,(port,processor)=>port+" / "+processor);}
    static T WithReader<T>(CancellationToken token,Func<string,T> action){
        return CheckHardware(token,(port,processor)=>action(port));
    }
    static T CheckHardware<T>(CancellationToken token,Func<string,string,T> action){
        using(var mutex=new Mutex(false,@"Local\BambuSpoolManager.Reader")){
            try{if(!mutex.WaitOne(0))throw new Failure("Another reader job is active.");}
            catch(AbandonedMutexException){}
            try{
                ValidateClient(Root);
                var port=Discover();
                RequireVersion(Run(null,token),"Client:","Client version");
                var result=Run(port,token);
                string processor=Validate(result);
                token.ThrowIfCancellationRequested();
                return action(port,processor);
            }finally{mutex.ReleaseMutex();}
        }
    }
    static string Field(string output,string label,string name){
        var rows=Regex.Matches(output,@"(?m)^[ \t]*"+label+@"[ \t]*([^\r\n]*)");
        if(rows.Count==0)throw new Failure("Missing "+name+" in Iceman response.");
        if(rows.Count!=1)throw new Failure("Multiple "+name+" entries in Iceman response.");
        return rows[0].Groups[1].Value.Trim();
    }
    static void RequireVersion(string output,string label,string name){
        var row=Field(output,label,name);
        if(!Regex.IsMatch(row,@"\AIceman/master/"+Regex.Escape(Version)+@"(?:[ \t]|\z)"))
            throw new Failure(name+" mismatch. Expected Iceman/master/"+Version+".");
    }
    static string Validate(string output){
        var processor=Field(output,@"--=[ \t]+uC:","processor");
        if(!Regex.IsMatch(processor,@"\AAT91SAM7S512 Rev [AB]\z"))
            throw new Failure("Unsupported processor or revision. Expected AT91SAM7S512 Rev A or B.");
        if(Field(output,@"Firmware\.+","firmware platform")!="PM3 GENERIC")
            throw new Failure("Firmware platform mismatch. Expected PM3 GENERIC.");
        RequireVersion(output,@"Bootrom\.+","Bootrom");
        RequireVersion(output,@"OS\.+","Firmware OS");
        return processor;
    }
#if !PORTABLE
    static void ExpectRejection(string input,string reason){
        try{Validate(input);throw new Exception("Invalid response accepted");}
        catch(Failure ex){if(!ex.Message.Contains(reason))throw;}
    }
    public static void Test(){
        var good="  Firmware.................. PM3 GENERIC\r\n  Bootrom.... Iceman/master/"+Version+" 2026\r\n  OS......... Iceman/master/"+Version+" 2026\r\n  --= uC: AT91SAM7S512 Rev A\r\n";
        foreach(var revision in new[]{"A","B"}){
            var sample=good.Replace("Rev A","Rev "+revision);
            if(Validate(sample)!="AT91SAM7S512 Rev "+revision)throw new Exception("Wrong revision");
            ExpectRejection(sample.Replace("512","256"),"processor");
            ExpectRejection(sample.Replace("GENERIC","RDV4"),"platform");
            ExpectRejection(sample.Replace("OS.","unknown."),"Missing Firmware OS");
            ExpectRejection(sample.Replace("OS......... Iceman/master/","OS......... Iceman/other/"),"Firmware OS mismatch");
            ExpectRejection(sample.Replace("Bootrom.... Iceman/master/","Bootrom.... Iceman/master/unexpected-"),"Bootrom mismatch");
            ExpectRejection(sample.Replace(Version,Version+"extra"),"Bootrom mismatch");
            ExpectRejection(sample+"  --= uC: AT91SAM7S512 Rev B\n","Multiple processor");
            ExpectRejection(sample+"  OS.... Iceman/master/invalid\n","Multiple Firmware OS");
        }
        foreach(var rev in new[]{"C","AA","B1","B extra",""})ExpectRejection(good.Replace("Rev A","Rev "+rev),"processor");
        ExpectRejection("success","Missing processor");
        ExpectRejection("","Missing processor");
        foreach(var bad in new[]{new string[0],new[]{"COM1","COM2"},new[]{"COM1 foo"}}){
            try{SelectPort(bad);throw new Exception("Invalid port accepted");}catch(Failure){}
        }
    }
#endif
}
