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
    const string Unstable="Unstable tag communication. Keep one tag flat and still, then retry.";
    const string Unsupported="Unsupported tag. Use a Bambu spool or a blank Gen 2 CUID.";
    sealed class NoTag:Failure {
        public NoTag():base("No tag detected. Center one tag on the reader and retry."){}
    }
    static string Identify(string result,int exit=0){
        var ids=Regex.Matches(result,@"(?i)\bUID[ \t]*:[ \t]*([^\r\n]*)");
        var types=Regex.Matches(result,@"(?i)\bSAK[ \t]*:[ \t]*([^\r\n]*)");
        if(Regex.IsMatch(result,@"(?i)\b(timeout|timed out|multiple tags|collision)\b"))throw new Failure(Unstable);
        bool missing=Regex.IsMatch(result,@"(?i)\bno (?:tag|card|ISO14443-A card)\b");
        if((missing||exit==-10) && ids.Count==0 && types.Count==0)throw new NoTag();
        if(exit!=0)throw new ClientExit(exit,result);
        if(missing||ids.Count!=1||types.Count!=1)throw new Failure(Unstable);
        string uid=Regex.Replace(ids[0].Groups[1].Value,@"[ \t]+\([^()]*\)[ \t]*$","").Trim();
        string type=types[0].Groups[1].Value;
        if(Regex.IsMatch(uid,@"(?i)^[0-9a-f]{2}(?:[ \t]*[0-9a-f]{2}){6}(?:(?:[ \t]*[0-9a-f]{2}){3})?$"))
            throw new Failure(Unsupported);
        if(!Regex.IsMatch(uid,@"(?i)^[0-9a-f]{2}(?:[ \t]*[0-9a-f]{2}){3}$")||
           !Regex.IsMatch(type,@"(?i)^[0-9a-f]{2}\b"))throw new Failure(Unstable);
        if(!Regex.IsMatch(type,@"^08\b"))throw new Failure(Unsupported);
        return Regex.Replace(uid,@"\s","").ToUpperInvariant();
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
    // Only show fixed diagnostic categories. Raw client output may include tag secrets.
    static void CheckScanResponse(string response){
        try{RequireClean(response);}
        catch(Failure){
            if(Regex.IsMatch(response,@"(?i)\bno tag\b"))
                throw new Failure(Unstable+" Iceman lost contact with the tag.");
            if(Regex.IsMatch(response,@"(?i)\b(timeout|timed out)\b"))
                throw new Failure(Unstable+" Iceman reported a tag communication timeout.");
            if(Regex.IsMatch(response,@"(?i)\bauth(?:entication)?\b[^\r\n]{0,60}\b(?:error|failed|failure)\b|\b(?:error|failed|failure)\b[^\r\n]{0,60}\bauth(?:entication)?\b"))
                throw new Failure("Iceman reported tag authentication errors. The read is incomplete.");
            throw;
        }
    }
    public sealed class BlankDetected:Exception {}
    // Only the initial poll is eligible here. Identity rechecks never retry.
    static string FirstDetection(Func<string> poll,CancellationToken token,IProgress<string> progress){
        return InspectIdentity(poll,token,progress.Report);
    }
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
            string uid=FirstDetection(()=>execute(Step.Identify,folder),token,progress);
            string stage="Spool preparation";
            token.ThrowIfCancellationRequested();
            try{
                progress.Report("Preparing spool read…");
                CheckScanResponse(execute(Step.Spool,folder));
                string generated=Path.Combine(folder,"hf-mf-"+uid+"-key.bin");
                keys=Exact(generated,192);
                File.Move(generated,Path.Combine(folder,"spool-key.bin"));
                token.ThrowIfCancellationRequested();
                stage="16-sector read";
                progress.Report("Reading 16 sectors…");
                CheckScanResponse(execute(Step.Dump,folder));
                data=Exact(Path.Combine(folder,"spool.bin"),1024);
                token.ThrowIfCancellationRequested();
            }catch(Failure primary){
                if(inspectBlank==null)throw;
                token.ThrowIfCancellationRequested();
                progress.Report("Checking for blank CUID…");
                try{inspectBlank(uid,folder);}
                catch(Failure secondary){
                    if(secondary is NoTag)throw new Failure(Unstable+"\n"+stage+" failed. "+primary.Message+
                        "\n\nContact was lost during the blank check. Nothing saved.");
                    if(primary.Message.StartsWith(Unstable,StringComparison.Ordinal))throw new Failure(primary.Message+" "+stage+" failed. Blank status unconfirmed. Nothing saved.");
                    throw new Failure("Tag detected on "+port+". "+stage+" failed.\n"+primary.Message+
                        "\n\nBlank status unconfirmed. "+secondary.Message+" Nothing saved. Do not reset the tag based on this result.");
                }
                throw new BlankDetected();
            }
            progress.Report("Checking scan…");
            try{
                if(Identify(execute(Step.Identify,folder))!=uid)throw new Failure("Tag changed. Nothing saved.");
            }catch(NoTag){throw new Failure(Unstable+" Contact was lost during the final check. Nothing saved.");}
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
        if(Identify(identity.Replace("00 00 00","00 00 00 ( ONUID, re-used )"))!="11000000")throw new Exception("UID annotation");
        CheckIdentityError("",-10,"No tag detected");
        CheckIdentityError("No ISO14443-A Card in field",0,"No tag detected");
        CheckIdentityError(identity,1,"Iceman exit 1");
        CheckIdentityError(identity+"\n"+identity,0,"Unstable");
        CheckIdentityError("timeout",-10,"Unstable");
        int polls=0;
        var recovered=FirstDetection(()=>{if(++polls<3)throw new NoTag();return identity;},CancellationToken.None,new Silent());
        if(polls!=3||recovered!="11000000")throw new Exception("Transient no-tag check failed");
        polls=0;
        try{FirstDetection(()=>{polls++;return "No tag";},CancellationToken.None,new Silent());throw new Exception("Missing tag accepted");}
        catch(NoTag){if(polls!=3)throw new Exception("Retry bound");}
        polls=0;
        try{FirstDetection(()=>{polls++;return identity+"\n"+identity;},CancellationToken.None,new Silent());throw new Exception("Ambiguous tag accepted");}
        catch(Failure){if(polls!=1)throw new Exception("Retried ambiguous scan");}
        CheckIdentityError(identity.Replace("08","18"),0,"Unsupported tag");
        CheckIdentityError(identity.Replace("11","11 22 33 44"),0,"Unsupported tag");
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
        foreach(var mode in new[]{"prepare","sector","lost","timeout","lostAfterFailure"}){
            var diagnostic=mode=="prepare"?"Spool preparation":mode=="sector"?"authentication errors":mode=="lost"?"lost contact":"communication timeout";
            try{
                using(Capture("COM9",Catalog.Demo(),CancellationToken.None,new Silent(),(step,dir)=>{
                    if(step==Step.Identify)return identity;
                    if(step==Step.Spool){
                        if(mode=="prepare")throw new Failure("Preparation failed.");
                        File.WriteAllBytes(Path.Combine(dir,"hf-mf-11000000-key.bin"),new byte[192]);
                        return "success";
                    }
                    return "PRIVATE_MARKER "+(mode=="sector"||mode=="lostAfterFailure"?"Auth error":mode=="lost"?"No tag":"timeout");
                },root,(uid,dir)=>{if(mode=="lostAfterFailure")throw new NoTag();throw new Failure("Unconfirmed blank");})){
                    throw new Exception("Failed read accepted");
                }
            }catch(Failure ex){
                if(mode=="lostAfterFailure"){
                    if(!ex.Message.Contains("authentication errors")||!ex.Message.Contains("Contact was lost")||
                        ex.Message.Contains("PRIVATE_MARKER"))throw new Exception("Missing primary failure");
                    continue;
                }
                if(!ex.Message.Contains(diagnostic)||!ex.Message.Contains("Blank status unconfirmed")||
                   ex.Message.Contains("PRIVATE_MARKER"))throw new Exception("Incorrect read diagnostic");
            }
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
    static void CheckIdentityError(string response,int exit,string expected){
        try{Identify(response,exit);throw new Exception("Invalid identity accepted");}
        catch(Failure e){if(!e.Message.Contains(expected))throw;}
    }
#endif
}
