// Copyright (C) 2026 AI Infused Anarchy
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading;
using System.Threading.Tasks;

partial class MainApp {
    static string StopReason(Exception ex,string stage,bool confirmed){
        string reason=ex is Catalog.DownloadFailure?"Public scan download failed. "+ex.Message:
            ex is Reader.Failure?ex.Message:
            ex is InvalidDataException?"Unsupported or inconsistent spool data.":
            ex is UnauthorizedAccessException?"Windows denied file access.":
            ex is IOException?"File operation failed. Check storage space and folder access.":
            "Could not complete source, reader or storage checks.";
        return stage+"\n\n"+reason+"\n\n"+(confirmed?
            "Confirmation was accepted. Completion is unverified. Keep the tag separate and preserve any recovery files.":
            "Stopped before confirmation. This attempt did not write to the tag.");
    }
#if !PORTABLE
    void TestDiagnostics(){
        var panel=ReaderPanel(true);
        panel.Measure(new Size(590,560));
        panel.Arrange(new Rect(0,0,590,560));
        Check(panel.Content is DockPanel && panel.Title=="Reader setup");
        panel.Close();
        foreach(int code in new[]{403,404,429,503,302}){
            var failure=new Catalog.DownloadFailure(Catalog.NetworkReason(System.Net.WebExceptionStatus.ProtocolError,code),code);
            string report=StopReason(failure,"Public source",false);
            Check(report.Contains("HTTP "+code)&&report.Contains("did not write")&&failure.Code==code);
        }
        Check(Catalog.NetworkReason(System.Net.WebExceptionStatus.Timeout,0).Contains("timed out"));
        Check(Catalog.NetworkReason(System.Net.WebExceptionStatus.NameResolutionFailure,0).Contains("DNS"));
        Check(Catalog.NetworkReason(System.Net.WebExceptionStatus.TrustFailure,0).Contains("Certificate"));
        Check(StopReason(new IOException("private"),"Verification",true).Contains("unverified"));
        Check(!StopReason(new IOException("private"),"Verification",true).Contains("private"));
    }
#endif
    internal static string VerifiedReport(string uid,bool reuse){
        return "Programming verified   /   UID "+uid+" matched\n"+
            "64 blocks (1,024 bytes) read back\n"+
            "Data and Block 0 matched. Key bytes excluded.\n"+
            "Authentication passed in all 16 sectors.\n"+
            "Stored access settings matched in all 16 sectors.\n\n"+
            "Block 0 write protection   /   Untested\n"+
            "Reprogramming   /   "+(reuse?"This rewrite passed. Future reuse unknown.":"Untested on this blank tag.")+"\n"+
            "AMS 1 / AMS 2   /   Recognition unknown\n\n"+
            "Some tags can become unreadable in an AMS. Reset cannot repair Block 0. If testing, use Read Tag afterward and check the history match for this write.";
    }
    static TextBlock Copy(string text,double size=14){
        return new TextBlock{Text=text,FontSize=size,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,6),LineHeight=size+6};
    }
    static Button Choice(string label,bool primary){
        return new Button{Content=label,Padding=new Thickness(16,9,16,9),Margin=new Thickness(8,0,0,0),
            Foreground=primary?Brushes.White:Brushes.Black,
            Background=primary?new SolidColorBrush(Color.FromRgb(8,107,81)):Brushes.White};
    }
    static Border Card(string title,string text,string rgb){
        var panel=new StackPanel();
        var heading=Copy(title,16);heading.FontWeight=FontWeights.SemiBold;panel.Children.Add(heading);
        panel.Children.Add(Copy(text));
        return new Border{Child=panel,Background=Brushes.White,Padding=new Thickness(14,6,14,8),CornerRadius=new CornerRadius(6),
            BorderThickness=new Thickness(6,0,0,0),BorderBrush=(Brush)new BrushConverter().ConvertFromString(rgb),Margin=new Thickness(0,5,0,6)};
    }
    static string Describe(Profile p){
        return p.Material+"  /  "+p.Color+"    "+p.Hex+"\nUID    "+p.UID+"    ·    "+p.Code+"\n"+p.Tag.Details+"\n"+p.Tag.Specs;
    }
    Window WriteWindow(Profile source,Reader.Plan target,out RadioButton reused){
        bool final=target!=null;
        var dialog=new Window{Owner=window.IsVisible?window:null,Title=final?"Confirm spool write":"Write Tag",
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=final?810:590,
            Height=Math.Min(SystemParameters.WorkArea.Height-40,final?810:735),MinWidth=510,MinHeight=400,
            FontFamily=new FontFamily("Segoe UI"),Background=new SolidColorBrush(Color.FromRgb(242,247,245)),
            Foreground=new SolidColorBrush(Color.FromRgb(17,57,50))};
        var root=new DockPanel{Margin=new Thickness(22)};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
        var cancel=Choice("Cancel",false);cancel.IsCancel=true;
        var proceed=Choice(final?"Write to this tag":"Inspect target",true);
        proceed.IsEnabledChanged+=delegate{proceed.Foreground=proceed.IsEnabled?Brushes.White:Brushes.DimGray;};
        proceed.IsEnabled=false;
        buttons.Children.Add(cancel);buttons.Children.Add(proceed);DockPanel.SetDock(buttons,Dock.Bottom);root.Children.Add(buttons);
        var content=new StackPanel();
        root.Children.Add(new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        dialog.Content=root;
        content.Children.Add(Copy(final?"Confirm the physical target":"Prepare a reusable spool tag",23));
        content.Children.Add(Copy(source.Origin=="GitHub"?"GitHub   /   "+Catalog.Revision.Substring(0,8)+"   ·   "+source.UID:"Encrypted local library   /   "+source.UID));
        var blank=new RadioButton{Content="Blank Gen 2 CUID",Margin=new Thickness(0,8,0,6)};
        reused=new RadioButton{Content="Previously programmed Bambu Gen 2 CUID",Margin=new Thickness(0,5,0,8)};
        var used=reused;
        var agree=new CheckBox{Margin=new Thickness(0,8,0,8)};
        var physical=new CheckBox{Margin=new Thickness(0,5,0,5)};
        var typed=new TextBox{MaxLength=8,Padding=new Thickness(8),FontSize=16,CharacterCasing=CharacterCasing.Upper};
        if(!final){
            content.Children.Add(Card("Selected profile",Describe(source),source.Hex));
            content.Children.Add(Copy("Remove all genuine spools and other tags. Place one expendable Gen 2 CUID flat on the reader and keep it still throughout the job."));
            content.Children.Add(blank);content.Children.Add(used);
            if(source.Origin=="GitHub")content.Children.Add(Copy("Inspection downloads this pinned 1 KB public scan for validation. No local data is sent."));
            content.Children.Add(Copy("Inspection checks the reader and current tag before a separate write confirmation. A locked tag requires a verified chain back to a blank CUID and physical identification."));
            agree.Content=Copy("I own this expendable CUID and have removed the original tag.");
        }else{
            var compare=new Grid();compare.ColumnDefinitions.Add(new ColumnDefinition());compare.ColumnDefinitions.Add(new ColumnDefinition());
            var before=Card("Current target    /    "+target.Port,target.Reuse?Describe(target.Previous):"Blank Gen 2 CUID\nUID    "+target.Uid+"\n16 transport sectors checked",target.Reuse?target.Previous.Hex:"#81968F");
            var after=Card("After writing",Describe(target.Source),target.Source.Hex);
            before.Margin=new Thickness(0,5,6,6);after.Margin=new Thickness(6,5,0,6);
            Grid.SetColumn(after,1);compare.Children.Add(before);compare.Children.Add(after);content.Children.Add(compare);
            var advanced=new Expander{Header="Additional tag fields",Content=Copy((target.Reuse?"Current\n"+target.Previous.Technical+"\n\n":"")+"Selected\n"+target.Source.Technical)};
            content.Children.Add(advanced);
            content.Children.Add(Copy((target.Reuse?"Existing data will be replaced after resetting sector permissions and keys. ":"")+
                "All 64 blocks, including UID, permissions and keys, will be programmed. Signature authenticity is unverified. Slicer settings are not written."));
            content.Children.Add(Copy("Some AMS units can damage Block 0 on susceptible tags. Reset cannot repair it. A failed or interrupted write may leave this tag unusable. An encrypted recovery copy and sector journal will be saved before writing. If verification fails, isolate the tag and retain the recovery folder for manual review. Recovery is not guaranteed."));
            if(target.PriorWrite!=null){
                content.Children.Add(Copy(EvidenceLabel(target.PriorWrite)));
                physical.Content=Copy((target.PriorWrite.UsesImport?"I restored my own trusted backup. ":"")+"I physically recognize this exact reusable CUID from that write. It is not a genuine spool tag.");
                content.Children.Add(physical);
            }
            content.Children.Add(Copy("Type the CURRENT target UID "+target.Uid+" to confirm replacement."));
            content.Children.Add(typed);
            agree.Content=Copy("I confirm this expendable tag, the selected profile and the recovery plan.");
        }
        content.Children.Add(agree);
        Action update=()=>proceed.IsEnabled=agree.IsChecked==true && (final?typed.Text==target.Uid && (target.PriorWrite==null||physical.IsChecked==true):blank.IsChecked==true||used.IsChecked==true);
        physical.Checked+=delegate{update();};physical.Unchecked+=delegate{update();};
        agree.Checked+=delegate{update();};agree.Unchecked+=delegate{update();};blank.Checked+=delegate{update();};used.Checked+=delegate{update();};typed.TextChanged+=delegate{update();};
        proceed.Click+=delegate{update();if(proceed.IsEnabled){if(final)target.PhysicalMatch=physical.IsChecked==true;dialog.DialogResult=true;}};
        return dialog;
    }
#if !PORTABLE
    void TestWriteWindow(){
        var demo=Catalog.Demo();
        var next=demo[0];var previous=demo[1];
        next.Origin=previous.Origin="Local";
        foreach(var sample in new[]{previous,next}){
            var data=Reader.Fixture(17,false);
            Array.Clear(data,32,16);
            System.Text.Encoding.ASCII.GetBytes("PLA").CopyTo(data,32);
            System.Text.Encoding.ASCII.GetBytes(sample.Material).CopyTo(data,64);
            System.Text.Encoding.ASCII.GetBytes(sample==previous?"2025_06_15_09_00":"2025_09_03_10_30").CopyTo(data,192);
            for(int i=0;i<3;i++)data[80+i]=Convert.ToByte(sample.Hex.Substring(1+2*i,2),16);
            data[83]=255;data[84]=232;data[85]=3;data[96]=55;data[98]=8;
            data[106]=190;data[104]=230;
            BitConverter.GetBytes(1.75f).CopyTo(data,88);
            sample.Tag=TagFields.Decode(data);
        }
        var plan=new Reader.Plan{Port="COM9",Source=next,Previous=previous,Uid=previous.UID,Reuse=true};
        RadioButton used;
        var review=WriteWindow(next,plan,out used);
        var root=(DockPanel)review.Content;
        var content=(StackPanel)((ScrollViewer)root.Children[1]).Content;
        var proceed=(Button)((StackPanel)root.Children[0]).Children[1];
        var typed=content.Children.OfType<TextBox>().Single();
        var ack=content.Children.OfType<CheckBox>().Single();
        Check(!proceed.IsEnabled);
        typed.Text=next.UID;ack.IsChecked=true;Check(!proceed.IsEnabled);
        typed.Text=previous.UID;Check(proceed.IsEnabled);
        ack.IsChecked=false;Check(!proceed.IsEnabled);
        typed.Clear();
        root.Background=review.Background;
        root.Measure(new Size(770,745));root.Arrange(new Rect(0,0,770,745));root.UpdateLayout();
        var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(770,745,96,96,PixelFormats.Pbgra32);
        bmp.Render(root);
        var enc=new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using(var file=File.Create("out/confirmation.png"))enc.Save(file);
        review.Close();
        plan.PriorWrite=new Reader.Record{At=DateTime.Now,UsesImport=true,Imported=true,Generation=2};
        var locked=WriteWindow(next,plan,out used);
        var body=(DockPanel)locked.Content;
        var fields=(StackPanel)((ScrollViewer)body.Children[1]).Content;
        Check(fields.Children.OfType<TextBlock>().Any(t=>t.Text.Contains("Restored write #2")));
        fields.Children.OfType<TextBox>().Single().Text=plan.Uid;
        var checks=fields.Children.OfType<CheckBox>().ToArray();
        checks[1].IsChecked=true;
        var final=(Button)((StackPanel)body.Children[0]).Children[1];
        Check(!final.IsEnabled);
        checks[0].IsChecked=true;
        Check(final.IsEnabled);
        locked.Close();
        plan.ResetHistory="Imported · Data and permissions match";
        var resetDialog=ResetReview(plan);
        var resetFields=((StackPanel)((ScrollViewer)resetDialog.Content).Content).Children;
        Check(resetFields.OfType<TextBlock>().Any(t=>t.Text.Contains("Restored write #2")));
        Check(resetFields.OfType<TextBlock>().Any(t=>t.Text.Contains("Tag type unverified")));
        Check(resetFields.OfType<TextBlock>().Any(t=>t.Text==plan.ResetHistory));
        var confirmReset=((StackPanel)resetFields.OfType<StackPanel>().Last()).Children.OfType<Button>().Last();
        resetFields.OfType<TextBox>().Single().Text="RESET "+plan.Uid;
        Check(!confirmReset.IsEnabled);
        resetFields.OfType<CheckBox>().Single().IsChecked=true;
        Check(confirmReset.IsEnabled);
        resetFields.OfType<TextBox>().Single().Text="RESET "+next.UID;
        Check(!confirmReset.IsEnabled);
        resetDialog.Close();
    }
#endif
    static string EvidenceLabel(Reader.Record record){
        var origin=record.Imported?"Restored write":record.UsesImport?"Local write with restored history":"Local write";
        return origin+" #"+record.Generation+"   ·   "+record.At.ToString("yyyy-MM-dd HH:mm")+
            "\nThe reader reported <n/a>. The data matches, but a genuine tag can have identical data."+
            (record.UsesImport?" Only proceed if this is your own trusted backup and you can distinguish this chip by its physical marking or continuous possession.":"");
    }
    Window ResetReview(Reader.Plan plan){
        var dialog=new Window{Owner=window.IsVisible?window:null,Title="Confirm tag reset",Width=570,Height=Math.Min(730,SystemParameters.WorkArea.Height-40),WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Brushes.WhiteSmoke};
        var panel=new StackPanel{Margin=new Thickness(22)};
        panel.Children.Add(Copy("Reset this reusable CUID?",23));
        panel.Children.Add(Card("Current spool   /   "+plan.Port,Describe(plan.Previous),plan.Previous.Hex));
        if(plan.PriorWrite==null)panel.Children.Add(Copy("Reader detected Gen 2 / CUID."));
        else{
            var warning=Copy("Warning — Tag type unverified",19);
            warning.Foreground=Brushes.DarkRed;
            warning.FontWeight=FontWeights.SemiBold;
            panel.Children.Add(warning);
            panel.Children.Add(Copy("Never reset a genuine Bambu tag. This could permanently erase it. Cancel if you cannot physically identify your expendable chip."));
            panel.Children.Add(Copy(EvidenceLabel(plan.PriorWrite)));
            panel.Children.Add(Copy(plan.ResetHistory,13));
        }
        panel.Children.Add(Copy("Clear all spool data and restore default sector permissions and keys. Keep the current UID and manufacturer block. Reset preserves Block 0 and cannot repair damage to it or restore a lost factory UID."));
        panel.Children.Add(Copy("An encrypted recovery copy will be saved first. Interruption can leave the tag unusable. If the reset fails, isolate it and keep the recovery files. Do not retry automatically."));
        var phrase="RESET "+plan.Uid;
        panel.Children.Add(Copy("Type "+phrase+" to confirm."));
        var typed=new TextBox{Padding=new Thickness(8),MaxLength=phrase.Length,CharacterCasing=CharacterCasing.Upper};
        panel.Children.Add(typed);
        var ack=new CheckBox{Content=Copy((plan.PriorWrite!=null && plan.PriorWrite.UsesImport?"I restored my own trusted backup. ":"")+"I recognize this exact expendable CUID, have removed all original tags and accept the recovery plan.")};
        panel.Children.Add(ack);
        var bar=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=Choice("Cancel",false);cancel.IsCancel=true;
        var proceed=Choice("Clear spool data",true);proceed.IsEnabled=false;
        Action update=()=>proceed.IsEnabled=ack.IsChecked==true && typed.Text==phrase;
        typed.TextChanged+=delegate{update();};ack.Checked+=delegate{update();};ack.Unchecked+=delegate{update();};
        proceed.Click+=delegate{update();if(proceed.IsEnabled){plan.PhysicalMatch=true;dialog.DialogResult=true;}};
        bar.Children.Add(cancel);bar.Children.Add(proceed);panel.Children.Add(bar);
        dialog.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        return dialog;
    }
    bool programming;
    async void WriteTag(object sender,RoutedEventArgs ev){
        if(readerJob!=null||syncing||!Find<Button>("ReadTag").IsEnabled){Status("Finish the active reader or catalog operation first.");return;}
        bool reset=ReferenceEquals(sender,Find<Button>("ResetTag"));
        var source=Current;
        bool reuse=true;
        if(reset){
            if(MessageBox.Show(window,"Place only your previously programmed expendable Gen 2 CUID on the reader. Remove all original tags. Inspect it now? A separate confirmation is required before clearing any data.","Inspect for reset",MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
        }else{
        if(source==null || source.Tag==null || (source.Origin!="GitHub" && (source.Origin!="Local"||!localLibrary.Contains(source.UID)))){
            MessageBox.Show(window,"Select a saved local scan or a GitHub scan with loaded details. Samples and temporary imports cannot be written.","Write Tag");return;
        }
        RadioButton used;
        var setup=WriteWindow(source,null,out used);
        if(setup.ShowDialog()!=true)return;
        reuse=used.IsChecked==true;
        }
        var snapshot=items.ToList();
        var job=new CancellationTokenSource();readerJob=job;
        var root=Path.Combine(Path.GetDirectoryName(cache),"Recovery");
        var state=Find<TextBlock>("ReaderState");
        string recovery=null;
        var shell=(UIElement)window.Content;
        shell.IsEnabled=false;
        bool confirmed=false;

        state.Text="Checking reader…";
        state.ToolTip=null;
        try{
            await Task.Run(()=>Reader.ProgramSpool(source,localLibrary,snapshot,reuse,root,job.Token,
                message=>window.Dispatcher.Invoke(new Action(()=>{state.Text=message;Status(message+"    ·    Keep the same target on the reader.");})),
                plan=>window.Dispatcher.Invoke(new Func<bool>(()=>{
                    RadioButton unused;
                    var review=reset?ResetReview(plan):WriteWindow(source,plan,out unused);
                    if(review.ShowDialog()!=true)return false;
                    recovery=Path.Combine(root,plan.Id);
                    programming=confirmed=true;return true;
                })),reset));
            if(reset){
                state.Text="Reset verified";
                Status("Blank state verified. Use Write Tag and select Blank Gen 2 CUID.");
                MessageBox.Show(window,"Spool data cleared. UID retained. Default sector settings and blank readback verified.\n\nRecovery files\n"+recovery,"Reset verified");
                return;
            }
            state.Text="Write verified";
            Status("Readback verified for "+source.Material+" / "+source.Color+"   ·   "+source.UID);
            MessageBox.Show(window,VerifiedReport(source.UID,reuse)+"\n\nRecovery files\n"+recovery,"RFID compatibility report");
        }
        catch(Exception ex){
            if(ex is OperationCanceledException && !confirmed){state.Text="Canceled";Status("Canceled before programming.");return;}
            string message=StopReason(ex,state.Text,confirmed);
            state.Text=reset?"Reset stopped":"Write stopped";
            Status(message.Replace("\n\n","   •   "));
            if(confirmed && Directory.Exists(recovery))message+="\n\nRecovery files\n"+recovery;
            MessageBox.Show(window,message,reset?"Reset Tag":"Write Tag",MessageBoxButton.OK,MessageBoxImage.Warning);
        }finally{programming=false;readerJob=null;job.Dispose();shell.IsEnabled=true;}
    }
}



