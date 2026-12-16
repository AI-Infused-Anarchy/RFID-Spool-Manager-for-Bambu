// Copyright (C) 2026 AI Infused Anarchy
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;

class ScanGroup {
    public List<Profile> Scans {get;set;}
    public string Material {get{return Scans[0].Material;}}
    public string Color {get{return Scans[0].Color;}}
    public string Paint {get{return Scans[0].Paint;}}
    public string Label {get{return (Scans.Any(p=>p.Star||p.ProfileStar)?"★  ":"")+Scans[0].CatalogCode.Split(' ')[0];}}
    public string Origin {get{return Scans[0].Origin;}}
}
partial class Profile {
    public string PublicPath;
    public bool BinaryOnly;
    public bool Star,ProfileStar;
    public string CatalogCode {get;private set;}
    public string ProfileKey {get{return "profile|"+Origin+"|"+Material+"|"+Color;}}
    public string Identity {get{return Origin+"-"+UID;}}
    public string Picker {get{return (Star?"★  ":"")+UID+(Tag==null?"":"   "+Tag.Summary);}}
    public TagFields Tag;
    public string Settings {
        get {
            // BambuStudio e80c5de1, X1C overrides plus material base and parent.
            switch(Material){
                case "ABS-GF": return "Nozzle    260 → 270 °C\nPart fan    10–30%    ·    Overhang    30%";
                case "ABS": return "Nozzle    260 → 270 °C\nPart fan    10–60%    ·    Overhang    80%";
                case "PLA Basic": case "PLA Matte": return "Nozzle    220 → 220 °C\nPart fan minimum    100%";
                case "PETG HF": return "Nozzle    230 → 245 °C\nPart fan    20–40%    ·    Overhang    100%";
                default: return "No verified preset for this material.";
            }
        }
    }
}
class TagFields {
    public string Summary, Details, Specs, Technical;
    public bool Extended;
    public DateTime? Produced;
    static string Text(byte[] b,int pos){
        var value=Encoding.ASCII.GetString(b,pos,16).TrimEnd('\0',' ');
        return Regex.IsMatch(value,@"\A[ -~]{1,16}\z")?value:"Unknown";
    }
    static string Hex(byte[] b,int pos,int length){
        return BitConverter.ToString(b,pos,length).Replace("-","");
    }
    static string Qty(double n,double max,string unit){
        return n>=0.01 && n<=max?n.ToString("0.##",CultureInfo.InvariantCulture)+" "+unit:"Unknown";
    }
    static int Word(byte[] b,int pos){return BitConverter.ToUInt16(b,pos);}
    public static TagFields Decode(byte[] b){
        string date=Encoding.ASCII.GetString(b,192,16).TrimEnd('\0');
        DateTime when;
        date=DateTime.TryParseExact(date,new[]{"yyyy_MM_dd_HH_mm","yyyy_M_d_H_m"},CultureInfo.InvariantCulture,DateTimeStyles.None,out when)?when.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture):"Date unknown";
        int grams=BitConverter.ToUInt16(b,84), lo=BitConverter.ToUInt16(b,106), hi=BitConverter.ToUInt16(b,104), bed=BitConverter.ToUInt16(b,102);
        string summary=date+"   ·   "+(grams>0&&grams<=10000?grams+" g":"Weight unknown");
        int format=Word(b,256), count=Word(b,258);
        string second=format==2 && count>=2?"\nSecondary RGBA    #"+Hex(b.Skip(260).Take(4).Reverse().ToArray(),0,4):"";
        string specs="Type    "+Text(b,32)+(Text(b,32)==Text(b,64)?"":"    ·    "+Text(b,64))
            +"\nFilament diameter    "+Qty(BitConverter.ToSingle(b,88),5,"mm")

            +"\nDrying    "+Qty(Word(b,96),200,"°C")+"    ·    "+Qty(Word(b,98),240,"h")
            +"\nPrimary RGBA    #"+Hex(b,80,4)
            +"\nColor count    "+(format==0?"1":format==2 && count>0?count.ToString():"Unknown")+second;
        string tech="Tray UID\n"+Hex(b,144,16)
            +"\nBed type code    "+Word(b,100)
            +"\nColor format    "+format
            +"\nCamera data (raw)\n"+Hex(b,128,12)
            +"\nAdditional date field    "+Text(b,208)
            +"\nBlock 17 flag (raw)    "+Hex(b,272,2)
            +"\n\nTentative interpretations"
            +"\nSpool width    "+Qty(Word(b,164)/100.0,500,"mm")
            +"\nFilament length    "+Qty(Word(b,228),10000,"m")
            +"\nNozzle diameter    "+Qty(BitConverter.ToSingle(b,140),3,"mm");
        return new TagFields{Produced=when==DateTime.MinValue?(DateTime?)null:when,Extended=true,Specs=specs,Technical=tech,Summary=summary,Details="Produced    "+date+"    ·    "+Qty(grams,10000,"g")+"\nHotend    "+(lo>=100&&hi>=lo&&hi<=500?lo+"–"+hi+" °C":"Unknown")+"    ·    Bed    "+(bed>0&&bed<=180?bed+" °C":"Unknown")};
    }
}
partial class Catalog {
    public class Dump { public Dictionary<string,string> blocks {get;set;} }
    public static byte[] Metadata(string json,string uid){
        var data=new JavaScriptSerializer{RecursionLimit=6,MaxJsonLength=65536}.Deserialize<Dump>(json);
        if(data.blocks==null || data.blocks.Count!=64)throw new InvalidDataException();
        var b=new byte[1024];
        foreach(int n in new[]{0,1,2,4,5,6,8,9,10,12,13,14,16,17}){
            string hex=data.blocks[n.ToString()];
            if(!Regex.IsMatch(hex,@"\A[0-9A-Fa-f]{32}\z")) throw new InvalidDataException();
            for(int i=0;i<16;i++)b[n*16+i]=Convert.ToByte(hex.Substring(i*2,2),16);
        }
        if(BitConverter.ToString(b,0,4).Replace("-","")!=uid || !Field(b,24).StartsWith("GF"))throw new InvalidDataException();
        return b;
    }
    public static byte[] PublicMetadata(Profile p){
        if(p.Origin!="GitHub"||p.PublicPath==null)throw new InvalidDataException();
        var url="https://raw.githubusercontent.com/"+Repo+"/"+Revision+"/"+string.Join("/",p.PublicPath.Split('/').Select(Uri.EscapeDataString));
        if(!p.BinaryOnly)return Metadata(Fetch(url,65536),p.UID);
        var raw=FetchBytes(url.Substring(0,url.Length-4)+"bin",1024);
        if(raw.Length!=1024 || BitConverter.ToString(raw,0,4).Replace("-","")!=p.UID || !Field(raw,24).StartsWith("GF"))throw new InvalidDataException();
        var fields=new byte[1024];
        foreach(int n in new[]{0,1,2,4,5,6,8,9,10,12,13,14,16,17})Buffer.BlockCopy(raw,n*16,fields,n*16,16);
        Array.Clear(raw,0,raw.Length);
        return fields;
    }
    public static void Apply(Profile p,byte[] b){
        string variant=Field(b,16), material=Field(b,24);
        p.Tag=TagFields.Decode(b);
        p.Hex="#"+BitConverter.ToString(b,80,3).Replace("-","");
        p.Code=material+" "+variant;
    }
}





