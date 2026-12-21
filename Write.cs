// Copyright (C) 2026 AI Infused Anarchy
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

partial class Profile { public string Blob; }

partial class Catalog {
    static void CheckBlob(byte[] b,string expected){
        using(var sha=SHA1.Create()){
            var hash=sha.ComputeHash(Encoding.ASCII.GetBytes("blob 1024\0").Concat(b).ToArray());
            if(b.Length!=1024||!BitConverter.ToString(hash).Replace("-","").Equals(expected,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Pinned scan mismatch.");
        }
    }
    public static byte[] WriteSource(Profile p){
        if(p.Origin!="GitHub" || p.PublicPath==null || p.Tag==null ||
           !Regex.IsMatch(p.Blob??"",@"\A[0-9a-f]{40}\z") ||
           !p.PublicPath.EndsWith("/"+p.UID+"/hf-mf-"+p.UID+"-dump.json",StringComparison.OrdinalIgnoreCase))
            throw new Reader.Failure("Load the selected public scan details first.");
        var path=Path.ChangeExtension(p.PublicPath,"bin").Replace('\\','/');
        var url="https://raw.githubusercontent.com/"+Repo+"/"+Revision+"/"+string.Join("/",path.Split('/').Select(Uri.EscapeDataString));
        byte[] b=FetchBytes(url,1024);
        CheckBlob(b,p.Blob);
        return b;
    }
}

partial class Reader {
    public class Plan {
        public string Port,Uid,Id;
        public Profile Previous,Source;
        public bool Reuse,Reset;
        public Record PriorWrite;
        public string ResetHistory;
        public bool PhysicalMatch;
    }
    static string Hex(byte[] b,int i,int n){return BitConverter.ToString(b,i,n).Replace("-","");}
    static bool Capable(string text){
        var lines=Regex.Matches(text,@"(?im)Magic capabilities\.*[ \t]*([^\r\n]+)");
        return lines.Count==1 && lines[0].Groups[1].Value.Trim()=="Gen 2 / CUID";
    }
    static bool LockedReport(string text){
        return Regex.Matches(text,"Magic Tag Information",RegexOptions.IgnoreCase).Count==1 &&
            Regex.IsMatch(text,@"(?im)Magic Tag Information[ \t]*\r?\n[ \t]*(?:\[.\][ \t]*)?<n/a>[ \t]*\r?$") &&
            !Regex.IsMatch(text,@"(?i)Magic capabilities|Gen 2 / CUID|error|timeout|failed to");
    }
    static void Header(byte[] b,string uid){
        if(b.Length!=1024||Hex(b,0,4)!=uid||uid=="00000000"||uid=="FFFFFFFF"||
           b[4]!=(b[0]^b[1]^b[2]^b[3])||b[5]!=8||b[6]!=4||b[7]!=0)
            throw new Failure("Unsupported 1 KB manufacturer block or inconsistent UID.");
    }
    static void Blank(byte[] b){
        for(int i=1;i<64;i++){
            if(i%4==3){
                if(Hex(b,i*16+6,4)!="FF078069")throw new Failure("Unexpected sector permissions. Target rejected.");
            }else if(b.Skip(i*16).Take(16).Any(v=>v!=0))throw new Failure("Target contains data. Blank mode stopped.");
        }
    }
    static bool Same(byte[] left,byte[] right){
        if(left.Length!=1024||right.Length!=1024)return false;
        for(int i=0;i<1024;i++){
            if(i/16%4==3 && (i%16<6||i%16>9))continue;
            if(left[i]!=right[i])return false;
        }
        return true;
    }
    static byte[] Row(string text,int number){
        var matches=Regex.Matches(text,@"(?im)^[ \t]*(?:\[.\][ \t]*)?"+number+@"[ \t]*\|[ \t]*((?:[0-9a-f]{2}[ \t]*){16})\|");
        if(matches.Count!=1)throw new Failure("Could not authenticate or read the expected sector.");
        string h=Regex.Replace(matches[0].Groups[1].Value,@"\s","");
        return Enumerable.Range(0,16).Select(i=>Convert.ToByte(h.Substring(i*2,2),16)).ToArray();
    }
    static byte[] Defaults(){return Enumerable.Repeat((byte)255,192).ToArray();}
    static string Key(byte[] keys,int s,bool second){return Hex(keys,(second?96:0)+s*6,6);}
    static string ReadLine(int block,byte[] keys,bool second){
        return "hf mf rdbl --blk "+block+(second?" -b":" -a")+" -k "+Key(keys,block/4,second);
    }
    sealed class WriteSession {
        readonly string port,folder;
        readonly CancellationToken token;
        readonly Action<string> report;
        string journal,originalUid;
        public bool Changed;
        public WriteSession(string device,string temp,CancellationToken cancel,Action<string> progress){
            port=device;folder=temp;token=cancel;report=progress;
        }
        string PathFor(string name){return Path.Combine(folder,name);}
        public Func<Step,string,string> Simulation=null;
        enum Stage { Capability,Snapshot,History,Authentication }
        // This method can only perform the initial, read-only inspection.
        // Neither confirmation nor the post-confirmation recheck is retried.
        byte[] InspectTarget(Plan plan,List<Profile> catalog,string rootForInspection,out byte[] current,out bool detected){
            report("Identifying target…");
            originalUid=plan.Uid=InspectIdentity(()=>Call(Step.Identify),token,report);
            if(plan.Reuse && !plan.Reset && plan.Uid==plan.Source.UID)
                throw new Failure("Source and target already have the same UID. Refusing to overwrite.");
            report("Preparing inspection…");
            current=plan.Reuse?Derive(plan.Uid):Defaults();
            Stage stage=Stage.Capability;
            bool? initial=null;
            for(int attempt=1;;attempt++){
                token.ThrowIfCancellationRequested();
                byte[] data=null;
                try{
                    stage=Stage.Capability;report("Checking tag type…");
                    detected=CheckTarget(plan.Uid,plan.Reuse,current);
                    if(initial.HasValue && initial.Value!=detected)throw new Failure("Tag capability changed during inspection.");
                    initial=detected;
                    stage=Stage.Snapshot;report("Reading target…");
                    data=Snapshot(current,plan.Uid);
                    if(plan.Reuse){
                        using(var old=new SpoolRead(port,(byte[])data.Clone(),(byte[])current.Clone(),plan.Uid,catalog))
                            plan.Previous=old.Profile;
                    }else Blank(data);
                    if(!detected){
                        stage=Stage.History;report("Checking history…");
                        plan.PriorWrite=ReuseEvidence(rootForInspection,catalog,data,current,plan.Uid,out plan.ResetHistory);
                    }
                    stage=Stage.Authentication;report("Checking access…");
                    Authenticate(current,plan.Reuse?"87878769":"FF078069",plan.Reuse);
                    return data;
                }catch(Failure failure){
                    if(data!=null)Array.Clear(data,0,data.Length);
                    var ex=failure as ClientExit;
                    if(attempt>1)throw new Failure("Inspection stopped after one read-only retry. "+failure.Message);
                    if(ex==null || !ex.Retryable || (stage!=Stage.Capability && stage!=Stage.Snapshot))throw;
                    report("Inspection retry 2/2…");
                    Pause(token);
                }
            }
        }
        string Call(Step step){return Simulation==null?Run(port,token,step,folder):Simulation(step,null);}
        string Batch(IEnumerable<string> commands){
            string script=PathFor("spool.cmd");
            File.WriteAllLines(script,commands,Encoding.ASCII);
            try{return Call(Step.Batch);}finally{File.Delete(script);}
        }
        byte[] Derive(string uid){
            string file=PathFor("hf-mf-"+uid+"-key.bin");
            RequireClean(Simulation==null?Run(null,token,Step.Derive,folder,uid):Simulation(Step.Derive,uid));
            var bytes=Exact(file,192);
            File.Delete(file);
            return bytes;
        }
        bool CheckTarget(string uid,bool reuse,byte[] keys){
            if(Identify(Call(Step.Identify))!=uid)throw new Failure("Target changed. Stop and inspect it.");
            string result=reuse?Batch(new[]{"hf mf info -b -k "+Key(keys,0,true)}):Call(Step.Inspect);
            bool known=Capable(result);
            if(!known && !(reuse && LockedReport(result))){
                int fields=Regex.Matches(result,"Magic capabilities",RegexOptions.IgnoreCase).Count;
                string detail=fields==0?"No usable capability field.":fields>1?"Multiple capability fields.":"Unsupported capability response.";
                throw new Failure("Target rejected. "+detail+" Check tag placement and use Check reader.");
            }
            if(Identify(Call(Step.Identify))!=uid)throw new Failure("Target changed.");
            return known;
        }
        byte[] Snapshot(byte[] keys,string uid){
            foreach(string name in new[]{"before.bin","before.json","before.eml"})File.Delete(PathFor(name));
            File.WriteAllBytes(PathFor("current.bin"),keys);
            RequireClean(Call(Step.Snapshot));
            byte[] b=Exact(PathFor("before.bin"),1024);
            Header(b,uid);
            return b;
        }
        void Authenticate(byte[] keys,string acl,bool both){
            var sectors=Enumerable.Range(0,16);
            var result=Batch(sectors.Select(i=>ReadLine(i*4+3,keys,false)));
            RequireClean(result);
            foreach(int s in sectors){
                var trailer=Row(result,s*4+3);
                if(Hex(trailer,6,4)!=acl)throw new Failure("Sector permissions do not match.");
                if(!both && Hex(trailer,10,6)!="FFFFFFFFFFFF")throw new Failure("Non-default transport state.");
            }
            if(both){
                var other=Batch(sectors.Select(i=>ReadLine(i*4+3,keys,true)));
                RequireClean(other);
                foreach(int s in sectors)if(Hex(Row(other,s*4+3),6,4)!=acl)throw new Failure("Secondary authentication failed.");
            }
        }
        void Log(string state){
            using(var f=new FileStream(journal,FileMode.Append,FileAccess.Write,FileShare.Read)){
                var line=Encoding.UTF8.GetBytes(DateTime.UtcNow.ToString("o")+" "+state+"\r\n");
                f.Write(line,0,line.Length);f.Flush(true);
            }
        }
        void Backup(string root,Plan plan,byte[] data,byte[] current,byte[] source,byte[] keys){
            string dir=Directory.CreateDirectory(Path.Combine(root,plan.Id)).FullName;
            journal=Path.Combine(dir,"state.log");
            byte[] plain=data.Concat(current).Concat(source).Concat(keys).ToArray();
            try{
                var sealedData=ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);
                using(var f=new FileStream(Path.Combine(dir,"recovery.spool"),FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    f.Write(sealedData,0,sealedData.Length);f.Flush(true);
                }
                var check=ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(dir,"recovery.spool")),null,DataProtectionScope.CurrentUser);
                try{if(!check.SequenceEqual(plain))throw new Failure("Backup check failed.");}finally{Array.Clear(check,0,check.Length);}
            }finally{Array.Clear(plain,0,plain.Length);}
            Log("Backup verified");
        }
        byte[] Trailer(int s,byte[] keys,bool second){
            int block=4*s+3;
            return Row(Batch(new[]{ReadLine(block,keys,second)}),block);
        }
        void Transition(int sector,byte[] old,bool reset){
            int block=sector*4+3;
            byte[] next=reset?Defaults():old;
            string before=reset?"FF078069":"87878769";
            string stage="Sector "+sector+(reset?" reset":" unlock");
            {
                var row=Trailer(sector,old,!reset);
                if(Hex(row,6,4)!=before || (reset && Hex(row,10,6)!=Key(old,sector,true)))throw new Failure("Unexpected sector state.");
                string value=Key(next,sector,false)+"FF078069"+Key(next,sector,true);
                if(Identify(Call(Step.Identify))!=originalUid)throw new Failure("Tag changed before reset.");
                Log(stage+" pending 1");
                Changed=true;
                try{Batch(new[]{"hf mf wrbl --blk "+block+(reset?" -a":" -b")+" -k "+Key(old,sector,!reset)+" -d "+value});}
                catch(Failure){Log(stage+" uncertain, checking");}
                try{
                    var actual=Trailer(sector,next,false);
                    if(Hex(actual,6,4)=="FF078069" && Hex(actual,10,6)==Key(next,sector,true)){
                        Log(stage+" confirmed");return;
                    }
                }catch(Failure){Log(stage+" not confirmed");}
                // Never submit a second write, even if the previous state is still readable.
            }
            throw new Failure("Unresolved sector "+sector+". Recovery required.");
        }
        public void InspectBlank(string uid){
            token.ThrowIfCancellationRequested();
            var keys=Defaults();
            CheckTarget(uid,false,keys);
            var data=Snapshot(keys,uid);
            try{
                Blank(data);
                Authenticate(keys,"FF078069",false);
                if(Identify(Call(Step.Identify))!=uid)throw new Failure("Tag changed during blank check.");
                token.ThrowIfCancellationRequested();
            }finally{Array.Clear(data,0,data.Length);}
        }
        public void Reset(List<Profile> catalog,string root,Func<Plan,bool> confirm){
            var plan=new Plan{Port=port,Reuse=true,Reset=true,Id=Guid.NewGuid().ToString("N")};
            byte[] current;bool detected;
            var original=InspectTarget(plan,catalog,root,out current,out detected);
            token.ThrowIfCancellationRequested();
            if(!confirm(plan)||!plan.PhysicalMatch)throw new OperationCanceledException();
            token.ThrowIfCancellationRequested();
            report("Rechecking target…");
            if(CheckTarget(plan.Uid,true,current)!=detected)throw new Failure("Capability changed. Nothing written.");
            var fresh=Snapshot(current,plan.Uid);
            if(!Same(original,fresh))throw new Failure("Target changed after confirmation.");
            if(!detected && ReuseEvidence(root,catalog,fresh,current,plan.Uid).Chain!=plan.PriorWrite.Chain)
                throw new Failure("History changed. Nothing written.");
            Authenticate(current,"87878769",true);
            var blank=new byte[1024];
            Array.Copy(original,blank,16);
            var defaults=Defaults();
            for(int s=0;s<16;s++){
                int pos=s*64+48;
                Array.Copy(defaults,0,blank,pos,6);
                Array.Copy(new byte[]{255,7,128,105},0,blank,pos+6,4);
                Array.Copy(defaults,0,blank,pos+10,6);
            }
            Blank(blank);
            report("Saving recovery copy…");
            Backup(root,plan,original,current,blank,defaults);
            Log("Reset pending");
            PrepareSectors(plan,current);
            var prepared=Snapshot(defaults,plan.Uid);
            for(int i=0;i<64;i++)if(i%4!=3&&!prepared.Skip(i*16).Take(16).SequenceEqual(original.Skip(i*16).Take(16)))throw new Failure("Target changed before clearing.");
            for(int s=0;s<16;s++){
                report("Clearing sector "+(s+1)+" of 16");
                if(Identify(Call(Step.Identify))!=plan.Uid)throw new Failure("Target changed before clearing.");
                var blocks=Enumerable.Range(4*s,3).Where(i=>i!=0 && original.Skip(i*16).Take(16).Any(x=>x!=0)).ToArray();
                if(blocks.Length==0)continue;
                Log("Sector "+s+" clearing");
                RequireClean(Batch(blocks.Select(i=>"hf mf wrbl --blk "+i+" -a -k "+Key(defaults,s,false)+" -d "+new string('0',32))));
            }
            report("Verifying blank…");
            CheckTarget(plan.Uid,false,defaults);
            var actual=Snapshot(defaults,plan.Uid);
            Blank(actual);
            if(!Same(blank,actual))throw new Failure("Blank readback mismatch.");
            Authenticate(defaults,"FF078069",false);
            if(Identify(Call(Step.Identify))!=plan.Uid)throw new Failure("Final target check failed.");
            for(int s=0;s<16;s++)Log("Sector "+s+" verified");
            Log("Complete");
        }
        void PrepareSectors(Plan plan,byte[] current){
            if(plan.Reuse){
                for(int s=0;s<16;s++){
                    report("Preparing sector "+(s+1)+" of 16");
                    if(Identify(Call(Step.Identify))!=plan.Uid)throw new Failure("Target changed.");
                    Transition(s,current,false);
                    Transition(s,current,true);
                }
            }
            Authenticate(Defaults(),"FF078069",false);
            CheckTarget(plan.Uid,false,Defaults());
        }
        public void Execute(Profile selected,Library library,List<Profile> catalog,bool reuse,string root,Func<Plan,bool> confirm){
            var plan=new Plan{Port=port,Reuse=reuse,Id=Guid.NewGuid().ToString("N")};
            report("Validating source…");
            byte[] data,keys;
            if(selected.Origin=="Local"){
                using(var scan=library.Open(selected.UID,catalog)){data=scan.CopyData();keys=scan.CopyKeys();}
                if(!keys.SequenceEqual(Derive(selected.UID)))throw new Failure("Local backup does not match the expected spool keys.");
            }else{
                report("Loading public scan…");
                data=Catalog.WriteSource(selected);
                report("Validating source…");
                keys=Derive(selected.UID);
            }
            Header(data,selected.UID);
            using(var validated=new SpoolRead(port,(byte[])data.Clone(),(byte[])keys.Clone(),selected.UID,catalog)){
                plan.Source=validated.Profile;
                if(plan.Source.Code!=selected.Code||plan.Source.Hex!=selected.Hex||
                    plan.Source.Tag.Details!=selected.Tag.Details||plan.Source.Tag.Specs!=selected.Tag.Specs)
                    throw new Failure("Scan differs from the selected profile. Refresh and inspect it.");
                plan.Source.Color=selected.Color;plan.Source.Material=selected.Material;
            }
            byte[] current;bool detected;
            var original=InspectTarget(plan,catalog,root,out current,out detected);
            token.ThrowIfCancellationRequested();
            if(!confirm(plan) || (!detected && !plan.PhysicalMatch))throw new OperationCanceledException();
            token.ThrowIfCancellationRequested();
            report("Rechecking target…");
            if(CheckTarget(plan.Uid,reuse,current)!=detected)throw new Failure("Capability changed. Nothing written.");
            var fresh=Snapshot(current,plan.Uid);
            if(!Same(original,fresh))throw new Failure("Target changed after confirmation.");
            if(!detected){
                var prior=ReuseEvidence(root,catalog,fresh,current,plan.Uid);
                if(prior.Chain!=plan.PriorWrite.Chain)throw new Failure("History changed. Nothing written.");
                Authenticate(current,"87878769",true);
            }
            report("Saving recovery copy…");
            Backup(root,plan,original,current,data,keys);
            File.WriteAllBytes(PathFor("source.bin"),data);
            File.WriteAllBytes(PathFor("source-key.bin"),keys);
            PrepareSectors(plan,current);
            var prepared=Snapshot(Defaults(),plan.Uid);
            for(int i=0;i<64;i++)if(i%4!=3&&!prepared.Skip(i*16).Take(16).SequenceEqual(original.Skip(i*16).Take(16)))throw new Failure("Tag data changed before programming.");
            if(Identify(Call(Step.Identify))!=plan.Uid)throw new Failure("Target changed.");
            report("Writing spool…");
            Log("Restore pending");
            Changed=true;
            try{RequireClean(Call(Step.Restore));}catch(Failure){Log("Restore result uncertain");}
            report("Verifying 64 blocks…");
            if(Identify(Call(Step.Identify))!=selected.UID)throw new Failure("UID verification failed.");
            RequireClean(Call(Step.Verify));
            if(!Same(data,Exact(PathFor("after.bin"),1024)))throw new Failure("Readback differs from the selected profile.");
            Authenticate(keys,"87878769",true);
            if(Identify(Call(Step.Identify))!=selected.UID)throw new Failure("Final target check failed.");
            for(int s=0;s<16;s++)Log("Sector "+s+" verified");
            Log("Complete");
        }
    }
    public static void ProgramSpool(Profile selected,Library library,List<Profile> catalog,bool reuse,string root,
        CancellationToken token,Action<string> report,Func<Plan,bool> confirm,bool reset=false){
        WithReader(token,port=>{
            string dir=Path.Combine(Path.GetTempPath(),"BambuWrite-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var job=new WriteSession(port,dir,token,report);
            try{
                if(reset)job.Reset(catalog,root,confirm);
                else job.Execute(selected,library,catalog,reuse,root,confirm);
            }
            catch{
                if(job.Changed)throw new Failure("Write incomplete or unverified. Keep this tag separate and do not retry automatically. Preserve the recovery folder for inspection.");
                throw;
            }finally{
                try{
                    foreach(string path in Directory.GetFiles(dir))File.Delete(path);
                    Directory.Delete(dir);
                }catch{throw new Failure("Check the recovery journal and Windows temporary BambuWrite folder. Cleanup failed.");}
            }
            return true;
        });
    }
#if !PORTABLE
    public static void TestWrite(){
        if(!Capable("[+] Magic capabilities... Gen 2 / CUID\r\n")||
           Capable("Magic capabilities... n/a")||Capable("Gen 2 / CUID")||
           Capable("Magic capabilities... Gen 2 / CUID\nMagic capabilities... Gen 1a"))throw new Exception("Capability gate");
        var b=new byte[1024];b[0]=17;b[4]=17;b[5]=8;b[6]=4;
        for(int i=0;i<16;i++){b[54+64*i]=255;b[55+64*i]=7;b[56+64*i]=128;b[57+64*i]=105;}
        Header(b,"11000000");Blank(b);
        var copy=(byte[])b.Clone();
        copy[48]=3;
        if(!Same(b,copy))throw new Exception("Masked key mismatch");
        copy[54]=1;if(Same(b,copy))throw new Exception("Access mismatch");
        copy[54]=255;copy[16]=1;if(Same(b,copy))throw new Exception("Data mismatch");
        try{Blank(copy);throw new Exception("Nonblank target accepted");}catch(Failure){}
        try{Header(b,"22000000");throw new Exception("Wrong UID");}catch(Failure){}
        string na="[=] --- Magic Tag Information\r\n[=] <n/a>\r\n";
        if(!LockedReport(na)||LockedReport(na+"Magic capabilities... Gen 1a")||LockedReport("<n/a>"))throw new Exception("Conflicting capability");
        TestJobs();
        var line="[=]   3 | 00 00 00 00 00 00 FF 07 80 69 FF FF FF FF FF FF | ........";
        if(Row(line,3)[6]!=255)throw new Exception("Trailer read");
        try{Row(line,7);throw new Exception("Wrong sector");}catch(Failure){}
    }
#endif
}



