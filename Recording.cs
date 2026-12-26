using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ManagedBass;

sealed class RadioCapture {
    sealed class Block {
        public readonly byte[] Bytes=new byte[32768];
        public int Count;
    }
    readonly ConcurrentQueue<Block> free=new ConcurrentQueue<Block>();
    readonly BlockingCollection<Block> pending=new BlockingCollection<Block>();
    readonly DSPProcedure callback;
    readonly int channel,rate,channels;
    readonly string root,name;
    readonly DateTime started;
    long written;
    int dsp;
    volatile bool finished;
    public string Saved,Error;
    public readonly Task Writer;
    public double Seconds {get{return Interlocked.Read(ref written)/(4.0*rate*channels);}}
    public static string Root(string folder){
        return String.IsNullOrWhiteSpace(folder)?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),"WOW Player","Gravações"):folder;
    }
    public static string Clean(string name){
        name=(name??"").Trim();
        foreach(char c in Path.GetInvalidFileNameChars())name=name.Replace(c,'_');
        if(name.Length>70)name=name.Substring(0,70);
        name=name.Trim(' ','.');
        if(name.Length>0 && char.IsHighSurrogate(name[name.Length-1]))name=name.Substring(0,name.Length-1);
        if(name=="")name="Rádio";
        if(Regex.IsMatch(name,@"(?i)^(con|prn|aux|nul|com[1-9]|lpt[1-9])(\.|$)"))name="_"+name;
        return name;
    }
    public static string BasePath(string folder,string station,DateTime time){
        string safe=Clean(station);
        return Path.Combine(Root(folder),time.ToString("yyyy-MM-dd"),safe,time.ToString("yyyy-MM-dd HH-mm-ss")+" - "+safe);
    }
    public RadioCapture(int stream,int frequency,int count,string folder,string station){
        channel=stream;rate=frequency;channels=count;root=folder;name=station;started=DateTime.Now;
        for(int i=0;i<64;i++)free.Enqueue(new Block());
        callback=Receive;
        dsp=Bass.ChannelSetDSP(channel,callback,IntPtr.Zero,100);
        if(dsp==0)throw new IOException("Não foi possível capturar o áudio da rádio.");
        Writer=Task.Factory.StartNew(Write,CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
    }
    // The audio callback never waits for disk or for the encoder.
    void Receive(int handle,int stream,IntPtr data,int length,IntPtr user){
        for(int offset=0;offset<length && !finished;){
            Block b;
            if(!free.TryDequeue(out b)){
                Error="A gravação foi interrompida porque o disco ou o codificador não acompanhou o áudio.";
                finished=true;pending.CompleteAdding();return;
            }
            b.Count=Math.Min(length-offset,b.Bytes.Length);
            Marshal.Copy(IntPtr.Add(data,offset),b.Bytes,0,b.Count);
            try{pending.Add(b);}catch(InvalidOperationException){return;}
            offset+=b.Count;
        }
    }
    public void Stop(){
        if(dsp==0)return;
        Bass.ChannelRemoveDSP(channel,dsp);dsp=0;
        finished=true;pending.CompleteAdding();
        GC.KeepAlive(callback);
    }
    void Write(){
        string tmp=null;
        try{
            var target=BasePath(root,name,started);
            string dir=Path.GetDirectoryName(target);
            Directory.CreateDirectory(dir);
            tmp=Path.Combine(dir,"wow-"+Guid.NewGuid().ToString("N")+".partial");
            string args="-nostdin -hide_banner -loglevel error -f f32le -ar "+rate+" -ac "+channels+
                " -i pipe:0 -threads 1 -c:a flac -compression_level 3 -sample_fmt s16 -f flac -n \""+tmp+"\"";
            var start=new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg.exe"),args){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardError=true};
            using(var proc=Process.Start(start)){
                proc.BeginErrorReadLine();
                try{
                    using(var input=proc.StandardInput.BaseStream){
                        foreach(var b in pending.GetConsumingEnumerable()){
                            input.Write(b.Bytes,0,b.Count);
                            Interlocked.Add(ref written,b.Count);
                            free.Enqueue(b);
                        }
                    }
                    if(!proc.WaitForExit(10000) || proc.ExitCode!=0)throw new IOException("Falha ao finalizar o FLAC. Confira o espaço disponível.");
                }finally{
                    if(!proc.HasExited)proc.Kill();
                }
            }
            if(written==0)throw new IOException("Nenhum áudio recebido para salvar.");
            string path=target+".flac";
            for(int n=2;File.Exists(path);n++)path=target+" ("+n+").flac";
            File.Move(tmp,path);
            Saved=path;
        }catch(Exception e){
            Error=e.Message;
            if(tmp!=null && File.Exists(tmp)){
                if(written==0)Decoder.Delete(tmp);
                else Error+=" Arquivo parcial em "+tmp;
            }
        }finally{finished=true;}
    }
}

