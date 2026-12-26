using System;
using System.Runtime.InteropServices;
using ManagedBass;

partial class Audio {
    [DllImport("bass_fx.dll")] static extern int BASS_FX_TempoCreate(int source,uint flags);
    [DllImport("bass_fx.dll")] static extern int BASS_FX_ReverseCreate(int source,float blockSeconds,uint flags);
    [DllImport("bass_fx.dll")] static extern int BASS_FX_TempoGetSource(int channel);
    const ChannelAttribute TempoAttribute=(ChannelAttribute)0x10000;
    const ChannelAttribute PitchAttribute=(ChannelAttribute)0x10001;
    const ChannelAttribute ReverseDirectionAttribute=(ChannelAttribute)0x11000;
    const int MaximumTempoPercent=600;
    bool pitched,reverseStream,activeReverse;
    int sourceFrequency,activePitch,activeSpeed=100;
    string openedPath;
    public double Compensation;
    public int ActiveSpeed {get{return Loaded&&pitched?activeSpeed:100;}}
    public bool ActiveReverse {get{return Loaded&&pitched&&activeReverse;}}
    public bool PitchAvailable {get{return !Loaded || (Settings.Pitch==0 && Settings.Speed==100 && !Settings.Reverse) || pitched;}}

    static void FreeSource(int source,bool tracker){if(tracker)Bass.MusicFree(source);else Bass.StreamFree(source);}
    static bool SetTempo(int stream,int pitch,int speed,int baseFrequency){
        int tempoPercent=Math.Min(speed,MaximumTempoPercent);
        double frequencyMultiplier=speed/(double)tempoPercent;
        if(baseFrequency<=0 || baseFrequency*frequencyMultiplier>1000000)return false;
        if(!Bass.ChannelSetAttribute(stream,TempoAttribute,tempoPercent-100) ||
            !Bass.ChannelSetAttribute(stream,PitchAttribute,pitch))return false;
        float outputFrequency=frequencyMultiplier>1.0001? (float)(baseFrequency*frequencyMultiplier):0;
        return Bass.ChannelSetAttribute(stream,ChannelAttribute.Frequency,outputFrequency);
    }
    static int PitchStream(string file,int pitch,int speed,bool reverse,out int baseFrequency){
        baseFrequency=0;
        bool tracker;
        int source=OpenFile(file,BassFlags.Decode|BassFlags.Float,out tracker);
        if(source==0)return 0;
        baseFrequency=Bass.ChannelGetInfo(source).Frequency;
        if(reverse){
            int reversed=BASS_FX_ReverseCreate(source,2,(uint)(BassFlags.Decode|BassFlags.Float|(BassFlags)0x10000));
            if(reversed==0){FreeSource(source,tracker);return 0;}
            source=reversed;tracker=false;
            if(!Bass.ChannelSetAttribute(source,ReverseDirectionAttribute,-1)){
                FreeSource(source,false);return 0;
            }
        }
        // FREESOURCE transfers decoder ownership to the tempo stream.
        int stream=BASS_FX_TempoCreate(source,0x10000);
        if(stream==0){FreeSource(source,tracker);return 0;}
        if(SetTempo(stream,pitch,speed,baseFrequency))return stream;
        Bass.StreamFree(stream);
        return 0;
    }
    public bool ChangePitch(int value,double volume){return ChangeTempo(value,Settings.Speed,Settings.Reverse,volume);}
    public bool ChangeSpeed(int speed,double volume){return ChangeTempo(Settings.Pitch,speed,Settings.Reverse,volume);}
    public bool ChangeReverse(bool reverse,double volume){return ChangeTempo(Settings.Pitch,Settings.Speed,reverse,volume);}
    bool ChangeTempo(int pitch,int speed,bool reverse,double volume){
        if(Live || pitch < -12 || pitch>12 || speed<50 || speed>1200)return false;
        bool needed=pitch!=0 || speed!=100 || reverse;
        if(!Loaded){Settings.Pitch=pitch;Settings.Speed=speed;Settings.Reverse=reverse;return true;}
        if(pitched && needed && reverseStream==reverse){
            int oldPitch=activePitch,oldSpeed=activeSpeed;
            bool oldReverse=activeReverse;
            if(!SetTempo(channel,pitch,speed,sourceFrequency)){
                SetTempo(channel,oldPitch,oldSpeed,sourceFrequency);
                activePitch=oldPitch;activeSpeed=oldSpeed;activeReverse=oldReverse;
                return false;
            }
            activePitch=pitch;activeSpeed=speed;activeReverse=reverse;
        }else if(pitched || needed){
            int candidate,rate=sourceFrequency;
            bool candidateModule=false;
            if(needed)candidate=PitchStream(openedPath,pitch,speed,reverse,out rate);
            else candidate=OpenFile(openedPath,BassFlags.Float,out candidateModule);
            if(candidate==0)return false;
            PlaybackState previousState=State;
            double at=Position;
            if(at>.01 && !Bass.ChannelSetPosition(candidate,Bass.ChannelSeconds2Bytes(candidate,at))){
                FreeSource(candidate,candidateModule);return false;
            }
            bool shouldStart=previousState==PlaybackState.Playing || previousState==PlaybackState.Paused;
            if(shouldStart){
                if(!Bass.ChannelSetAttribute(candidate,ChannelAttribute.Volume,0) || !Bass.ChannelPlay(candidate,false)){
                    FreeSource(candidate,candidateModule);return false;
                }
                if(previousState==PlaybackState.Paused && !Bass.ChannelPause(candidate)){
                    FreeSource(candidate,candidateModule);return false;
                }
            }
            double gain=trackGain;
            Bass.ChannelSetAttribute(candidate,ChannelAttribute.Volume,0);
            Clear();
            channel=candidate;module=candidateModule;pitched=needed;reverseStream=needed&&reverse;sourceFrequency=needed?rate:0;
            activePitch=pitch;activeSpeed=speed;activeReverse=reverse;
            Settings.Pitch=pitch;Settings.Speed=speed;Settings.Reverse=reverse;
            InitializeChannel(0);
            Effects(gain,0);
            if(previousState==PlaybackState.Playing)Bass.ChannelPlay(channel,false);
            if(previousState==PlaybackState.Paused)Bass.ChannelPause(channel);
            Volume(volume);
        }
        Settings.Pitch=pitch;Settings.Speed=speed;Settings.Reverse=reverse;
        return true;
    }
}

