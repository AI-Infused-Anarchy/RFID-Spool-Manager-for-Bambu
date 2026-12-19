// SPDX-License-Identifier: GPL-3.0-only
import SwiftUI
import AppKit
import UniformTypeIdentifiers

let cache = root.appendingPathComponent("catalog.data")
let accent = Color(red:0.03,green:0.53,blue:0.43)
struct Item: Identifiable {
    let id: String
    let scans: [Scan]
    var first: Scan { scans[0] }
    func matching(_ term:String) -> Item? {
        if term.isEmpty || first.group.lowercased().contains(term) {return self}
        let matches=scans.filter {
            ($0.uid+" "+$0.code+" #"+$0.rgb+" "+$0.material+" "+$0.color).lowercased().contains(term)
        }
        guard !matches.isEmpty else {return nil}
        let exact=matches.filter {
            $0.uid.lowercased()==term || $0.code.lowercased()==term || $0.rgb.lowercased()==term || "#"+$0.rgb.lowercased()==term
        }
        return Item(id:id,scans:exact.isEmpty ? matches : exact)
    }
}
extension Scan {
    var tint: Color {
        let n = Int(rgb,radix:16) ?? 0
        return Color(red:Double(n>>16)/255,green:Double((n>>8)&255)/255,blue:Double(n&255)/255)
    }
    var preset: String? {
        switch material {
        case "ABS","ABS-GF":return "260 → 270 °C    •    Fan " + (material=="ABS" ? "10–60%" : "10–30%")
        case "PLA Basic","PLA Matte":return "220 → 220 °C    •    Fan min. 100%"
        case "PETG HF":return "230 → 245 °C    •    Fan 20–40%"
        default:return nil
        }
    }
}
func ask(_ title:String,_ text:String,_ button:String,phrase:String? = nil) -> Bool {
    let alert = NSAlert()
    alert.messageText = title; alert.informativeText = text
    let field = NSTextField(frame:NSRect(x:0,y:0,width:300,height:26))
    if let phrase = phrase {
        alert.alertStyle = .warning
        field.placeholderString = "Type "+phrase
        alert.accessoryView = field
    }
    alert.addButton(withTitle:"Cancel")
    alert.addButton(withTitle:button)
    return alert.runModal() == .alertSecondButtonReturn && (phrase==nil || field.stringValue==phrase)
}
final class Model: ObservableObject {
    @Published var syncJob: Task<Void,Never>?
    func duplicate(_ s:Scan)->Bool { catalog?.repeated.contains(s.uid)==true }
    func conflict(_ s:Scan)->Bool { catalog?.conflicting.contains(s.uid)==true }
    func writeIssue(_ s:Scan)->String? { s.local ? nil : catalog?.writeIssue(s) }
    @Published var status = "Sync GitHub to load the filament catalog, or inspect a local backup."
    static var running = false
    @Published var busy = false { didSet { Model.running = busy } }
    @Published var search = "" {didSet{filter()}}
    @Published var scope = 0 {didSet{filter()}}
    @Published var material = "All materials" {didSet{filter()}}
    @Published var materials = ["All materials"]
    @Published var items = [Item]()
    @Published var selected: String? {didSet{if oldValue != selected {pick=nil}}}
    @Published var pick: String?
    @Published var stars = Set(UserDefaults.standard.stringArray(forKey:"favoriteProfiles") ?? [])
    @Published var client = UserDefaults.standard.string(forKey:"client") ?? ""
    @Published var ports = Reader.ports()
    private var catalog: Catalog?
    private var local = [String:Data]()
    var all = [Item]()
    var group: Item? {items.first{$0.id==selected}}
    var current: Scan? {group?.scans.first{$0.id==pick} ?? group?.first}
    func task<T>(_ label:String,_ run:@escaping () throws->T,_ done:@escaping (T)->Void) {
        guard !busy else {return}
        busy=true; status=label
        DispatchQueue.global(qos:.userInitiated).async {
            let result = Result {try run()}
            DispatchQueue.main.async {
                self.busy=false
                switch result {
                case .success(let value):done(value)
                case .failure(let e):
                    self.status=(e as? Problem)?.message ?? "Operation failed. Check file access, Keychain, connection and reader setup."
                    let alert=NSAlert();alert.messageText=label;alert.informativeText=self.status;alert.runModal()
                }
            }
        }
    }
    func refresh(){
        var scans=catalog?.scans ?? []
        var names=[String:Scan]()
        var ambiguous = Set<String>()
        for s in scans {
            let key=s.code+s.rgb
            if let other=names[key], other.group != s.group {ambiguous.insert(key)}
            names[key]=s
        }
        var resolved=[String:Set<String>]()
        for data in local.values {
            if let raw=try? Scan(data) {
                let label = ambiguous.contains(raw.code+raw.rgb) ? nil : names[raw.code+raw.rgb]
                var s=(try? Scan(data,material:label?.material,color:label?.color)) ?? raw
                if stars.contains(raw.group) {resolved[raw.group,default:[]].insert(s.group)}
                s.local=true; scans.append(s)
            }
        }
        let favorites=stars.subtracting(resolved.keys).union(resolved.values.joined())
        if favorites != stars {
            stars=favorites
            UserDefaults.standard.set(Array(stars),forKey:"favoriteProfiles")
        }
        all=Dictionary(grouping:scans,by:{($0.local ? "L/":"G/")+$0.group}).map { key,list in
            Item(id:key,scans:list.sorted{($0.produced,$0.id)>($1.produced,$1.id)})
        }.sorted{ $0.first.group.localizedStandardCompare($1.first.group) == .orderedAscending }
        materials=["All materials"]+Set(scans.map{$0.material}).sorted()
        filter()
    }
    func filter(){
        let term=search.trimmingCharacters(in:.whitespacesAndNewlines).lowercased()
        items=all.compactMap{ row in
            let s=row.first
            guard (scope==0 || (scope==1 && stars.contains(s.group)) || (scope==2 && s.local)),
                  material=="All materials" || material==s.material else {return nil}
            return row.matching(term)
        }
        if group==nil {selected=items.first?.id}
        if pick != current?.id {pick=current?.id}
    }
    func star(_ s:Scan){
        if !stars.insert(s.group).inserted {stars.remove(s.group)}
        UserDefaults.standard.set(Array(stars),forKey:"favoriteProfiles");filter()
    }
    func start(){
        task("Loading library",{
            var saved=[String:Data]()
            let folder=root.appendingPathComponent("Library")
            let catalog=try? Catalog(bounded(cache,53095954))
            guard fm.fileExists(atPath:folder.path) else {return (saved,catalog,"")}
            do {
                let files=try fm.contentsOfDirectory(at:folder,includingPropertiesForKeys:nil).filter{$0.pathExtension=="spool"}
                guard !files.isEmpty else {return (saved,catalog,"")}
                let v=try Vault()
                for f in files.prefix(10000) {
                    if let d=try? v.open(f,size:1024),let s=try? validateSpool(d),f.lastPathComponent==s.uid+".spool" {saved[s.uid]=d}
                }
                let missing=files.count-saved.count
                return (saved,catalog,missing>0 ? " \(missing) saved scans unavailable." : "")
            } catch {
                return (saved,catalog," "+((error as? Problem)?.message ?? "Cannot open the local library. Check file access."))
            }
        }){ value in
            self.local=value.0; self.catalog=value.1; self.refresh()
            self.status=value.1==nil ? "Sync GitHub to load profiles, or open a local backup." : "Loaded verified catalog from this Mac."
            self.status+=value.2
        }
    }
    func sync(){
        guard !busy else{return}
        busy=true;status="Downloading pinned GitHub catalog • 53 MB"
        syncJob = Task { @MainActor in
            defer { busy=false; syncJob=nil }
            do {
                let worker = Task.detached(priority:.userInitiated) {
                    let c=try await Catalog.download()
                    try makeFolder(root)
                    try c.archive.write(to:cache,options:.atomic)
                    return c
                }
                let parsed=try await withTaskCancellationHandler(operation:{try await worker.value},onCancel:{worker.cancel()})
                catalog=parsed;refresh();status="\(parsed.scans.count) public scans • Pinned revision d2778110"
            } catch {status=Task.isCancelled ? "Sync canceled." : "Could not verify the catalog. Previous data unchanged."}
        }
    }
    private var lastWrite: CompatibilityReport?
    func review(_ data:Data, live:Bool = false) {
        guard let s=try? validateSpool(data) else {status="Incomplete or incompatible spool backup.";return}
        let comparison = live ? lastWrite.map { $0.comparison(data)+"\n\n" } ?? "" : ""
        let message=comparison+s.summary+"\n\nDisplay metadata only. Tag signature unverified. Saving encrypts a local copy using your Mac’s Keychain."
        guard ask(live ? "Bambu spool read successfully" : "Review spool",message,"Save to library") else {status="Review closed. Nothing saved.";return}
        task("Saving scan",{try Vault().saveScan(data)}){ _ in
            self.local[s.uid]=data;self.search="";self.material="All materials";self.scope=2;self.refresh()
            self.selected=self.items.first{$0.scans.contains{$0.uid==s.uid}}?.id
            self.pick=self.group?.scans.first{$0.uid==s.uid}?.id
            self.status="Saved encrypted copy. Original unchanged."
        }
    }
    func load(){
        let panel=NSOpenPanel();panel.message="Select one 1 KB Bambu spool dump (.bin). The original stays unchanged."
        guard panel.runModal() == .OK,let f=panel.url else{return}
        task("Opening backup",{
            try require(f.pathExtension.lowercased()=="bin","Select a binary spool dump.")
            let d=try bounded(f,1024)
            let s=try validateSpool(d)
            if f.lastPathComponent.lowercased().hasPrefix("hf-mf-") {
                try require(f.lastPathComponent.lowercased()=="hf-mf-"+s.uid.lowercased()+"-dump.bin","Filename UID mismatch.")
            }
            return d
        }){self.review($0)}
    }
    func setup(){
        let panel=NSOpenPanel();panel.message="Choose the trusted Iceman proxmark3 executable. Use ⇧⌘G to enter its path."
        if panel.runModal() == .OK,let u=panel.url, u.lastPathComponent=="proxmark3" {
            let real=u.resolvingSymlinksInPath()
            do {
                let hash=try Reader.fingerprint(real)
                guard ask("Trust this local program?",real.path+"\n\nSHA-256\n"+hash+"\n\nVerify the build and its libraries independently. This program will run with your account permissions and can access tag data. This fingerprint detects later changes only.","Trust this build") else{return}
                client=real.path
                UserDefaults.standard.set(client,forKey:"client")
                UserDefaults.standard.set(hash,forKey:"clientSHA256")
                status="Client pinned. Connect to verify hardware."
            } catch {status="Cannot verify a native proxmark3 executable."}
        }
        ports=Reader.ports()
    }
    func reader() -> Reader? {
        ports=Reader.ports()
        #if LOCAL_CLIENT
        do {try Reader.verifyBundle()} catch {status="Bundled client failed verification. Rebuild this app.";return nil}
        guard ports.count==1 else{status="Connect one USB Proxmark3 Easy. Disconnect other USB modems.";return nil}
        return Reader(Reader.bundled,ports[0],pin:localClientHash)
        #else
        guard !client.isEmpty else{status="Choose the trusted Iceman executable in Reader setup.";return nil}
        guard ports.count==1 else{status="Connect one USB Proxmark3 Easy. Disconnect other USB modems.";return nil}
        guard let pin=UserDefaults.standard.string(forKey:"clientSHA256") else{status="Use Reader setup to verify this client before connecting.";return nil}
        return Reader(URL(fileURLWithPath:client),ports[0],pin:pin)
        #endif
    }
    func connect(){
        guard let r=reader() else{return}
        task("Checking reader",{try r.session{r.port+" • "+r.processor}}){self.status="Connected • "+$0}
    }
    func read(){
        guard let r=reader(),ask("Read one spool","Place a single spool tag flat on the reader and keep it still. No data will be written.","Read") else{return}
        task("Reading tag",{try r.session{try r.read()}}){ d in
            if let d=d { self.status="Bambu spool read successfully";self.review(d,live:true) }
            else {
                self.status="Blank Gen 2 CUID verified • No profile to save."
                let alert=NSAlert()
                alert.messageText="Blank Gen 2 CUID verified"
                alert.informativeText="All 16 sectors have default settings and the spool data blocks are empty. No reset is needed."
                alert.addButton(withTitle:"Done")
                alert.runModal()
            }
        }
    }
    func write(_ s:Scan){
        guard !conflict(s) else {status="Blocked because the catalog contains inconsistent data for this UID.";return}
        guard let r=reader(),ask("Inspect a blank Gen 2 CUID","Experimental Mac support. Remove genuine tags. Use only one expendable blank Gen 2 CUID you own. No changes before the second confirmation.","Inspect") else{return}
        let source=s.local ? local[s.uid] : (try? Catalog.record(catalog?.archive ?? Data(),s.offset))
        guard let data=source, (try? validateSpool(data))?.uid == s.uid else{status="Source unavailable.";return}
        task("Inspecting and programming tag",{
            try r.session {
                try r.write(data,confirm:{ plan in
                    DispatchQueue.main.sync {
                        let phrase="WRITE "+plan.target
                        let warning="I confirm this is my expendable blank Gen 2 CUID. All tag contents and UID will change. Interruption can ruin the tag. Keep it still until readback ends. Some AMS units can damage Block 0 on susceptible tags. Reset cannot repair it. An encrypted recovery copy will be saved first. No automatic rollback.\n\nType "+phrase+" to proceed."
                        return ask("Write to "+plan.target+"?",(s.local ? "Local copy" : "Pinned GitHub scan")+"\n"+s.material+" • "+s.color+"\n"+plan.profile.summary+"\n\n"+warning,"Write & verify",phrase:phrase)
                    }
                },backup:{try Vault().recovery($0.blank,$0.source)})
            }
        }){ _ in
            let report=CompatibilityReport(uid:s.uid,verified:data)
            self.lastWrite=report
            self.status="Write verified. Check filament suitability before printing."
            let alert=NSAlert()
            alert.messageText="RFID compatibility report"
            alert.informativeText=report.summary
            alert.addButton(withTitle:"Done")
            alert.runModal()
        }
    }
}

