// Copyright (C) 2026 AI Infused Anarchy
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class Reader {
    public sealed class Record {
        public string Id,Prior,Uid,Label,Color;
        public DateTime At;
        public bool Complete,Matched,FromBlank,Reset,Imported,UsesImport;
        internal string Before,After,Chain;
        public int Generation;
    }
    // Match only readable bytes and permissions, plus the separately recorded spool keys.
    static string Fingerprint(byte[] payload,int start){
        byte[] state=new byte[1216];
        try{
            Buffer.BlockCopy(payload,start,state,0,state.Length);
            for(int i=48;i<1024;i+=64){
                Array.Clear(state,i,6);
                Array.Clear(state,i+10,6);
            }
            using(var hash=SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(state));
        }finally{Array.Clear(state,0,state.Length);}
    }
    internal static Record ReuseEvidence(string root,List<Profile> catalog,byte[] live,byte[] auth,string uid){
        string unused;
        return ReuseEvidence(root,catalog,live,auth,uid,out unused);
    }
    internal static Record ReuseEvidence(string root,List<Profile> catalog,byte[] live,byte[] auth,string uid,out string comparison){
        var local=History(root,catalog,live,auth);
        var restored=History(Path.Combine(Path.GetDirectoryName(root),"ImportedHistory"),catalog,live,auth);
        foreach(var job in restored)job.Imported=true;
        // Validate a single timeline so a later reset or rewrite in either store retires older data.
        var evidence=PriorVerifiedWrite(local.Concat(restored).ToList(),uid);
        comparison=MainApp.CompareHistory(uid,local,restored,true);
        return evidence;
    }
    static Record PriorVerifiedWrite(List<Record> records,string uid){
        var stop=new Failure("Programming history contains conflicting or disconnected writes. Open History to review earlier jobs. Keep all recovery files.");
        var incomplete=records.Count(x=>!x.Complete);
        if(incomplete>0)throw new Failure("Incomplete or unreadable jobs in History ("+incomplete+"). These may belong to another tag. Keep all recovery files and review History before continuing.");
        var active=new Dictionary<string,Record>();
        var used=new HashSet<string>();
        var roots=new HashSet<string>();
        foreach(var row in records.OrderBy(x=>x.At.ToUniversalTime())){
            if(!used.Add(row.Id))throw stop;
            var link=(row.Imported?"I":"L")+row.Id+":"+row.At.ToUniversalTime().Ticks+":"+row.Before+":"+row.After;
            row.UsesImport=row.Imported;
            if(row.Reset){
                Record last;
                if(active.TryGetValue(row.Prior,out last)){
                    if(last.After!=row.Before||last.At.ToUniversalTime()>=row.At.ToUniversalTime())throw stop;
                    active.Remove(row.Prior);
                }
                roots.Remove(row.Prior);
                continue;
            }
            if(active.ContainsKey(row.Uid)||(!row.FromBlank && row.Uid==row.Prior))throw stop;
            if(row.FromBlank){
                if(!roots.Add(row.Prior)||active.ContainsKey(row.Prior))throw stop;
                row.Generation=1;
                row.Chain=link;
            }else{
                Record prior;
                if(!active.TryGetValue(row.Prior,out prior)||prior.After!=row.Before||
                    prior.At.ToUniversalTime()>=row.At.ToUniversalTime())throw stop;
                active.Remove(row.Prior);
                row.Generation=prior.Generation+1;
                row.UsesImport|=prior.UsesImport;
                using(var hash=SHA256.Create())
                    row.Chain=Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(prior.Chain+"|"+link)));
            }
            active.Add(row.Uid,row);
        }
        if(!records.Any(x=>!x.Reset&&x.Uid==uid))
            throw new Failure("The reader could not confirm Gen 2 capability. There is no verified app write for this UID in local or restored history. A saved scan alone cannot identify a reusable chip.");
        Record latest;
        if(!active.TryGetValue(uid,out latest))
            throw new Failure("A later reset or rewrite retired this UID. The previous write cannot verify the current tag.");
        if(!latest.Matched)
            throw new Failure("The UID appears in History, but the scanned contents do not match the latest verified write. Check that only the intended reusable tag is on the reader.");
        return latest;
    }
    static bool Regular(string path){
        return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
    }
    public static List<Record> History(string root,List<Profile> profiles,byte[] live=null,byte[] auth=null){
        var rows=new List<Record>();
        try{File.GetAttributes(root);}
        catch(DirectoryNotFoundException){return rows;}
        catch(FileNotFoundException){return rows;}
        if(!Regular(root))throw new Failure("Recovery folder is redirected.");
        foreach(var dir in Directory.EnumerateDirectories(root).Where(d=>Regex.IsMatch(Path.GetFileName(d),@"\A[0-9a-f]{32}\z")).Take(1001)){
            if(rows.Count>=1000)throw new Failure("Too many recovery folders to inspect safely.");
            var record=new Record{Id=Path.GetFileName(dir),Label="Incomplete or unreadable job",Color="#82938F"};
            rows.Add(record);
            try{
                var file=Path.Combine(dir,"recovery.spool");
                var log=Path.Combine(dir,"state.log");
                if(!Regular(dir)||!Regular(file)||!Regular(log)||new FileInfo(log).Length>65536||new FileInfo(file).Length>8192)continue;
                var lines=File.ReadAllLines(log);
                if(lines.Length<19||!lines.First().EndsWith(" Backup verified")||!lines.Last().EndsWith(" Complete"))continue;
                bool reset=lines.Any(l=>l.EndsWith(" Reset pending"));
                if(reset==lines.Any(l=>l.EndsWith(" Restore pending")))continue;
                if(!Enumerable.Range(0,16).All(n=>lines[lines.Length-17+n].EndsWith(" Sector "+n+" verified")))continue;
                var at=DateTime.ParseExact(lines.Last().Split(' ')[0],"o",CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind);
                var payload=ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser);
                try{
                    if(payload.Length!=2432)continue;
                    var uid=Hex(payload,1216,4);
                    if(reset){
                        var blank=payload.Skip(1216).Take(1024).ToArray();
                        Header(blank,uid);Blank(blank);
                        if(!blank.Take(16).SequenceEqual(payload.Take(16))||!payload.Skip(2240).SequenceEqual(Defaults()))continue;
                        using(var old=new SpoolRead(null,payload.Take(1024).ToArray(),payload.Skip(1024).Take(192).ToArray(),uid,profiles)){
                            record.At=at.ToLocalTime();record.Uid=record.Prior=uid;
                            record.Before=Fingerprint(payload,0);record.After=Fingerprint(payload,1216);
                            record.Label="Reset to blank · "+old.Profile.Material+" / "+old.Profile.Color;
                            record.Reset=record.Complete=true;
                        }
                        continue;
                    }
                    using(var scan=new SpoolRead(null,payload.Skip(1216).Take(1024).ToArray(),payload.Skip(2240).ToArray(),uid,profiles)){
                        record.At=at.ToLocalTime();
                        record.Prior=Hex(payload,0,4);
                        record.Uid=uid;
                        record.Label=scan.Profile.Material+" / "+scan.Profile.Color;
                        record.Color=scan.Profile.Hex;
                        record.Before=Fingerprint(payload,0);
                        record.After=Fingerprint(payload,1216);
                        record.Complete=true;
                        var before=payload.Take(1024).ToArray();
                        try{
                            Header(before,record.Prior);
                            Blank(before);
                            record.FromBlank=payload.Skip(1024).Take(192).SequenceEqual(Defaults());
                        }catch(Failure){}
                        finally{Array.Clear(before,0,before.Length);}
                        if(live!=null && auth!=null && auth.Length==192){
                            var data=scan.CopyData();
                            try{record.Matched=Same(live,data)&&payload.Skip(2240).SequenceEqual(auth);}
                            finally{Array.Clear(data,0,data.Length);}
                        }
                    }
                }finally{Array.Clear(payload,0,payload.Length);}
            }catch(Exception){record.Complete=false;record.Matched=false;}
        }
        return rows.OrderByDescending(r=>r.At).ToList();
    }
}

