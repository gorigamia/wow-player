using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

sealed class DiscordRpc:IDisposable {
    sealed class Frame {
        public uint Opcode;
        public string Payload;
    }
    static readonly Encoding Utf8=new UTF8Encoding(false);
    readonly string clientId;
    readonly object stateLock=new object(),pipeLock=new object();
    readonly AutoResetEvent changed=new AutoResetEvent(false);
    readonly Thread worker;
    volatile bool stopping;
    volatile NamedPipeClientStream active;
    string activity;
    public string ClientId {get{return clientId;}}
    public static bool ValidId(string value){return Regex.IsMatch(value??"",@"^\d{17,20}$");}

    public DiscordRpc(string id){
        if(!ValidId(id))throw new ArgumentException("Application ID do Discord inválido.","id");
        clientId=id;
        worker=new Thread(Run){IsBackground=true,Name="WOW Player Discord RPC"};
        worker.Start();
    }
    static string Limit(string text){
        text=String.IsNullOrWhiteSpace(text)?"WOW Player":text.Trim();
        if(text.Length<=128)return text;
        int length=Char.IsHighSurrogate(text[127])?127:128;
        return text.Substring(0,length);
    }
    public void SetActivity(string details,string state,long? started=null,long? ends=null){
        var value=new Dictionary<string,object>{{"type",2},{"details",Limit(details)}};
        if(!String.IsNullOrWhiteSpace(state))value["state"]=Limit(state);
        if(started.HasValue || ends.HasValue){
            var timestamps=new Dictionary<string,object>();
            if(started.HasValue)timestamps["start"]=started.Value;
            if(ends.HasValue)timestamps["end"]=ends.Value;
            value["timestamps"]=timestamps;
        }
        var serializer=new JavaScriptSerializer{MaxJsonLength=16384};
        string next=serializer.Serialize(value);
        lock(stateLock){if(activity==next)return;activity=next;}
        changed.Set();
    }
    public void Clear(){
        lock(stateLock){if(activity==null)return;activity=null;}
        changed.Set();
    }
    string Current(){lock(stateLock)return activity;}
    void SendActivity(NamedPipeClientStream pipe){
        var args=new Dictionary<string,object>{{"pid",Process.GetCurrentProcess().Id}};
        string current=Current();
        args["activity"]=current==null?null:new JavaScriptSerializer{MaxJsonLength=16384}.DeserializeObject(current);
        var request=new Dictionary<string,object>{{"cmd","SET_ACTIVITY"},{"args",args},{"nonce",Guid.NewGuid().ToString("N")}};
        WriteFrame(pipe,1,new JavaScriptSerializer{MaxJsonLength=16384}.Serialize(request));
    }
    void Run(){
        while(!stopping){
            NamedPipeClientStream pipe=null;
            try{
                for(int i=0;i<10 && !stopping;i++){
                    pipe=new NamedPipeClientStream(".","discord-ipc-"+i,PipeDirection.InOut,PipeOptions.None);
                    try{pipe.Connect(250);active=pipe;break;}
                    catch(TimeoutException){pipe.Dispose();pipe=null;}
                    catch(IOException){pipe.Dispose();pipe=null;}
                }
                if(pipe==null || !pipe.IsConnected){
                    changed.WaitOne(2500);continue;
                }
                var hello=new Dictionary<string,object>{{"v",1},{"client_id",clientId}};
                WriteFrame(pipe,0,new JavaScriptSerializer().Serialize(hello));
                Frame ready=ReadFrame(pipe);
                if(ready==null || ready.Opcode!=1)throw new IOException("Discord IPC handshake failed.");
                SendActivity(pipe);
                using(var cancel=new CancellationTokenSource()){
                    var reader=Task.Run(()=>ReadLoop(pipe,cancel.Token));
                    while(!stopping && !reader.IsCompleted){
                        if(changed.WaitOne(1000))lock(pipeLock)SendActivity(pipe);
                    }
                    cancel.Cancel();
                    try{pipe.Dispose();}catch(IOException){}
                    try{reader.Wait(500);}catch(AggregateException){}
                }
            }catch(Exception){
                if(pipe!=null)try{pipe.Dispose();}catch(IOException){}
                if(!stopping)changed.WaitOne(2500);
            }finally{
                if(pipe!=null)try{pipe.Dispose();}catch(IOException){}
                if(Object.ReferenceEquals(active,pipe))active=null;
            }
        }
    }
    void ReadLoop(NamedPipeClientStream pipe,CancellationToken token){
        while(!stopping && !token.IsCancellationRequested){
            Frame frame=ReadFrame(pipe);
            if(frame==null || frame.Opcode==2)return;
            if(frame.Opcode==3){
                lock(pipeLock)WriteFrame(pipe,4,frame.Payload);
            }
        }
    }
    static void ReadExact(Stream stream,byte[] buffer,int count){
        int offset=0;
        while(offset<count){
            int read=stream.Read(buffer,offset,count-offset);
            if(read<=0)throw new EndOfStreamException();
            offset+=read;
        }
    }
    static Frame ReadFrame(Stream stream){
        var header=new byte[8];
        try{ReadExact(stream,header,header.Length);}catch(EndOfStreamException){return null;}
        uint opcode=BitConverter.ToUInt32(header,0),length=BitConverter.ToUInt32(header,4);
        if(length>16384)throw new InvalidDataException("Discord IPC frame too large.");
        var body=new byte[(int)length];
        ReadExact(stream,body,body.Length);
        return new Frame{Opcode=opcode,Payload=Utf8.GetString(body)};
    }
    static void WriteFrame(Stream stream,uint opcode,string json){
        byte[] body=Utf8.GetBytes(json??"");
        if(body.Length>16384)throw new InvalidDataException("Discord IPC frame too large.");
        var frame=new byte[8+body.Length];
        Buffer.BlockCopy(BitConverter.GetBytes(opcode),0,frame,0,4);
        Buffer.BlockCopy(BitConverter.GetBytes((uint)body.Length),0,frame,4,4);
        Buffer.BlockCopy(body,0,frame,8,body.Length);
        stream.Write(frame,0,frame.Length);stream.Flush();
    }
    public void Dispose(){
        stopping=true;changed.Set();
        var pipe=active;
        if(pipe!=null)try{pipe.Dispose();}catch(IOException){}
        if(worker!=null && worker.IsAlive)worker.Join(1500);
    }
}
