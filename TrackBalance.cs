using System;
using System.Linq;
using System.Threading;
using ManagedBass;

static class TrackBalance {
    // Equal-width octaves, averaged over multiple positions and channels.
    public static int[] Analyze(string path,CancellationToken token){
        token.ThrowIfCancellationRequested();
        bool module;
        int stream=Audio.OpenFile(path,BassFlags.Decode|BassFlags.Float,out module);
        if(stream==0)return null;
        try{
            long bytes=Bass.ChannelGetLength(stream);
            var info=Bass.ChannelGetInfo(stream);
            const int size=8192;
            if(bytes<=0 || info.Channels<=0 || info.Channels>16)return null;
            int frames=(int)Math.Min(16,bytes/(size*4*info.Channels));
            if(frames==0)return null;
            var spectrum=new float[info.Channels*size/2];
            var energy=new double[10];
            long range=bytes-size*4*info.Channels;
            for(int j=0;j<frames;j++){
                token.ThrowIfCancellationRequested();
                long offset=(long)(range*((j+.5)/frames));
                if(!Bass.ChannelSetPosition(stream,offset-offset%(4*info.Channels)))continue;
                if(Bass.ChannelGetData(stream,spectrum,(int)(DataFlags.FFT8192|DataFlags.FFTIndividual))<=0)continue;
                int bin=Math.Max(1,(int)(22.0*size/info.Frequency));
                var local=new double[10];
                for(int b=0;b<10;b++){
                    int end=Math.Min(size/2,(int)Math.Round(Audio.Hz[b]*Math.Sqrt(2)*size/info.Frequency));
                    while(bin<end){
                        for(int c=0;c<info.Channels;c++){
                            double v=spectrum[bin*info.Channels+c];local[b]+=v*v;
                        }
                        bin++;
                    }
                }
                double total=local.Sum();
                if(total<1e-7)continue;
                for(int b=0;b<10;b++)energy[b]+=local[b]/total;
            }
            return Suggest(energy);
        }finally{if(module)Bass.MusicFree(stream);else Bass.StreamFree(stream);}
    }
    public static int[] Suggest(double[] energy){
        double peak=energy.Max();
        if(!(peak>0) || energy.Count(x=>x>peak*.0001)<4)return null;
        var result=new int[10];
        for(int b=0;b<10;b++){
            if(energy[b]<peak*.0001)continue;
            // Follow the broad spectral slope, correcting only local deviations.
            double sum=0;int count=0;
            for(int k=Math.Max(0,b-2);k<=Math.Min(9,b+2);k++){
                if(k==b || energy[k]<peak*.0001)continue;
                sum+=10*Math.Log10(energy[k]);count++;
            }
            if(count>=2)result[b]=(int)Math.Round(Math.Max(-3,Math.Min(2,(sum/count-10*Math.Log10(energy[b]))*.3)));
        }
        return result;
    }
}
