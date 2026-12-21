// Copyright (C) 2026 AI Infused Anarchy
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Text.RegularExpressions;

partial class Profile {
    public Profile Example;
    public Profile DisplaySample {get{return Tag!=null?this:Example;}}
    public string Specs {get{return DisplaySample==null?"":DisplaySample.Tag.Specs;}}
    public string Technical {get{return DisplaySample==null?"":DisplaySample.Tag.Technical;}}
    public string Preview {
        get {
            var p=DisplaySample;
            if(p==null)return "";
            return p.Hex+"    ·    "+p.Code+"\n"+p.Tag.Details+"\n"+(p==this?"Tag UID    ":"Sample UID    ")+p.UID;
        }
    }
}
class Swatches {
    readonly string file;
    readonly Dictionary<string,string> saved=new Dictionary<string,string>();
    // First 44 bytes retain the legacy layout. No trailers or key fields.
    static readonly int[] positions=Enumerable.Range(16,16).Concat(Enumerable.Range(80,6))
        .Concat(Enumerable.Range(102,6)).Concat(Enumerable.Range(192,16))
        .Concat(Enumerable.Range(32,16)).Concat(Enumerable.Range(64,16))
        .Concat(Enumerable.Range(88,4)).Concat(Enumerable.Range(96,6))
        .Concat(Enumerable.Range(128,32)).Concat(Enumerable.Range(164,2))
        .Concat(Enumerable.Range(208,16)).Concat(Enumerable.Range(228,2))
        .Concat(Enumerable.Range(256,8)).Concat(Enumerable.Range(272,2)).ToArray();
    public Swatches(string index){
        file=Path.Combine(Path.GetDirectoryName(index),"colors-"+Catalog.Revision+".txt");
        if(!File.Exists(file)||new FileInfo(file).Length>5000000)return;
        foreach(var line in File.ReadLines(file)){
            var fields=line.Split('|');
            if(fields.Length==2 && fields[0].Length<=320 && (fields[1].Length==88||fields[1].Length==positions.Length*2) && Regex.IsMatch(fields[1],@"\A[0-9A-F]+\z"))
                saved[fields[0]]=fields[1];
        }
    }
    public void Remember(Profile p,byte[] data){
        if(p.PublicPath==null||p.Origin!="GitHub")throw new InvalidDataException();
        Catalog.Apply(p,data);
        saved[p.PublicPath]=string.Concat(positions.Select(i=>data[i].ToString("X2")));
    }
    public void Save(){
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string temp=file+Guid.NewGuid().ToString("N");
        File.WriteAllLines(temp,saved.Select(x=>x.Key+"|"+x.Value));
        if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
    }
    public void Restore(List<Profile> items){
        foreach(var p in items){
            string value;
            if(p.PublicPath==null || !saved.TryGetValue(p.PublicPath,out value))continue;
            var bytes=new byte[1024];
            for(int i=0;i<value.Length/2;i++)bytes[positions[i]]=Convert.ToByte(value.Substring(i*2,2),16);
            try{
                Catalog.Apply(p,bytes);
                if(value.Length==88){
                    p.Tag.Extended=false;
                    p.Tag.Specs="Sync GitHub to load additional fields.";
                    p.Tag.Technical="";
                }
            }catch(InvalidDataException){saved.Remove(p.PublicPath);}
        }
        Link(items);
    }
    public static IEnumerable<Profile> Newest(IEnumerable<Profile> scans){
        return scans.OrderByDescending(p=>p.Tag==null?null:p.Tag.Produced)
            .ThenByDescending(p=>p.Tag!=null && p.Tag.Extended)
            .ThenBy(p=>p.UID,StringComparer.Ordinal);
    }
    public static void Link(IEnumerable<Profile> items){
        foreach(var group in items.Where(x=>x.PublicPath!=null).GroupBy(x=>x.ProfileKey)){
            var sample=Newest(group).FirstOrDefault(x=>x.Tag!=null);
            foreach(var p in group)p.Example=sample;
        }
    }
    public static string Summary(List<Profile> items){
        var groups=items.Where(x=>x.PublicPath!=null).GroupBy(x=>x.ProfileKey).ToList();
        int n=groups.Count(g=>g.First().Example!=null && g.First().Example.Tag.Extended);
        int dated=items.Count(p=>p.PublicPath!=null && p.Tag!=null && p.Tag.Produced.HasValue);
        return n+" of "+groups.Count+" profiles    ·    "+dated+" of "+items.Count(p=>p.PublicPath!=null)+" dated scans    ·    Newest known first";
    }
    public string DownloadSummary {get;private set;}
    public async Task Fill(List<Profile> items,Action<string> progress,Func<bool> stop,bool allDates=false){
        int failed=0;
        DownloadSummary="";
        var missing=items.Where(p=>p.PublicPath!=null && (p.Example==null||!p.Example.Tag.Extended)).GroupBy(p=>p.ProfileKey).Select(g=>g.Take(4).ToList()).ToList();
        if(allDates)missing=items.Where(p=>p.PublicPath!=null && (p.Tag==null||!p.Tag.Extended)).Select(p=>new List<Profile>{p}).ToList();
        for(int i=0;i<missing.Count && !stop();i+=4){
            var batch=missing.Skip(i).Take(4).ToList();
            await Task.WhenAll(batch.Select(async group=>{
                foreach(var p in group){
                    if(stop())return;
                    try{
                        var data=await Task.Run(()=>Catalog.PublicMetadata(p));
                        lock(saved){Remember(p,data);}
                        return;
                    }catch(Catalog.DownloadFailure e){
                        lock(saved){DownloadSummary="   •   "+(++failed)+" failed downloads. Last error: "+e.Message;}
                        if(e.Code!=404)return;
                    }
                    catch(InvalidDataException){}
                    catch(ArgumentException){}
                    catch(InvalidOperationException){}
                    catch(KeyNotFoundException){}
                }
            }));
            if(allDates && (i+4)%200!=0 && i+4<missing.Count && !stop())continue;
            Link(items);
            Save();
            progress("Loading tag details    ·    "+Math.Min(i+4,missing.Count)+" / "+missing.Count);
        }
    }
}



