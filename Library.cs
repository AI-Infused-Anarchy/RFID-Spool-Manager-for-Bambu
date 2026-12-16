// Copyright (C) 2026 AI Infused Anarchy
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Text.RegularExpressions;

sealed class SpoolRead : IDisposable {
    public readonly Profile Profile;
    public readonly string Port;
    readonly byte[] dump,keys;
    internal byte[] CopyData(){return (byte[])dump.Clone();}
    internal byte[] CopyKeys(){return (byte[])keys.Clone();}
    public SpoolRead(string port,byte[] data,byte[] secret,string uid,IEnumerable<Profile> catalog){
        Port=port;
        if(data.Length!=1024||secret.Length!=192||secret.All(x=>x==0))throw new InvalidDataException();
        for(int sector=0;sector<16;sector++){
            int acl=64*sector+54;
            if(data[acl]!=0x87||data[acl+1]!=0x87||data[acl+2]!=0x87||data[acl+3]!=0x69)
                throw new InvalidDataException();
        }
        int populated=0;
        for(int block=40;block<64;block++){
            if(block%4!=3 && data.Skip(block*16).Take(16).Any(x=>x!=0))populated++;
        }
        if(populated<16)throw new InvalidDataException();
        Profile=Catalog.Decode(data,uid,catalog);
        dump=data;keys=secret;
    }
    public void Dispose(){Array.Clear(dump,0,dump.Length);Array.Clear(keys,0,keys.Length);}
    public byte[] Protect(){
        var plain=dump.Concat(keys).ToArray();
        try{return ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);}
        finally{Array.Clear(plain,0,plain.Length);}
    }
}
class Library {
    readonly string root;
    public Library(string path){root=path;}
    string FileFor(string uid){
        if(!Regex.IsMatch(uid,@"\A[0-9A-F]{8}\z"))throw new InvalidDataException();
        return Path.Combine(root,uid+".spool");
    }
    public bool Contains(string uid){return File.Exists(FileFor(uid));}
    public void Save(SpoolRead scan){
        Directory.CreateDirectory(root);
        if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)throw new IOException();
        var final=FileFor(scan.Profile.UID);
        var temp=Path.Combine(root,Guid.NewGuid().ToString("N")+".tmp");
        try{
            var encrypted=scan.Protect();
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                f.Write(encrypted,0,encrypted.Length);
                f.Flush(true);
            }
            File.Move(temp,final);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public SpoolRead Open(string uid,List<Profile> items){
        string file=FileFor(uid);
                if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
                byte[] blob;
                using(var r=new BinaryReader(File.OpenRead(file))){
                    if(r.BaseStream.Length>8192)throw new InvalidDataException();
                    blob=r.ReadBytes(8192);
                }
                var plain=ProtectedData.Unprotect(blob,null,DataProtectionScope.CurrentUser);
                try{
                    if(plain.Length!=1216)throw new InvalidDataException();
                    return new SpoolRead(null,plain.Take(1024).ToArray(),plain.Skip(1024).ToArray(),uid,items);
                }finally{Array.Clear(plain,0,plain.Length);}
    }
    public int Load(List<Profile> items){
        if(!Directory.Exists(root))return 0;
        int failed=0;
        foreach(var file in Directory.EnumerateFiles(root,"*.spool").Take(10000)){
            try{
                var uid=Path.GetFileNameWithoutExtension(file);
                using(var scan=Open(uid,items))items.Add(scan.Profile);
            }catch{failed++;}
        }
        return failed;
    }
}


