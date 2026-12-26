using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using ManagedBass;

partial class Player {
    internal const string GameFormats="*.spc;*.vgm;*.vgz;*.gym;*.nsf;*.nsfe;*.gbs;*.ay;*.hes;*.kss;*.sap";
    internal const string TrackerFormats="*.mod;*.xm;*.it;*.s3m;*.mtm;*.mo3;*.med;*.okt;*.m15;*.nst;*.stk;*.669;*.stm;*.umx;*.dbm;*.mptm;*.ptm;*.amf;*.far;*.ult;*.sfx;*.pt36";
    const string Formats="*.mp3;*.mp2;*.mp1;*.wav;*.wave;*.flac;*.ogg;*.oga;*.opus;*.mid;*.midi;*.aif;*.aiff;*.wv;*.ape;*.m4a;*.aac;*.wma;*.dsf;*.dff;*.oma;*.omg;*.aa3;*.aea;*.at3;*.at9;*.atrac;*.atrac3;*.at3p;"+GameFormats+";"+TrackerFormats;
    const int Full=676;
    readonly PanelWindow main=new PanelWindow("WOW PLAYER",Full),
        queue=new PanelWindow("Fila de reprodução",392), eq=new PanelWindow("EQ",384);
    readonly FrameworkElement deck=PanelWindow.Read("Deck");
    readonly Audio audio;
    readonly List<string> files=new List<string>();
    readonly Random random=new Random();
    
