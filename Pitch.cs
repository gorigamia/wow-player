using System;
using System.Runtime.InteropServices;
using ManagedBass;

partial class Audio {
    [DllImport("bass_fx.dll")] static extern int BASS_FX_TempoCreate(int source,uint flags);
    const ChannelAttribute PitchAttribute=(ChannelAttribute)0x10001;
    bool pitched;
    string openedPath;
    public double Compensation;
    public bool PitchAvailable {get{return !Loaded || Settings.Pitch==0 || pitched;}}

    static int PitchStream(string file,int value){
        bool tracker;
        int decoder=OpenFile(file,BassFlags.Decode|BassFlags.Float,out tracker);
        if(decoder==0)return 0;
        // FREESOURCE transfers decoder ownership to the tempo stream.
        int stream=BASS_FX_TempoCreate(decoder,0x10000);
        if(stream==0){
            if(tracker)Bass.MusicFree(decoder);else Bass.StreamFree(decoder);
            return 0;
        }
        if(Bass.ChannelSetAttribute(stream,PitchAttribute,value))return stream;
        Bass.StreamFree(stream);
        return 0;
    }
    public bool ChangePitch(int value,double volume){
        if(Live)return false;
        if(value < -12 || value>12)return false;
        if(Loaded && pitched){
            if(!Bass.ChannelSetAttribute(channel,PitchAttribute,value))return false;
        }else if(Loaded && value!=0){
            int candidate=PitchStream(openedPath,value);
            if(candidate==0)return false;
            bool playing=State==PlaybackState.Playing;
            double at=Position;
            if(at>.01 && !Bass.ChannelSetPosition(candidate,Bass.ChannelSeconds2Bytes(candidate,at))){
                Bass.StreamFree(candidate);return false;
            }
            double gain=trackGain;
            Clear();
            channel=candidate;module=false;pitched=true;
            InitializeChannel(volume);
            Effects(gain,volume);
            if(playing && !Play())return false;
        }
        Settings.Pitch=value;
        return true;
    }
}

