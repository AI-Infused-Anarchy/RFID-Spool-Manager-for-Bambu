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
    static void TestJobs(){
        ExpectHistoryFailure("no verified app write");
        ExpectHistoryFailure("Incomplete",new Record());
        var entry=new Record{Complete=true,Uid="fixture",Prior="blank",Id="one",FromBlank=true,At=DateTime.UtcNow};
        ExpectHistoryFailure("do not match",entry);
        ExpectHistoryFailure("conflicting",entry,entry);
        ExpectHistoryFailure("retired",entry,new Record{Complete=true,Reset=true,Prior="fixture",Id="two",At=entry.At.AddMinutes(1)});
        foreach(string mode in new[]{"cancel","swap","ambiguous","blank","reuse","readback","interrupted","retry","history","noProof","noHistory","wrongData","duplicateHistory","third","brokenChain","clear","clearLocked","clearUnknown","clearCancel","clearSwap","clearFault"}){
            string root=Directory.CreateDirectory(Path.Combine("out",Guid.NewGuid().ToString("N"))).FullName;
            bool clear=mode.StartsWith("clear");
            bool locked=mode=="clearLocked"||mode=="clearUnknown"||new[]{"history","noProof","noHistory","wrongData","duplicateHistory","third","brokenChain"}.Contains(mode);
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
                        var dir=Directory.CreateDirectory(Path.Combine(root,Guid.NewGuid().ToString("N"))).FullName;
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
                int writes=0;
                bool approved=false;
                var session=new WriteSession("COM9",root,CancellationToken.None,s=>{});
                session.Simulation=(step,uid)=>{
                    const string magic="[+] Magic capabilities... Gen 2 / CUID";
                    switch(step){
                        case Step.Derive:File.WriteAllBytes(Path.Combine(root,"hf-mf-"+uid+"-key.bin"),secret);break;
                        case Step.Identify:return "[+] UID: "+Hex(card,0,4)+"\n[+] SAK: 08 [2]";
                        case Step.Inspect:return mode=="ambiguous"?"Magic capabilities... n/a":magic;
                        case Step.Snapshot:File.WriteAllBytes(Path.Combine(root,"before.bin"),card);break;
                        case Step.Restore:
                            if(!approved)throw new Exception("Missing approval");
                            writes++;card=File.ReadAllBytes(Path.Combine(root,"source.bin"));break;
                        case Step.Verify:
                            if(mode=="readback")card[80]++;
                            File.WriteAllBytes(Path.Combine(root,"after.bin"),card);break;
                        case Step.Batch:
                            var output=new StringBuilder();
                            foreach(string line in File.ReadAllLines(Path.Combine(root,"spool.cmd"))){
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
                            if(!plan.Reset||mode=="clearUnknown")throw new Exception("Unexpected reset confirmation");
                            if(mode=="clearSwap")card[0]=55;
                            plan.PhysicalMatch=mode!="clearCancel";
                            return approved=plan.PhysicalMatch;
                        });
                    }else session.Execute(src.Profile,lib,catalog,reuse,root,plan=>{

                if(locked && mode!="history" && mode!="third" && mode!="noProof")throw new Exception("Invalid history accepted");
                        if(mode=="third" && plan.PriorWrite.Generation!=2)throw new Exception("Missing predecessor");
                        plan.PhysicalMatch=mode=="history"||mode=="third";
                        if(mode=="swap")card[0]=44;
                        return approved=mode!="cancel";
                    });
                    finished=true;
                }catch(OperationCanceledException){if(mode!="cancel" && mode!="noProof" && mode!="clearCancel")throw;}
                catch(Failure){if(mode=="clear"||mode=="clearLocked"||mode=="blank"||mode=="reuse"||mode=="retry")throw;}
                bool expected=mode=="clear"||mode=="clearLocked"||mode=="third"||mode=="history"||mode=="blank"||mode=="reuse"||mode=="retry";
                if(finished!=expected || (mode=="interrupted"&&writes!=2) ||
                   (mode=="reuse"&&writes!=33)||(mode=="retry"&&writes!=34)||
                   (mode=="blank"&&writes!=1)||(mode=="readback"&&writes!=1)||
                   ((!approved||mode=="swap")&&writes!=0))throw new Exception("Unexpected outcome: "+mode);
                if(clear){
                    if(finished){
                        Blank(card);
                        if(!card.Take(16).SequenceEqual(startHeader))throw new Exception("Header changed");
                        var records=History(root,catalog);
                        if(!records.First().Reset||!records.First().Complete)throw new Exception("Missing verified reset");
                        try{PriorVerifiedWrite(records,"22000000");throw new Exception("Retired record accepted");}catch(Failure){}
                    }else if(mode!="clearFault" && writes!=0)throw new Exception("Unapproved reset");
                    else if(mode=="clearFault" && (writes==0||History(root,catalog).Any(x=>x.Complete)))throw new Exception("Missing failure");
                }else if(locked){
                    if(mode=="third" && PriorVerifiedWrite(History(root,catalog,card,secret),src.Profile.UID).Generation!=3)throw new Exception("Third write not linked");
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
            Directory.Delete(root,true);
        }
    }
}





