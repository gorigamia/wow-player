using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using ManagedBass;

// The input URL comes from the radio dialog. Never allow file: segments on a network stream.
sealed class RadioPipe:IDisposable {
    readonly Process process;
    readonly CancellationTokenSource stop=new CancellationTokenSource();
    public volatile string Meta="";
    public volatile string Codec="",Kbps="",StationName="";
    public volatile bool Ready;
    public volatile string Rate="";
    bool outputStarted;
    internal void ParseLine(string line){
        if(line==null || line.Length>1024)return;
        var tag=Regex.Match(line,@"(?i)(StreamTitle|icy-name|icy-br|icy-title)\s*[:=]\s*(.*)");
        if(tag.Success){
            string value=tag.Groups[2].Value.Trim();
            switch(tag.Groups[1].Value.ToLowerInvariant()){
                case "icy-name":StationName=value;break;
                case "icy-br":if(Regex.IsMatch(value,@"^[1-9]\d*$"))Kbps=value;break;
                default:Meta="StreamTitle='"+value+"';";break;
            }
        }
        if(line.StartsWith("Output #") || line.StartsWith("Stream mapping:"))outputStarted=true;
        if(outputStarted)return;
        var fmt=Regex.Match(line,@"Audio:\s*([\w-]+)");
        if(!fmt.Success)return;
        Codec=fmt.Groups[1].Value.ToUpperInvariant();
        if(Codec=="AAC" && line.Contains("HE-AAC"))Codec="AAC+";
        var hz=Regex.Match(line,@"(\d+) Hz");
        int frequency;
        if(Int32.TryParse(hz.Groups[1].Value,out frequency))Rate=(frequency/1000.0).ToString("0.##")+" kHz";
        var rate=Regex.Match(line,@"(\d+) kb/s");
        if(Kbps=="" && rate.Success)Kbps=rate.Groups[1].Value;
    }
    public int Handle;
    public Task Pump;
    RadioPipe(string url){
        string args="-nostdin -hide_banner -nostats -loglevel verbose -rw_timeout 10000000 -analyzeduration 1200000 -probesize 131072 -protocol_whitelist http,https,tcp,tls,crypto -threads 2 -filter_threads 1 -i \""+url+"\" -vn -map 0:a:0 -ac 2 -ar 48000 -f f32le pipe:1";
        process=new Process{StartInfo=new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg.exe"),args){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardErrorEncoding=System.Text.Encoding.UTF8}};
        process.ErrorDataReceived+=(s,e)=>ParseLine(e.Data);
        process.Start();
        process.BeginErrorReadLine();
    }
    public static RadioPipe Open(string url,int device){
        Bass.CurrentDevice=device;
        var pipe=new RadioPipe(url);
        try{
            pipe.Handle=Bass.CreateStream(48000,2,BassFlags.Float,StreamProcedureType.Push);
            if(pipe.Handle==0)throw new IOException();
            pipe.Pump=Task.Factory.StartNew(pipe.Feed,CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
            return pipe;
        }catch{pipe.Dispose();throw;}
    }
    void Feed(){
        var token=stop.Token;
        byte[] block=new byte[16384];
        try{
            using(var output=process.StandardOutput.BaseStream){
                int carry=0;
                while(!token.IsCancellationRequested){
                    int read=output.Read(block,carry,block.Length-carry);
                    if(read==0)break;
                    int size=read+carry;
                    carry=size%8;size-=carry;
                    if(token.IsCancellationRequested)break;
                    int queued=Bass.StreamPutData(Handle,block,size);
                    if(queued<0)break;
                    if(size>0)Ready=true;
                    if(carry>0)Buffer.BlockCopy(block,size,block,0,carry);
                    while(queued>384000 && !token.WaitHandle.WaitOne(60))
                        queued=Bass.StreamPutData(Handle,IntPtr.Zero,0);
                }
            }
        }catch(IOException){}catch(InvalidOperationException){}
        finally{
            if(!token.IsCancellationRequested)Bass.StreamPutData(Handle,IntPtr.Zero,(int)StreamProcedureType.End);
        }
    }
    public void Dispose(){
        stop.Cancel();
        try{if(!process.HasExited)process.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        if(Pump==null){process.Dispose();stop.Dispose();return;}
        Pump.ContinueWith(t=>{process.Dispose();stop.Dispose();},TaskScheduler.Default);
    }
}
