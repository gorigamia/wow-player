using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ManagedBass;
using System.Windows.Threading;

partial class Player {
    static void Render(PanelWindow panel,string name) {
        var root=(FrameworkElement)panel.Win.Content;
        var size=new Size(panel.Win.Width,panel.Win.Height);
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        var bmp=new RenderTargetBitmap((int)size.Width,(int)size.Height,96,96,PixelFormats.Pbgra32);
        bmp.Render(root);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create(name+".png"))png.Save(f);
    }
    static void Check(bool ok,string name) {
        if(!ok)throw new Exception(name+" "+Bass.LastError);
    }
    void Import(string[] paths,bool play=true,Action<Window,int> progress=null){
        var frame=new DispatcherFrame();
        System.Threading.Tasks.Task task=null;
        main.Win.Dispatcher.BeginInvoke(new Action(()=>{
            task=ImportAsync(paths,play,false,progress);
            task.ContinueWith(t=>frame.Continue=false);
        }));
        Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();
    }
    void SoundTest(){
        string path=Path.GetFullPath("balance.wav");
        using(var w=new BinaryWriter(File.Create(path))){
            const int samples=44100*2;
            w.Write(0x46464952);w.Write(36+samples*4);w.Write(0x45564157);
            w.Write(0x20746D66);w.Write(16);w.Write(131073);w.Write(44100);
            w.Write(176400);w.Write(1048580);w.Write(0x61746164);w.Write(samples*4);
            for(int n=0;n<samples;n++){
                double sample=0;
                foreach(int hz in Audio.Hz)sample+=(hz==1000?8:1)*Math.Sin(2*Math.PI*n*hz/44100);
                short v=(short)(sample*1200);
                w.Write(v);w.Write((short)-v);
            }
        }
        int[] values=TrackBalance.Analyze(path,System.Threading.CancellationToken.None);
        Check(values!=null && values[5]==-3 && Array.TrueForAll(values,v=>v>=-3 && v<=2),"suggestion");
        Check(audio.Load(path,50),"balance open");
        Check(Array.FindAll(Headphones.All,h=>h.Name.StartsWith("KZ Sonata")).Length==4,"KZ labels");
        Check(Headphones.All.Length==27,"headphone count");
        for(int index=1;index<Headphones.All.Length;index++){
            phones.SelectedIndex=index;
            var hp=Headphones.All[index];
            Check(hp.Bands.Length==10 && Math.Abs(audio.Compensation-hp.Preamp)<.01,"profile "+hp.Name);
            for(int j=0;j<10;j++)Check(Math.Abs(audio.Gains[j]-hp.Bands[j])<.01 && gainsText[j].Text!="!","band "+hp.Name);
        }
        phones.SelectedIndex=1;
        Check(Math.Abs(audio.Gains[6]-8.1)<.01 && Math.Abs(audio.Compensation+8)<.01,"K52");
        recommendation=values;Compare();
        Check(Math.Abs(audio.Gains[5]+3.7)<.01,"combined");
        Compare();Check(Math.Abs(audio.Gains[5]+.7)<.01,"undo");
        ClearSuggestion();phones.SelectedIndex=0;
        Check(audio.Bypassed,"manual reset");
        mono.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Check(prefs.Mono && !audio.Bypassed && audio.Play(),"mono on");
        System.Threading.Thread.Sleep(140);
        var silence=audio.ChannelPeak();
        Check(silence>=0 && silence<.001,"opposite channels cancel");
        mono.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        audio.Position=.7;
        System.Threading.Thread.Sleep(140);
        Check(!prefs.Mono && audio.Bypassed && audio.ChannelPeak()>.05,"stereo restored");
        audio.Clear();
    }
    void Test() {
        Check(audio.MissingPlugins==null,"plugins"+audio.MissingPlugins);
        using(var w=new BinaryWriter(File.Create("tone.wav"))) {
            w.Write(0x46464952);w.Write(36+441000);w.Write(0x45564157);
            w.Write(0x20746D66);w.Write(16);w.Write(65537);w.Write(44100);
            w.Write(88200);w.Write(1048578);w.Write(0x61746164);w.Write(441000);
            for(int i=0;i<220500;i++) w.Write((short)(9000*Math.Sin(i*2000*Math.PI/44100)*(i<88200?1:0.1+1.8*Math.Pow(Math.Sin(i*.000081),2)*Math.Abs(Math.Cos(i*.00017)))));
        }
        Check(audio.Load(Path.GetFullPath("tone.wav"),35),"pitch source");
        audio.Position=.3;
        Check(audio.ChangePitch(12,35) && Math.Abs(audio.Position-.3)<.08 && Math.Abs(audio.Duration-5)<.05,"pitch seek");
        Check(audio.Play(),"pitch play");
        System.Threading.Thread.Sleep(350);
        Check(audio.Analyze() && audio.Spectrum[93]>.01 && audio.Spectrum[93]>audio.Spectrum[46]*4,"pitch octave");
        Check(audio.ChangePitch(0,35),"pitch reset");
        audio.Position=.25;
        Check(audio.ChangeSpeed(1200,35),"set playback speed 12x");
        double fastPosition=audio.Position;
        System.Threading.Thread.Sleep(160);
        Check(audio.State==PlaybackState.Playing && audio.Position-fastPosition>1.2,"12x playback rate");
        audio.Clear();Check(audio.Load(Path.GetFullPath("tone.wav"),35),"slow speed source");
        Check(audio.ChangeSpeed(50,35) && audio.Play(),"set playback speed 0.5x");
        double slowPosition=audio.Position;
        System.Threading.Thread.Sleep(200);
        Check(audio.State==PlaybackState.Playing && audio.Position>slowPosition+.04 && audio.Position<slowPosition+.2,"0.5x playback rate "+(audio.Position-slowPosition).ToString("0.000"));
        Check(audio.ChangeSpeed(100,35),"restore playback speed");
        Check(Audio.AutomaticGain(.01,.05)==4 && Audio.AutomaticGain(.01,1.5)*1.5<=.970001,"AGC peak safety");
        audio.Position=3.5;
        Check(audio.ChangeReverse(true,35),"reverse enable");
        double reversePosition=audio.Position;
        System.Threading.Thread.Sleep(250);
        Check(audio.State==PlaybackState.Playing && audio.Position<reversePosition-.1,"reverse playback");
        audio.Pause();double pausedReverse=audio.Position;
        System.Threading.Thread.Sleep(80);
        Check(audio.State==PlaybackState.Paused && Math.Abs(audio.Position-pausedReverse)<.05,"reverse pause");
        audio.Position=4.2;Check(Math.Abs(audio.Position-4.2)<.1,"reverse seek");
        Check(audio.Play(),"reverse resume");double seekReverse=audio.Position;
        System.Threading.Thread.Sleep(120);
        Check(audio.Position<seekReverse-.1,"reverse resume direction");
        audio.Pause();double pausedAtSwitch=audio.Position;double expectedLevel=audio.CurrentLevel;
        Check(audio.ChangeReverse(false,35) && audio.State==PlaybackState.Paused && Math.Abs(audio.Position-pausedAtSwitch)<.08,"reverse switch preserves paused state");
        Check(Math.Abs(audio.CurrentLevel-expectedLevel)<.001,"gain is restored after processing setup");
        Check(audio.Play(),"normal resume after reverse switch");double normalPosition=audio.Position;
        System.Threading.Thread.Sleep(100);
        Check(audio.Position>normalPosition+.05 && Math.Abs(audio.CurrentLevel-expectedLevel)<.001,"normal direction and restored gain after reverse switch");
        audio.Clear();
        SoundTest();
        var optionsPanel=MakePreferences();
        Render(optionsPanel,"options");
        var selectPage=(Action<int>)optionsPanel.Body.Tag;
        for(int j=1;j<10;j++){selectPage(j);Render(optionsPanel,"pref"+j);}
        var config=new Options{Pitch=-3,Speed=1200,Reverse=true,StereoWidth=150,Bass=4,Treble=-2,CompressionThreshold=-20,CompressionRatio=4,Limiter=true,Agc=true,DiscordClientId="1586184579591704589",Headphone="AKG K52",Mono=true,Top=true,Preamp=4,Replay=true,Soundfont="á.sf2"};
        config.RecordingFolder=Path.GetFullPath("Gravações teste");
        config.Save(Path.GetFullPath("settings-test.xml"));
        var restored=Options.Read("settings-test.xml");
        Check(restored.RecordingFolder==config.RecordingFolder,"recording folder persistence");
        Check(restored.Pitch==-3 && restored.Speed==1200 && restored.Reverse && restored.StereoWidth==150 && restored.Bass==4 && restored.Treble==-2 && restored.CompressionThreshold==-20 && restored.CompressionRatio==4 && restored.Limiter && restored.Agc && restored.DiscordClientId==config.DiscordClientId && restored.Headphone=="AKG K52" && restored.Mono && restored.Top && restored.Replay && restored.Soundfont=="á.sf2" && restored.Preamp==4,"options");
        string cachePath=Path.GetFullPath("scan-test.tsv");
        var scanCache=new LibraryScanCache(cachePath);
        var firstScan=new TrackRow(Path.GetFullPath("tone.wav"));firstScan.Read(System.Threading.CancellationToken.None,scanCache);
        firstScan.Db=-3.5;firstScan.Subtracks=4;firstScan.Subtrack=2;scanCache.Store(firstScan);scanCache.Save();
        var cachedRow=new TrackRow(firstScan.FileName);
        Check(new LibraryScanCache(cachePath).TryRead(cachedRow,System.Threading.CancellationToken.None) && cachedRow.Title==firstScan.Title && cachedRow.Length==firstScan.Length && cachedRow.Db==firstScan.Db && cachedRow.Subtracks==4 && cachedRow.Subtrack==2,"library scan cache");
        ApplyOptions(new Options{Retro=true,Theme=1},true);
        Render(main,"retro");
        ApplyOptions(new Options(),true);
        Render(main,"idle");
        File.Copy("tone.wav","second.wav",true);
        Import(new[]{Path.GetFullPath("tone.wav"),Path.GetFullPath("second.wav")});
        Check(audio.Loaded && audio.Duration==5 && audio.Bypassed,"load with DSP bypass");
        for(int i=0;i<10;i++)Check(audio.Band(i,0),"eq"+i);
        System.Threading.Thread.Sleep(120);
        Check(audio.Analyze() && audio.Spectrum[46]>0.01,"FFT");
        float flat=audio.Spectrum[46];
        Check(audio.Band(5,-12),"gain");
        audio.Position=1;
        System.Threading.Thread.Sleep(650);
        Check(audio.Analyze(),"measurement");
        double db=20*Math.Log10(audio.Spectrum[46]/flat);
        Check(Math.Abs(db+12)<1,"gain "+db);
        Tick();
        worker.Wait();
        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background,new Action(()=>{}));
        Check(Find<System.Windows.Shapes.Path>("Peaks").Data!=null,"wave");
        Render(main,"deck");
        double windowWidth=main.Win.Width,windowHeight=main.Win.Height;
        main.Win.Width=820*scale;main.Win.Height=445*scale;
        Render(main,"narrow");
        Check(hosts[2].TranslatePoint(new Point(hosts[2].ActualWidth,0),modules).X<=modules.ActualWidth+1,"EQ fits narrow window");
        Check(queue.Caption.Visibility==Visibility.Collapsed && count.Visibility==Visibility.Collapsed,"compact queue header");
        main.Win.Width=windowWidth;main.Win.Height=windowHeight;
        Render(main,"restored");
        Mode(2);Render(main,"card");Mode(0);
        PlayPause();
        Check(audio.State==PlaybackState.Paused,"pause");
        for(int k=0;k<500;k++)RequestSeek(k*.006,true);
        Check(pendingSeek && audio.State==PlaybackState.Paused,"coalesced seek preview");
        updating=true;Seek.Value=2.75;updating=false;
        CommitSeek();
        Check(!pendingSeek && Math.Abs(audio.Position-2.75)<.05,"commit final seek");
        Scrub(wave.ActualWidth*.4);
        Check(Math.Abs(audio.Position-2)<.05,"seek");
        search.Text="missing track";
        int pausedIndex=current;
        PlayPause();
        Check(current==pausedIndex && audio.State==PlaybackState.Playing,"resume hidden track");
        search.Clear();
        prefs.Preamp=-3;prefs.Replay=true;prefs.Compress=true;prefs.Reverb=true;
        prefs.Quantize=true;prefs.Mono=true;prefs.Dither=true;
        audio.Effects(-3,100);
        Check(Math.Abs(audio.CurrentLevel-.501187)<.002,"replaygain");
        Check(audio.EffectsActive,"compressor reverb");
        Check(Math.Abs(PlaybackRemaining(9,10,200,false)-.5)<.001 &&
            Math.Abs(PlaybackRemaining(1,10,200,true)-.5)<.001 &&
            Math.Abs(PlaybackRemaining(9,10,1200,true)-.75)<.001,"crossfade time by direction and speed");
        prefs.Speed=1200;prefs.Reverse=true;
        Check(audio.ActiveSpeed==100 && !audio.ActiveReverse,"unprocessed track uses active normal playback settings");
        audio.Position=4.15;prefs.Crossfade=1;Tick();
        Check(current==1 && audio.Fading,"transition");
        audio.FinishFade();audio.Settings=new Options();
        Check(current==1,"advance");
        Step(1,true);
        Check(!audio.Loaded,"end");
        Shade(); Check(timer.Interval.TotalMilliseconds==100,"background cadence");Render(main,"mini"); Shade();
        Check(timer.Interval.TotalMilliseconds<100,"foreground cadence");
        worker.Wait();
        string result="OK "+db+" dB";
        foreach(string path in Directory.GetFiles(".","tone.*")) {
            Check(audio.Load(Path.GetFullPath(path),30) && audio.Play(),"play "+path);
            float[] peaks=null;
            ReadPeaks(Path.GetFullPath(path),System.Threading.CancellationToken.None,v=>peaks=v);
            Check(peaks!=null && peaks[20]>.1 && System.Linq.Enumerable.Max(peaks)>peaks[20]*1.35,"peaks "+path);
            audio.Clear();
            result+=" "+Path.GetExtension(path);
        }
        if(File.Exists("tone.flac")){
            File.Copy("tone.flac","demo.flac",true);
            var cover=new DrawingVisual();
            using(var g=cover.RenderOpen()){
                g.DrawRectangle(new LinearGradientBrush(Parse("#071935"),Parse("#3188AB"),65),null,new Rect(0,0,512,512));
                g.DrawEllipse(new LinearGradientBrush(Parse("#FFF7CD"),Parse("#FC8654"),90),null,new Point(266,197),104,104);
                for(int i=0;i<75;i++){
                    var path=new StreamGeometry();
                    using(var ctx=path.Open()){
                        ctx.BeginFigure(new Point(0,190+i*5),false,false);
                        for(int x=0;x<=512;x+=3)
                            ctx.LineTo(new Point(x,220+i*5+48*Math.Sin(x*.009-i*.04)+16*Math.Cos(x*.021+i*.07)),true,false);
                    }
                    g.DrawGeometry(null,new Pen(new SolidColorBrush(Mix(Parse("#78EDFF"),Parse("#091C43"),i/75.0)),3),path);
                }
            }
            var image=new RenderTargetBitmap(512,512,96,96,PixelFormats.Pbgra32);image.Render(cover);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
            using(var stream=File.Create("test-art.png"))encoder.Save(stream);
            using(var tag=TagLib.File.Create("demo.flac")){
                tag.Tag.Title="Horizonte";tag.Tag.Performers=new[]{"WOW Studio"};tag.Tag.Album="Sinais";
                tag.Tag.ReplayGainTrackGain=-3.5;
                tag.Tag.Pictures=new[]{new TagLib.Picture("test-art.png"){Type=TagLib.PictureType.FrontCover}};
                tag.Save();
            }
            Import(new[]{Path.GetFullPath("demo.flac"),Path.GetFullPath("tone.mp3"),Path.GetFullPath("tone.ogg"),Path.GetFullPath("tone.opus")},false);
            coverTask.Wait();worker.Wait();
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            Check(cardImage.Source!=null && rows[current].Title=="Horizonte" && rows[current].Gain!="—","metadata");
            Check(lastPeaks!=null && audio.State!=PlaybackState.Playing,"preview");
            Favorite();Tab(true);Check(list.Items.Count==1,"favorites");Tab(false);
            search.Text="studio";Check(list.Items.Count==1,"filter");search.Clear();
            search.Text="FLAC";Check(list.Items.Count==1,"filter format");search.Clear();
            Scrub(wave.ActualWidth*.48);
            PlayPause();System.Threading.Thread.Sleep(120);Tick();
            Render(main,"library");
            Colorize();Render(main,"green");Colorize();Render(main,"graphite");Colorize();
            Mode(2);Render(main,"artwork");Mode(0);
            hidden[2]=true;ArrangePanels();Render(main,"no-eq");
            hidden[2]=false;ArrangePanels();
            Reset();
            result+=" • tags + cover + preview + favorites + search + layouts";
        }
        AddPlaylist("Teste",new[]{files[0],files[0]});
        SaveLists("lists.tsv");
        tabs.Children.Remove(buttons["Teste"]);buttons.Clear();playlists.Clear();
        LoadLists("lists.tsv");Tab(false,"Teste");Check(list.Items.Count==2,"saved tabs");Tab(false);
        foreach(var p in panels){
            p.Win.ShowActivated=false;p.Win.Opacity=0;
        }
        for(int i=0;i<3;i++){
            Float(i);
            Check(panels[i].Win.IsVisible && panels[i].Win.Content==hosts[i],"detach");
            Float(i);
            Check(!panels[i].Win.IsVisible && modules.Children.Contains(hosts[i]),"dock");
        }
        TileWindows();
        phones.SelectedIndex=1;SetPitch(-2);
        Render(eq,"k52");
        phones.SelectedIndex=0;SetPitch(0);
        var windows=Array.ConvertAll(panels,p=>p.Win);
        var group=Group(main.Win,windows);
        Check(group.Count==4,"default group");
        var original=Bounds(eq.Win);
        var start=Bounds(main.Win);
        MoveGroup(group,new Vector(23,29),new Rect[0],true);
        Check(eq.Win.Left==original.X+23 && eq.Win.Top==original.Y+29,"group movement");
        Check(Joined(Bounds(queue.Win),Bounds(eq.Win)),"neighbor");
        eq.Win.Top+=80;eq.Win.Left+=45;
        double separated=eq.Win.Top;
        group=Group(main.Win,windows);
        Check(group.Count==3,"release");
        MoveGroup(group,new Vector(-23,-29),new Rect[0],true);
        Check(eq.Win.Top==separated,"independent window");
        var area=new Rect(0,0,1600,1200);
        var target=new Rect(400,400,200,200);
        foreach(var point in new[]{new Point(292,405),new Point(608,405),new Point(405,292),new Point(405,608)}){
            Rect r=new Rect(point,new Size(100,100));
            Vector offset=SnapOffset(new[]{r},new[]{target},area);
            Check(Joined(Rect.Offset(r,offset),target),"edge");
        }
        Check(!Joined(new Rect(300,300,100,100),target),"corner");
        Check(SnapOffset(new[]{new Rect(620,400,100,100)},new[]{target},area)==new Vector(),"distance");
        eq.Win.Left=queue.Win.Left+queue.Win.Width;
        eq.Win.Top=queue.Win.Top+queue.Win.Height-40;
        Check(Group(main.Win,windows).Count==4,"chain");
        SwitchLayout();
        Check(modules.Children.Contains(hosts[0]) && !eq.Win.IsVisible,"unified mode");
        string sampleDir=Path.GetFullPath("Coleção");
        Directory.CreateDirectory(Path.Combine(sampleDir,"Álbum"));
        string waveFile=Path.Combine(sampleDir,"Álbum","Canção.wave");
        File.Copy("tone.wav",waveFile,true);
        if(File.Exists("demo.m4a"))File.Copy("demo.m4a",Path.Combine(sampleDir,"Música.m4a"),true);
        var aea=new byte[2048+212*100];
        aea[1]=8;aea[260]=100;aea[264]=1;
        var atrac=Path.Combine(sampleDir,"Silêncio.aea");
        File.WriteAllBytes(atrac,aea);
        Import(new[]{sampleDir},false);
        var ar=rows[files.IndexOf(atrac)];
        Check(ar.Codec=="ATRAC1" && ar.Length!="—","ATRAC probe "+ar.Codec);
        Reset();
        string tmp=Decoder.ConvertFile(atrac,System.Threading.CancellationToken.None);
        Check(audio.Load(tmp,10) && audio.Play() && audio.Duration>1,"ATRAC decode");
        audio.Clear();Decoder.Delete(tmp);
        Check(rows[files.IndexOf(waveFile)].Length!="—" && audio.Load(waveFile,20),"WAVE");audio.Clear();
        if(File.Exists("demo.m4a")){
            var m=rows[files.IndexOf(Path.Combine(sampleDir,"Música.m4a"))];
            Check(m.Number=="07" && m.Year=="2024" && m.Artist=="Teste" && m.Album=="Teste","M4A tags "+m.Number+" "+m.Year);
            Check(audio.Load(m.FileName,15) && audio.Play(),"M4A playback");audio.Clear();
        }
        var m3u=Path.Combine(sampleDir,"Ouvir.m3u");
        File.WriteAllLines(m3u,new[]{"#EXTM3U","Álbum/Canção.wave","../tone.wav","missing.mp3","Álbum/Canção.wave"},System.Text.Encoding.GetEncoding(1252));
        Import(new[]{m3u},false);
        Check(entries.Count==3 && entries[0].FileName==waveFile && entries[2].FileName==waveFile,"M3U relative");
        Step(1);Step(1);Check(playingEntry==entries[2],"M3U repetitions");
        string export=Path.GetFullPath("Exportação.m3u8");
        WriteList(export,entries);Import(new[]{export},false);
        Check(entries.Count==3 && entries[0].FileName==waveFile,"M3U8 roundtrip");
        list.SelectedItem=entries[2];Remove();
        Check(entries.Count==2 && entries[0].FileName==waveFile && entries[1].FileName!=waveFile,"remove selected duplicate");
        Reset();Tab(false);Render(main,"tags");
        string batchFolder=Path.GetFullPath("scan-batch");Directory.CreateDirectory(batchFolder);
        var many=new string[384];
        for(int k=0;k<many.Length;k++){
            many[k]=Path.Combine(batchFolder,"song-"+k.ToString("000")+".wav");
            using(var w=new BinaryWriter(File.Create(many[k]))){
                w.Write(0x46464952);w.Write(38);w.Write(0x45564157);w.Write(0x20746D66);w.Write(16);w.Write(65537);w.Write(44100);
                w.Write(88200);w.Write(1048578);w.Write(0x61746164);w.Write(2);w.Write((short)0);
            }
        }
        int percent=0;bool cancelled=false;
        try{
            Import(many,false,(popup,value)=>{
                percent=value;
                if(value<40)return;
                var view=(FrameworkElement)popup.Content;
                var size=new Size(popup.Width,popup.Height);
                view.Measure(size);view.Arrange(new Rect(size));view.UpdateLayout();
                var bitmap=new RenderTargetBitmap(398,156,96,96,PixelFormats.Pbgra32);
                bitmap.Render(view);
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
                using(var f=File.Create("progress.png"))png.Save(f);
                CancelImport();
            });
        }catch(OperationCanceledException){cancelled=true;}
        Check(cancelled && percent>=40 && percent<100,"cancel");
        Import(many,false,(popup,value)=>percent=value);
        Check(percent==100,"complete");
        Reset();worker.Wait();
        int hits=cacheHits;
        string probeFile=Path.GetFullPath("cache-test.wav");
        File.Copy("tone.wav",probeFile,true);
        ScanWave(probeFile);worker.Wait();StopWave();
        ScanWave(probeFile);worker.Wait();StopWave();
        Check(cacheHits==hits+1,"repeated waveform");
        File.SetLastWriteTimeUtc(probeFile,File.GetLastWriteTimeUtc(probeFile).AddSeconds(-10));
        ScanWave(probeFile);worker.Wait();StopWave();
        Check(cacheHits==hits+1,"changed file invalidates waveform");
        prefs.Folders=Path.GetFullPath("watch-test");
        Directory.CreateDirectory(prefs.Folders);
        ConfigureWatchers();
        string incoming=Path.Combine(prefs.Folders,"new.wav");
        if(File.Exists(incoming))File.Delete(incoming);
        File.Copy("tone.wav",incoming);
        Check(System.Threading.SpinWait.SpinUntil(()=>{lock(changes)return changes.Contains(incoming);},3000),"folder notification");
        StopWatchers();prefs.Folders="";
        MediaTests();
        GameTests();
        var liveProperty=typeof(Audio).GetProperty("Live");var liveSetter=liveProperty.GetSetMethod(true);
        Check(liveSetter!=null,"live state test hook");
        liveSetter.Invoke(audio,new object[]{true});
        var liveOptions=new Options{Speed=1200,Pitch=5,Reverse=true};
        ApplyOptions(liveOptions);
        Check(audio.Live && prefs.Speed==1200 && prefs.Pitch==5 && prefs.Reverse,"live options retained for next local track");
        string liveSettingsPath=Path.GetFullPath("live-options-test.xml");liveOptions.Save(liveSettingsPath);
        var savedLiveOptions=Options.Read(liveSettingsPath);
        Check(savedLiveOptions.Speed==1200 && savedLiveOptions.Pitch==5 && savedLiveOptions.Reverse,"live options persist for next local track");
        liveSetter.Invoke(audio,new object[]{false});ApplyOptions(new Options(),true);
        File.WriteAllText("test.log",result+" • resize + scopes"+(File.Exists("tone.mp3")?" + ICY radio":"")+" • pitch + speed 12x + reverse + mono + 26 headphones + AKG K52 + analyzer"+" • DSP bypass + cadence + cache + watcher"+" • settings + replaygain + DSP + crossfade • progress + cancel • dock + folder + WAVE + ATRAC1 + M3U/M3U8"+(File.Exists("demo.m4a")?" + M4A":""));
    }
}
























