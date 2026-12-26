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
            if(compressor!=0)Bass.FXSetParameters(compressor,new DXCompressorParameters{
                fGain=0,fAttack=12,fRelease=180,fThreshold=Settings.CompressionThreshold,
                fRatio=Settings.CompressionRatio,fPredelay=4
            });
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
    float agcEnvelope,limiterGain=1;
    internal static double AutomaticGain(double envelope,double peak){
        double gain=envelope<.001?1:Math.Min(4,.18/envelope);
        return peak>0?Math.Min(gain,.97/peak):gain;
    }
    internal bool Bypassed {get{return effect==0 && processor==0 && compressor==0 && reverb==0;}}
    public void ApplyChannelMode(){if(Loaded)UpdateProcessor();}
    void UpdateProcessor(){
        var settings=Settings;
        bool needed=settings.Mono || settings.Quantize || settings.StereoWidth!=100 || settings.Limiter || settings.Agc;
        if(!needed){
            if(processor!=0 && Bass.ChannelRemoveDSP(channel,processor)){processor=0;samples=null;}
            return;
        }
        if(processor!=0)return;
        var info=Bass.ChannelGetInfo(channel);
        int channels=info.Channels,rate=info.Frequency;
        var noise=new Random();
        agcEnvelope=0;limiterGain=1;
        samples=(handle,stream,data,length,user)=>{
            var o=Settings;
            if(!o.Mono && !o.Quantize && o.StereoWidth==100 && !o.Limiter && !o.Agc)return;
            double agcAttack=Math.Exp(-1.0/Math.Max(1,rate*.05));
            double agcRelease=Math.Exp(-1.0/Math.Max(1,rate*.8));
            double limiterRelease=Math.Exp(-1.0/Math.Max(1,rate*.08));
            double width=o.StereoWidth/100.0;
            unsafe{
                float* pcm=(float*)data;
                for(int frame=0;frame+channels<=length/4;frame+=channels){
                    if(o.Mono){
                        double mono=0;
                        for(int k=0;k<channels;k++)mono+=pcm[frame+k];
                        mono/=channels;
                        for(int k=0;k<channels;k++)pcm[frame+k]=(float)mono;
                    }else if(channels>=2 && width!=1){
                        double left=pcm[frame],right=pcm[frame+1];
                        double mid=(left+right)*.5,side=(left-right)*.5*width;
                        pcm[frame]=(float)(mid+side);pcm[frame+1]=(float)(mid-side);
                    }
                    if(o.Agc){
                        double power=0,peak=0;
                        for(int k=0;k<channels;k++){
                            double sample=pcm[frame+k];
                            power+=sample*sample;peak=Math.Max(peak,Math.Abs(sample));
                        }
                        float rms=(float)Math.Sqrt(power/channels);
                        double coefficient=rms>agcEnvelope?agcAttack:agcRelease;
                        agcEnvelope=(float)(coefficient*agcEnvelope+(1-coefficient)*rms);
                        double gain=AutomaticGain(agcEnvelope,peak);
                        for(int k=0;k<channels;k++)pcm[frame+k]=(float)(pcm[frame+k]*gain);
                    }
                    if(o.Limiter){
                        double peak=0;
                        for(int k=0;k<channels;k++)peak=Math.Max(peak,Math.Abs(pcm[frame+k]));
                        double target=peak>.97?.97/peak:1;
                        if(target<limiterGain)limiterGain=(float)target;
                        else limiterGain=(float)(1-(1-limiterGain)*limiterRelease);
                        for(int k=0;k<channels;k++)pcm[frame+k]*=limiterGain;
                    }
                    if(o.Quantize){
                        for(int k=0;k<channels;k++){
                            double d=o.Dither?noise.NextDouble()-noise.NextDouble():0;
                            pcm[frame+k]=(float)(Math.Min(8388607,Math.Max(-8388608,Math.Round(pcm[frame+k]*8388608+d)))/8388608);
                        }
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









