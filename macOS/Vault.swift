// SPDX-License-Identifier: GPL-3.0-only
import Foundation
import Security
import CryptoKit

struct Vault {
    let folder: URL
    let key: SymmetricKey
    #if TESTING
    init(testFolder:URL, testKey:SymmetricKey) {folder=testFolder;key=testKey}
    #endif
    static func canInitialize(_ parent:URL) throws -> Bool {
        for name in ["Library","Recovery"] {
            let path = parent.appendingPathComponent(name)
            if fm.fileExists(atPath:path.path) {
                let files = try fm.contentsOfDirectory(atPath:path.path)
                if files.contains(where:{name=="Recovery" || $0.hasSuffix(".spool")}) {return false}
            }
        }
        return true
    }
    init() throws {
        folder = root.appendingPathComponent("Library")
        try makeFolder(folder)
        let query: [String:Any] = [kSecClass as String:kSecClassGenericPassword,
          kSecAttrAccount as String:"local-v1",kSecAttrService as String:"io.github.ai-infused-anarchy.spools"]
        var read = query
        read[kSecReturnData as String] = true
        var found: CFTypeRef?
        let status = SecItemCopyMatching(read as CFDictionary,&found)
        if status == errSecItemNotFound {
            try require(try Self.canInitialize(root),"Existing encrypted records have no available Keychain key. Restore the original login Keychain before continuing.")
            let generated = SymmetricKey(size:.bits256)
            var add = query
            add[kSecValueData as String] = generated.withUnsafeBytes { Data($0) }
            add[kSecAttrAccessible as String] = kSecAttrAccessibleWhenUnlockedThisDeviceOnly
            try require(SecItemAdd(add as CFDictionary,nil)==errSecSuccess,"Cannot create a Keychain entry.")
            key = generated
        } else {
            guard status == errSecSuccess, let data = found as? Data, data.count==32 else { throw Problem("Unlock the login Keychain to use saved scans.") }
            key = SymmetricKey(data:data)
        }
    }
    func open(_ url:URL, size:Int) throws -> Data {
        let blob = try bounded(url,size+28)
        return try AES.GCM.open(AES.GCM.SealedBox(combined:blob),using:key)
    }
    func save(_ data: Data, to file: URL) throws {
        guard let encrypted = try AES.GCM.seal(data,using:key).combined else { throw Problem("Encryption failed.") }
        try encrypted.write(to:file,options:.withoutOverwriting)
        try require(try open(file,size:data.count)==data,"Could not verify encrypted backup.")
    }
    func saveScan(_ data: Data) throws {
        let file = folder.appendingPathComponent(data.prefix(4).hex+".spool")
        try require(!fm.fileExists(atPath:file.path),"Already saved. Existing backups are protected.")
        try save(data,to:file)
    }
    func recovery(_ before: Data,_ after: Data) throws -> URL {
        let dir = root.appendingPathComponent("Recovery/"+UUID().uuidString)
        try makeFolder(dir)
        try save(before+after,to:dir.appendingPathComponent("images.sealed"))
        return dir
    }
}