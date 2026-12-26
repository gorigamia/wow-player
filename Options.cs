using System;
using System.IO;
using System.Xml.Serialization;
using System.Linq;
using System.Windows.Input;
using System.Collections.Generic;

public class Options {
    public string Headphone="";
    public int Pitch,Speed=100,StereoWidth=100,Bass,Treble,Scope,Resolution=4096,ScopeGain=1;
    public int CompressionThreshold=-14,CompressionRatio=3;
    public int ScopeMs;
    public bool ScopeGrid=true,ScopeSync=true;
    public string LastStation="";
    public string RecordingFolder="",DiscordClientId="1586184579591704589";
    public bool OnlineCovers=true;
    public bool Retro,Top,Tray,Single,Hotkeys,Mono,Reverse,Replay,Quantize,Dither,Compress,Limiter,Agc,Reverb,DirectSound,DiscordPresence=true;
    public bool Snap=true,Group=true,Spectrum=true,FFmpeg=true,Restore=true,History=false,Wave=true;
    public int Theme,Opacity=100,Mini=82,Fps=60,Preamp,Buffer=500,Rate=44100,Crossfade,Scroll,Size=100;
    public string Views="",Device="",Caption="%artist% - %title%",Column="%title%",Folders="",Soundfont="";
    public string[] Keys={"P","Left","Right","Up","Down"};
    public int[] Bands=new int[10];
    public string[] Disabled=new string[0];
    public Options Copy(){
        var copy=(Options)MemberwiseClone();copy.Keys=(string[])Keys.Clone();copy.Bands=(int[])Bands.Clone();return copy;
    }
    public static Options Read(string file){
        try{
            using(var input=File.OpenRead(file)){
                var o=(Options)new XmlSerializer(typeof(Options)).Deserialize(input);
                if(o.Scope<0 || o.Scope>8 || o.ScopeMs<0 || o.ScopeMs>40 || !new[]{2048,4096,8192}.Contains(o.Resolution) || o.ScopeGain<1 || o.ScopeGain>4 || o.Pitch < -12 || o.Pitch>12 || o.Speed<50 || o.Speed>1200 || o.StereoWidth<0 || o.StereoWidth>200 || o.Bass < -12 || o.Bass>12 || o.Treble < -12 || o.Treble>12 || o.CompressionThreshold < -36 || o.CompressionThreshold>0 || o.CompressionRatio<1 || o.CompressionRatio>12 || o.Keys.Length!=5 || o.Bands.Length!=10 || o.Theme<0 || o.Theme>2 || o.Fps<10 || o.Fps>120 ||
                    o.Opacity<30 || o.Opacity>100 || o.Mini<30 || o.Mini>100 || o.Size<75 || o.Size>130 ||
                    Math.Abs(o.Preamp)>12 || o.Buffer<100 || o.Buffer>3000 || o.Scroll<0 || o.Scroll>250 ||
                    o.Crossfade<0 || o.Crossfade>12 || o.Bands.Any(x=>Math.Abs(x)>12))return new Options();
                return o;
            }
        }catch(Exception){return new Options();}
    }
    public void Save(string file){
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string tmp=file+"."+Guid.NewGuid().ToString("N");
        using(var stream=File.Create(tmp))new XmlSerializer(typeof(Options)).Serialize(stream,this);
        if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
    }
    internal static string Format(string pattern,TrackRow row){
        var value=pattern.Replace("%title%",row.Title).Replace("%artist%",row.Artist=="—"?"":row.Artist)
            .Replace("%album%",row.Album=="—"?"":row.Album).Replace("%year%",row.Year)
            .Replace("%track%",row.Number).Replace("%codec%",row.Codec).Trim(' ','-','•');
        return value.Length==0?row.Title:value;
    }
}





