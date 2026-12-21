// Copyright (C) 2026 AI Infused Anarchy
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.IO;
using System.Threading;
using System.Text;
using System.Text.RegularExpressions;

partial class Reader {
    internal static byte[] Fixture(byte uid,bool blank){
        var data=new byte[1024];data[0]=data[4]=uid;data[5]=8;data[6]=4;
        if(!blank){
            Encoding.ASCII.GetBytes("A00-G1").CopyTo(data,16);
            Encoding.ASCII.GetBytes("GFA00").CopyTo(data,24);
            Encoding.ASCII.GetBytes("PLA Basic").CopyTo(data,32);
            data[81]=174;data[82]=66;
            for(int block=40;block<64;block++)if(block%4!=3)data[block*16]=1;
        }
        for(int i=0;i<16;i++){
            var index=i*64+48;
            var key=Enumerable.Repeat((byte)(blank?255:17),6).ToArray();
            key.CopyTo(data,index);key.CopyTo(data,index+10);
            (blank?new byte[]{255,7,128,105}:new byte[]{135,135,135,105}).CopyTo(data,index+6);
        }
        return data;
    }
    static void ExpectHistoryFailure(string reason,params Record[] rows){
        try{PriorVerifiedWrite(rows.ToList(),"fixture");}
        catch(Failure ex){if(ex.Message.Contains(reason))return;throw;}
        throw new Exception("History unexpectedly accepted");
    }
    static void TestDiagnosticsAndPolling(){
            const string sentinel="PRIVATE-11223344";
            var failure=new ClientExit(-21,sentinel);
            if(!failure.Message.Contains("PM3_EFAILED")||!failure.Message.Contains("0xFFFFFFEB")||failure.Message.Contains(sentinel))throw new Exception("Exit decoding");
            foreach(var reason in new[]{"authentication failure","collision","UID: 11","partial response","denied"})
                if(new ClientExit(-21,reason).Retryable)throw new Exception("Unsafe retry classification");
            if(new ClientExit(-22,"").Retryable||new ClientExit(123,"").Retryable)throw new Exception("Unexpected retry code");
            int calls=0;
            try{InspectIdentity(()=>{calls++;throw failure;},CancellationToken.None,s=>{});throw new Exception("Missing failure");}
            catch(Failure ex){if(calls!=2||!ex.Message.Contains("2 attempts")||!ex.Message.Contains("PM3_EFAILED"))throw new Exception("Unbounded inspection");}
            using(var cancel=new CancellationTokenSource()){
                calls=0;
                try{InspectIdentity(()=>{calls++;throw failure;},cancel.Token,s=>cancel.Cancel());throw new Exception("Cancel ignored");}
                catch(OperationCanceledException){if(calls!=1)throw;}
            }
    }
    static void TestJobs(){
        TestDiagnosticsAndPolling();
        var first=MainApp.VerifiedReport("11000000",false);
        if(!first.Contains("11000000") || !first.Contains("write protection   /   Untested") ||
           !first.Contains("Recognition unknown") || first.Contains("rewrite passed") ||
           !MainApp.VerifiedReport("22000000",true).Contains("This rewrite passed"))
            throw new Exception("Incorrect compatibility report");
        ExpectHistoryFailure("no verified app write");
        ExpectHistoryFailure("local or restored history");
        ExpectHistoryFailure("Incomplete",new Record());
        var entry=new Record{Complete=true,Uid="fixture",Prior="blank",Id="one",FromBlank=true,At=DateTime.UtcNow};
        ExpectHistoryFailure("do not match",entry);
        ExpectHistoryFailure("conflicting",entry,entry);
        ExpectHistoryFailure("retired",entry,new Record{Complete=true,Reset=true,Prior="fixture",Id="two",At=entry.At.AddMinutes(1)});
        foreach(bool transfer in new[]{false,true})
        foreach(string mode in new[]{"cancel","swap","ambiguous","blank","reuse","readback","interrupted","retry","history","noProof","noHistory","wrongData","duplicateHistory","third","brokenChain","clear","clearLocked","clearUnknown","clearCancel","clearSwap","clearFault","historyChanged","clearNoProof","clearUnknownAuth","clearUnknownError","clearUnknownChange","clearUnknownSwap","clearUnknownCancel","clearTransient","clearPersistent","clearRecheck","clearAuthExit","clearRetrySwap","clearSnapshot","clearWriteExit"}){
            string sandbox=Directory.CreateDirectory(Path.Combine("out",Guid.NewGuid().ToString("N"))).FullName;
            string root=Directory.CreateDirectory(Path.Combine(sandbox,"Recovery")).FullName;
            string imported=Path.Combine(sandbox,"ImportedHistory");
            bool clear=mode.StartsWith("clear");
            bool locked=mode=="clearLocked"||mode.StartsWith("clearUnknown")||mode=="clearNoProof"||mode=="historyChanged"||new[]{"history","noProof","noHistory","wrongData","duplicateHistory","third","brokenChain"}.Contains(mode);
            bool reuse=clear||locked||mode=="reuse"||mode=="interrupted"||mode=="retry";
            var card=Fixture(34,!reuse);
            var startHeader=card.Take(16).ToArray();
            var lib=new Library(root);
            var catalog=Catalog.Demo();
            var secret=Enumerable.Repeat((byte)17,192).ToArray();
            using(var src=new SpoolRead(null,Fixture(17,false),secret,"11000000",catalog)){
                lib.Save(src);
                bool chained=mode=="third"||mode=="brokenChain";
                if(locked && mode!="noHistory" && mode!="clearUnknown"){
                    for(int count=0;count<(mode=="duplicateHistory"||chained?2:1);count++){
                        var dir=Directory.CreateDirectory(Path.Combine(transfer && count==0?imported:root,Guid.NewGuid().ToString("N"))).FullName;
                        var prior=Fixture(55,true);var priorKeys=Defaults();var after=card;
                        if(chained && count==0)after=Fixture(66,false);
                        if(chained && count==1){
                            prior=Fixture(66,false);priorKeys=secret;
                            if(mode=="brokenChain")prior[81]^=1;
                        }
                        var plain=prior.Concat(priorKeys).Concat(after).Concat(secret).ToArray();
                        File.WriteAllBytes(Path.Combine(dir,"recovery.spool"),System.Security.Cryptography.ProtectedData.Protect(plain,null,System.Security.Cryptography.DataProtectionScope.CurrentUser));
                        var lines=new[]{"Backup verified","Restore pending"}.Concat(Enumerable.Range(0,16).Select(i=>"Sector "+i+" verified")).Concat(new[]{"Complete"});
                        File.WriteAllLines(Path.Combine(dir,"state.log"),lines.Select(x=>DateTime.UtcNow.AddMinutes(count-3).ToString("o")+" "+x));
                    }
                }
                if(mode=="wrongData")card[80]++;
                int writes=0,failures=0;
                bool approved=false;
                var session=new WriteSession("COM9",root,CancellationToken.None,s=>{});
                session.Simulation=(step,uid)=>{
                    const string magic="[+] Magic capabilities... Gen 2 / CUID";
                    switch(step){
                        case Step.Derive:File.WriteAllBytes(Path.Combine(root,"hf-mf-"+uid+"-key.bin"),secret);break;
                        case Step.Identify:return "[+] UID: "+Hex(card,0,4)+"\n[+] SAK: 08 [2]";
                        case Step.Inspect:return mode=="ambiguous"?"Magic capabilities... n/a":magic;
                        case Step.Snapshot:
                            if(mode=="clearSnapshot"&&failures==0){failures++;throw new ClientExit(-4,"");}
                            File.WriteAllBytes(Path.Combine(root,"before.bin"),card);break;
                        case Step.Restore:
                            if(!approved)throw new Exception("Missing approval");
                            writes++;card=File.ReadAllBytes(Path.Combine(root,"source.bin"));break;
                        case Step.Verify:
                            if(mode=="readback")card[80]++;
                            File.WriteAllBytes(Path.Combine(root,"after.bin"),card);break;
                        case Step.Batch:
                            var output=new StringBuilder();
                            foreach(string line in File.ReadAllLines(Path.Combine(root,"spool.cmd"))){
                                if(line.StartsWith("hf mf info") && (mode=="clearPersistent" || (mode=="clearTransient" && failures==0) ||
                                    (mode=="clearRecheck" && approved) || (mode=="clearRetrySwap" && failures==0))){
                                    if(mode=="clearRetrySwap")card[0]=55;
                                    failures++;throw new ClientExit(-21,"");
                                }
                                if(mode=="clearAuthExit" && line.StartsWith("hf mf rdbl")){failures++;throw new ClientExit(-21,"");}
                                if(line.StartsWith("hf mf info") && mode=="clearUnknownError")return "Magic Tag Information\n<n/a>\nerror";
                                if(line.StartsWith("hf mf info") && mode=="clearUnknownChange" && approved)return magic;
                                if(mode=="clearUnknownAuth" && line.StartsWith("hf mf rdbl"))throw new Failure("Authentication");
                                if(line.StartsWith("hf mf info"))return locked?"[=] --- Magic Tag Information\n[=] <n/a>":magic;
                                int n=int.Parse(Regex.Match(line,@"--blk (\d+)").Groups[1].Value);
                                if(clear && n%4!=3){
                                    if(!approved||n<=0||n>=64||!line.StartsWith("hf mf wrbl")||!line.EndsWith("-d "+new string('0',32)))throw new Exception("Invalid clear");
                                    writes++;
                                    output.AppendLine("[+] Success"); if(mode!="clearFault")Array.Clear(card,n*16,16);
                                    continue;
                                }
                                if(n%4!=3||n>=64)throw new Exception("Unexpected trailer");
                                if(!line.Contains("-k "+Hex(card,n*16+(line.Contains(" -b ")?10:0),6)))throw new Failure("Authentication");
                                if(line.StartsWith("hf mf wrbl")){
                                    if(!approved)throw new Exception("Missing approval");
                                    writes++;
                                    if(mode=="clearWriteExit"){failures++;throw new ClientExit(-21,"");}
                                    if(mode=="interrupted" || (mode=="retry"&&writes==1))throw new Failure("Simulated interrupt");
                                    string h=line.Substring(line.Length-32);
                                    for(int j=0;j<16;j++)card[n*16+j]=Convert.ToByte(h.Substring(2*j,2),16);
                                    if(mode=="reuse"&&writes==1)throw new Failure("Ambiguous result");
                                }else output.AppendLine("[=] "+n+" | "+BitConverter.ToString(card,n*16,16).Replace("-"," ")+" | ...");
                            }
                            return output.ToString();
                        default:throw new Exception("Unexpected reader operation");
                    }
                    return "success";
                };
                if(mode=="blank"||mode=="ambiguous"||mode=="reuse"){
                    bool verified=false;
                    try{
                        Capture("COM9",catalog,CancellationToken.None,new Silent(),
                            (step,dir)=>step==Step.Identify?session.Simulation(step,null):"Failed",root,
                            (uid,dir)=>session.InspectBlank(uid));
                        throw new Exception("Unexpected spool");
                    }catch(BlankDetected){verified=true;}catch(Failure){}
                    if(verified!=(mode=="blank")||writes!=0)throw new Exception("Blank inspection result "+mode);
                }
                bool finished=false;
                try{
                    if(clear){
                        session.Reset(catalog,root,plan=>{
                            if(!plan.Reset||mode=="clearUnknown"||mode=="clearUnknownAuth"||mode=="clearUnknownError")throw new Exception("Unexpected reset confirmation");
                            if(locked&&!plan.ResetHistory.Contains((transfer?"Imported":"Local")+" · Data and permissions match"))throw new Exception("Missing history comparison");
                            if(locked && plan.PriorWrite.UsesImport!=transfer)throw new Exception("Reset provenance");
                            if(mode=="clearNoProof")return true;
                            if(mode=="clearSwap"||mode=="clearUnknownSwap")card[0]=55;
                            plan.PhysicalMatch=mode!="clearCancel" && mode!="clearUnknownCancel";
                            return approved=plan.PhysicalMatch;
                        });
                    }else session.Execute(src.Profile,lib,catalog,reuse,root,plan=>{

                        if(locked && mode!="history" && mode!="third" && mode!="noProof" && mode!="historyChanged")throw new Exception("Invalid history accepted");
                        if(locked && plan.PriorWrite.UsesImport!=transfer)throw new Exception("Write provenance");
                        if(mode=="historyChanged"){
                            Directory.CreateDirectory(imported);
                            var old=Path.Combine(transfer?imported:root,plan.PriorWrite.Id);
                            Directory.Move(old,Path.Combine(transfer?root:imported,plan.PriorWrite.Id));
                            plan.PhysicalMatch=true;return approved=true;
                        }
                        if(mode=="third" && plan.PriorWrite.Generation!=2)throw new Exception("Missing predecessor");
                        plan.PhysicalMatch=mode=="history"||mode=="third";
                        if(mode=="swap")card[0]=44;
                        return approved=mode!="cancel";
                    });
                    finished=true;
                }catch(OperationCanceledException){if(mode!="cancel" && mode!="noProof" && mode!="clearCancel" && mode!="clearNoProof" && mode!="clearUnknownCancel")throw;}
                catch(Failure ex){
                    if(mode=="clearPersistent"&&(!ex.Message.Contains("read-only retry")||!ex.Message.Contains("PM3_EFAILED")))throw;
                    if(mode=="clear"||mode=="clearLocked"||mode=="blank"||mode=="reuse")throw;
                }
                bool expected=mode=="clear"||mode=="clearLocked"||mode=="third"||mode=="history"||mode=="blank"||mode=="reuse"||mode=="clearTransient"||mode=="clearSnapshot";
                if(mode=="clearPersistent" && failures!=2)throw new Exception("Persistent failure bound");
                if(new[]{"clearTransient","clearSnapshot","clearRetrySwap","clearRecheck","clearAuthExit","clearWriteExit"}.Contains(mode)&&failures!=1)
                    throw new Exception("Unexpected number of attempts "+mode);
                if(finished!=expected || (mode=="interrupted"&&writes!=1) ||
                   (mode=="reuse"&&writes!=33)||(mode=="retry"&&writes!=1)||
                   (mode=="blank"&&writes!=1)||(mode=="readback"&&writes!=1)||
                   ((!approved||mode=="swap")&&writes!=0))throw new Exception("Unexpected outcome: "+mode);
                if(clear){
                    if(finished){
                        Blank(card);
                        if(!card.Take(16).SequenceEqual(startHeader))throw new Exception("Header changed");
                        var records=History(root,catalog);
                        if(!records.First().Reset||!records.First().Complete)throw new Exception("Missing verified reset");
                        try{ReuseEvidence(root,catalog,Fixture(34,false),secret,"22000000");throw new Exception("Retired record accepted");}catch(Failure){}
                    }else if(mode=="clearWriteExit"){if(writes!=1)throw new Exception("Repeated write");}
                    else if(mode!="clearFault" && writes!=0)throw new Exception("Unapproved reset");
                    else if(mode=="clearFault" && (writes==0||History(root,catalog).Any(x=>x.Complete)))throw new Exception("Missing failure");
                }else if(locked){
                    if(mode=="third" && ReuseEvidence(root,catalog,card,secret,src.Profile.UID).Generation!=3)throw new Exception("Third write not linked");
                    if(mode=="history" && ReuseEvidence(root,catalog,card,secret,src.Profile.UID).Generation!=2)throw new Exception("Second write not linked");
                    if(writes!=(mode=="history"||mode=="third"?33:0))throw new Exception("History simulation mismatch");
                }else if(writes>0){
                    var record=History(root,catalog,card,secret).Single();
                    if(record.Complete!=finished||record.Matched!=finished)throw new Exception("History result mismatch");
                    if(finished){
                        var changed=(byte[])card.Clone();changed[80]^=1;
                        if(History(root,catalog,changed,secret).Single().Matched||History(root,catalog,card,Defaults()).Single().Matched)throw new Exception("History false match");
                    }
                    var log=File.ReadAllText(Directory.GetFiles(root,"state.log",SearchOption.AllDirectories).Single());
                    if(log.Contains("Complete")!=finished||Directory.GetFiles(root,"recovery.spool",SearchOption.AllDirectories).Length!=1)throw new Exception("Journal mismatch");
                }
            }
            Directory.Delete(sandbox,true);
        }
    }
}