partial class MainApp {
    // Per-store comparisons are informational. Inspection validates the full timeline separately.
    internal static string CompareHistory(string uid,List<Reader.Record> local,List<Reader.Record> imported,bool checkedChain=false){
        var lines=new List<string>();
        var states=new List<string>();
        for(int index=0;index<2;index++){
            var rows=index==0?local:imported;
            string label=index==0?"Local":"Imported";
            if(rows==null){lines.Add(label+" · History unavailable");continue;}
            var jobs=rows.Where(x=>x.Complete && (x.Uid==uid||x.Prior==uid))
                .OrderByDescending(x=>x.At.ToUniversalTime()).ToList();
            int missing=rows.Count(x=>!x.Complete);
            string result="No record for this UID";
            if(jobs.Count>0){
                var last=jobs[0];
                bool retired=last.Reset||last.Uid!=uid;
                bool ambiguous=jobs.Skip(1).Any(x=>x.At.ToUniversalTime()==last.At.ToUniversalTime());
                result=ambiguous?"Conflicting records":retired?"Reset or rewritten since this UID was used":
                    last.Matched?"Data and permissions match":"Scan differs from record";
                if(!ambiguous)states.Add(retired?"retired":last.After);
                result+=" · "+last.At.ToString("yyyy-MM-dd HH:mm");
            }
            lines.Add(label+" · "+result+(missing>0?"\n"+label+" · "+missing+" incomplete or unreadable job(s), possibly unrelated":""));
        }
        if(checkedChain)lines.Add("The current scan matches the latest entry in the combined history.");
        else{
            if(states.Distinct().Count()>1)lines.Add("Conflicting histories. Keep the tag separate and check the original records.");
            lines.Add("Matching data cannot identify the physical chip. Reuse requires separate inspection and physical identification.");
        }
        return string.Join("\n",lines);
    }
    static List<Reader.Record> ReviewRecords(string folder,List<Profile> catalog,byte[] data,byte[] secret){
        try{return Reader.History(folder,catalog,data,secret);}
        catch{return null;}
    }
    string HistoryMessage(SpoolRead read,List<Profile> catalog){
        var data=read.CopyData();
        var secret=read.CopyKeys();
        try{
            var folder=Path.GetDirectoryName(cache);
            return CompareHistory(read.Profile.UID,ReviewRecords(Path.Combine(folder,"Recovery"),catalog,data,secret),
                ReviewRecords(Path.Combine(folder,"ImportedHistory"),catalog,data,secret));
        }catch{return "Write history could not be checked.";}
        finally{Array.Clear(data,0,data.Length);Array.Clear(secret,0,secret.Length);}
    }
    void ShowHistory(object sender,RoutedEventArgs args){
        try{
            var records=Reader.History(Path.Combine(Path.GetDirectoryName(cache),"Recovery"),items);
            var panel=new StackPanel{Margin=new Thickness(20)};
            panel.Children.Add(Copy("Programming history",23));
            panel.Children.Add(Copy("Verified writes from this Windows account. A matching record identifies the data. Physically check the reusable chip separately."));
            if(records.Count==0)panel.Children.Add(Copy("No write records yet."));
            foreach(var r in records){
                panel.Children.Add(Card(r.Label,r.Complete?r.At.ToString("yyyy-MM-dd HH:mm")+"    ·    16 sectors verified\nUID    "+r.Prior+"  →  "+r.Uid+"\nJob    "+r.Id.Substring(0,8):"Job "+r.Id.Substring(0,8)+"    ·    Cannot be used for identification",r.Color));
            }
            var imported=Reader.History(Path.Combine(Path.GetDirectoryName(cache),"ImportedHistory"),items);
            if(imported.Count>0){
                panel.Children.Add(Copy("Imported history",21));
                panel.Children.Add(Copy("Restored jobs are checked alongside local jobs during inspection. You must independently recognize the physical chip."));
                foreach(var r in imported)panel.Children.Add(Card(r.Label,
                    (r.Complete?r.At.ToString("yyyy-MM-dd HH:mm")+"   ·   "+r.Prior+" → "+r.Uid:"Incomplete or unreadable")+
                    "\nImported job   "+r.Id.Substring(0,8),r.Color));
            }
            new Window{Title="Programming history",Owner=window,Width=540,Height=560,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Background=new SolidColorBrush(Color.FromRgb(242,247,245)),Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}}.ShowDialog();
        }catch{Status("Programming history unavailable. Check access to the recovery folder.");}
    }
}




