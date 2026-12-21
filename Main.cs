// Copyright (C) 2026 AI Infused Anarchy
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Threading.Tasks;
using Microsoft.Win32;

partial class MainApp {
    Window window;
    ListBox rows;
    TextBox query;
    ComboBox materials,colors;
    List<Profile> items=Catalog.Demo();
    string cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BambuSpoolManager","metadata.cache");
    T Find<T>(string name){ return (T)window.FindName(name); }
    const string CoffeeUrl="https://buymeacoffee.com/ai_infused_anarchy";
    Action<string> openLink=url=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url){UseShellExecute=true});
    void SupportProject(object sender,RoutedEventArgs args){
        try{openLink(CoffeeUrl);}
        catch(Exception){MessageBox.Show(window,"Could not open your browser. Visit "+CoffeeUrl,"Buy Me a Coffee",MessageBoxButton.OK,MessageBoxImage.Information);}
    }
    void AboutProject(object sender,RoutedEventArgs args){
        var version=System.Diagnostics.FileVersionInfo.GetVersionInfo(System.Reflection.Assembly.GetExecutingAssembly().Location).ProductVersion;
        MessageBox.Show(window,"RFID Spool Manager for Bambu  "+version+"\n\n© 2026 AI Infused Anarchy\nGNU GPL version 3 only • No warranty. See LICENSE.\n\nAn independent project for managing filament spool tags. Unaffiliated with Bambu Lab.\n\nThank you for using RFID Spool Manager for Bambu! Optional contributions help fund testing hardware and continued development. All features are available without a contribution.","About RFID Spool Manager for Bambu",MessageBoxButton.OK,MessageBoxImage.Information);
    }
    void Status(string message){Find<TextBlock>("Status").Text=message;}
    void Reload(){
        RefreshStars();
        localOnly.Content="Local library ("+items.Count(p=>p.Origin=="Local")+")";
        materials.ItemsSource=new[]{"All materials"}.Concat(items.Select(x=>x.Material).Distinct().OrderBy(x=>x));
        colors.ItemsSource=new[]{"All colors"}.Concat(items.Select(x=>x.Color).Distinct().OrderBy(x=>x));
        materials.SelectedIndex=colors.SelectedIndex=0;
        query.Clear(); Filter();
    }
    ComboBox scans;
    CheckBox onlyStars;
    string favorites;
    Library localLibrary;
    CheckBox localOnly;
    HashSet<string> stars=new HashSet<string>();
    Profile Current {get{return scans.SelectedItem as Profile;}}
    void RefreshStars(){
        foreach(var p in items){
            p.Star=stars.Contains(p.Identity);
            p.ProfileStar=stars.Contains(p.ProfileKey);
        }
    }
    void Filter(bool keepScan=false){
        var previous=Current;
        Find<TextBlock>("Hint").Visibility=query.Text.Length==0?Visibility.Visible:Visibility.Hidden;
        var list=items.Where(x=>(localOnly.IsChecked!=true || x.Origin=="Local") && x.Matches(query.Text.Trim()) && (onlyStars.IsChecked!=true || x.Star || x.ProfileStar) &&
            (materials.SelectedIndex<=0 || x.Material==(string)materials.SelectedItem) &&
            (colors.SelectedIndex<=0 || x.Color==(string)colors.SelectedItem)).ToList();
        var groups=list.GroupBy(x=>new{x.Origin,x.Material,x.Color}).Select(g=>new ScanGroup{Scans=Swatches.Newest(g).ToList()}).ToList();
        rows.ItemsSource=groups;
        rows.SelectedItem=groups.FirstOrDefault(g=>g.Scans.Contains(previous))??groups.FirstOrDefault();
        if(keepScan && previous!=null && scans.Items.Contains(previous)) scans.SelectedItem=previous;
        int duplicates=items.GroupBy(x=>x.UID).Count(g=>g.Count()>1);
        Find<TextBlock>("Count").Text=(list.Count==0?"No matches. Clear search or change filters.":groups.Count+(groups.Count==1?" profile":" profiles"))+
            (duplicates>0?"     •     Warning — "+duplicates+" duplicate UIDs":"");
    }
    void ShowScan(){
        var p=Current;
        var details=Find<StackPanel>("Details");
        details.DataContext=p;
        details.Visibility=p==null?Visibility.Hidden:Visibility.Visible;
        if(p==null)return;
        Find<StackPanel>("TagExtras").Visibility=p.DisplaySample==null?Visibility.Collapsed:Visibility.Visible;
        Find<Expander>("TechnicalPanel").Visibility=p.DisplaySample!=null&&p.DisplaySample.Tag.Extended?Visibility.Visible:Visibility.Collapsed;
        Find<Button>("FavoriteProfile").Content=p.ProfileStar?"★ Profile saved":"☆ Favorite profile";
        int dated=scans.Items.Cast<Profile>().Count(x=>x.Tag!=null&&x.Tag.Produced.HasValue);
        Find<TextBlock>("ScanLabel").Text=p.Origin+"   ·   "+dated+" of "+scans.Items.Count+" dated";
        Find<TextBlock>("Latest").Text=p.Tag!=null && p.Tag.Produced.HasValue && p==p.Example?"Latest known production date":"";
        Find<Button>("Favorite").Content=p.Star?"★ Saved scan":"☆ Save scan";
        Find<Button>("LoadScan").ToolTip=p.BinaryOnly?"Read a 1 KB public binary scan in memory. Only display fields are saved.":"Load public JSON scan details.";
        Find<Button>("LoadScan").Visibility=p.PublicPath!=null && (p.Tag==null||!p.Tag.Extended)?Visibility.Visible:Visibility.Collapsed;
        Find<TextBlock>("Metadata").Text=(p.Tag==null?"Catalog    ":"Tag profile    ")+p.Code+"\nRGB    "+p.Hex+"\n"+
            (p.Tag!=null?p.Tag.Details:p.PublicPath!=null?"Load this scan for production date, weight and tag temperatures.":"Sample data");
    }
    void Toggle(object sender,RoutedEventArgs ev){
        var p=Current;
        if(p==null)return;
        var next=new HashSet<string>(stars);
        string key=object.ReferenceEquals(sender,Find<Button>("FavoriteProfile"))?p.ProfileKey:p.Identity;
        if(!next.Add(key)) next.Remove(key);
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(favorites));
            string temp=favorites+Guid.NewGuid().ToString("N");
            File.WriteAllLines(temp,next);
            if(File.Exists(favorites))File.Replace(temp,favorites,null);else File.Move(temp,favorites);
            bool expanded=Find<Expander>("Advanced").IsExpanded;
            stars=next;
            RefreshStars();
            Filter(true);
            if(Current==p)Find<Expander>("Advanced").IsExpanded=expanded;
        }catch{Status("Could not save favorites. Check local storage.");}
    }
    Swatches swatches;
    bool cancelSync, syncing;
    async void LoadScan(object sender,RoutedEventArgs ev){
        var p=Current;
        if(p==null)return;
        var button=(Button)sender;
        button.IsEnabled=false;
        Find<Button>("Sync").IsEnabled=false;
        Find<Button>("ReadTag").IsEnabled=false;
        try{
            var b=await Task.Run(()=>Catalog.PublicMetadata(p));
            swatches.Remember(p,b);
            Swatches.Link(items);
            swatches.Save();
            Filter(true);
            Find<Expander>("Advanced").IsExpanded=true;
            Status("Loaded public tag metadata for "+p.UID+" • Available offline");
        }catch(Catalog.DownloadFailure ex){Status(ex.Message);}
        catch{Status("Could not validate this public scan. Check connectivity or scan format.");}
        finally{button.IsEnabled=true;Find<Button>("Sync").IsEnabled=true;Find<Button>("ReadTag").IsEnabled=readerJob==null;}
    }
    async void Sync(object sender,RoutedEventArgs ev){
        var button=(Button)sender;
        if(syncing){cancelSync=true;button.IsEnabled=false;Status("Stopping after current requests…");return;}
        syncing=true;cancelSync=false;
        Find<Button>("ReadTag").IsEnabled=false;
        button.Content="Cancel sync";
        Find<Button>("LoadScan").IsEnabled=false;
        Status("Fetching GitHub metadata…");
        try{
            var remote=await Task.Run(()=>Catalog.Read(cache,true));
            if(cancelSync){Status("Sync canceled.");return;}
            swatches=new Swatches(cache);
            swatches.Restore(remote);
            items=remote.Concat(items.Where(x=>x.Origin=="Local")).ToList();
            Reload();
            await swatches.Fill(remote,s=>{
                Status(s);
                bool expanded=Find<Expander>("Advanced").IsExpanded;
                Filter();
                Find<Expander>("Advanced").IsExpanded=expanded;
            },()=>cancelSync,true);
            Status((cancelSync?"Sync stopped    ·    ":"")+Swatches.Summary(remote)+swatches.DownloadSummary);
        }catch(Catalog.DownloadFailure ex){Status("Sync incomplete. "+ex.Message);}
        catch{Status("Sync incomplete. Check connectivity and local storage.");}
        finally{syncing=false;Find<Button>("ReadTag").IsEnabled=readerJob==null;button.Content="Sync GitHub";button.IsEnabled=true;Find<Button>("LoadScan").IsEnabled=true;}
    }
    Window Review(Profile p,SpoolRead read=null,string history=null){
        bool live=read!=null;
        bool duplicate=live && localLibrary.Contains(p.UID);
        var dialog=new Window{Owner=window.IsVisible?window:null,Title=live?"Bambu spool read successfully — Review scan":"Review local backup",Width=510,Height=Math.Min(780,SystemParameters.WorkArea.Height-50),
            WindowStartupLocation=WindowStartupLocation.CenterOwner,MinWidth=390,MinHeight=380};
        var body=new DockPanel{Margin=new Thickness(22)};
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var add=new Button{Content=live?"Save to local library":"Add to session",IsEnabled=!duplicate,Background=System.Windows.Media.Brushes.Honeydew,Padding=new Thickness(14,8,14,8),Margin=new Thickness(10,0,0,0)};
        add.Click+=delegate{
            if(live){
                try{localLibrary.Save(read);}
                catch{MessageBox.Show(dialog,"Could not save. Check storage or an existing entry for this UID. No existing record was replaced.","Local library");return;}
            }
            dialog.DialogResult=true;
        };
        footer.Children.Add(new Button{Content="Cancel",IsCancel=true,Padding=new Thickness(14,8,14,8)});
        footer.Children.Add(add); DockPanel.SetDock(footer,Dock.Bottom);body.Children.Add(footer);
        var info=new StackPanel();
        info.Children.Add(new TextBlock{Text=p.Material+"  /  "+p.Color,FontSize=21,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
        info.Children.Add(new Border{Height=12,CornerRadius=new CornerRadius(5),Background=(System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(p.Hex),Margin=new Thickness(0,10,0,10)});
        if(history!=null)info.Children.Add(Copy(history));
        if(duplicate)info.Children.Add(new TextBlock{Text="Already in your library. The saved backup is protected. This does not indicate a tag failure.",Foreground=System.Windows.Media.Brushes.DarkRed,TextWrapping=TextWrapping.Wrap});
        info.Children.Add(new TextBlock{Text=(live?"Proxmark3  /  "+read.Port+"  ·  64 blocks  ·  Read only":"Read-only backup")+"\nSignature unverified   ·   "+(p.Color==p.Hex?"No unique catalog color match.":"Display name inferred from catalog.")+
            "\n\n"+p.Preview+"\n\n"+p.Specs+"\n\n"+p.Technical+(live?"\n\nSave stores the scan and keys encrypted for this Windows account. Cancel discards this scan.":"\n\nNo hardware access. Metadata lasts until exit."),LineHeight=21,TextWrapping=TextWrapping.Wrap});
        body.Children.Add(new ScrollViewer{Content=info,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,0,14)});
        dialog.Content=body;
        return dialog;
    }
    void Import(object sender,RoutedEventArgs ev){
        var dialog=new OpenFileDialog{InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Filter="Spool dump|hf-mf-????????-dump.bin",DereferenceLinks=false};
        if(dialog.ShowDialog(window)!=true)return;
        try{
            var p=Catalog.Import(dialog.FileName,items);
            if(Review(p).ShowDialog()!=true)return;
            if(items.Any(x=>x.Origin=="Local" && x.UID==p.UID)){Status("UID already in the local library. Existing record retained.");return;}
            SelectLocal(p);
            Status("Local metadata only • Session only • Tag authenticity and key data unverified");
        }catch{Status("Backup rejected. Choose a readable 1 KB spool dump with matching filename and supported metadata.");}
    }
    void SelectLocal(Profile p){
        items.RemoveAll(x=>x.Origin=="Local" && x.UID==p.UID);
        items.Insert(0,p);
        onlyStars.IsChecked=false;
        localOnly.IsChecked=true;
        Reload();
        query.Text=p.UID;
        scans.SelectedItem=p;
    }
    const string ScanBuild="Windows Beta 14";
    static string AppVersion {get{return System.Diagnostics.FileVersionInfo.GetVersionInfo(System.Reflection.Assembly.GetExecutingAssembly().Location).ProductVersion;}}
    void ScanError(string message){
        string title=message.StartsWith("No tag detected",StringComparison.Ordinal)?"No tag detected":
            message.StartsWith("Unstable tag communication",StringComparison.Ordinal)?"Unstable tag communication":
            message.StartsWith("Unsupported tag",StringComparison.Ordinal)?"Unsupported tag":"Scan stopped";
        var state=Find<TextBlock>("ReaderState");
        state.Text=title;
        state.ToolTip=message;
        Status(message);
        MessageBox.Show(window,message,ScanBuild+" — "+title,MessageBoxButton.OK,MessageBoxImage.Warning);
    }
    async void ReadTag(object sender,RoutedEventArgs ev){
        if(readerJob!=null){readerJob.Cancel();return;}
        var button=Find<Button>("ReadTag");
        var state=Find<TextBlock>("ReaderState");
        var job=new System.Threading.CancellationTokenSource();
        readerJob=job;
        button.Content="Cancel";
        state.ToolTip=null;
        state.Text="Checking reader…";
        Find<Button>("ConnectReader").IsEnabled=false;
        Find<Button>("Sync").IsEnabled=false;
        Find<Button>("Import").IsEnabled=false;
        Find<Button>("LoadScan").IsEnabled=false;
        var snapshot=items.ToList();
        var progress=new Progress<string>(message=>{if(readerJob==job)state.Text=message;});
        try{
            using(var read=await Task.Run(()=>Reader.Scan(job.Token,snapshot,progress))){
                job.Token.ThrowIfCancellationRequested();
                state.Text=read.Port+"  ·  Spool read";
                state.Text="Comparing local and imported history…";
                string history=await Task.Run(()=>HistoryMessage(read,snapshot));
                job.Token.ThrowIfCancellationRequested();
                if(Review(read.Profile,read,history).ShowDialog()==true){
                    SelectLocal(read.Profile);
                    Status("Saved to your encrypted local library. USB port released.");
                }else Status("Review closed. No new record saved.");
            }
        }catch(OperationCanceledException){state.Text="Scan canceled";Status("Nothing saved.");}
        catch(Reader.BlankDetected){
            state.Text="Blank Gen 2 CUID";
            Status("Blank tag verified. No spool profile to save.");
            MessageBox.Show(window,"Blank Gen 2 CUID verified. All 16 sectors have default settings and all spool data blocks are empty.\n\nSelect a profile and use Write Tag in blank mode. No reset is needed.","Read Tag — blank tag",MessageBoxButton.OK,MessageBoxImage.Information);
        }
        catch(Reader.Failure ex){ScanError(ex.Message);}
        catch(InvalidDataException){ScanError("Incomplete or unsupported Bambu spool. No record saved.");}
        catch{ScanError("Check reader access and temporary storage. No tag data was written.");}
        finally{
            button.Content="Read Tag";
            Find<Button>("ConnectReader").IsEnabled=true;
            Find<Button>("Sync").IsEnabled=true;
            Find<Button>("Import").IsEnabled=true;
            Find<Button>("LoadScan").IsEnabled=true;
            readerJob=null;job.Dispose();
        }
    }
    System.Threading.CancellationTokenSource readerJob;
    async void CheckReader(object sender,RoutedEventArgs ev){
        await RunReaderCheck();
    }
    async System.Threading.Tasks.Task RunReaderCheck(){
        if(readerJob!=null){readerJob.Cancel();return;}
        var button=Find<Button>("ConnectReader");
        var state=Find<TextBlock>("ReaderState");
        var job=new System.Threading.CancellationTokenSource();
        readerJob=job;
        button.Content="Cancel";
        Find<Button>("ReadTag").IsEnabled=false;
        state.ToolTip=null;
        state.Text="Checking USB…";
        try{
            string identity=await Task.Run(()=>Reader.Connect(job.Token));
            state.Text="●  Verified";
            state.ToolTip=identity+" · PM3 GENERIC\nClient, bootrom and OS    "+Reader.Version+"\nRead-only check complete. Port released.";
            Status("Proxmark3   /   "+identity+"   ·   Client and firmware match   ·   USB port released");
        }catch(OperationCanceledException){state.Text="Check canceled";}
        catch(Reader.Failure ex){state.Text="Check failed";state.ToolTip=ex.Message;Status(ex.Message);}
        catch{state.Text="Reader unavailable";Status("Check Windows USB access and the installed Iceman client.");}
        finally{
            lastReaderCheck=DateTime.Now.ToString("g")+"   •   "+state.Text+"\n"+(state.ToolTip??"USB connection not verified.");
            Find<Button>("ReadTag").IsEnabled=!syncing;button.Content="Check reader";readerJob=null;job.Dispose();
        }
    }
    void Start(bool test){
        using(var stream=typeof(MainApp).Assembly.GetManifestResourceStream("Main.xaml"))
            window=(Window)XamlReader.Load(stream);
        window.Title+="  •  "+ScanBuild;
        using(var icon=typeof(MainApp).Assembly.GetManifestResourceStream("spool.ico")){
            var images=new System.Windows.Media.Imaging.IconBitmapDecoder(icon,System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            window.Icon=images.Frames.Last();
        }
        Find<Button>("ConnectReader").Click+=CheckReader;
        Find<Button>("ReadTag").Click+=ReadTag;
        Find<Button>("WriteTag").Click+=WriteTag;
        Find<Button>("ResetTag").Click+=WriteTag;
        Find<Button>("Coffee").Click+=SupportProject;
        Find<Button>("AboutApp").Click+=AboutProject;
        Find<Button>("History").Click+=ShowHistory;
        Find<Button>("TransferData").Click+=ShowTransfer;
        Find<Button>("SetupReader").Click+=SetupReader;
        localOnly=Find<CheckBox>("LocalOnly");
        localOnly.Click+=delegate{query.Clear();materials.SelectedIndex=colors.SelectedIndex=0;onlyStars.IsChecked=false;Filter();};
        localLibrary=new Library(Path.Combine(Path.GetDirectoryName(cache),"Library"));
        window.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
            if(readerJob!=null){e.Cancel=true;if(programming){Status("Wait for write verification before closing.");return;}readerJob.Cancel();Status("Canceling reader check. Close again after it stops.");}
        };
        if(!test)window.Closing+=BackupOnClose;
        rows=Find<ListBox>("Rows"); query=Find<TextBox>("Query");
        materials=Find<ComboBox>("Materials"); colors=Find<ComboBox>("Colors");
        scans=Find<ComboBox>("Scans"); onlyStars=Find<CheckBox>("OnlyStars");
        favorites=test?Path.GetFullPath("out/"+Guid.NewGuid()+".txt"):Path.Combine(Path.GetDirectoryName(cache),"favorites.txt");
        try{if(File.Exists(favorites)&&new FileInfo(favorites).Length<1000000)stars=new HashSet<string>(File.ReadAllLines(favorites));}
        catch{Status("Could not read favorites.");Find<Button>("Favorite").IsEnabled=Find<Button>("FavoriteProfile").IsEnabled=false;}
        onlyStars.Click+=delegate{Filter();};
        Find<Button>("Favorite").Click+=Toggle;
        Find<Button>("FavoriteProfile").Click+=Toggle;
        Find<Button>("LoadScan").Click+=LoadScan;
        scans.SelectionChanged+=delegate{ShowScan();};
        rows.SelectionChanged+=delegate{
            var group=rows.SelectedItem as ScanGroup;
            Find<Expander>("Advanced").IsExpanded=group!=null && group.Scans.Any(x=>x.UID.Equals(query.Text.Trim(),StringComparison.OrdinalIgnoreCase));
            scans.Margin=new Thickness(0);
            scans.ItemsSource=group==null?null:group.Scans;
            scans.SelectedIndex=group==null?-1:0;
            ShowScan();
        };        query.TextChanged+=delegate{Filter();};
        colors.SelectionChanged+=delegate{Filter();}; materials.SelectionChanged+=delegate{Filter();};
        Find<Button>("Sync").Click+=Sync; Find<Button>("Import").Click+=Import;
        Status("Sample profiles    /    Import a local dump or sync public metadata to get started");
        if(!test && File.Exists(cache)){
            try{items=Catalog.Read(cache,false); swatches=new Swatches(cache); swatches.Restore(items); Status(Swatches.Summary(items));}
            catch{Status("Unreadable cache • Showing samples");}
        }
        if(!test){
            try{int failed=localLibrary.Load(items);if(failed>0)Status(failed+" local records could not be opened.");}
            catch{Status("Local library unavailable. Check folder access.");}
        }
        Reload();
#if !PORTABLE
        if(test){
            string opened=null;
            openLink=url=>opened=url;
            Find<Button>("Coffee").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(opened=="https://buymeacoffee.com/ai_infused_anarchy");
            TestWriteWindow();
            TestDiagnostics();
            TestTransfer();
            var previewItem=new Profile("PLA Wood","Black Walnut","DEAD0002","GFA16 A16-K0","#4F3F24","Local"){Tag=TagFields.Decode(new byte[1024])};
            var review=Review(previewItem);
            Check(review.Content is DockPanel && review.Title=="Review local backup");
            review.Close();
            SelectLocal(previewItem);
            Check(localOnly.IsChecked==true && Current==previewItem && rows.Items.Count==1);
            items.Remove(previewItem);localOnly.IsChecked=false;Reload();
            query.Text="dead0002"; Check(rows.Items.Count==1);
            query.Text="A00-G1"; Check(rows.Items.Count==1);
            query.Clear(); materials.SelectedItem="PLA Basic"; Check(rows.Items.Count==2);
            colors.SelectedItem="Lavender"; Check(rows.Items.Count==0);
            items.Add(new Profile("PLA Basic","Bambu Green","DEAD0009","DEMO09","#00AE42","Sample"));
            Reload();Check(rows.Items.Count==6 && scans.Items.Count==2);
            scans.SelectedIndex=1; Toggle(null,null);
            Check(Current.UID=="DEAD0009" && File.ReadAllLines(favorites).Single()=="Sample-DEAD0009");
            onlyStars.IsChecked=true; Filter();Check(rows.Items.Count==1 && scans.Items.Count==1);
            Toggle(null,null);Check(rows.Items.Count==0 && File.ReadAllLines(favorites).Length==0);
            File.Delete(favorites);
            return;
        }
#endif
        new Application().Run(window);
    }
#if PORTABLE
    [STAThread] static int Main(){
        try{new MainApp().Start(false);return 0;}
        catch{MessageBox.Show("Unable to start. Check Windows .NET Framework and local data access.","RFID Spool Manager for Bambu");return 1;}
    }
#else
    static void Check(bool ok,[System.Runtime.CompilerServices.CallerLineNumber]int line=0){if(!ok)throw new Exception("Assertion failed on line "+line);}
    [STAThread] static int Main(string[] args){
        try{
            if(args.Contains("--sync-test")){
                string file=Path.GetFullPath("out/test.cache");
                var data=Catalog.Read(file,true);
                Check(data.Count==Catalog.Read(file,false).Count);
                File.WriteAllText("out/sync.txt",data.Count+" profiles, "+data.Count(x=>x.Code!="Unknown")+" mapped");
                return 0;
            }
            bool test=args.Contains("--test");
            if(test){
                Reader.Test();
                Reader.TestWrite();
                var b=new byte[1024]; b[0]=17;
                foreach(var kv in new Dictionary<int,string>{{16,"A00-G1"},{24,"GFA00"},{32,"PLA Basic"}})
                    System.Text.Encoding.ASCII.GetBytes(kv.Value).CopyTo(b,kv.Key);
                System.Text.Encoding.ASCII.GetBytes("2025_12_01_10_30").CopyTo(b,192);
                b[84]=232;b[85]=3;b[106]=240;b[104]=24;b[105]=1;b[102]=90;
                BitConverter.GetBytes(1.75f).CopyTo(b,88);
                BitConverter.GetBytes(0.4f).CopyTo(b,140);
                BitConverter.GetBytes((ushort)6625).CopyTo(b,164);
                b[96]=65;b[98]=8;b[256]=2;b[258]=2;
                b[260]=255;b[261]=51;b[262]=34;b[263]=17;
                var blocks=Enumerable.Range(0,64).ToDictionary(i=>i.ToString(),i=>BitConverter.ToString(b,i*16,16).Replace("-",""));
                string json=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new {blocks});
                var tag=TagFields.Decode(Catalog.Metadata(json,"11000000"));
                Check(tag.Summary.Contains("2025-12-01") && tag.Summary.Contains("1000 g") && tag.Details.Contains("240–280"));
                Check(tag.Technical.Contains("66.25 mm") && tag.Specs.Contains("1.75 mm") && tag.Specs.Contains("65 °C") && tag.Specs.Contains("#112233FF"));
                Check(tag.Technical.Contains("0.4 mm") && tag.Details.Contains("10:30"));
                try{Catalog.Metadata(json,"22000000");Check(false);}catch(InvalidDataException){}
                var dir=Directory.CreateDirectory("out/"+Guid.NewGuid()).FullName;
                Reader.TestScan(dir,b,scan=>{
                    var app=new MainApp{window=new Window(),localLibrary=new Library(dir)};
                    var dialog=app.Review(scan.Profile,scan);
                    Check(dialog.Title=="Bambu spool read successfully — Review scan" && !app.localLibrary.Contains(scan.Profile.UID));
                    dialog.Close();
                });
                var path=Path.Combine(dir,"hf-mf-11000000-dump.bin");
                File.WriteAllBytes(path,b);
                Check(Catalog.Import(path).Code=="GFA00 A00-G1" && File.ReadAllBytes(path).SequenceEqual(b));
                var wood=(byte[])b.Clone();
                Array.Clear(wood,35,13);
                System.Text.Encoding.ASCII.GetBytes("A16-K0").CopyTo(wood,16);
                System.Text.Encoding.ASCII.GetBytes("GFA16").CopyTo(wood,24);
                System.Text.Encoding.ASCII.GetBytes("PLA Wood").CopyTo(wood,64);
                wood[80]=79;wood[81]=63;wood[82]=36;
                File.WriteAllBytes(path,wood);
                var walnut=Catalog.Import(path,Catalog.Demo());
                Check(walnut.Material=="PLA Wood" && walnut.Color=="Black Walnut" && walnut.Hex=="#4F3F24");
                Check(Catalog.Import(path).Material=="PLA Wood" && Catalog.Import(path).Color=="#4F3F24");
                if(File.Exists("out/test.cache")){
                    var lib=Catalog.Read("out/test.cache",false);
                    Check(Catalog.Import(path,lib).Color=="Black Walnut" && File.ReadAllBytes(path).SequenceEqual(wood));
                }
                foreach(var bad in new[]{new byte[1024],new byte[12],new byte[1025]}){
                    File.WriteAllBytes(path,bad);
                    try{Catalog.Import(path);Check(false);}catch(InvalidDataException){}
                }
                var store=new Swatches(path);
                var first=new Profile("PLA Basic","Green","11000000","Demo","Unknown","GitHub"){PublicPath="one"};
                var second=new Profile("PLA Basic","Green","22000000","Demo","Unknown","GitHub"){PublicPath="two"};
                b[81]=174;b[82]=66;
                store.Remember(first,b);store.Save();
                first.Tag=null;first.Hex="Unknown";
                new Swatches(path).Restore(new List<Profile>{first,second});
                Check(first.Tag!=null && second.Tag==null && second.Paint=="#00AE42" && second.Preview.Contains(first.UID) && second.Specs.Contains("#112233FF") && second.Technical.Contains("0.4 mm"));
                var unknown=new Profile("PLA Basic","Green","00000000","Demo","Unknown","GitHub"){PublicPath="third"};
                second.Tag=new TagFields{Produced=new DateTime(2025,12,1,10,31,0),Extended=true};
                first.Star=true;
                var sequence=new List<Profile>{unknown,first,second};
                Swatches.Link(sequence);
                Check(first.Example==second && Swatches.Newest(sequence).SequenceEqual(new[]{second,first,unknown}));
                File.Delete(Path.Combine(dir,"colors-"+Catalog.Revision+".txt"));
                File.Delete(path);Directory.Delete(dir);
            }
            new MainApp().Start(test);
            return 0;
        }catch(Exception e){
            if(args.Length>0)File.WriteAllText("out/error.txt",e.ToString());
            else MessageBox.Show("Unable to start the catalog. Check Windows .NET Framework availability.");
            return 1;
        }
    }
#endif
}



