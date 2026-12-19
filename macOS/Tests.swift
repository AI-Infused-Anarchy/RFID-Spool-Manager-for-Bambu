// SPDX-License-Identifier: GPL-3.0-only
import Foundation
import CryptoKit

@main struct Tests {
    static func fixture(_ id:UInt8, blank:Bool)->Data {
        var d=Data(count:1024)
        d[0]=id;d[4]=id;d[5]=8;d[6]=4
        if !blank {
            for (offset,text) in [(16,"A00-G1"),(24,"GFA00"),(32,"PLA Basic")] {
                d.replaceSubrange(offset..<offset+text.utf8.count,with:text.utf8)
            }
            for i in 40..<64 where i%4 != 3 { d[16*i]=1 }
        }
        for i in stride(from:48,to:1024,by:64) {
            for j in 0..<16 {d[i+j]=blank ? 255 : 17}
            for j in 6...8 {d[i+j]=blank ? (j==6 ? 255 : j==7 ? 7 : 128) : 135}
            d[i+9]=105
        }
        return d
    }
    static func main() throws {
        var blue=fixture(17,blank:false)
        blue[80]=10
        var older=fixture(18,blank:false)
        older[80]=20
        older[22]=48
        let first=try Scan(blue,material:"PLA Basic",color:"Blue")
        let second=try Scan(older,material:"PLA Basic",color:"Blue")
        let model=Model()
        model.all=[Item(id:first.group,scans:[first,second])]
        for term in ["  #140000 ","140000",second.code.lowercased(),second.uid] {
            model.search=term
            precondition(model.current?.id==second.id && model.group?.scans.count==1)
        }
        model.search=first.code
        precondition(model.current?.id==first.id && model.group?.scans.count==1)
        model.search="blue"
        precondition(model.group?.scans.count==2)
        model.pick=second.id
        model.stars=[first.group]
        model.scope=1
        precondition(model.current?.id==second.id)
        model.search="no matches"
        precondition(model.current==nil && model.items.isEmpty)
        print("Passed catalog search and favorite selection checks")
        let hardware="  Firmware.................. PM3 GENERIC\r\n  --= uC: AT91SAM7S512 Rev A\r\n OS... Iceman/master/v4.21611-636-gda509461b-suspect 2026\r\n Bootrom... Iceman/master/v4.21611-636-gda509461b 2026\r\n"
        let revB=hardware.replacingOccurrences(of:"Rev A",with:"Rev B")
        try require(try verifiedProcessor(hardware)=="AT91SAM7S512 Rev A","Rev A rejected")
        try require(try verifiedProcessor(revB)=="AT91SAM7S512 Rev B","Rev B rejected")
        for (field,replacement) in [("Rev A","Rev C"),("Rev A","Rev AA"),("512","256"),("GENERIC","RDV4"),("OS...","Other"),("Bootrom","Unknown"),("da509461b","invalid"),("Rev A","Rev A\n--= uC: AT91SAM7S512 Rev B")] {
            precondition((try? verifiedProcessor(hardware.replacingOccurrences(of:field,with:replacement))) == nil)
        }
        let valid="[+] UID: 11 00 00 00 ( ONUID, re-used )\r\n[+] SAK: 08 [2]\r\n"
        try require(try scanIdentity(valid)=="11000000","Annotated reader output rejected")
        let cases:[(String,Int32,Bool,String)]=[("",246,true,"No tag"),("",-10,false,"Unstable"),("No ISO14443-A Card in field",0,true,"No tag"),("timeout",0,true,"Unstable"),(valid+valid,0,true,"Unstable"),("UID: 11000000\nSAK: 18",0,true,"Unsupported"),("UID: 11223344556677\nSAK: 08",0,true,"Unsupported"),(valid,1,true,"failed")]
        for (text,code,initial,expected) in cases {
            do { _ = try scanIdentity(text,exit:code,initial:initial);fatalError("Unexpected acceptance") }
            catch let problem as Problem { precondition(problem.message.contains(expected)) }
        }
        print("Passed Rev A/B, firmware and scan diagnostic checks")
        try makeFolder(root)
        defer {try? fm.removeItem(at:root)}
        var source=fixture(17,blank:false)
        let report=CompatibilityReport(uid:"11000000",verified:source)
        precondition(report.summary.contains("write protection • Untested"))
        precondition(report.comparison(source).contains("match the last write"))
        var changed=source
        changed[48] ^= 1
        precondition(report.comparison(changed).contains("match the last write"))
        changed[54] ^= 1
        precondition(report.comparison(changed).contains("permissions differ"))
        changed[5] ^= 1
        precondition(report.comparison(changed).contains("Block 0 differs"))
        changed[0] ^= 1
        precondition(report.comparison(changed).contains("Different UID"))
        precondition(report.comparison(Data()).contains("unavailable"))
        source[41*16]=0
        _ = try validateSpool(source)
        var incomplete=source
        incomplete[52*16]=0
        precondition((try? validateSpool(incomplete))==nil)
        let key=SymmetricKey(size:.bits256)
        let lib=root.appendingPathComponent("Library")
        try makeFolder(lib)
        let store=Vault(testFolder:lib,testKey:key)
        try store.saveScan(source)
        let saved=lib.appendingPathComponent("11000000.spool")
        let reopened=Vault(testFolder:lib,testKey:key)
        try require(try reopened.open(saved,size:1024)==source,"Round trip failed")
        try require(try !Vault.canInitialize(root),"Would replace lost key")
        precondition((try? store.saveScan(source))==nil)
        var sealed=try Data(contentsOf:saved)
        sealed[100] ^= 1
        try sealed.write(to:saved)
        precondition((try? reopened.open(saved,size:1024))==nil)
        let testFile=root.appendingPathComponent("proxmark3")
        var binary=Data(repeating:0,count:8192)
        binary.replaceSubrange(0..<4,with:[0xCF,0xFA,0xED,0xFE])
        try binary.write(to:testFile)
        try fm.setAttributes([.posixPermissions:0o700],ofItemAtPath:testFile.path)
        let pin=try Reader.fingerprint(testFile)
        binary[64]=1
        try binary.write(to:testFile)
        try fm.setAttributes([.posixPermissions:0o700],ofItemAtPath:testFile.path)
        try require(try Reader.fingerprint(testFile) != pin,"Modified client not detected")
        print("Passed encrypted vault round-trip, overwrite, tampering, missing-key and client change checks")
        for mode in ["ok","cancel","changed","unknown","fault","read","blank","dirty","recovery"] {
            let r=Reader(URL(fileURLWithPath:"/invalid"),"test")
            var card=mode=="read" ? source : fixture(34,blank:true)
            if mode=="dirty" {card[100]=1}
            var writes=0, approved=false, backed=false, finished=false
            r.fake={ args in
                let uid=card.prefix(4).hex
                switch args.last! {
                case "--version":return "v4.21611-636-gda509461b"
                case "hw version":return mode=="read" ? hardware : revB
                case "hf 14a reader":return "UID: "+uid+"\nSAK: 08"
                case "hf mf info":return mode=="unknown" ? "<n/a>" : "Magic capabilities... Gen 2 / CUID"
                case "hf mf keygen -u 11000000 -d -k 4","hf mf keygen -u 22000000 -d -k 4":
                    try Data(repeating:17,count:192).write(to:r.file("hf-mf-"+(args.last!.contains("11000000") ? "11000000":"22000000")+"-key.bin"))
                case "hf mf dump --1k -k current.bin -f before":
                    if mode=="blank" && (try? Data(contentsOf:r.file("current.bin")).first)==17 {return "failed"}
                    try card.write(to:r.file("before.bin"))
                case "spool.cmd":
                    var output=""
                    for i in stride(from:3,to:64,by:4) {
                        output += "\(i) | "+card[i*16..<i*16+16].hex+" |\n"
                    }
                    return output
                case "hf mf restore --1k --force -f source.bin -k source-key.bin":
                    precondition(approved && backed)
                    writes+=1;card=source
                    if mode=="fault"{card[80]=77}
                default:fatalError("Unexpected command")
                }
                return "ok"
            }
            do {
                try r.session {
                    if mode=="read" || mode=="blank" {
                        let result=try r.read()
                        precondition(mode=="blank" ? result==nil : result==source)
                    }else{
                        try r.write(source,confirm:{_ in
                            if mode=="changed"{card[0]=55}
                            approved=mode != "cancel";return approved
                        },backup:{_ in
                            if mode=="recovery"{throw Problem("Simulated failure")}
                            backed=true;return r.work
                        })
                    }
                }
                finished=true
            }catch{if ["ok","read","blank"].contains(mode){throw error}}
            precondition(finished==["ok","read","blank"].contains(mode))
            precondition(writes==(["ok","fault"].contains(mode) ? 1 : 0))
            precondition(!fm.fileExists(atPath:r.work.path))
            r.fake=nil
        }
        print("Passed simulated read, write, verification and safety checks")
    }
}
