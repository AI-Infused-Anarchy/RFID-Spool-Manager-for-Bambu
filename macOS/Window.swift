// SPDX-License-Identifier: GPL-3.0-only
import SwiftUI

struct Spool: View {
    let c:Color
    var body:some View {
        ZStack{
            Circle().fill(c).overlay(Circle().stroke(.gray.opacity(0.35)))
            ForEach(0..<3){i in Circle().stroke(.white.opacity(0.32),lineWidth:1.5).padding(CGFloat(i*4+4))}
            Circle().fill(Color(nsColor:.windowBackgroundColor)).scaleEffect(0.34)
        }
    }
}
struct Inspector: View {
    @ObservedObject var m:Model
    let s:Scan
    func row(_ title:String,_ value:String)->some View {
        HStack{Text(title).foregroundStyle(.secondary);Spacer();Text(value).monospacedDigit().textSelection(.enabled)}
    }
    var body:some View {
        ScrollView{
            VStack(alignment:.leading,spacing:14){
                HStack(spacing:16){
                    Spool(c:s.tint).frame(width:68,height:68)
                    VStack(alignment:.leading){
                        Text(s.color).font(.title2.bold())
                        Text(s.material).foregroundStyle(.secondary)
                        Text("#"+s.rgb).font(.system(.caption,design:.monospaced))
                    }
                    Spacer()
                    Button{m.star(s)}label:{Image(systemName:m.stars.contains(s.group) ? "star.fill":"star").foregroundStyle(.orange).font(.title2)}.buttonStyle(.plain).help("Toggle favorite")
                }
                Divider()
                if let g=m.group {
                    Picker("Scan",selection:Binding(get:{s.id},set:{m.pick=$0})){
                        ForEach(g.scans){v in Text(v.produced+"   "+v.uid).tag(v.id)}
                    }
                }
                Group{
                    row("Source",s.local ? "Local copy":"GitHub")
                    row("Profile",s.code)
                    row("UID",s.uid)
                    if m.duplicate(s) {Text(m.conflict(s) ? "Conflicting public records for this UID. Writing disabled." : "This UID occurs more than once in the catalog. Check source and color.").foregroundStyle(.orange)}
                    row("Produced",s.produced.isEmpty ? "Unknown":s.produced)
                    row("Weight",(1...10000).contains(s.weight) ? "\(s.weight) g":"Unknown")
                    row("Diameter",s.diameter>0 && s.diameter<=5 ? String(format:"%.2f mm",s.diameter):"Unknown")
                }
                VStack(alignment:.leading,spacing:10){
                    Text("Tag settings").font(.headline)
                    row("Hotend",s.temperature)
                    row("Bed",(1...180).contains(s.bed) ? "\(s.bed) °C":"Unknown")
                    row("Drying",(1...200).contains(s.dry) && (1...240).contains(s.hours) ? "\(s.dry) °C • \(s.hours) h":"Unknown")
                }.padding().background(accent.opacity(0.09),in:RoundedRectangle(cornerRadius:12))
                if let preset=s.preset {
                    Text("X1 Carbon preset").font(.headline)
                    Text(preset)
                    Text("First → other layers. Reference only.").font(.caption).foregroundStyle(.secondary)
                }
                Divider()
                Text("Tag signatures and actual filament are unverified. Writing requires an expendable blank Gen 2 CUID.").font(.callout).foregroundStyle(.secondary)
                if let issue=m.writeIssue(s) {
                    Text("Writing unavailable. "+issue).foregroundStyle(.orange)
                } else {
                    Button{m.write(s)}label:{Label("Write Tag…",systemImage:"wave.3.right").frame(maxWidth:.infinity)}.controlSize(.large).buttonStyle(.borderedProminent).disabled(m.conflict(s))
                }
            }.padding(22)
        }
    }
}
struct LibraryView:View {
    @StateObject var m=Model()
    var body:some View {
        VStack(spacing:0) {
            HStack(spacing:12){
                Image(systemName:"circle.hexagongrid.fill").font(.largeTitle).foregroundStyle(.mint)
                VStack(alignment:.leading){
                    Text("RFID Spool Manager for Bambu").font(.title3.bold())
                    Text("AI Infused Anarchy    /    Mac preview 4").font(.caption).foregroundStyle(.mint)
                }
                Spacer()
                #if LOCAL_CLIENT
                Text("Iceman included").font(.caption)
                #else
                Button("Reader setup…"){m.setup()}
                #endif
                Button("Connect"){m.connect()}
                Button("Read Tag…"){m.read()}.buttonStyle(.borderedProminent)
            }.controlSize(.large).padding(18).background(Color(red:0.04,green:0.22,blue:0.20)).environment(\.colorScheme,.dark)
            HStack(spacing:0){
                VStack(spacing:12){
                    HStack{
                        Text("Filament catalog").font(.title2.bold())
                        Spacer()
                        Button("Import…"){m.load()}
                        Button("Sync GitHub"){m.sync()}
                    }
                    TextField("Search by material, color, UID or code",text:$m.search).textFieldStyle(.roundedBorder).controlSize(.large)
                    HStack {
                        Picker("",selection:$m.scope){Text("All").tag(0);Text("Favorites").tag(1);Text("Local").tag(2)}.labelsHidden().pickerStyle(.segmented)
                        Picker("",selection:$m.material){ForEach(m.materials,id:\.self){Text($0)}}.labelsHidden().frame(width:145)
                    }
                    if m.items.isEmpty {
                        Spacer()
                        Image(systemName:"square.stack.3d.up").font(.system(size:40)).foregroundStyle(accent)
                        Text(m.scope==2 ? "Import a backup or read a tag" : m.scope==1 ? "Star a profile to save it here" : m.search.isEmpty && m.material=="All materials" ? "Sync GitHub to browse profiles" : "No matching profiles").font(.headline)
                        Text("You can browse saved profiles offline.").foregroundStyle(.secondary)
                        Spacer()
                    }else{
                        List(m.items,selection:$m.selected){item in
                            HStack(spacing:12){
                                Spool(c:item.first.tint).frame(width:37,height:37)
                                VStack(alignment:.leading){
                                    Text(item.first.color).font(.headline)
                                    Text(item.first.material).foregroundStyle(.secondary)
                                }
                                Spacer()
                                if m.stars.contains(item.first.group){Image(systemName:"star.fill").foregroundStyle(.orange)}
                                Text(item.first.local ? "Local":item.scans.count==1 ? "1 scan":"\(item.scans.count) scans").font(.caption)
                            }.padding(.vertical,5).tag(item.id)
                        }.listStyle(.inset)
                    }
                    HStack{Text(m.items.count==1 ? "1 profile":"\(m.items.count) profiles");Spacer();Link("Buy Me a Coffee ↗",destination:URL(string:"https://buymeacoffee.com/ai_infused_anarchy")!)}.font(.callout)
                }.padding(18)
                Divider()
                Group{
                    if let s=m.current{Inspector(m:m,s:s)}
                    else {VStack(spacing:16){Spool(c:accent).frame(width:96,height:96);Text("Select a filament").font(.title3.bold());Text("Inspect production details and temperature settings here.").multilineTextAlignment(.center).foregroundStyle(.secondary).frame(width:225)}}
                }.frame(width:372).frame(maxHeight:.infinity).background(Color(nsColor:.controlBackgroundColor))
            }
            Divider()
            HStack{
                if m.busy {ProgressView().controlSize(.small)}
                Text(m.status).font(.callout)
                Spacer()
                Text(m.ports.count==1 ? m.ports[0]:"USB reader").font(.caption.monospaced())
            }.padding(12)
        }.disabled(m.busy).overlay(alignment:.bottomTrailing){
            if let job=m.syncJob { Button("Cancel sync"){job.cancel()}.padding(8).background(.regularMaterial) }
        }.tint(accent).frame(minWidth:910,minHeight:600).onAppear{
            if CommandLine.arguments.contains("--ci-window-check") && ProcessInfo.processInfo.environment["GITHUB_ACTIONS"]=="true" {
                DispatchQueue.main.asyncAfter(deadline:.now()+1) {
                    if NSApplication.shared.windows.contains(where:{$0.isVisible && $0.title=="RFID Spool Manager for Bambu"}) {
                        #if LOCAL_CLIENT
                        do { try Reader.verifyBundle() } catch { fatalError("Client verification failed: \(error)") }
                        #endif
                        print("window ready")
                    }
                    NSApplication.shared.terminate(nil)
                }
            } else {m.start()}
        }
    }
}
final class Delegate:NSObject,NSApplicationDelegate {
    func applicationShouldTerminate(_ sender:NSApplication)->NSApplication.TerminateReply {
        Model.running ? .terminateCancel : .terminateNow
    }
}
@main struct SpoolApp:App {
    @NSApplicationDelegateAdaptor(Delegate.self) var delegate
    var body:some Scene {
        Window("RFID Spool Manager for Bambu",id:"library"){LibraryView()}.defaultSize(width:1080,height:740)
    }
}
