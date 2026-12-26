using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Threading;
using Microsoft.Win32;
using ManagedBass;
using Forms=System.Windows.Forms;

partial class Player {
    static readonly string DataPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WOW Player");
    static Mutex instance;
    readonly Dictionary<string,int> history=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);

    readonly DispatcherTimer inboxTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
    readonly DispatcherTimer endFade=new DispatcherTimer();
    Forms.NotifyIcon tray;
    DiscordRpc discord;
    HwndSource sourceWindow;
    ControlTemplate aeroPlay;
    double scale=1;
    int crossMs;
    bool counted;
    [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);

    static bool Forward(Options o,string[] args){
        if(!o.Single)return false;
        bool first;
        instance=new Mutex(true,@"Local\WOWPlayer-"+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value,out first);
        if(first)return false;
        Directory.CreateDirectory(DataPath);
        string path=Path.Combine(DataPath,Guid.NewGuid().ToString("N"));
        File.WriteAllLines(path+".tmp",args.Select(a=>a=="--radios"?a:Path.GetFullPath(a)));
        File.Move(path+".tmp",path+".open");
        return true;
    }
    void Receive(){
        if(!Directory.Exists(folder))return;
        try{
            foreach(string file in Directory.GetFiles(folder,"*.open")){
                Guid id;
                if(!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file),"N",out id))continue;
                var paths=File.ReadAllLines(file);File.Delete(file);
                RestoreWindow();
                if(paths.Length==1 && paths[0]=="--radios")ShowStations();
                else if(paths.Length>0)AddPaths(paths);
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static void RegisterTypes(IEnumerable<string> selected){
        string exe=System.Reflection.Assembly.GetExecutingAssembly().Location;
        const string key=@"Software\WOW Player\Capabilities";
        foreach(string ext in selected){
            string id="WOWPlayer"+ext;
            using(var app=Registry.CurrentUser.CreateSubKey(key)){
                app.SetValue("ApplicationName","WOW Player");
                app.SetValue("ApplicationDescription","Reprodutor de músicas e playlists locais");
                using(var types=app.CreateSubKey("FileAssociations"))types.SetValue(ext,id);
            }
            using(var root=Registry.CurrentUser.CreateSubKey(@"Software\Classes\"+id)){
                root.SetValue("","WOW Player "+ext);
                using(var cmd=root.CreateSubKey(@"shell\open\command"))cmd.SetValue("","\""+exe+"\" \"%1\"");
            }
            using(var apps=Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))apps.SetValue("WOW Player",key);
        }
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:defaultapps"){UseShellExecute=true});
    }
    void RestoreWindow(){
        main.Win.Show();main.Win.WindowState=WindowState.Normal;main.Win.Activate();
    }
    void SetTray(bool enabled){
        if(enabled && tray==null){
            tray=new Forms.NotifyIcon{Text="WOW Player",Icon=System.Drawing.SystemIcons.Application,Visible=true};
            tray.DoubleClick+=(s,e)=>RestoreWindow();
            var menu=new Forms.ContextMenuStrip();
            menu.Items.Add("Abrir WOW Player",null,(s,e)=>RestoreWindow());
            menu.Items.Add("Tocar / pausar",null,(s,e)=>PlayPause());
            menu.Items.Add("Próxima",null,(s,e)=>Step(1));
            menu.Items.Add("Sair",null,(s,e)=>main.Win.Close());
            tray.ContextMenuStrip=menu;
        }else if(!enabled && tray!=null){tray.Visible=false;tray.Dispose();tray=null;}
        if(main.Win.IsVisible)main.Win.ShowInTaskbar=!enabled;
    }
    IntPtr OnKey(IntPtr hwnd,int msg,IntPtr id,IntPtr data,ref bool handled){
        if(msg!=0x312 || preferences!=null)return IntPtr.Zero;
        switch(id.ToInt32()){
            case 800:PlayPause();break;
            case 801:Step(-1);break;
            case 802:Step(1);break;
            case 803:Volume.Value=Math.Min(100,Volume.Value+5);break;
            case 804:Volume.Value=Math.Max(0,Volume.Value-5);break;
            default:return IntPtr.Zero;
        }
        handled=true;return IntPtr.Zero;
    }
    void SetHotkeys(bool enabled){
        if(sourceWindow==null || sourceWindow.IsDisposed)return;
        for(int i=0;i<5;i++)UnregisterHotKey(sourceWindow.Handle,800+i);
        if(!enabled)return;
        var errors=new List<string>();
        for(int i=0;i<5;i++){
            Key key;
            if(!Enum.TryParse(prefs.Keys[i],out key) || !RegisterHotKey(sourceWindow.Handle,800+i,0x4003,(uint)KeyInterop.VirtualKeyFromKey(key)))
                errors.Add(prefs.Keys[i]);
        }
        if(errors.Count>0)MessageBox.Show("Atalhos indisponíveis com Ctrl + Alt: "+String.Join(", ",errors),"WOW Player");
    }
    void RegisterPlay(){
        if(!prefs.History || counted || current<0)return;
        counted=true;
        var path=files[current];int n;history.TryGetValue(path,out n);history[path]=n+1;
    }
    void LoadHistory(){
        try{
            foreach(string line in File.ReadLines(Path.Combine(folder,"historico.tsv"))){
                var pair=line.Split('\t');int n;
                if(pair.Length==2 && int.TryParse(pair[0],out n))history[pair[1]]=n;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void SetupOptions(){
        sourceWindow=HwndSource.FromHwnd(new WindowInteropHelper(main.Win).Handle);
        sourceWindow.AddHook(OnKey);
        watchDelay.Tick+=(s,e)=>{watchDelay.Stop();FlushChanges();};
        audit.Tick+=(s,e)=>ScanWatched();
        inboxTimer.Tick+=(s,e)=>Receive();
        if(prefs.Single)inboxTimer.Start();
        if(prefs.History)LoadHistory();
        ApplyOptions(prefs,true);
        if(audio.Fallback)Status("Saída selecionada indisponível. Usando o dispositivo padrão.");
    }
    void ApplyOptions(Options o,bool initial=false){
        var old=prefs;
        audio.Settings=o;
        if(!initial && (o.Speed!=old.Speed || o.Pitch!=old.Pitch || o.Reverse!=old.Reverse)){
            if(audio.Live)Status("A velocidade vale para as próximas faixas locais.");
            else if(!audio.ChangeSpeed(o.Speed,Volume.Value)){
                o.Speed=old.Speed;o.Pitch=old.Pitch;o.Reverse=old.Reverse;
                Status("Não foi possível alterar a velocidade desta faixa.");
            }
        }
        theme=o.Theme;ApplyTheme();fade=o.Mini/100.0;
        var typeface=new FontFamily(o.Retro?"Consolas":"Segoe UI");
        Find<TextBlock>("Song").FontFamily=typeface;
        Find<TextBlock>("Info").FontFamily=typeface;
        list.FontFamily=typeface;list.RowHeight=o.Retro?21:25;
        Find<Button>("Play").Template=o.Retro?(ControlTemplate)Find<Button>("Next").Template:aeroPlay;
        foreach(var p in panels.Concat(new[]{main})){
            p.Win.Topmost=o.Top || (p==main && compact);
            p.Win.Opacity=o.Opacity/100.0;
        }
        SetTray(o.Tray);SetHotkeys(o.Hotkeys);
        RefreshCadence();
        UpdateScope();
        ((Border)wave.Parent).Visibility=o.Wave?Visibility.Visible:Visibility.Collapsed;
        if(!o.Wave)StopWave();
        else if(!radioActive && current>=0 && !old.Wave)ScanWave(temporary??files[current]);
        for(int i=0;i<10;i++)eqSliders[i].Value=o.Bands[i];
        if(bassSlider!=null)bassSlider.Value=o.Bass;
        if(trebleSlider!=null)trebleSlider.Value=o.Treble;
        if(widthSlider!=null)widthSlider.Value=o.StereoWidth;
        if(speedSlider!=null)speedSlider.Value=o.Speed;
        SyncTools();
        TrackRow.Pattern=o.Column;
        if(!initial){
            if(o.History && !old.History)LoadHistory();
            list.Items.Refresh();
            if(audio.Loaded){
                audio.ApplyChannelMode();
                if(current>=0)audio.Effects(rows[current].Db,Volume.Value);
            }
            DisplayTrack();BuildTree();
        }
        if(initial || old.Folders!=o.Folders){
            ConfigureWatchers();
            if(!initial)ScanWatched();
        }
        ConfigureDiscord();
    }
    void ConfigureDiscord(){
        string id=prefs.DiscordPresence?(prefs.DiscordClientId??"").Trim():"";
        if(discord!=null && discord.ClientId==id)return;
        if(discord!=null){discord.Clear();discord.Dispose();discord=null;}
        if(id!=""){
            if(!DiscordRpc.ValidId(id)){Status("Application ID do Discord inválido. Confira Ctrl+P → Discord Rich Presence.");return;}
            discord=new DiscordRpc(id);
        }
        UpdateDiscordPresence();
    }
    void UpdateDiscordPresence(){
        if(discord==null)return;
        if(!prefs.DiscordPresence){discord.Clear();return;}
        if(radioActive && liveStation!=null){
            string details=String.IsNullOrWhiteSpace(liveStation.Song)?liveStation.Label:radioLabel;
            discord.SetActivity(details,"Ao vivo • "+liveStation.Label);
            return;
        }
        if(current<0 || !audio.Loaded || audio.State==PlaybackState.Stopped){discord.Clear();return;}
        var row=rows[current];
        string state=row.Artist=="—"?"WOW Player":row.Artist+(row.Album=="—"?"":" • "+row.Album);
        if(audio.State==PlaybackState.Paused){discord.SetActivity(row.Title,"Pausado • "+state);return;}
        double position=audio.Position,duration=audio.Duration,rate=Math.Max(.5,audio.ActiveSpeed/100.0);
        double elapsed=(audio.ActiveReverse?Math.Max(0,duration-position):Math.Max(0,position))/rate;
        long started=(DateTimeOffset.UtcNow-TimeSpan.FromSeconds(elapsed)).ToUnixTimeSeconds();
        long? ends=duration>0?(long?)(started+(long)Math.Ceiling(duration/rate)):null;
        discord.SetActivity(row.Title,state,started,ends);
    }
    void ShutdownOptions(){
        if(discord!=null){discord.Clear();discord.Dispose();discord=null;}
        StopWatchers();inboxTimer.Stop();endFade.Stop();
        SetHotkeys(false);
        if(tray!=null){tray.Visible=false;tray.Dispose();tray=null;}
        prefs.Theme=theme;prefs.Mini=(int)Math.Round(fade*100);
        prefs.Bands=eqSliders.Select(s=>(int)s.Value).ToArray();
        scanCache.Save();
        try{
            prefs.Save(SettingsFile);
            if(prefs.History)File.WriteAllLines(Path.Combine(folder,"historico.tsv"),history.Select(x=>x.Value+"\t"+x.Key));
        }catch(Exception){}
    }
    void UpdateTitle(){
        var title=Find<TextBlock>("Song");
        title.RenderTransform=Transform.Identity;
        title.TextTrimming=TextTrimming.CharacterEllipsis;
        Find<StackPanel>("TrackLabel").Orientation=Orientation.Vertical;
        if(current<0){main.Win.Title="WOW Player";return;}
        string label=Options.Format(prefs.Caption,rows[current]);
        main.Win.Title=label+" • WOW Player";
        if(visualTitle!=null)visualTitle.Text=label;
        if(compact)main.Caption.Text=label;
        if(prefs.Scroll==0)return;
        Find<StackPanel>("TrackLabel").Orientation=Orientation.Horizontal;
        title.TextTrimming=TextTrimming.None;
        title.HorizontalAlignment=HorizontalAlignment.Left;
        var move=new TranslateTransform();title.RenderTransform=move;
        title.Dispatcher.BeginInvoke(new Action(()=>{
            if(title.RenderTransform!=move)return;
            title.UpdateLayout();
            double extra=title.DesiredSize.Width-((FrameworkElement)title.Parent).ActualWidth;
            if(extra>0)move.BeginAnimation(TranslateTransform.XProperty,new System.Windows.Media.Animation.DoubleAnimation(0,-extra,TimeSpan.FromSeconds(extra/prefs.Scroll)){
                AutoReverse=true,RepeatBehavior=System.Windows.Media.Animation.RepeatBehavior.Forever});
        }),DispatcherPriority.Loaded);
    }
}








