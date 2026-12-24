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
    public const string Version="v4.23346";   // client/firmware version this build targets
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
                    if(timer.ElapsedMilliseconds>(step==Step.Restore?180000:step==Step.Dump||step==Step.Snapshot||step==Step.Verify||step==Step.Batch?60000:15000))throw new Failure("Reader timed out. Check USB and retry.");
                    lock(output)if(overflow)throw new Failure("Unexpected client output.");
                }
                proc.WaitForExit();
                cancel.ThrowIfCancellationRequested();
                if(overflow||proc.ExitCode!=0)throw new Failure("Iceman failed. Close other reader sessions and retry.");
                return Regex.Replace(output.ToString(),@"\x1B\[[0-9;]*[a-zA-Z]","");
            }finally{if(!proc.HasExited){proc.Kill();proc.WaitForExit(1500);}}
        }
    }
    public static string Connect(CancellationToken token){return WithReader(token,port=>port);}
    static T WithReader<T>(CancellationToken token,Func<string,T> action){
        using(var mutex=new Mutex(false,@"Local\BambuSpoolManager.Reader")){
            try{if(!mutex.WaitOne(0))throw new Failure("Another reader job is active.");}
            catch(AbandonedMutexException){}
            try{
                ValidateClient(Root);
                var port=Discover();
                if(!Run(null,token).Contains(Version))throw new Failure("Unexpected Iceman build.");
                var result=Run(port,token);
                Validate(result);
                token.ThrowIfCancellationRequested();
                return action(port);
            }finally{mutex.ReleaseMutex();}
        }
    }
    static void Validate(string output){
        // accept Rev A or Rev B, and allow the -suspect version suffix
        if(!Regex.IsMatch(output,@"AT91SAM7S512 Rev [AB]")||!output.Contains("PM3 GENERIC")||
           !Regex.IsMatch(output,@"(?im)^\s*OS\.+\s+Iceman/master/"+Regex.Escape(Version)+@"[-\s]")||
           !Regex.IsMatch(output,@"(?im)^\s*Bootrom\.+\s+Iceman/master/"+Regex.Escape(Version)+@"[-\s]"))
            throw new Failure("Reader or firmware could not be verified. Check the reader and client.");
    }
#if !PORTABLE
    public static void Test(){
        string good="AT91SAM7S512 Rev B PM3 GENERIC\nBootrom.... Iceman/master/"+Version+" 2026\nOS......... Iceman/master/"+Version+" 2026";
        Validate(good);
        foreach(var bad in new[]{"",good.Replace("OS.","missing:"),good.Replace("GENERIC","unknown"),"success"}){
            try{Validate(bad);throw new Exception("Invalid response accepted");}catch(Failure){}
        }
        foreach(var bad in new[]{new string[0],new[]{"COM1","COM2"},new[]{"COM1 foo"}}){
            try{SelectPort(bad);throw new Exception("Invalid port accepted");}catch(Failure){}
        }
    }
#endif
}