partial class Audio {
    public RadioCapture Record(string folder,string name){
        if(!Live || !Loaded)throw new InvalidOperationException("Conecte uma rádio primeiro.");
        return new RadioCapture(channel,frequency,Channels,folder,name);
    }
}

partial class Player {
    RadioCapture recording;
    Task recordingTasks=Task.FromResult(0);
    Button recordButton;
    string lastRecording;
    void RecordingControls(WrapPanel bar){
        recordButton=EqButton("● Gravar","Gravar a rádio atual • Ctrl+R",ToggleRecording);
        recordButton.IsEnabled=false;
        bar.Children.Add(recordButton);
        bar.Children.Add(EqButton("Gravações","Abrir pasta de gravações",OpenRecordings));
    }
    void OpenRecordings(){
        try{
            string root=RadioCapture.Root(prefs.RecordingFolder);
            Directory.CreateDirectory(root);
            Process.Start(new ProcessStartInfo("explorer.exe","\""+root+"\""){UseShellExecute=true});
        }catch(Exception ex){MessageBox.Show(main.Win,ex.Message,"Gravações");}
    }
    void RecordingState(){
        recordButton.IsEnabled=audio.Live && liveStation!=null;
        if(recording==null){
            recordButton.Content="● Gravar";recordButton.SetResourceReference(Control.ForegroundProperty,"ink");
            radioButton.Content="Rádios";return;
        }
        recordButton.Foreground=Brushes.Salmon;
        recordButton.Content="■ Parar "+Clock(recording.Seconds);
        radioButton.Content="● REC "+Clock(recording.Seconds);
    }
    void ToggleRecording(){
        if(recording!=null){EndRecording();return;}
        if(!audio.Live || liveStation==null){Status("Conecte uma rádio para gravar.");return;}
        try{
            var capture=recording=audio.Record(prefs.RecordingFolder,liveStation.Label);
            RecordingState();
            recordingTasks=recordingTasks.IsCompleted?capture.Writer:Task.WhenAll(recordingTasks,capture.Writer);
            capture.Writer.ContinueWith(t=>{
                if(main.Win.Dispatcher.HasShutdownStarted)return;
                main.Win.Dispatcher.BeginInvoke(new Action(()=>{
                    if(recording==capture)EndRecording();
                    if(capture.Saved!=null){
                        lastRecording=capture.Saved;
                        recordButton.ToolTip="Última gravação • "+lastRecording;
                        if(recording==null)Status("Gravação salva • "+Path.GetFileName(lastRecording));
                    }
                    if(capture.Error!=null && main.Win.IsVisible)MessageBox.Show(main.Win,capture.Error,"Gravação de rádio");
                }));
            },TaskScheduler.Default);
        }catch(Exception ex){MessageBox.Show(main.Win,ex.Message,"Gravação de rádio");}
    }
    void EndRecording(){
        if(recording==null)return;
        recording.Stop();recording=null;RecordingState();
    }
}
