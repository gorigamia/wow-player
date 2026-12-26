using System;
using System.IO;
using ManagedBass;
using System.Runtime.InteropServices;

partial class Audio : IDisposable {
    public static readonly int[] Hz = { 31,63,125,250,500,1000,2000,4000,8000,16000 };
    public readonly float[] Gains = new float[10], Spectrum = new float[1024];
    int effect;
    [StructLayout(LayoutKind.Sequential)]
    struct PeakEq {
        public int Band;
        public float Width,Q,Center,Gain;
        public int Channels;
    }
    [DllImport("bass_fx.dll")] static extern int BASS_FX_GetVersion();
    [DllImport("bass.dll")] static extern bool BASS_FXSetParameters(int handle,ref PeakEq parameters);
    [DllImport("bass.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
    static extern bool BASS_SetConfigPtr(uint option,string value);
    public string MissingPlugins {get; private set;}
    public bool MidiReady {get; private set;}
    int channel, frequency;
    bool module;
    public bool Ready {get; private set;}
    public double Duration {get; private set;}
    public bool Loaded {get {return channel != 0;}}
    public PlaybackState State {get {return Loaded ? Bass.ChannelIsActive(channel) : PlaybackState.Stopped;}}
    public double Position {
        get { return Bass.ChannelBytes2Seconds(channel,Bass.ChannelGetPosition(channel)); }
        set { Bass.ChannelSetPosition(channel,Bass.ChannelSeconds2Bytes(channel,value)); }
    }
    public Audio(int device = -1,Options settings=null) {
        Settings=settings??new Options();
        if(device<0 && Settings.Device!=""){
            for(int i=1;i<Bass.DeviceCount;i++){
                var info=Bass.GetDeviceInfo(i);
                if(info.IsEnabled && info.Name==Settings.Device){device=i;break;}
            }
            Fallback=device<0;
        }
        Ready=Bass.Init(device,Settings.Rate,Settings.DirectSound?DeviceInitFlags.DirectSound:DeviceInitFlags.Default);
        if(!Ready && device!=0){Fallback=true;Ready=Bass.Init(-1,44100);}
        Bass.PlaybackBufferLength=Settings.Buffer;
        if(!Ready) return;
        BASS_FX_GetVersion();
        foreach(string plugin in Plugins)
            if(Array.IndexOf(Settings.Disabled,plugin)<0)
            if(Bass.PluginLoad(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,plugin+".dll"))==0)
                MissingPlugins+=" "+plugin;
        var font=Settings.Soundfont!=""?Settings.Soundfont:Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"default.sf2");
        if(!File.Exists(font))font=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"GeneralUser-GS.sf2");
        MidiReady=File.Exists(font) && BASS_SetConfigPtr(0x80010403u,font); // MIDI_DEFFONT | UNICODE
    }
    public void Volume(double level) {
        if(Loaded) Bass.ChannelSetAttribute(channel,ChannelAttribute.Volume,Level(level));
    }
    public bool Band(int i,float gain) {
        Gains[i]=gain;
        if(!Loaded)return true;
        if(effect==0)return EnableEq();
        if(Array.TrueForAll(Gains,v=>v==0)){
            if(!Bass.ChannelRemoveFX(channel,effect))return false;
            effect=0;
            return true;
        }
        return SetBand(i,gain);
    }
    bool EnableEq(){
        if(Array.TrueForAll(Gains,v=>v==0))return true;
        // BASS_FX_BFX_PEAKEQ supports bands below 80 Hz.
        effect=Bass.ChannelSetFX(channel,(EffectType)0x10004,0);
        if(effect==0)return false;
        bool ok=true;
        for(int j=0;j<Gains.Length;j++)ok &= SetBand(j,Gains[j]);
        return ok;
    }
    bool SetBand(int i,float gain){
        var p=new PeakEq {Band=i,Width=1,Center=Math.Min(Hz[i],frequency*.45f),Gain=gain,Channels=-1};
        return BASS_FXSetParameters(effect,ref p);
    }
    public void Clear() {
        Live=false;
        if(Loaded) {
            if(module) Bass.MusicFree(channel); else Bass.StreamFree(channel);
            channel=0;
        }
        pitched=false;reverseStream=false;sourceFrequency=0;activePitch=0;activeSpeed=100;activeReverse=false;
    }
    public static int OpenFile(string path,BassFlags flags,out bool tracker) {
        int stream=Bass.CreateStream(path,0,0,flags);
        tracker=stream==0;
        return tracker ? Bass.MusicLoad(path,0,0,flags|BassFlags.Prescan|BassFlags.MusicStopBack,44100) : stream;
    }
    public bool Load(string path,double volume) {
        Clear();
        if(!Ready) return false;
        openedPath=path;
        module=false;
        if(Settings.Pitch!=0 || Settings.Speed!=100 || Settings.Reverse)
            channel=PitchStream(path,Settings.Pitch,Settings.Speed,Settings.Reverse,out sourceFrequency);
        pitched=Loaded;
        reverseStream=pitched && Settings.Reverse;
        if(!pitched)channel=OpenFile(path,BassFlags.Float,out module);
        if(!Loaded)return false;
        activePitch=pitched?Settings.Pitch:0;activeSpeed=pitched?Settings.Speed:100;activeReverse=pitched&&Settings.Reverse;
        InitializeChannel(volume);
        return true;
    }
    void InitializeChannel(double volume){
        compressor=reverb=processor=effect=0;trackGain=0;
        samples=null;
        UpdateProcessor();
        var info=Bass.ChannelGetInfo(channel);frequency=info.Frequency;Channels=info.Channels;
        if(sourceFrequency<=0)sourceFrequency=info.Frequency;
        Duration=Bass.ChannelBytes2Seconds(channel,Bass.ChannelGetLength(channel));
        Volume(volume);
        EnableEq();
    }
    public bool Play() {return Bass.ChannelPlay(channel,false);}
    public void Pause() {Bass.ChannelPause(channel);}
    public bool Analyze() {return Loaded && Bass.ChannelGetData(channel,Spectrum,(int)DataFlags.FFT2048)>0;}
    public void Dispose() {FinishFade();Clear(); if(Ready) Bass.Free();}
}










