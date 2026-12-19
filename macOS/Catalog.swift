// SPDX-License-Identifier: GPL-3.0-only
// Copyright 2026 AI Infused Anarchy
import Foundation
import CryptoKit
import Compression

struct Problem: LocalizedError {
    let message: String
    init(_ message: String) { self.message = message }
    var errorDescription: String? { message }
}
func require(_ ok: Bool, _ reason: String) throws { if !ok { throw Problem(reason) } }
extension String {
    func matches(_ pattern: String) -> Bool { range(of: pattern, options: .regularExpression) != nil }
}
extension Data {
    var hex: String { map { String(format:"%02X",$0) }.joined() }
    func word(_ i: Int) -> Int { Int(self[i]) + Int(self[i+1])*256 }
    func long(_ i: Int) -> Int { word(i) + (word(i+2)<<16) }
    func field(_ i: Int,_ n: Int) -> String {
        let part = self[i..<i+n].prefix { $0 != 0 }
        guard part.allSatisfy({ (32...126).contains($0) }) else { return "" }
        return String(decoding:part,as:UTF8.self)
    }
    var digest: String { Data(SHA256.hash(data:self)).hex }
}
struct Scan: Identifiable {
    let uid, material, color, rgb, code, produced: String
    let weight, minTemp, maxTemp, bed, dry, hours: Int
    let diameter: Float
    var local = false
    var offset = -1
    var id: String { (local ? "local-" : "public-") + uid + "-\(offset)" }
    var group: String { material + "/" + color }
    var temperature: String { minTemp >= 100 && maxTemp >= minTemp && maxTemp <= 500 ? "\(minTemp)–\(maxTemp) °C" : "Unknown" }
    var summary: String { "\(material) • \(color)\n\(code)   #\(rgb)\n\(weight) g   \(temperature)\nUID \(uid)   \(produced)" }
    init(_ d: Data, material label: String? = nil, color name: String? = nil) throws {
        try require(d.count == 1024, "Choose a complete 1 KB binary spool backup.")
        uid = d.prefix(4).hex
        let m = d.field(24,8), v = d.field(16,8)
        try require(m.matches("^GF[A-Z0-9-]{1,6}$") && v.matches("^[A-Z0-9-]{3,8}$") && uid != "00000000", "Unsupported spool metadata.")
        code = m + " " + v
        rgb = d[80..<83].hex
        material = label ?? (d.field(64,16).isEmpty ? d.field(32,16) : d.field(64,16))
        color = name ?? "#" + rgb
        weight = d.word(84); minTemp = d.word(106); maxTemp = d.word(104)
        dry = d.word(96); hours = d.word(98); bed = d.word(102)
        diameter = Float(bitPattern: UInt32(d.long(88)))
        let p = d.field(192,16).split(separator:"_").compactMap { Int($0) }
        if p.count == 5, (2000...2100).contains(p[0]), (1...12).contains(p[1]), (1...31).contains(p[2]), (0...23).contains(p[3]), (0...59).contains(p[4]) {
            produced = String(format:"%04d-%02d-%02d %02d:%02d",p[0],p[1],p[2],p[3],p[4])
        } else { produced = "" }
    }
}
struct Catalog {
    static let revision = "d27781108dc077a0a47cf633babe89f0593a027c"
    static let url = URL(string:"https://codeload.github.com/queengooborg/Bambu-Lab-RFID-Library/zip/"+revision)!
    static let hash = "F5D99153421F0DAB071108D15E68557CF1F89C8C4194E7B3E293D9851C3798EA"
    let archive: Data
    let scans: [Scan]
    let repeated: Set<String>
    let conflicting: Set<String>
    // Read only the pinned archive's fixed-size spool records. Never extract paths.
    static func record(_ data: Data, _ i: Int) throws -> Data {
        let n = data.count
        try require(i >= 0 && i+46 <= n && data.long(i)==0x02014b50 && data.long(i+24)==1024,"Invalid entry.")
        let header = data.long(i+42), size = data.long(i+20)
        try require(header+30 <= n && data.long(header)==0x04034b50 && size <= 2048,"Invalid offset.")
        let start = header + 30 + data.word(header+26) + data.word(header+28)
        try require(start+size <= n && size > 0,"Truncated record.")
        if data.word(i+10)==0 && size==1024 { return data.subdata(in:start..<start+size) }
        try require(data.word(i+10)==8,"Unsupported compression.")
        var output = [UInt8](repeating:0,count:1025)
        let count = data.withUnsafeBytes { (bytes:UnsafeRawBufferPointer) in
            compression_decode_buffer(&output,1025,bytes.bindMemory(to:UInt8.self).baseAddress!+start,size,nil,COMPRESSION_ZLIB)
        }
        try require(count==1024,"Invalid record size.")
        return Data(output.prefix(1024))
    }
    func writeIssue(_ scan:Scan) -> String? {
        do {
            _ = try validateSpool(Self.record(archive,scan.offset))
            return nil
        } catch {return error.localizedDescription}
    }
    init(_ data: Data) throws {
        try require(data.count==53095954 && data.digest==Self.hash,"Catalog integrity check failed. Previous catalog preserved.")
        let end = data.count - 22 - 40
        try require(data.long(end)==0x06054b50,"Invalid archive directory.")
        var i = data.long(end+16), result = [Scan]()
        for _ in 0..<data.word(end+10) {
            try require(i+46<=end && data.long(i)==0x02014b50,"Invalid archive.")
            let len = data.word(i+28), next = i+46+len+data.word(i+30)+data.word(i+32)
            try require(next<=end,"Invalid catalog path.")
            defer { i = next }
            guard data.long(i+24)==1024, len<400 else {continue}
            let path = data.field(i+46,len).components(separatedBy:"/")
            guard (5...6).contains(path.count), let file = path.last, file.hasSuffix("-dump.bin"),
                  let bytes = try? Self.record(data,i), file.lowercased()=="hf-mf-"+bytes.prefix(4).hex.lowercased()+"-dump.bin",
                  var scan = try? Scan(bytes,material:path[2],color:path[3]) else {continue}
            scan.offset = i; result.append(scan)
        }
        try require(result.count>9000,"Catalog incomplete.")
        let collisions = Dictionary(grouping:result,by:{$0.uid}).filter{$0.value.count>1}
        repeated = Set(collisions.keys)
        conflicting = Set(try collisions.compactMap { uid,rows in
            let hashes = try rows.map { try Self.record(data,$0.offset).digest }
            return Set(hashes).count > 1 ? uid : nil
        })
        archive = data; scans = result
    }
}
let fm = FileManager.default
#if TESTING
let root = fm.temporaryDirectory.appendingPathComponent("SpoolTests-"+UUID().uuidString)
#else
let root = fm.urls(for:.applicationSupportDirectory,in:.userDomainMask)[0].appendingPathComponent("AIInfusedAnarchy/SpoolManager")
#endif
func makeFolder(_ path:URL) throws {
    try fm.createDirectory(at:path,withIntermediateDirectories:true,attributes:[.posixPermissions:0o700])
    let attrs=try fm.attributesOfItem(atPath:path.path)
    try require(attrs[.type] as? FileAttributeType == .typeDirectory &&
                (attrs[.ownerAccountID] as? NSNumber)?.uint32Value == getuid(),"Unsafe local directory.")
    try fm.setAttributes([.posixPermissions:0o700],ofItemAtPath:path.path)
}
func bounded(_ file:URL, _ size:Int) throws -> Data {
    let a = try fm.attributesOfItem(atPath:file.path)
    try require(a[.type] as? FileAttributeType == .typeRegular && (a[.size] as? NSNumber)?.intValue == size,"Unexpected file type or size.")
    let f = try FileHandle(forReadingFrom:file); defer { try? f.close() }
    let d = try f.read(upToCount:size+1) ?? Data()
    try require(d.count==size,"Incomplete file.")
    return d
}
final class NoRedirect: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest, completionHandler: @escaping @Sendable (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}

extension Catalog {
    static func download() async throws -> Catalog {
        let config=URLSessionConfiguration.ephemeral
        config.timeoutIntervalForResource=180
        let session=URLSession(configuration:config,delegate:NoRedirect(),delegateQueue:nil)
        defer {session.invalidateAndCancel()}
        let (stream,response)=try await session.bytes(from:Catalog.url)
        let cap=53095954
        try require((response as? HTTPURLResponse)?.statusCode==200 && response.url==Catalog.url &&
                    (response.expectedContentLength == -1 || response.expectedContentLength==Int64(cap)),"Unexpected catalog response.")
        var data=Data(capacity:cap)
        for try await byte in stream {
            if data.count>=cap {throw Problem("Catalog exceeds limit.")}
            if data.count % 65536 == 0 {try Task.checkCancellation()}
            data.append(byte)
        }
        let c=try Catalog(data)
        try Task.checkCancellation()
        return c
    }
}
