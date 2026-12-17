// SPDX-License-Identifier: GPL-3.0-only
import Foundation
import Darwin

private let rejected = "Incomplete reader response. Keep exactly one supported tag on the reader."
private let unstable = "Unstable tag communication. Keep one tag flat and still, then retry."
private let absent = "No tag detected. Center one tag on the reader and retry."
private let unsupported = "Unsupported tag. Use a Bambu spool or a blank Gen 2 CUID."
func scanIdentity(_ text:String, exit:Int32 = 0, initial:Bool = true) throws -> String {
    let ids = groups(#"(?im)\bUID[ \t]*:[ \t]*([^\r\n]*)"#,text)
    let types = groups(#"(?im)\bSAK[ \t]*:[ \t]*([^\r\n]*)"#,text)
    let missing = text.matches(#"(?i)\bno (?:tag|card|ISO14443-A card)\b"#)
    if text.matches(#"(?i)\b(timeout|timed out|multiple tags|collision)\b"#) {throw Problem(unstable)}
    if missing || (exit == -10 || exit == 246) && ids.isEmpty && types.isEmpty {
        throw Problem(initial && ids.isEmpty && types.isEmpty ? absent : unstable)
    }
    if exit != 0 {throw Problem("Tag identification failed (Iceman exit \(exit)). Check the reader connection.")}
    guard ids.count==1, types.count==1 else {throw Problem(unstable)}
    let id = ids[0].replacingOccurrences(of:#"[ \t]+\([^()]*\)[ \t]*$"#,with:"",options:.regularExpression).filter{!$0.isWhitespace}
    if id.matches(#"(?i)^(?:[a-f0-9]{14}|[a-f0-9]{20})$"#) {throw Problem(unsupported)}
    guard ids[0].matches(#"(?i)^[0-9a-f]{2}(?:[ \t]*[0-9a-f]{2}){3}\b"#),id.matches(#"(?i)^[a-f0-9]{8}$"#),types[0].matches(#"(?i)^[0-9a-f]{2}\b"#) else {throw Problem(unstable)}
    try require(types[0].matches(#"^08\b"#),unsupported)
    return id.uppercased()
}
func verifiedProcessor(_ hw:String) throws -> String {
    let processors=groups(#"(?im)^[ \t]*--=[ \t]+uC:[ \t]*([^\r\n]*)"#,hw).map{$0.trimmingCharacters(in:.whitespaces)}
    try require(processors.count==1 && ["AT91SAM7S512 Rev A","AT91SAM7S512 Rev B"].contains(processors[0]),"Expected one AT91SAM7S512 Rev A or Rev B processor.")
    let platforms=groups(#"(?im)^[ \t]*Firmware\.+[ \t]*([^\r\n]*)"#,hw)
    try require(platforms.map{$0.trimmingCharacters(in:.whitespaces)}==["PM3 GENERIC"],"Expected one PM3 GENERIC firmware platform.")
    for label in ["Bootrom","OS"] {
        let rows=groups("(?im)^[ \\t]*"+label+"\\.+[ \\t]*([^\\r\\n]*)",hw)
        try require(rows.count==1 && rows[0].matches(#"^Iceman/master/v4\.21611-636-gda509461b(?:-suspect)?(?:[ \t]|$)"#),label+" version missing, conflicting or incompatible. Expected Iceman da509461b.")
    }
    return processors[0]
}
func clean(_ text: String) throws {
    let s = text.replacingOccurrences(of:#"(?i)0:\s*Failed\s*/\s*1:\s*Success"#,with:"",options:.regularExpression)
    try require(!s.isEmpty && !s.matches(#"(?i)\b(fail(ed|ure)?|error|aborted|timeout|timed out|partial|denied|couldn't|unable|incomplete|no tag)\b"#),rejected)
}
func groups(_ pattern:String,_ text:String) -> [String] {
    guard let re = try? NSRegularExpression(pattern:pattern) else {return []}
    return re.matches(in:text,range:NSRange(text.startIndex...,in:text)).compactMap {
        guard let r = Range($0.range(at:1),in:text) else {return nil}
        return String(text[r])
    }
}
func checkHeader(_ data:Data, _ uid:String) throws {
    try require(data.count==1024 && data.prefix(4).hex==uid && uid != "00000000" && uid != "FFFFFFFF" &&
                data[4]==data.prefix(4).reduce(0,^) && data[5]==8 && data[6]==4 && data[7]==0,"Unsupported tag header or UID.")
}
func validateSpool(_ d:Data) throws -> Scan {
    let s = try Scan(d)
    try checkHeader(d,s.uid)
    try require(s.code.matches("^GF[A-Z][0-9]{2} ") && d.field(32,16).matches("^(PLA|ABS|PETG|ASA|TPU|PC|PA|Support)[a-zA-Z0-9 +.-]*$"),"Unsupported material.")
    for i in stride(from:54,to:1024,by:64) {
        try require(d[i..<i+4].hex=="87878769","Unsupported spool permissions.")
    }
    // Block 41 is legitimately empty in most pinned scans. All other data blocks here are required.
    for i in 40..<64 where i%4 != 3 && i != 41 {
        try require(d[i*16..<i*16+16].contains { $0 != 0 },"Incomplete spool data.")
    }
    return s
}
func sameState(_ a:Data,_ b:Data) -> Bool {
    guard a.count==1024 && b.count==1024 else {return false}
    return (0..<1024).allSatisfy { i in
        if i%64>=48 && !(54...57).contains(i%64) {return true}
        return a[i]==b[i]
    }
}
struct CompatibilityReport {
    let uid: String
    private let baseline: Data
    init(uid: String, verified: Data) {
        self.uid = uid
        var masked = verified
        for i in stride(from:48,to:masked.count-15,by:64) {
            masked.resetBytes(in:i..<i+6)
            masked.resetBytes(in:i+10..<i+16)
        }
        baseline = masked
    }
    var summary: String {
        """
        Programming verified • UID \(uid) matched
        64 blocks (1,024 bytes) read back
        Data and Block 0 matched. Key bytes excluded.
        Authentication passed in all 16 sectors.
        Stored access settings matched in all 16 sectors.

        Block 0 write protection • Untested
        Reprogramming • Untested on this blank tag
        AMS 1 / AMS 2 • Recognition unknown

        Some tags can become unreadable in an AMS. Reset cannot repair Block 0. If testing, use Read Tag again before quitting to compare the same chip.
        """
    }
    func comparison(_ data: Data) -> String {
        guard data.count == 1024 else {return "Incomplete scan. Comparison unavailable."}
        if !data.prefix(4).elementsEqual(baseline.prefix(4)) {return "Different UID from the last write. Cannot establish chip identity."}
        if !data.prefix(16).elementsEqual(baseline.prefix(16)) {return "Block 0 differs from the last write. Keep the tag separate."}
        return sameState(data,baseline) ? "Block 0, data and permissions match the last write this session. This does not prove future protection." : "Data or permissions differ from the last write. Keep the tag separate."
    }
}

struct WritePlan {
    let source, blank: Data
    let profile: Scan
    let target: String
}
final class Reader {
    #if LOCAL_CLIENT
    static var bundled: URL {
        Bundle.main.bundleURL.resolvingSymlinksInPath().appendingPathComponent("Contents/Helpers/proxmark3")
    }
    static func verifyBundle() throws {
        let actual = try fingerprint(bundled)
        try require(bundled.resolvingSymlinksInPath().path == bundled.path && actual == localClientHash,
                    "Bundled client missing or changed. Rebuild the app.")
    }
    #endif
    let client: URL
    let port: String
    private(set) var processor = ""
    let pin: String
    static func fingerprint(_ url:URL) throws -> String {
        let info = try fm.attributesOfItem(atPath:url.path)
        guard url.lastPathComponent=="proxmark3", fm.isExecutableFile(atPath:url.path),
              let size=info[.size] as? NSNumber, (4096...134217728).contains(size.intValue),
              let mode=info[.posixPermissions] as? NSNumber, mode.intValue & 0o6002 == 0 else {
            throw Problem("Expected a regular Mac client without elevated or world-writable permissions.")
        }
        let bytes=try bounded(url,size.intValue)
        try require(["CFFAEDFE","CAFEBABE","CAFEBABF"].contains(bytes.prefix(4).hex),"A native Mac executable is required.")
        return bytes.digest
    }
    let work: URL
    var fake: (([String]) throws -> String)?
    static func ports() -> [String] {
        ((try? fm.contentsOfDirectory(atPath:"/dev")) ?? []).filter { $0.matches(#"^cu\.usbmodem[A-Za-z0-9_-]+$"#) }.map { "/dev/"+$0 }.sorted()
    }
    init(_ client:URL,_ port:String, pin:String = "") {
        self.pin=pin
        self.client = client.resolvingSymlinksInPath()
        self.port = port
        #if TESTING
        work = root.appendingPathComponent("Sessions/"+UUID().uuidString)
        #else
        work = fm.temporaryDirectory.appendingPathComponent("SpoolManager-Sessions/"+UUID().uuidString)
        #endif
    }
    func file(_ name:String) -> URL {work.appendingPathComponent(name)}
    func session<T>(_ body:() throws -> T) throws -> T {
        try makeFolder(root)
        let fd = open(root.appendingPathComponent("reader.lock").path,O_CREAT|O_RDWR|O_NOFOLLOW,0o600)
        try require(fd>=0,"Reader lock unavailable.")
        defer {close(fd)}
        try require(flock(fd,LOCK_EX|LOCK_NB)==0,"Another reader session is active.")
        let parent = work.deletingLastPathComponent()
        try makeFolder(parent)
        try require(try fm.contentsOfDirectory(atPath:parent.path).isEmpty,
                    "A previous reader session left sensitive files. Close all readers, inspect SpoolManager-Sessions in the user temporary directory and securely remove only the abandoned session before retrying.")
        try makeFolder(work)
        let result = Result { try checked(body) }
        do { try fm.removeItem(at:work) } catch {
            throw Problem("Sensitive session files could not be removed. Preserve Recovery and check SpoolManager-Sessions. Do not repeat a write.")
        }
        return try result.get()
    }
    private func checked<T>(_ body:() throws -> T) throws -> T {
        if fake==nil {
            try require(client.lastPathComponent=="proxmark3" && fm.isExecutableFile(atPath:client.path),"Choose a trusted native proxmark3 executable.")
            try require(Self.ports()==[port],"Connect one Proxmark3 Easy and refresh the USB port.")
        }
        let v = try run(["--version"])
        #if LOCAL_CLIENT
        try require(groups(#"(?m)^Client:\s+Iceman/HEAD/(\S+)"#,v) == [localClientVersion],
                    "Unexpected bundled client version.")
        #else
        try require(v.matches(#"(?<![A-Za-z0-9])v4\.21611-636-gda509461b(?:-suspect)?(?![A-Za-z0-9-])"#),"Use the Iceman client built from da509461b. Firmware is never flashed.")
        #endif
        let hw = try command("hw version")
        processor = try verifiedProcessor(hw)
        return try body()
    }
    private func run(_ args:[String],initial:Bool = false) throws -> String {
        if let f = fake {return try f(args)}
        #if LOCAL_CLIENT
        try require(client.path == Self.bundled.path && pin == localClientHash,"Unrecognized client.")
        #endif
        try require(try Reader.fingerprint(client)==pin,"Reader client changed. Verify its origin and repeat Reader setup.")
        try require(Self.ports()==[port],"USB device list changed. Stop and inspect the connection.")
        let p = Process(), log = file("process.out")
        try Data().write(to:log)
        defer {try? fm.removeItem(at:log)}
        let h = try FileHandle(forWritingTo:log)
        defer {try? h.close()}
        p.executableURL = client
        p.arguments = ["--incognito"]+args
        p.currentDirectoryURL = work
        p.environment = ["HOME":work.path,"TMPDIR":work.path,"PATH":"/usr/bin:/bin:/usr/sbin:/sbin","LC_ALL":"C"]
        p.standardInput = FileHandle.nullDevice; p.standardOutput = h; p.standardError = h
        try p.run()
        let limit = ProcessInfo.processInfo.systemUptime + ((args.last ?? "").hasPrefix("hf mf restore") ? 180 : 60)
        while p.isRunning {
            if ProcessInfo.processInfo.systemUptime > limit || h.offsetInFile > 131072 {
                p.terminate()
                Thread.sleep(forTimeInterval:0.2)
                if p.isRunning {kill(p.processIdentifier,SIGKILL)}
                p.waitUntilExit()
                throw Problem("Reader timed out or returned excessive output.")
            }
            Thread.sleep(forTimeInterval:0.05)
        }
        p.waitUntilExit()
        try require(h.offsetInFile<=131072 && p.terminationReason == .exit,rejected)
        let text = String(decoding:try Data(contentsOf:log),as:UTF8.self).replacingOccurrences(of:#"\x1B\[[0-9;]*[a-zA-Z]"#,with:"",options:.regularExpression)
        if p.terminationStatus != 0 && args.last=="hf 14a reader" {
            _ = try scanIdentity(text,exit:p.terminationStatus,initial:initial)
        }
        try require(p.terminationStatus==0,rejected)
        return text
    }
    private func command(_ cmd:String) throws -> String {try run(["-p",port,"-f","-c",cmd])}
    private func identify(initial:Bool = false) throws -> String {
        try scanIdentity(run(["-p",port,"-f","-c","hf 14a reader"],initial:initial),initial:initial)
    }
    private func keys(_ uid:String) throws -> Data {
        try require(uid.matches("^[A-F0-9]{8}$"),rejected)
        let output = file("hf-mf-"+uid+"-key.bin")
        if fm.fileExists(atPath:output.path) {try fm.removeItem(at:output)}
        try clean(run(["-c","hf mf keygen -u "+uid+" -d -k 4"]))
        let data = try bounded(output,192)
        try require(data.contains{$0 != 0},"Missing spool keys.")
        return data
    }
    private func dump(_ keys:Data) throws -> Data {
        try keys.write(to:file("current.bin"))
        for ext in ["bin","eml","json"] {
            let path = file("before."+ext)
            if fm.fileExists(atPath:path.path){try fm.removeItem(at:path)}
        }
        try clean(command("hf mf dump --1k -k current.bin -f before"))
        return try bounded(file("before.bin"),1024)
    }
    private func authenticate(_ keys:Data, blank:Bool) throws {
        for side in (blank ? ["a"] : ["a","b"]) {
            let lines = (0..<16).map { sector -> String in
                let offset = (side=="a" ? 0 : 96) + sector*6
                return "hf mf rdbl --blk \(sector*4+3) -\(side) -k "+keys[offset..<offset+6].hex
            }
            try (lines.joined(separator:"\n")+"\n").write(to:file("spool.cmd"),atomically:true,encoding:.ascii)
            let text = try run(["-p",port,"-f","-s","spool.cmd"])
            try clean(text)
            for i in stride(from:3,to:64,by:4) {
                let rows = groups("(?im)^[ \\t]*(?:\\[.\\][ \\t]*)?\(i)[ \\t]*\\|[ \\t]*((?:[0-9a-f]{2}[ \\t]*){16})\\|",text)
                try require(rows.count==1,"Sector authentication failed.")
                let row = rows[0].filter{!$0.isWhitespace}.uppercased()
                try require(row.dropFirst(12).prefix(8)==(blank ? "FF078069":"87878769") && (!blank || row.hasSuffix("FFFFFFFFFFFF")),"Unexpected sector settings.")
            }
        }
    }
    private func blank(_ uid:String) throws -> Data {
        let report = try command("hf mf info")
        let markers = groups(#"(?im)Magic capabilities\.*[ \t]*([^\r\n]+)"#,report)
        try require(markers.map{$0.trimmingCharacters(in:.whitespaces)}==["Gen 2 / CUID"],"Cannot confirm Gen 2 CUID. No write attempted.")
        let defaults = Data(repeating:255,count:192)
        let d = try dump(defaults)
        try checkHeader(d,uid)
        for i in 1..<64 {
            let block = d[i*16..<i*16+16]
            try require(i%4==3 ? block.dropFirst(6).prefix(4).hex=="FF078069" : block.allSatisfy{$0==0},"Blank tag required. Target contains data or has unexpected settings.")
        }
        try authenticate(defaults,blank:true)
        try require(try identify()==uid,"Target changed.")
        return d
    }
    func read() throws -> Data? {
        let uid = try identify(initial:true)
        var stage="Spool preparation"
        let source:Data
        do {
            let key = try keys(uid)
            stage="16-sector read"
            source = try dump(key)
            stage="Spool format check"
            try checkHeader(source,uid)
            _ = try validateSpool(source)
        } catch {
            try require(try identify()==uid,"Tag changed.")
            do { _ = try blank(uid) }
            catch {
                let reason = stage=="Spool format check" ? "Unsupported or incomplete spool data." : stage+" failed. Communication may be unstable."
                throw Problem(reason+" Blank status unconfirmed. Nothing saved. Keep one tag still and retry. Do not reset based on this result.")
            }
            return nil
        }
        try require(try identify()==uid,"Tag changed. Nothing saved.")
        return source
    }
    func prepare(_ data:Data) throws -> WritePlan {
        let profile = try validateSpool(data)
        _ = try keys(profile.uid)
        let uid = try identify()
        return try WritePlan(source:data,blank:blank(uid),profile:profile,target:uid)
    }
    func write(_ data:Data, confirm:(WritePlan)->Bool, backup:(WritePlan)throws->URL) throws {
        let plan = try prepare(data)
        try require(confirm(plan),"Canceled. Nothing written.")
        let key = try keys(plan.profile.uid)
        try plan.source.write(to:file("source.bin")); try key.write(to:file("source-key.bin"))
        try require(try identify()==plan.target,"Target changed.")
        try require(try sameState(blank(plan.target),plan.blank),"Different target. Canceled.")
        let dir = try backup(plan)
        func mark(_ status:String) throws {
            try Data(status.utf8).write(to:dir.appendingPathComponent("status.txt"),options:.atomic)
        }
        try mark("Backup verified")
        try require(try identify()==plan.target,"Target changed.")
        try mark("Write pending")
        do {
            let result = try command("hf mf restore --1k --force -f source.bin -k source-key.bin")
            try mark("Verifying")
            try require(try identify()==plan.profile.uid,"UID mismatch.")
            let actual = try dump(key)
            try require(sameState(actual,plan.source),"Data mismatch.")
            try authenticate(key,blank:false)
            try require(try identify()==plan.profile.uid,"Tag changed.")
            try clean(result)
            try mark("Verified")
        } catch { throw Problem("Write incomplete or unverified. Isolate this tag and retain the encrypted Recovery folder. Do not retry automatically.") }
    }
}
