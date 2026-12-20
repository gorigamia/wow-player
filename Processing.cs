using System;
using System.IO;
using ManagedBass;
using ManagedBass.DirectX8;

partial class Audio {
    public static readonly string[] Plugins={"bassflac","bassopus","bassmidi","basswv","bassape","bassalac","basswma","bassdsd","basshls"};
    public Options Settings;
    public bool Fallback;
    int compressor,reverb,oldStream;
    bool oldModule;
    double trackGain;
    DSPProcedure samples,oldSamples;
    public void Effects(double gain,double volume){
        trackGain=gain;
        Volume(volume);
        if(!Loaded)return;
        UpdateProcessor();
        if(compressor!=0)Bass.ChannelRemoveFX(channel,compressor);
        if(reverb!=0)Bass.ChannelRemoveFX(channel,reverb);
        compressor=reverb=0;
        if(Settings.Compress){
            compressor=Bass.ChannelSetFX(channel,EffectType.DXCompressor,-1);
            Bass.FXSetParameters(compressor,new DXCompressorParameters{fGain=0,fAttack=12,fRelease=180,fThreshold=-14,fRatio=3,fPredelay=4});
        }
        if(Settings.Reverb){
            reverb=Bass.ChannelSetFX(channel,EffectType.DXReverb,-2);
            Bass.FXSetParameters(reverb,new DXReverbParameters{fInGain=0,fReverbMix=-15,fReverbTime=750,fHighFreqRTRatio=.6f});
        }
    }
    internal float ChannelPeak(){
        var data=new float[2048];
        if(Bass.ChannelGetData(channel,data,data.Length*sizeof(float))<=0)return -1;
        float peak=0;foreach(float value in data)peak=Math.Max(peak,Math.Abs(value));
        return peak;
    }
    internal double CurrentLevel {get{return Bass.ChannelGetAttribute(channel,ChannelAttribute.Volume);}}
    internal bool EffectsActive {get{return compressor!=0 && reverb!=0;}}
    internal bool Fading {get{return oldStream!=0;}}
    float Level(double volume){
        double db=Settings.Preamp+Compensation+(Settings.Replay?trackGain:0);
        return (float)(volume*.01*Math.Pow(10,Math.Max(-48,Math.Min(18,db))/20));
    }
    // Process the floating-point channel after EQ and effects, before device mixing.
    int processor;
    internal bool Bypassed {get{return effect==0 && processor==0 && compressor==0 && reverb==0;}}
    public void ApplyChannelMode(){if(Loaded)UpdateProcessor();}
    void UpdateProcessor(){
        if(!Settings.Mono && !Settings.Quantize){
            if(processor!=0 && Bass.ChannelRemoveDSP(channel,processor)){processor=0;samples=null;}
            return;
        }
        if(processor!=0)return;
        int channels=Bass.ChannelGetInfo(channel).Channels;
        var noise=new Random();
        samples=(handle,stream,data,length,user)=>{
            var o=Settings;
            if(!o.Mono && !o.Quantize)return;
            unsafe{
                float* pcm=(float*)data;
                for(int frame=0;frame+channels<=length/4;frame+=channels){
                    double mono=0;
                    if(o.Mono){
                        for(int k=0;k<channels;k++)mono+=pcm[frame+k];
                        mono/=channels;
                    }
                    for(int k=0;k<channels;k++){
                        double v=o.Mono?mono:pcm[frame+k];
                        if(o.Quantize){
                            double d=o.Dither?noise.NextDouble()-noise.NextDouble():0;
                            v=Math.Min(8388607,Math.Max(-8388608,Math.Round(v*8388608+d)))/8388608;
                        }
                        pcm[frame+k]=(float)v;
                    }
                }
            }
        };
        processor=Bass.ChannelSetDSP(channel,samples,IntPtr.Zero,-10);
    }
    public void FadeOut(int ms){
        FinishFade();
        oldStream=channel;oldModule=module;oldSamples=samples;
        channel=0;
        Bass.ChannelSlideAttribute(oldStream,ChannelAttribute.Volume,0,ms);
    }
    public void FinishFade(){
        if(oldStream==0)return;
        if(oldModule)Bass.MusicFree(oldStream);else Bass.StreamFree(oldStream);
        oldStream=0;GC.KeepAlive(oldSamples);oldSamples=null;
    }
    public bool FadeIn(int ms,double volume){
        Bass.ChannelSetAttribute(channel,ChannelAttribute.Volume,0);
        if(!Play())return false;
        return Bass.ChannelSlideAttribute(channel,ChannelAttribute.Volume,Level(volume),ms);
    }
}









