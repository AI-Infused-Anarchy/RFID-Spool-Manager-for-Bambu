// Copyright (C) 2026 AI Infused Anarchy
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Web.Script.Serialization;

partial class Profile {
    public string Material {get;set;}
    public string Color {get;set;}
    public string UID {get;set;}
    public string Code {get;set;}
    public string Hex {get;set;}
    public string Origin {get;set;}
    public string Paint {get{return Hex=="Unknown"?(Example==null?"#DFE7E4":Example.Hex):Hex;}}
    public string Info {get{return "UID    "+UID+"\nProfile    "+Code+"\nRGB    "+Hex+"\nSource    "+Origin;}}
    public Profile(string m,string c,string u,string id,string rgb,string src){
        Material=m; Color=c; UID=u; Code=id; CatalogCode=id; Hex=rgb; Origin=src;
    }
    public bool Matches(string q){
        return (Material+" "+Color+" "+Hex+" "+Paint).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0 ||
            UID.Equals(q,StringComparison.OrdinalIgnoreCase) || (Code+" "+CatalogCode).Split('/',' ').Contains(q,StringComparer.OrdinalIgnoreCase);
    }
    public override string ToString(){return Material+" "+Color+" "+UID;}
}

partial class Catalog {
    public const string Revision="d27781108dc077a0a47cf633babe89f0593a027c";
    const string Repo="queengooborg/Bambu-Lab-RFID-Library";
    public static List<Profile> Demo(){
        return new List<Profile>{
            new Profile("PLA Basic","Bambu Green","DEAD0001","GFA00 A00-G1","#00AE42","Sample"),
            new Profile("PLA Wood","Black Walnut","DEAD0002","GFA16 A16-K0","#4F3F24","Sample"),
            new Profile("PLA Basic","Coral","DEAD0003","DEMO03","#F06B56","Sample"),
            new Profile("PETG HF","Ocean Blue","DEAD0004","DEMO04","#2486BE","Sample"),
            new Profile("PLA Matte","Lavender","DEAD0005","DEMO05","#AE9CD5","Sample"),
            new Profile("PETG HF","Sunflower","DEAD0006","DEMO06","#F5BC38","Sample")
        };
    }
    static string Field(byte[] data,int pos){
        string s=Encoding.ASCII.GetString(data,pos,8).TrimEnd('\0');
        if(!Regex.IsMatch(s,@"\A[A-Z0-9-]{3,8}\z")) throw new InvalidDataException();
        return s;
    }
    public static Profile Import(string path,IEnumerable<Profile> library=null){
        var match=Regex.Match(Path.GetFileName(path),@"\Ahf-mf-([0-9a-fA-F]{8})-dump\.bin\z");
        if(!match.Success || path.StartsWith(@"\\") || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException();
        byte[] data;
        using(var r=new BinaryReader(File.OpenRead(path))){
            if(r.BaseStream.Length!=1024) throw new InvalidDataException();
            data=r.ReadBytes(1024);
        }
        return Decode(data,match.Groups[1].Value.ToUpperInvariant(),library);
    }
    public static Profile Decode(byte[] data,string expected,IEnumerable<Profile> library){
        if(data.Length!=1024)throw new InvalidDataException();
        string uid=BitConverter.ToString(data,0,4).Replace("-","");
        string type=Field(data,24);
        if(data.Length!=1024 || uid=="00000000" || uid!=expected ||
            !Regex.IsMatch(type,@"^GF[A-Z][0-9]{2}$")) throw new InvalidDataException();
        string name=Encoding.ASCII.GetString(data,32,16).TrimEnd('\0');
        if(!Regex.IsMatch(name,@"^(PLA|ABS|PETG|ASA|TPU|PC|PA|Support)[a-zA-Z0-9 +.-]*$")) throw new InvalidDataException();
        var rgb="#"+BitConverter.ToString(data,80,3).Replace("-","");
        string detail=Encoding.ASCII.GetString(data,64,16).TrimEnd('\0',' ');
        if(Regex.IsMatch(detail,@"\A[A-Za-z0-9][A-Za-z0-9 +.-]{1,15}\z") &&
           detail.StartsWith(name,StringComparison.OrdinalIgnoreCase))name=detail;
        string variant=Field(data,16), code=type+" "+variant;
        var catalog=(library??Enumerable.Empty<Profile>()).Where(p=>p.Origin=="GitHub"||p.Origin=="Sample");
        var candidates=catalog.Where(p=>p.Code==code ||
            (variant.StartsWith(type.Substring(2)+"-",StringComparison.Ordinal) &&
             p.CatalogCode.Split(' ','/').Contains(variant))).ToList();
        var exact=candidates.Where(p=>p.Hex==rgb).ToList();
        var choices=(exact.Count>0?exact:candidates.Where(p=>p.Hex=="Unknown")).GroupBy(p=>p.ProfileKey).ToList();
        string color=rgb;
        if(choices.Count==1){
            var selected=choices[0].First();
            name=selected.Material;color=selected.Color;
        }
        return new Profile(name,color,uid,code,rgb,"Local"){Tag=TagFields.Decode(data)};
    }
    static string Fetch(string url,int limit){
        return new UTF8Encoding(false,true).GetString(FetchBytes(url,limit));
    }
    internal class DownloadFailure:Exception {
        internal readonly int Code;
        internal DownloadFailure(string reason,int code=0):base(reason){Code=code;}
    }
    const int TimeoutSeconds=12;
    internal static string NetworkReason(WebExceptionStatus status,int code){
        if(code!=0){
            string advice=code==404?"File unavailable at the pinned revision.":
                code==429?"Request limit reached.":code==403?"Access denied.":
                code>=500?"Remote service error.":code>=300 && code<400?"Redirect refused.":"Request refused.";
            return "HTTP "+code+" — "+advice;
        }
        switch(status){
            case WebExceptionStatus.Timeout:return "Request timed out ("+TimeoutSeconds+" s limit).";
            case WebExceptionStatus.NameResolutionFailure:return "DNS lookup failed.";
            case WebExceptionStatus.ProxyNameResolutionFailure:return "Proxy DNS lookup failed.";
            case WebExceptionStatus.TrustFailure:return "Certificate validation failed.";
            case WebExceptionStatus.SecureChannelFailure:return "Secure TLS connection failed.";
            case WebExceptionStatus.ConnectFailure:return "Connection failed. Check network access.";
            default:return "Network error ("+status+").";
        }
    }
    static byte[] FetchBytes(string url,int limit){
        string host=new Uri(url).Host;
        try{return RequestBytes(url,limit);}
        catch(WebException ex){
            using(var response=ex.Response){
                var http=response as HttpWebResponse;
                int code=http==null?0:(int)http.StatusCode;
                throw new DownloadFailure(host+" — "+NetworkReason(ex.Status,code),code);
            }
        }catch(InvalidDataException){throw new DownloadFailure(host+" — Unexpected response size or status.");}
        catch(IOException){throw new DownloadFailure(host+" — Download interrupted while reading the response.");}
    }
    static byte[] RequestBytes(string url,int limit){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var request=(HttpWebRequest)WebRequest.Create(url);
        request.UserAgent="SpoolManager/0.1"; request.AllowAutoRedirect=false;
        request.Timeout=request.ReadWriteTimeout=TimeoutSeconds*1000;
        using(var response=(HttpWebResponse)request.GetResponse())
        using(var stream=response.GetResponseStream())
        using(var r=new BinaryReader(stream)){
            if(response.StatusCode!=HttpStatusCode.OK){
                int code=(int)response.StatusCode;
                throw new DownloadFailure(request.RequestUri.Host+" — "+NetworkReason(WebExceptionStatus.ProtocolError,code),code);
            }
            if(response.ContentLength>limit) throw new InvalidDataException();
            var bytes=r.ReadBytes(limit+1);
            if(bytes.Length>limit) throw new InvalidDataException();
            return bytes;
        }
    }
    public class Entry {public string sha{get;set;} public string path{get;set;} public string type{get;set;} public int size{get;set;}}
    public class Tree {public bool? truncated{get;set;} public string sha{get;set;} public Entry[] tree{get;set;}}
    public static List<Profile> Parse(string json,string md){
        var tree=new JavaScriptSerializer{RecursionLimit=8,MaxJsonLength=18000000}.Deserialize<Tree>(json);
        if(tree.sha!=Revision || tree.truncated!=false || tree.tree.Length>60000) throw new InvalidDataException();
        var codes=new Dictionary<string,string>();
        string material="";
        foreach(string line in md.Split('\n')){
            var h=Regex.Match(line,@"^#### \[([^\]]{1,70})\]");
            if(h.Success) material=h.Groups[1].Value;
            var row=Regex.Match(line,@"^\| *\[([^\]]{1,80})\][^|]{1,300}\| *([0-9]{5}) *\| *([A-Za-z0-9/-]{1,100}) *\|");
            if(row.Success) codes[material+"/"+row.Groups[1].Value]=row.Groups[2].Value+" "+row.Groups[3].Value;
        }
        var jsonPaths=new HashSet<string>(tree.tree.Where(e=>e.type=="blob"&&e.path!=null&&e.path.EndsWith(".json")).Select(e=>e.path));
        var result=new List<Profile>();
        foreach(var e in tree.tree){
            if(e.type!="blob" || e.size!=1024 || e.path==null || e.path.Length>300) continue;
            var p=e.path.Split('/');
            if(!p.All(s=>Regex.IsMatch(s,@"\A[A-Za-z0-9][A-Za-z0-9 ()+&_,.-]{0,79}\z")&&!s.Contains("..")))continue;
            string uid;
            if(p.Length!=5||!Regex.IsMatch(p[3],@"\A[a-fA-F0-9]{8}\z")||!p[4].Equals("hf-mf-"+p[3]+"-dump.bin",StringComparison.OrdinalIgnoreCase))continue;
            uid=p[3];
            string code;
            codes.TryGetValue(p[1]+"/"+p[2],out code);
            result.Add(new Profile(p[1],p[2],uid.ToUpperInvariant(),code??"Unknown","Unknown","GitHub"){Blob=e.sha,PublicPath=e.path.Substring(0,e.path.Length-3)+"json",BinaryOnly=!jsonPaths.Contains(e.path.Substring(0,e.path.Length-3)+"json")});
        }
        if(!result.Any(x=>x.Code!="Unknown")) throw new InvalidDataException();
        return result;
    }
    public static List<Profile> Read(string file,bool online){
        if(!online){
            using(var r=new BinaryReader(File.OpenRead(file))){
                if(r.BaseStream.Length>18600000 || r.ReadString()!=Revision) throw new InvalidDataException();
                return Parse(r.ReadString(),r.ReadString());
            }
        }
        var json=Fetch("https://api.github.com/repos/"+Repo+"/git/trees/"+Revision+"?recursive=1",18000000);
        var md=Fetch("https://raw.githubusercontent.com/"+Repo+"/"+Revision+"/README.md",500000);
        var items=Parse(json,md);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string tmp=file+Guid.NewGuid().ToString("N");
        using(var w=new BinaryWriter(File.Open(tmp,FileMode.CreateNew))){
            w.Write(Revision); w.Write(json); w.Write(md);
        }
        if(File.Exists(file)) File.Replace(tmp,file,null); else File.Move(tmp,file);
        return items;
    }
}













