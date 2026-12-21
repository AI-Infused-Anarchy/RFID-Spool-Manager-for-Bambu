// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

sealed partial class Transfer : IDisposable {
    internal readonly SortedSet<string> Stars=new SortedSet<string>(StringComparer.Ordinal);
    internal readonly SortedDictionary<string,byte[]> Scans=new SortedDictionary<string,byte[]>();
    // Job = 2432 bytes of recovery data followed by the original status journal.
    internal readonly SortedDictionary<string,byte[]> Jobs=new SortedDictionary<string,byte[]>();
    internal string Revision=Catalog.Revision;
    internal DateTime Created=DateTime.UtcNow;
    const int MaxStars=1000000, MaxLog=65536;
    static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);
    internal sealed class Problem:Exception {internal Problem(string text):base(text){}}
    static void Require(bool ok){if(!ok)throw new InvalidDataException();}
    static void Regular(string file){
        Require((File.GetAttributes(file)&FileAttributes.ReparsePoint)==0);
    }
    static bool Exists(string path){
        try{Regular(path);return true;}
        catch(FileNotFoundException){return false;}
        catch(DirectoryNotFoundException){return false;}
    }
    static byte[] Read(string path,int limit){
        Regular(path);
        using(var f=File.OpenRead(path))
        using(var reader=new BinaryReader(f)){
            Require(f.Length<=limit);
            return Exact(reader,(int)f.Length);
        }
    }
    static byte[] Exact(BinaryReader r,int n){
        Require(n>=0 && n<=r.BaseStream.Length-r.BaseStream.Position);
        var bytes=r.ReadBytes(n);Require(bytes.Length==n);return bytes;
    }
    static void NewFile(string file,byte[] bytes){
        using(var f=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            f.Write(bytes,0,bytes.Length);f.Flush(true);
        }
    }
    static void Wipe(byte[] a){Array.Clear(a,0,a.Length);}
    public void Dispose(){
        foreach(var a in Scans.Values)Wipe(a);
        foreach(var a in Jobs.Values)Wipe(a);
    }
    void ParseStars(byte[] data){
        Require(data.Length<=MaxStars);
        foreach(var line in Utf.GetString(data).TrimStart('\uFEFF').Split('\n')){
            var s=line.TrimEnd('\r');
            if(s.Length==0)continue;
            Require(s.Length<=512 && !s.Any(char.IsControl) &&
                Regex.IsMatch(s,@"\A(?:profile\|(?:GitHub|Local|Sample)\|.+\|.+|(?:GitHub|Local|Sample)-[0-9A-F]{8})\z"));
            Stars.Add(s);
        }
    }
    byte[] StarBytes(){
        var b=Utf.GetBytes(string.Join("\n",Stars));
        Require(b.Length<=MaxStars);return b;
    }
    static byte[] OpenPrivate(string file,int expected){
        var data=ProtectedData.Unprotect(Read(file,8192),null,DataProtectionScope.CurrentUser);
        if(data.Length!=expected){Wipe(data);throw new InvalidDataException();}
        return data;
    }
    void AddScan(string id,byte[] data){
        Require(Regex.IsMatch(id,@"\A[0-9A-F]{8}\z") && Scans.Count<10000 && !Scans.ContainsKey(id));
        Scans.Add(id,data);
        using(var scan=new SpoolRead(null,data.Take(1024).ToArray(),data.Skip(1024).ToArray(),id,new Profile[0])){}
    }
    long jobBytes;
    void AddJob(string id,byte[] data){
        Require(Regex.IsMatch(id,@"\A[0-9a-f]{32}\z") && data.Length>=2432 && data.Length<=2432+MaxLog);
        if(Jobs.ContainsKey(id)){
            if(!Jobs[id].SequenceEqual(data))throw new Problem("Different histories have the same job ID. Merge stopped.");
            Wipe(data);return;
        }
        Require(Jobs.Count<1000 && (jobBytes+=data.Length)<=32*1024*1024);
        Jobs.Add(id,data);
        Require(!Utf.GetString(data,2432,data.Length-2432).Any(c=>c!='\r'&&c!='\n'&&(c<32||c>126)));
    }
    internal static Transfer Capture(string root){
        var t=new Transfer();
        try{
            if(!Exists(root))return t;
            var stars=Path.Combine(root,"favorites.txt");
            if(Exists(stars))t.ParseStars(Read(stars,MaxStars));
            var lib=Path.Combine(root,"Library");
            if(Exists(lib))foreach(var file in Directory.EnumerateFiles(lib,"*.spool"))
                t.AddScan(Path.GetFileNameWithoutExtension(file),OpenPrivate(file,1216));
            foreach(var name in new[]{"Recovery","ImportedHistory"}){
                var folder=Path.Combine(root,name);
                if(!Exists(folder))continue;
                foreach(var dir in Directory.EnumerateDirectories(folder)){
                    var id=Path.GetFileName(dir);
                    if(!Regex.IsMatch(id,@"\A[0-9a-f]{32}\z"))continue;
                    Regular(dir);
                    var log=Path.Combine(dir,"state.log");
                    var bytes=OpenPrivate(Path.Combine(dir,"recovery.spool"),2432);
                    try{t.AddJob(id,bytes.Concat(Exists(log)?Read(log,MaxLog):new byte[0]).ToArray());}
                    finally{Wipe(bytes);}
                }
            }
            return t;
        }catch{t.Dispose();throw;}
    }
    byte[] Pack(){
        using(var stream=new MemoryStream())
        using(var w=new BinaryWriter(stream)){
            try{
                w.Write(Created.Ticks);w.Write(Utf.GetBytes(Revision));
                var fav=StarBytes();w.Write(fav.Length);w.Write(fav);
                w.Write(Scans.Count);
                foreach(var p in Scans){w.Write(Utf.GetBytes(p.Key));w.Write(p.Value);}
                w.Write(Jobs.Count);
                foreach(var p in Jobs){w.Write(Utf.GetBytes(p.Key));w.Write(p.Value.Length);w.Write(p.Value);}
                Require(stream.Length<BackupEnvelope.Limit);return stream.ToArray();
            }finally{Wipe(stream.GetBuffer());}
        }
    }
    internal static Transfer Load(string path,string password){
        var raw=BackupEnvelope.Transform(Read(path,BackupEnvelope.Limit+72),password,false);
        var t=new Transfer();
        try{
            using(var r=new BinaryReader(new MemoryStream(raw))){
                t.Created=new DateTime(r.ReadInt64(),DateTimeKind.Utc);
                t.Revision=Utf.GetString(Exact(r,40));Require(Regex.IsMatch(t.Revision,@"\A[a-f0-9]{40}\z"));
                int n=r.ReadInt32();Require(n>=0 && n<=MaxStars);t.ParseStars(Exact(r,n));
                n=r.ReadInt32();Require(n>=0 && n<=10000);
                for(int i=0;i<n;i++)t.AddScan(Utf.GetString(Exact(r,8)),Exact(r,1216));
                n=r.ReadInt32();Require(n>=0 && n<=1000);
                for(int i=0;i<n;i++){
                    var id=Utf.GetString(Exact(r,32));int size=r.ReadInt32();
                    Require(size>=2432 && size<=2432+MaxLog && !t.Jobs.ContainsKey(id));
                    t.AddJob(id,Exact(r,size));
                }
                Require(r.BaseStream.Position==raw.Length);
                return t;
            }
        }catch{t.Dispose();throw;}
        finally{Wipe(raw);}
    }
    internal void Save(string path,string password){
        Require(path.EndsWith(".bsmbackup",StringComparison.OrdinalIgnoreCase));
        if(Exists(path))throw new Problem("Choose a new filename. Existing backups are never overwritten.");
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        var raw=Pack();
        try{
            NewFile(tmp,BackupEnvelope.Transform(raw,password,true));
            using(var verified=Load(tmp,password)){
                var check=verified.Pack();
                try{Require(check.SequenceEqual(raw));}finally{Wipe(check);}
            }
            File.Move(tmp,path);
        }finally{Wipe(raw);if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal string Summary(){
        int profiles=Stars.Count(s=>s.StartsWith("profile|",StringComparison.Ordinal));
        return profiles+" favorite profiles   •   "+(Stars.Count-profiles)+" favorite scans\n"+
            Scans.Count+" library scans   •   "+Jobs.Count+" history records";
    }
    internal string Preview(Transfer previous){
        foreach(var s in Scans)if(previous.Scans.ContainsKey(s.Key)&&!previous.Scans[s.Key].SequenceEqual(s.Value))
            throw new Problem("A library UID has different contents on this PC. Nothing merged. Keep both backups.");
        foreach(var j in Jobs)if(previous.Jobs.ContainsKey(j.Key)&&!previous.Jobs[j.Key].SequenceEqual(j.Value))
            throw new Problem("A history job conflicts with this PC. Nothing merged. Keep both backups.");
        int scans=Scans.Keys.Except(previous.Scans.Keys).Count(),jobs=Jobs.Keys.Except(previous.Jobs.Keys).Count();
        int stars=Stars.Except(previous.Stars).Count();
        Require(scans+previous.Scans.Count<=10000 && jobs+previous.Jobs.Count<=1000 &&
            jobBytes+previous.Jobs.Where(p=>!Jobs.ContainsKey(p.Key)).Sum(p=>(long)p.Value.Length)<=32*1024*1024 &&
            Utf.GetByteCount(string.Join("\n",previous.Stars.Union(Stars)))<=MaxStars);
        return "Add "+stars+" favorites, "+scans+" library scans and "+jobs+" history records.\n"+
            (Scans.Count+Jobs.Count+Stars.Count-scans-jobs-stars)+" duplicates will be skipped.";
    }
    static void Seal(string path,byte[] data){
        NewFile(path,ProtectedData.Protect(data,null,DataProtectionScope.CurrentUser));
        var check=OpenPrivate(path,data.Length);
        try{Require(check.SequenceEqual(data));}finally{Wipe(check);}
    }
    static string Folder(string root,string name){
        var dir=Directory.CreateDirectory(Path.Combine(root,name)).FullName;
        Regular(dir);return dir;
    }
    bool Same(Transfer other){
        return Stars.SetEquals(other.Stars) && Scans.Count==other.Scans.Count && Jobs.Count==other.Jobs.Count &&
            Scans.All(p=>other.Scans.ContainsKey(p.Key)&&other.Scans[p.Key].SequenceEqual(p.Value)) &&
            Jobs.All(p=>other.Jobs.ContainsKey(p.Key)&&other.Jobs[p.Key].SequenceEqual(p.Value));
    }
    internal string Merge(string root,Transfer previous,string password){
        Preview(previous);
        Directory.CreateDirectory(root);Regular(root);
        using(var guard=new FileStream(Path.Combine(root,"transfer.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
            using(var now=Capture(root))if(!now.Same(previous))throw new Problem("Local data changed. Review the merge again.");
            if(Stars.IsSubsetOf(previous.Stars)&&Scans.Keys.All(previous.Scans.ContainsKey)&&Jobs.Keys.All(previous.Jobs.ContainsKey))return null;
            var id=Guid.NewGuid().ToString("N");
            var undo=Path.Combine(Folder(root,"Backups"),"Before-restore-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+id.Substring(0,8)+".bsmbackup");
            previous.Save(undo,password);
            string stage=Folder(root,"stage-"+id);
            var moved=new Stack<Action>();
            try{
                var lib=Folder(root,"Library");var history=Folder(root,"ImportedHistory");
                foreach(var p in Scans.Where(p=>!previous.Scans.ContainsKey(p.Key)))
                    Seal(Path.Combine(stage,p.Key+".spool"),p.Value);
                foreach(var p in Jobs.Where(p=>!previous.Jobs.ContainsKey(p.Key))){
                    var dir=Folder(stage,p.Key);var data=p.Value.Take(2432).ToArray();
                    try{Seal(Path.Combine(dir,"recovery.spool"),data);}finally{Wipe(data);}
                    NewFile(Path.Combine(dir,"state.log"),p.Value.Skip(2432).ToArray());
                }
                var fav=Path.Combine(root,"favorites.txt");
                var pending=Path.Combine(stage,"favorites.txt");
                NewFile(pending,Utf.GetBytes(string.Join("\n",previous.Stars.Union(Stars))));
                using(var now=Capture(root))if(!now.Same(previous))throw new Problem("Local data changed. Review the merge again.");
                foreach(var s in Scans.Keys.Except(previous.Scans.Keys)){
                    var dst=Path.Combine(lib,s+".spool");var src=Path.Combine(stage,s+".spool");
                    File.Move(src,dst);moved.Push(()=>File.Move(dst,src));
                }
                foreach(var j in Jobs.Keys.Except(previous.Jobs.Keys)){
                    var dst=Path.Combine(history,j);var src=Path.Combine(stage,j);
                    Directory.Move(src,dst);moved.Push(()=>Directory.Move(dst,src));
                }
                if(!Stars.IsSubsetOf(previous.Stars)){
                    if(Exists(fav))File.Replace(pending,fav,null);else File.Move(pending,fav);
                }
                return undo;
            }catch{
                bool failed=false;
                while(moved.Count>0)try{moved.Pop()();}catch{failed=true;}
                if(failed)throw new Problem("Merge interrupted. Some additions may remain. Preserve the pre-restore backup in Backups.");
                throw;
            }finally{
                try{Regular(stage);Directory.Delete(stage,true);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
}
