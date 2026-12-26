using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

static class Decoder {
    public static bool Atrac(string path){
        return Regex.IsMatch(path,@"\.(oma|omg|aa3|aea|at3|at9|atrac|atrac3|at3p)$",RegexOptions.IgnoreCase);
    }
    static string Run(string path,string output,CancellationToken token,int subtrack=0){
        token.ThrowIfCancellationRequested();
        var args="-nostdin -hide_banner -nostats -protocol_whitelist file -threads 2 -filter_threads 1 "+
            (subtrack>0?"-track_index "+subtrack+" ":"")+"-i \""+path+"\"";
        if(output!=null)args+=" -map 0:a:0 -vn -c:a pcm_f32le -n \""+output+"\"";
        var start=new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg.exe"),args){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,StandardErrorEncoding=Encoding.UTF8
        };
        using(var proc=Process.Start(start))
        using(token.Register(()=>{try{if(!proc.HasExited)proc.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}})){
            string report=proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            token.ThrowIfCancellationRequested();
            if(output!=null && proc.ExitCode!=0)throw new InvalidDataException("Falha na decodificação.");
            return report;
        }
    }
    public static void Probe(TrackRow row,CancellationToken token){
        string report=Run(row.FileName,null,token);
        var audio=Regex.Match(report,@"Audio: ([^ ,]+).*?, (\d+) Hz");
        if(!audio.Success)return;
        bool game=report.Contains("Input #0, libgme,");
        bool tracker=report.Contains("Input #0, libopenmpt,");
        if(!game && !tracker)row.Codec=audio.Groups[1].Value.ToUpperInvariant();
        row.Rate=(int.Parse(audio.Groups[2].Value)/1000.0).ToString("0.###");
        var dur=Regex.Match(report,@"Duration: (\d+):(\d+):(\d+)");
        if(dur.Success)row.Length=(int.Parse(dur.Groups[1].Value)*60+int.Parse(dur.Groups[2].Value))+":"+dur.Groups[3].Value;
        var br=Regex.Match(report,@"bitrate: (\d+) kb/s");
        if(br.Success && !game && !tracker)row.Kbps=br.Groups[1].Value;
        foreach(Match m in Regex.Matches(report,@"(?im)^[ \t]*(title|artist|album|date|year|track|game|song|author|tracks)[ \t]*:[ \t]*([^\r\n]+)")){
            string value=m.Groups[2].Value.Trim();
            switch(m.Groups[1].Value.ToLowerInvariant()){
                case "tracks":
                    int count;
                    if(game && Int32.TryParse(value,out count))row.Subtracks=Math.Min(256,count);
                    break;
                case "song":case "title":row.Title=value;break;
                case "author":case "artist":row.Artist=value;break;
                case "game":case "album":row.Album=value;break;
                case "date":case "year":row.Year=value.Substring(0,Math.Min(value.Length,4));break;
                case "track":row.Number=value.Split('/')[0];break;
            }
        }
    }
    public static void Delete(string path){
        if(path==null)return;
        try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public static string ConvertFile(string path,CancellationToken token,int subtrack=0){
        string output=Path.Combine(Path.GetTempPath(),"wow-"+Guid.NewGuid().ToString("N")+".wav");
        try{Run(path,output,token,subtrack);return output;}
        catch{Delete(output);throw;}
    }
}

partial class Player {
    CancellationTokenSource decoding;
    string temporary;
    void ReleaseDecoded(){
        if(decoding!=null){decoding.Cancel();decoding=null;}
        if(temporary==null)return;
        string old=temporary;temporary=null;
        Task.WhenAll(worker,analysisTask).ContinueWith(t=>Decoder.Delete(old),TaskScheduler.Default);
    }
    async void DecodeTrack(int i,bool play){
        var job=decoding=new CancellationTokenSource();
        var path=files[i];
        var row=rows[i];
        Status("Preparando áudio local…");
        try {
            int subtrack=row.Subtrack;
            string wav=await Task.Run(()=>Decoder.ConvertFile(path,job.Token,subtrack));
            int index=rows.IndexOf(row);
            if(job.IsCancellationRequested || index<0){Decoder.Delete(wav);return;}
            temporary=wav;
            if(audio.Load(wav,Volume.Value))BeginTrack(index,play,wav);
            else Status("Não foi possível reproduzir o áudio convertido.");
        } catch(OperationCanceledException){}
        catch(Exception){if(!job.IsCancellationRequested)Status("Arquivo inválido, protegido ou incompatível.");}
        finally{if(decoding==job)decoding=null;job.Dispose();}
    }
}