    readonly ScaleTransform[] bars=new ScaleTransform[52];
    readonly int[] binEnds=new int[52];
    readonly double[] levels=new double[52];
    readonly DispatcherTimer timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(16)};
    readonly string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WOW Player");
    readonly LibraryScanCache scanCache;
    int current=-1,repeat,theme;
    bool shuffle,updating,compact;
    double previous=65;
    Button smallPlay;
    T Find<T>(string id) where T:FrameworkElement {return (T)deck.FindName(id);}
    Slider Volume {get{return Find<Slider>("Volume");}}
    Slider Seek;
    void Click(string id,Action action) {Find<Button>(id).Click+=(s,e)=>action();}
    void Status(string message) {Find<TextBlock>("Detail").Text=message;}
    void Mark(Button b,bool active) {b.SetResourceReference(Control.ForegroundProperty,active?"accent":"ink"); if(active)b.SetResourceReference(Control.BackgroundProperty,"lcd");else b.Background=Brushes.Transparent;}
    Player(Audio engine) {
        audio=engine;
        scanCache=new LibraryScanCache(Path.Combine(folder,"biblioteca.tsv"));
        BuildLayout();
        aeroPlay=Find<Button>("Play").Template;
        Click("Open",Open);
        Click("Play",PlayPause);
        Click("Next",()=>Step(1));
        Click("Prev",()=>Step(-1));
        Click("Mute",()=>{if(Volume.Value>0){previous=Volume.Value;Volume.Value=0;}else Volume.Value=previous;});
        Click("Shuffle",()=>Mark(Find<Button>("Shuffle"),shuffle=!shuffle));
        Click("Repeat",()=>{
            repeat=(repeat+1)%3;
            var b=Find<Button>("Repeat");
            b.Content=repeat==2?"\uE8ED":"\uE8EE";
            b.ToolTip=new[]{"Repetição desligada","Repetir fila","Repetir faixa"}[repeat];
            Mark(b,repeat!=0);
        });
        Volume.ValueChanged+=(s,e)=>{
            audio.Volume(e.NewValue);
            Find<Button>("Mute").Content=e.NewValue==0?"\uE74F":"\uE767";
            Volume.ToolTip=Math.Round(e.NewValue)+"%";
        };
        Seek=Find<Slider>("Seek");
        SetupWave();
        Seek.ValueChanged+=(s,e)=>{RequestSeek(e.NewValue,wave.IsMouseCaptured || Seek.IsMouseCaptureWithin);
            Progress(e.NewValue);};
        for(int i=0;i<bars.Length;i++) {
            binEnds[i]=Math.Max(i==0?2:binEnds[i-1]+1,(int)Math.Pow(900,(i+1.0)/bars.Length));
            levels[i]=2;
            bars[i]=new ScaleTransform(1,2.0/29);
            var bar=new Border{Height=29,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(1,0,1,0),
                RenderTransformOrigin=new Point(.5,1),RenderTransform=bars[i],CornerRadius=new CornerRadius(1)};
            bar.SetResourceReference(Border.BackgroundProperty,"accent");
            Find<UniformGrid>("Spectrum").Children.Add(bar);
        }
        SetupScopes();
        endFade.Tick+=(s,e)=>{endFade.Stop();audio.FinishFade();};
        timer.Tick+=(s,e)=>Tick();
        connectTimer.Tick+=ConnectionTimeout;
        main.Win.StateChanged+=(s,e)=>RefreshCadence();
        main.Win.Activated+=(s,e)=>RefreshCadence();
        main.Win.Deactivated+=(s,e)=>RefreshCadence();
        main.Win.Closed+=(s,e)=>{timer.Stop();SetRendering(false);StopRadio();ShutdownOptions();CancelImport();ClearSuggestion();StopWave();audio.Clear();ReleaseDecoded();Save();};
    }
    void BuildEq() {
        var bands=new UniformGrid{Rows=1};
        var stack=new StackPanel();
        eq.Body.Children.Add(new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});stack.Children.Add(bands);
        var sliders=eqSliders;
        foreach(int hz in Audio.Hz) {
            int i=sliders.Count;
            var panel=new StackPanel {HorizontalAlignment=HorizontalAlignment.Center};
            var value=new TextBlock{Text="0",HorizontalAlignment=HorizontalAlignment.Center};
            gainsText[i]=value;
            value.SetResourceReference(TextBlock.ForegroundProperty,"accent");
            var slider=new Slider{Orientation=Orientation.Vertical,Minimum=-12,Maximum=12,Height=88,Width=20,IsSnapToTickEnabled=true,TickFrequency=1};
            slider.ValueChanged+=(s,e)=>UpdateCurve(i);
            panel.Children.Add(value);
            panel.Children.Add(slider);
            panel.Children.Add(new TextBlock{Text=hz<1000?hz.ToString():hz/1000+"k",HorizontalAlignment=HorizontalAlignment.Center});
            sliders.Add(slider);
            bands.Children.Add(panel);
        }
        var visual=new Grid{Height=38,Margin=new Thickness(0,5,0,6),ClipToBounds=true};
        visual.SetResourceReference(Panel.BackgroundProperty,"lcd");
        for(int i=1;i<=3;i++){
            var line=new Border{Height=1,Opacity=i==2?.48:.2,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,i*9.5,0,0)};
            line.SetResourceReference(Border.BackgroundProperty,"muted");visual.Children.Add(line);
        }
        var curve=new System.Windows.Shapes.Polyline{StrokeThickness=2};
        curve.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"accent");
        visual.Children.Add(curve);
        drawEq=()=>{
            var points=new PointCollection();
            for(int j=0;j<10;j++)points.Add(new Point((j+.5)*visual.ActualWidth/10,19-audio.Gains[j]*1.2));
            curve.Points=points;
        };
        visual.SizeChanged+=(s,e)=>drawEq();
        stack.Children.Add(visual);
        var presets=new UniformGrid{Rows=1};
        stack.Children.Add(presets);
        int[][] gains={new[]{4,3,2,0,-1,-1,1,2,3,3},new[]{-4,-2,0,1,3,4,3,1,0,-2},new[]{2,2,0,0,1,2,1,0,2,2}};
        for(int j=0;j<3;j++){
            int k=j;
            var b=new Button{Content=new[]{"Rock","Voz","Jazz"}[k],Margin=new Thickness(2,0,2,0)};
            b.SetResourceReference(FrameworkElement.StyleProperty,"chip");
            b.Click+=(s,e)=>{for(int i=0;i<10;i++)sliders[i].Value=gains[k][i];};
            presets.Children.Add(b);
        }
        BuildSoundTools(stack);
        eq.Add("Graves","Realçar graves",()=>{for(int i=0;i<10;i++)sliders[i].Value=Math.Max(0,6-2*i);});
        eq.Add("Zerar","Restaurar apenas o EQ manual",()=>sliders.ForEach(v=>v.Value=0));
    }
    void Keys(object s,KeyEventArgs e) {
        if(e.Key==Key.P && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;Preferences();return;}
        if(e.OriginalSource is TextBox)return;
        if(e.Key==Key.R && Keyboard.Modifiers==ModifierKeys.Control){ToggleRecording();e.Handled=true;return;}
        if(e.Key==Key.F10 || e.SystemKey==Key.F10 || (e.Key==Key.Escape && maximized))Zoom();
        else if(e.Key==Key.V && Keyboard.Modifiers==ModifierKeys.None)SelectScope(prefs.Scope+1);
        else if(e.Key==Key.L && Keyboard.Modifiers==ModifierKeys.Control)RadioDialog();
        else if(e.Key==Key.F11)ToggleVisualizer();
        else if(e.Key==Key.F7)SwitchLayout();
        else if(e.Key==Key.F9)Mode(mode==2?0:2);
        else if(e.Key==Key.Space)PlayPause();
        else if(e.Key==Key.D && Keyboard.Modifiers==ModifierKeys.Control)OpenFolder();
        else if(e.Key==Key.S && Keyboard.Modifiers==ModifierKeys.Control)ExportList();
        else if(e.Key==Key.O && Keyboard.Modifiers==ModifierKeys.Control)Open();
        else if(e.Key==Key.F8)Shade();
        else return;
        e.Handled=true;
    }
    void Open() {
        var dialog=new OpenFileDialog{Multiselect=true,Filter="Músicas e playlists|"+Formats+";mod.*;*.m3u;*.m3u8|Jogos e MIDI|"+GameFormats+";*.mid;*.midi|Amiga e trackers|"+TrackerFormats+";mod.*|Playlists|*.m3u;*.m3u8|Músicas|"+Formats};
        if(dialog.ShowDialog(main.Win)==true) AddPaths(dialog.FileNames);
    }
    void Reset() {
        StopRadio();
        smallScope.Clear();radioScope.Clear();
        if(largeScope!=null)largeScope.Clear();
        timer.Stop();
        StopWave();
        ClearSuggestion();
        counted=false;
        if(crossMs==0){endFade.Stop();audio.FinishFade();}
        audio.Clear();
        ReleaseDecoded();
        current=-1;
        UpdateTitle();
        ShowCover(null);
        cardTitle.Text="WOW Player";cardArtist.Text="";
        Seek.IsEnabled=false;
        Seek.Value=0;
        Find<TextBlock>("Song").Text="Escolha uma música";
        Find<TextBlock>("Info").Text="PLAYER OFFLINE";
        Find<TextBlock>("Elapsed").Text=Find<TextBlock>("Total").Text="00:00";
        Status("Arraste arquivos aqui ou clique em Abrir");
        State(false);
    }
    void State(bool playing) {
        Find<Button>("Play").Content=smallPlay.Content=playing?"\uE769":"\uE768";
        main.Caption.Text=compact && current>=0?rows[current].Title:"WOW PLAYER";
        if(playing){RegisterPlay();timer.Start();RefreshCadence();}
        else {timer.Stop();SetRendering(false);for(int i=0;i<bars.Length;i++){levels[i]=2;bars[i].ScaleY=2.0/29;}
            if(bigBars!=null)foreach(var bar in bigBars)((ScaleTransform)bar.RenderTransform).ScaleY=.005;
        }
        UpdateDiscordPresence();
    }
    void PlayPause() {
        if(radioActive){Reset();return;}
        if(stationMode){PlayStation();return;}
        if(files.Count==0){Open();return;}
        if(!audio.Loaded) {Start(SelectedIndex());return;}
        if(audio.State==PlaybackState.Playing) {audio.FinishFade();audio.Pause();State(false);}
        else if(audio.Play()) State(true);
        else Status("Não foi possível retomar o áudio.");
    }
    void Start(int i,bool play=true,TrackRow entry=null) {
        if(i<0 || i>=files.Count)return;
        Reset();
        string path=files[i];
        playingEntry=entry??list.SelectedItem as TrackRow;
        playingEntry=VisibleRow(i);
        if(playingEntry!=null && list.Items.Contains(playingEntry)){list.SelectedItem=playingEntry; list.ScrollIntoView(playingEntry);}
        string ext=Path.GetExtension(path).ToLowerInvariant();
        if((ext==".mid" || ext==".midi") && !audio.MidiReady) {
            Status("Escolha um SoundFont em Ctrl+P → Plug-ins de entrada e reinicie.");
            return;
        }
        if(!audio.Load(path,Volume.Value)){
            if(audio.Ready && prefs.FFmpeg)DecodeTrack(i,play);else Status(audio.Ready?"Formato não suportado pelo decodificador ativo.":"Nenhuma saída de áudio disponível.");
            return;
        }
        BeginTrack(i,play,path);
    }
    void BeginTrack(int i,bool play,string source){
        string path=files[i];
        audio.Effects(rows[i].Db,Volume.Value);
        if(play && !(crossMs>0?audio.FadeIn(crossMs,Volume.Value):audio.Play())){
            var error=Bass.LastError;
            audio.Clear();
            Status(audio.Ready?"Falha ao abrir a faixa ("+error+").":"Nenhuma saída de áudio disponível.");
            return;
        }
        current=i;
        if(!audio.PitchAvailable)eqMessage.Text="Velocidade, pitch ou reverso indisponível nesta faixa.";
        Find<TextBlock>("Song").Text=Path.GetFileNameWithoutExtension(path);
        Find<TextBlock>("Info").Text=Path.GetExtension(path).TrimStart('.').ToUpperInvariant()+"    /    "+(i+1).ToString("00");
        Status(Path.GetFileName(Path.GetDirectoryName(path)));
        Seek.Maximum=Math.Max(0,audio.Duration);
        Seek.IsEnabled=audio.Duration>0;
        if(Seek.IsEnabled && prefs.Wave) ScanWave(source);
        if(rows[i].Length=="—"){rows[i].Length=Clock(audio.Duration);rows[i].Update();}
        Find<TextBlock>("Total").Text=Clock(audio.Duration);
        State(play);
        DisplayTrack();
        if(rows[i].Subtracks>1)Status("Trilha "+(rows[i].Subtrack+1)+" de "+rows[i].Subtracks+" • Botão direito para escolher outra");
        LoadCover(path);
    }
    void Step(int direction,bool automatic=false) {
        if(!automatic && (radioActive || stationMode)){StationStep(direction);return;}
        if(files.Count==0) return;
        if(list.Items.Count==0){if(automatic)Reset();return;}
        int index=current<0?-1:list.Items.IndexOf(VisibleRow(current));
        int next=index+direction;
        if(automatic && repeat==2){Start(current);return;}
        else if(shuffle && list.Items.Count>1) next=index+random.Next(1,list.Items.Count);
        else if(automatic && repeat==0 && next>=list.Items.Count) {Reset();list.SelectedIndex=0;return;}
        var item=(TrackRow)list.Items[(next+list.Items.Count)%list.Items.Count];
        Start(rows.IndexOf(item.Original),true,item);
    }
    static string Clock(double value) {
        int sec=Math.Max(0,(int)value);
        return (sec/60).ToString("00")+":"+(sec%60).ToString("00");
    }
    bool VisualsHidden {get{return visualizer==null && (compact || main.Win.WindowState==WindowState.Minimized);}}
    void RefreshCadence(){
        SetRendering(main.Win.IsVisible && !VisualsHidden && timer.IsEnabled && (prefs.Spectrum || visualizer!=null));
        timer.Interval=TimeSpan.FromMilliseconds(VisualsHidden?100:50);
    }
    internal static double PlaybackRemaining(double position,double duration,int speed,bool reverse){
        if(duration<=0 || speed<1)return 0;
        double media=reverse?Math.Max(0,position):Math.Max(0,duration-position);
        return media/(speed/100.0);
    }
    void Tick() {
        if(radioActive){PollRadio();return;}
        if(pendingSeek)return;
        if(audio.State==PlaybackState.Stopped){Step(1,true);return;}
        bool hiddenDisplay=VisualsHidden;
        if(rendering && prefs.Crossfade==0)return;
        double position=audio.Position,duration=audio.Duration;
        int speed=audio.ActiveSpeed;
        bool reverse=audio.ActiveReverse;
        double rate=Math.Max(.5,speed/100.0);
        double remaining=PlaybackRemaining(position,duration,speed,reverse);
        double fadeWindow=duration>0?Math.Min(prefs.Crossfade,duration/rate*.48):0;
        bool nearTrackEnd=reverse?position<duration-.15:position>.15;
        // Fast playback needs a shorter poll interval near the transition or it can pass the fade window between ticks.
        int ms=remaining<=fadeWindow+.25?Math.Max(5,Math.Min(20,(int)Math.Ceiling(25/rate))):hiddenDisplay?100:50;
        if(timer.Interval.TotalMilliseconds!=ms)timer.Interval=TimeSpan.FromMilliseconds(ms);
        if(prefs.Crossfade>0 && current>=0 && temporary==null && duration>0 && nearTrackEnd &&
           remaining<=fadeWindow &&
           (repeat!=0 || shuffle || list.Items.IndexOf(VisibleRow(current))+1<list.Items.Count)){
            crossMs=Math.Max(1,(int)Math.Ceiling(Math.Min(remaining,prefs.Crossfade)*1000));
            audio.FadeOut(crossMs);
            endFade.Stop();endFade.Interval=TimeSpan.FromMilliseconds(crossMs+40);endFade.Start();
            try{Step(1,true);}finally{crossMs=0;}
            return;
        }
        if(hiddenDisplay || rendering)return;
        UpdateProgress(position);
        UpdateSpectrum();
    }
    void Save() {
        try {
            Directory.CreateDirectory(folder);
            File.WriteAllLines(Path.Combine(folder,"fila.txt"),files);
            File.WriteAllLines(Path.Combine(folder,"favoritas.txt"),favorites);
            SaveLists(Path.Combine(folder,"playlists.tsv"));
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void Show(string[] args) {
        main.Win.Show();
        foreach(var panel in panels)panel.Win.Owner=main.Win;
        TileWindows();
        SetupOptions();
        LoadStations();
        LoadFavorites();
        string saved=Path.Combine(folder,"fila.txt");
        if(!File.Exists(saved))
            saved=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VitraSom","fila.txt");
        if(!File.Exists(saved))
            saved=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Aural","fila.txt");
        bool showRadios=args.Length==1 && args[0]=="--radios";
        if(showRadios)ShowStations();
        if(!showRadios && args.Length>0) AddPaths(args.Select(Path.GetFullPath).ToArray());
        else if(prefs.Restore && File.Exists(saved)) {
            try {AddPaths(File.ReadAllLines(saved),false);}
            catch(IOException) {Status("Não foi possível ler a fila.");}
            catch(UnauthorizedAccessException) {Status("Sem acesso à fila.");}
        }
        if(audio.MissingPlugins!=null) Status("Plugins indisponíveis —"+audio.MissingPlugins);
        if(!audio.Ready) Status("Verifique a saída de áudio e reinicie o player.");
        main.Win.Activate();
        ScanWatched();
    }
    [STAThread] static int Main(string[] args) {
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        bool benchmark=args.Length==1 && args[0]=="--benchmark";
        bool catalog=args.Length==1 && args[0]=="--test-catalog";
        bool directory=args.Length==1 && args[0]=="--test-directory";
        bool streams=args.Length==1 && args[0]=="--test-stations";
        bool test=benchmark || catalog || directory || streams || args.Length==1 && args[0]=="--test";
        try {
            if(test) {
                Directory.CreateDirectory("test-output");
                Directory.SetCurrentDirectory("test-output");
            }
            if(catalog){CatalogTest();return 0;}
            if(directory){
                var results=RadioBrowser.Search("jazz","",false,System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                Check(results.Count>0 && results.Count<=50,"online directory");
                File.WriteAllText("directory.log","OK "+results.Count+" results");
                return 0;
            }
            var options=test?new Options():Options.Read(Path.Combine(DataPath,"preferencias.xml"));
            if(!test && Forward(options,args))return 0;
            var app=new Application {ShutdownMode=ShutdownMode.OnMainWindowClose};
            using(var engine=new Audio(test?0:-1,options)) {
                var player=new Player(engine);
                app.MainWindow=player.main.Win;
                if(streams)player.CheckStationsOnline();
                else if(benchmark)player.Benchmark();
                else if(test) player.Test();
                else {app.Dispatcher.BeginInvoke(new Action(()=>player.Show(args)));app.Run();}
                player.StopWave();
                player.worker.Wait();
                player.radioWorker.Wait();
                player.recordingTasks.Wait();
                player.analysisTask.ContinueWith(t=>{},System.Threading.Tasks.TaskScheduler.Default).Wait();
            }
            return 0;
        } catch(Exception ex) {
            if(test) File.WriteAllText("test.log",ex.ToString());
            else MessageBox.Show(ex.Message,"WOW Player");
            return 1;
        }
    }
}























