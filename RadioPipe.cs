using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ManagedBass;

// The input URL comes from the radio dialog. Never allow file: segments on a network stream.
sealed class RadioPipe:IDisposable {
    readonly Process process;
    readonly CancellationTokenSource stop=new CancellationTokenSource();
    public volatile string Meta="";
    public int Handle;
    public Task Pump;
    RadioPipe(string url){
        string args="-nostdin -hide_banner -nostats -loglevel info -rw_timeout 10000000 -protocol_whitelist http,https,tcp,tls,crypto -threads 2 -filter_threads 1 -i \""+url+"\" -vn -map 0:a:0 -ac 2 -ar 48000 -f f32le pipe:1";
        process=new Process{StartInfo=new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg.exe"),args){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true}};
        process.ErrorDataReceived+=(s,e)=>{
            string line=e.Data;
            if(line==null || line.Length>512)return;
            int pos=line.IndexOf("StreamTitle",StringComparison.OrdinalIgnoreCase);
            if(pos>=0 && (pos=line.IndexOf(':',pos))>=0)Meta="StreamTitle='"+line.Substring(pos+1).Trim()+"';";
        };
        process.Start();
        process.BeginErrorReadLine();
    }
    public static RadioPipe Open(string url,int device){
        Bass.CurrentDevice=device;
        var pipe=new RadioPipe(url);
        try{
            pipe.Handle=Bass.CreateStream(48000,2,BassFlags.Float,StreamProcedureType.Push);
            if(pipe.Handle==0)throw new IOException();
            pipe.Pump=Task.Run(()=>pipe.Feed());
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
