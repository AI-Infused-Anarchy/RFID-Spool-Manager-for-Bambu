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
        public bool Complete,Matched,FromBlank,Reset;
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
    static Record PriorVerifiedWrite(List<Record> records,string uid){
        var stop=new Failure("Programming history contains conflicting or disconnected writes. Open History to review earlier jobs. Keep all recovery files.");
        var incomplete=records.Count(x=>!x.Complete);
        if(incomplete>0)throw new Failure("Incomplete or unreadable jobs in History ("+incomplete+"). These may belong to another tag. Keep all recovery files and review History before continuing.");
        var active=new Dictionary<string,Record>();
        var used=new HashSet<string>();
        var roots=new HashSet<string>();
        foreach(var row in records.OrderBy(x=>x.At.ToUniversalTime())){
            if(!used.Add(row.Id))throw stop;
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
                row.Chain=row.Id;
            }else{
                Record prior;
                if(!active.TryGetValue(row.Prior,out prior)||prior.After!=row.Before||
                    prior.At.ToUniversalTime()>=row.At.ToUniversalTime())throw stop;
                active.Remove(row.Prior);
                row.Generation=prior.Generation+1;
                row.Chain=prior.Chain+"/"+row.Id;
            }
            active.Add(row.Uid,row);
        }
        if(!records.Any(x=>!x.Reset&&x.Uid==uid))
            throw new Failure("The reader could not confirm Gen 2 capability and there is no verified app write for this UID. A saved scan cannot establish that the chip is rewritable. Use a confirmed blank CUID or a tag with verified app history.");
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
        if(!Directory.Exists(root))return rows;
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
    string HistoryMessage(SpoolRead read,List<Profile> catalog){
        var data=read.CopyData();
        var secret=read.CopyKeys();
        try{
            var matches=Reader.History(Path.Combine(Path.GetDirectoryName(cache),"Recovery"),catalog,data,secret).Where(x=>x.Matched).ToList();
            if(matches.Count==0)return "No matching app write. Scans saved from a reader do not establish CUID identity.";
            return matches.Count+" matching write(s). Latest "+matches[0].At.ToString("yyyy-MM-dd HH:mm")+". This identifies content only.";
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
            new Window{Title="Programming history",Owner=window,Width=540,Height=560,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Background=new SolidColorBrush(Color.FromRgb(242,247,245)),Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}}.ShowDialog();
        }catch{Status("Programming history unavailable. Check access to the recovery folder.");}
    }
}




