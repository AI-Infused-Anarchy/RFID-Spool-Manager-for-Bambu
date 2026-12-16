// Copyright (C) 2026 AI Infused Anarchy
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;

partial class Reader {
    enum Step {Version, Identify, Spool, Dump, Inspect, Snapshot, Verify, Restore, Batch, Derive}
    static string Command(Step step){
        switch(step){
            case Step.Inspect:return "hf mf info";
            case Step.Snapshot:return "hf mf dump --1k -k current.bin -f before";
            case Step.Verify:return "hf mf dump --1k -k source-key.bin -f after";
            case Step.Restore:return "hf mf restore --1k --force -f source.bin -k source-key.bin";
            case Step.Version:return "hw version";
            case Step.Identify:return "hf 14a reader";
            case Step.Spool:return "hf mf keygen -r -d -k 4";
            case Step.Dump:return "hf mf dump --1k -k spool-key.bin -f spool";
            default:throw new Failure("Unsupported operation.");
        }
    }
    static string Identify(string result){
        var found=Regex.Matches(result,@"(?im)\bUID\s*:\s*([0-9a-f]{2}(?:[ \t]*[0-9a-f]{2}){3})(?![ \t]*[0-9a-f]{2}\b)");
        if(found.Count!=1||!Regex.IsMatch(result,@"(?i)\bSAK\s*:\s*08\b"))
            throw new Failure("Place one supported Bambu spool tag flat on the reader and retry.");
        return Regex.Replace(found[0].Groups[1].Value,@"\s","").ToUpperInvariant();
    }
    static byte[] Exact(string file,int size){
        if(!File.Exists(file)||(File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)
            throw new Failure("Expected spool files were not produced. Keep the spool still and retry.");
        using(var reader=new BinaryReader(File.OpenRead(file))){
            if(reader.BaseStream.Length!=size)throw new InvalidDataException();
            return reader.ReadBytes(size);
        }
    }
    static void RequireClean(string output){
        // Iceman prints this legend even after a successful operation.
        output=Regex.Replace(output,@"(?im)^[ \t]*(?:\[\+\][ \t]*)?\([ \t]*0:Failed[ \t]*/[ \t]*1:Success[ \t]*\)[ \t]*\r?$","");
        if(string.IsNullOrWhiteSpace(output)||Regex.IsMatch(output,@"(?i)\b(fail(ed|ure)?|error|aborted|timeout|timed out|partial|denied|couldn't|unable|incomplete)\b|can't read|cannot read|no tag"))
            throw new Failure("Incomplete spool read. Reposition the tag and try again.");
    }
    public sealed class BlankDetected:Exception {}
    public static SpoolRead Scan(CancellationToken token,List<Profile> profiles,IProgress<string> progress){
        return WithReader(token,port=>Capture(port,profiles,token,progress,
            (step,folder)=>Run(port,token,step,folder),null,
            (uid,folder)=>new WriteSession(port,folder,token,progress.Report).InspectBlank(uid)));
    }
    static SpoolRead Capture(string port,List<Profile> profiles,CancellationToken token,IProgress<string> progress,
        Func<Step,string,string> execute,string tempRoot=null,Action<string,string> inspectBlank=null){
        string folder=Path.Combine(tempRoot??Path.GetTempPath(),"BambuRead-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        byte[] data=null,keys=null;
        try{
            token.ThrowIfCancellationRequested();
            progress.Report("Identifying spool…");
            string uid=Identify(execute(Step.Identify,folder));
            token.ThrowIfCancellationRequested();
            try{
                progress.Report("Preparing spool read…");
                RequireClean(execute(Step.Spool,folder));
                string generated=Path.Combine(folder,"hf-mf-"+uid+"-key.bin");
                keys=Exact(generated,192);
                File.Move(generated,Path.Combine(folder,"spool-key.bin"));
                token.ThrowIfCancellationRequested();
                progress.Report("Reading 16 sectors…");
                RequireClean(execute(Step.Dump,folder));
                data=Exact(Path.Combine(folder,"spool.bin"),1024);
                token.ThrowIfCancellationRequested();
            }catch(Failure){
                if(inspectBlank==null)throw;
                token.ThrowIfCancellationRequested();
                progress.Report("Checking for blank CUID…");
                try{inspectBlank(uid,folder);}
                catch(Failure){throw new Failure("Could not verify a Bambu spool or blank Gen 2 CUID. Keep one tag flat on the reader and retry. Do not assume it is blank.");}
                throw new BlankDetected();
            }
            progress.Report("Checking scan…");
            if(Identify(execute(Step.Identify,folder))!=uid)throw new Failure("Tag changed. Nothing saved.");
            token.ThrowIfCancellationRequested();
            return new SpoolRead(port,data,keys,uid,profiles);
        }catch{
            if(data!=null)Array.Clear(data,0,data.Length);
            if(keys!=null)Array.Clear(keys,0,keys.Length);
            throw;
        }finally{
            try{
                foreach(var file in Directory.GetFiles(folder))File.Delete(file);
                Directory.Delete(folder);
            }catch{throw new Failure("Temporary scan cleanup failed. Check your Windows temporary folder for BambuRead files.");}
        }
    }
#if !PORTABLE
    class Silent : IProgress<string>{public void Report(string s){}}
    public static void TestScan(string root,byte[] fixture,Action<SpoolRead> inspect){
        var data=(byte[])fixture.Clone();
        for(int i=0;i<16;i++){
            int offset=i*64+54;
            data[offset]=data[offset+1]=data[offset+2]=0x87;data[offset+3]=0x69;
        }
        for(int i=40;i<64;i++)if(i%4!=3)data[i*16]=1;
        const string identity="[+] UID: 11 00 00 00\n[+] SAK: 08 [2]";
        var library=new Library(root);
        foreach(var mode in new[]{"empty","partial","swap","short","prepareError","error","badsector","ok"}){
            int checks=0;
            try{
                using(var result=Capture("COM9",Catalog.Demo(),CancellationToken.None,new Silent(),(step,dir)=>{
                    if(step==Step.Identify)return mode=="empty"?"":mode=="swap"&&checks++>0?identity.Replace("11","22"):identity;
                    if(step==Step.Spool){
                        File.WriteAllBytes(Path.Combine(dir,"hf-mf-11000000-key.bin"),Enumerable.Repeat((byte)1,192).ToArray());
                        return "[+] ( 0:Failed / 1:Success )\r\n"+(mode=="prepareError"?"[-] Failed to read tag\r\n":"")+"[+] Saved 192 bytes to binary file";
                    }
                    if(step==Step.Dump){
                        var copy=(byte[])data.Clone();
                        if(mode=="badsector")copy[54]=0;
                        File.WriteAllBytes(Path.Combine(dir,"spool.bin"),mode=="short"?new byte[20]:mode=="partial"?new byte[1024]:copy);
                        if(mode=="error")return "read failed\nsuccess";
                    }
                    return "success";
                },root)){
                    if(mode!="ok"||library.Contains(result.Profile.UID))throw new Exception("Unexpected acceptance");
                    inspect(result);
                    library.Save(result);
                    try{library.Save(result);throw new Exception("Duplicate accepted");}catch(IOException){}
                }
            }catch(Failure){if(mode=="ok")throw;}catch(InvalidDataException){if(mode=="ok")throw;}
        }
        using(var canceled=new CancellationTokenSource()){
            canceled.Cancel();
            try{Capture("COM9",Catalog.Demo(),canceled.Token,new Silent(),(step,dir)=>{throw new Exception("Canceled scan ran");},root);}
            catch(OperationCanceledException){}
        }
        if(Directory.GetDirectories(root,"BambuRead-*").Length!=0)throw new Exception("Temporary scan folder retained");
        var loaded=Catalog.Demo();
        if(library.Load(loaded)!=0||loaded.Last().UID!="11000000")throw new Exception("Library reload failed");
        File.Delete(Path.Combine(root,"11000000.spool"));
    }
#endif
}
