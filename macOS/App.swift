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
    private var all = [Item]()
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
        for s in scans {names[s.code+s.rgb]=s}
        for data in local.values {
            if let raw=try? Scan(data) {
                let label=names[raw.code+raw.rgb]
                var s=(try? Scan(data,material:label?.material,color:label?.color)) ?? raw
                s.local=true; scans.append(s)
            }
        }
        all=Dictionary(grouping:scans,by:{($0.local ? "L/":"G/")+$0.group}).map { key,list in
            Item(id:key,scans:list.sorted{($0.produced,$0.id)>($1.produced,$1.id)})
        }.sorted{ $0.first.group.localizedStandardCompare($1.first.group) == .orderedAscending }
        materials=["All materials"]+Set(scans.map{$0.material}).sorted()
        filter()
    }
    func filter(){
        let term=search.trimmingCharacters(in:.whitespacesAndNewlines).lowercased()
        items=all.filter{ row in
            let s=row.first
            guard (scope==0 || (scope==1 && stars.contains(s.group)) || (scope==2 && s.local)),
                  material=="All materials" || material==s.material else {return false}
            return term.isEmpty || s.group.lowercased().contains(term) || row.scans.contains {
                ($0.uid+" "+$0.code+" #"+$0.rgb+" "+$0.material+" "+$0.color).lowercased().contains(term)
            }
        }
        if group==nil {selected=items.first?.id}
        if !term.isEmpty { pick=group?.scans.first{$0.uid.lowercased()==term}?.id }
    }
    func star(_ s:Scan){
        if !stars.insert(s.group).inserted {stars.remove(s.group)}
        UserDefaults.standard.set(Array(stars),forKey:"favoriteProfiles");filter()
    }
    func start(){
        task("Loading library",{
            var saved=[String:Data]()
            let folder=root.appendingPathComponent("Library")
            var unreadable=0
            if fm.fileExists(atPath:folder.path) {
                let v=try Vault()
                let files=try fm.contentsOfDirectory(at:folder,includingPropertiesForKeys:nil)
                for f in files.prefix(10000) where f.pathExtension=="spool" {
                    if let d=try? v.open(f,size:1024),let s=try? validateSpool(d),f.lastPathComponent==s.uid+".spool" {saved[s.uid]=d}
                    else {unreadable+=1}
                }
            }
            return (saved,try? Catalog(bounded(cache,53095954)),unreadable)
        }){ value in
            self.local=value.0; self.catalog=value.1; self.refresh()
            self.status=value.1==nil ? "Sync GitHub to load profiles, or open a local backup." : "Loaded verified catalog from this Mac."
            if value.2>0 {self.status+=" \(value.2) saved scans unavailable."}
        }
    }
    func sync(){
        guard !busy else{return}
        busy=true;status="Downloading pinned GitHub catalog • 53 MB"
        Task {
            do {
                let (file,response)=try await URLSession.shared.download(from:Catalog.url)
                defer{try? fm.removeItem(at:file)}
                try require((response as? HTTPURLResponse)?.statusCode==200 && response.url?.host=="codeload.github.com","Catalog download failed.")
                let parsed=try await Task.detached {
                    let data=try bounded(file,53095954)
                    let c=try Catalog(data)
                    try makeFolder(root)
                    try data.write(to:cache,options:.atomic)
                    return c
                }.value
                await MainActor.run {catalog=parsed;refresh();busy=false;status="\(parsed.scans.count) public scans • Pinned revision d2778110"}
            } catch {await MainActor.run {busy=false;status="Could not verify the catalog. Previous data unchanged."}}
        }
    }
    func review(_ data:Data) {
        guard let s=try? validateSpool(data) else {status="Incomplete or incompatible spool backup.";return}
        let message=s.summary+"\n\nDisplay metadata only. Tag signature unverified. Saving encrypts a local copy using your Mac’s Keychain."
        guard ask("Review spool",message,"Save to library") else {status="Review closed. Nothing saved.";return}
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
        },review)
    }
    func setup(){
        let panel=NSOpenPanel();panel.message="Choose the trusted Iceman proxmark3 executable. Use ⇧⌘G to enter its path."
        if panel.runModal() == .OK,let u=panel.url, u.lastPathComponent=="proxmark3" {
            client=u.path;UserDefaults.standard.set(client,forKey:"client")
        }
        ports=Reader.ports()
    }
    func reader() -> Reader? {
        ports=Reader.ports()
        guard !client.isEmpty else{status="Choose the trusted Iceman executable in Reader setup.";return nil}
        guard ports.count==1 else{status="Connect one USB Proxmark3 Easy. Disconnect other USB modems.";return nil}
        return Reader(URL(fileURLWithPath:client),ports[0])
    }
    func connect(){
        guard let r=reader() else{return}
        task("Checking reader",{try r.session{r.port}}){self.status="Connected • "+$0}
    }
    func read(){
        guard let r=reader(),ask("Read one spool","Place a single spool tag flat on the reader and keep it still. No data will be written.","Read") else{return}
        task("Reading tag",{try r.session{try r.read()}}){ d in
            if let d=d { self.status="Scan complete";self.review(d) }
            else {self.status="Blank Gen 2 CUID verified • No profile to save."}
        }
    }
    func write(_ s:Scan){
        guard let r=reader(),ask("Inspect a blank Gen 2 CUID","Experimental Mac support. Remove genuine tags. Use only one expendable blank Gen 2 CUID you own. No changes before the second confirmation.","Inspect") else{return}
        let source=s.local ? local[s.uid] : (try? Catalog.record(catalog?.archive ?? Data(),s.offset))
        guard let data=source else{status="Source unavailable.";return}
        task("Inspecting and programming tag",{
            try r.session {
                try r.write(data,confirm:{ plan in
                    DispatchQueue.main.sync {
                        let phrase="WRITE "+plan.target
                        let warning="I confirm this is my expendable blank Gen 2 CUID. All tag contents and UID will change. Interruption can ruin the tag. Keep it still until readback ends. An encrypted recovery copy will be saved first. No automatic rollback.\n\nType "+phrase+" to proceed."
                        return ask("Write to "+plan.target+"?",s.material+" • "+s.color+"\n"+plan.profile.summary+"\n\n"+warning,"Write & verify",phrase:phrase)
                    }
                },backup:{try Vault().recovery($0.blank,$0.source)})
            }
        }){ _ in self.status="Verified UID, data, permissions and sector authentication. Check filament suitability before printing." }
    }
}

