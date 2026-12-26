using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using ManagedBass;

partial class Player {
    const int Columns=640;
    Task worker=Task.FromResult(0);
    CancellationTokenSource scan;
    Grid wave;
    int elapsedSecond=-1;
    TextBlock elapsedText;
    bool pendingSeek;
    void RequestSeek(double seconds,bool dragging){
        if(updating || !audio.Loaded || radioActive)return;
        pendingSeek=dragging;
        if(!dragging){audio.Position=seconds;UpdateDiscordPresence();}
    }
    void CommitSeek(){
        if(!pendingSeek)return;
        pendingSeek=false;
        if(audio.Loaded && !radioActive){audio.Position=Seek.Value;UpdateDiscordPresence();}
    }
    readonly TranslateTransform cursorOffset=new TranslateTransform();
    // Accessed only from the serial waveform worker. 96 x 640 floats = 240 KiB.
    readonly Dictionary<string,float[]> waveCache=new Dictionary<string,float[]>(StringComparer.OrdinalIgnoreCase);
    readonly Queue<string> waveOrder=new Queue<string>();
    readonly float[] waveBuffer=new float[16384];
    int cacheHits;
    readonly RectangleGeometry playedClip=new RectangleGeometry();
    void SetupWave() {
        wave=Find<Grid>("Wave");
        elapsedText=Find<TextBlock>("Elapsed");
        Find<Border>("CursorLine").RenderTransform=cursorOffset;
        Find<Path>("Played").Clip=playedClip;
        wave.MouseLeftButtonDown+=(s,e)=>{
            if(!Seek.IsEnabled)return;
            wave.CaptureMouse();
            Scrub(e.GetPosition(wave).X);
        };
        wave.MouseMove+=(s,e)=>{
            if(wave.IsMouseCaptured && e.LeftButton==MouseButtonState.Pressed)
                Scrub(e.GetPosition(wave).X);
        };
        wave.MouseLeftButtonUp+=(s,e)=>wave.ReleaseMouseCapture();
        wave.LostMouseCapture+=(s,e)=>CommitSeek();
        Seek.AddHandler(Mouse.LostMouseCaptureEvent,new MouseEventHandler((s,e)=>CommitSeek()),true);
        wave.SizeChanged+=(s,e)=>{Progress(Seek.Value);if(!resizing)DrawWave();};
    }
    void Scrub(double x) {
        if(wave.ActualWidth>0 && Seek.IsEnabled)
            Seek.Value=Math.Max(0,Math.Min(1,x/wave.ActualWidth))*Seek.Maximum;
    }
    void Progress(double seconds) {
        if(elapsedSecond!=(int)seconds){
            elapsedSecond=(int)seconds;
            elapsedText.Text=Clock(seconds);
        }
        if(!prefs.Wave)return;
        double x=Seek.Maximum>0?wave.ActualWidth*seconds/Seek.Maximum:0;
        playedClip.Rect=new Rect(0,0,x,wave.ActualHeight);
        cursorOffset.X=Math.Max(0,x-1);
    }
    void StopWave() {
        pendingSeek=false;
        if(scan!=null) {scan.Cancel();scan.Dispose();scan=null;}
        lastPeaks=null;
        wave.ReleaseMouseCapture();
        Find<Path>("Played").Data=Find<Path>("Peaks").Data=null;
        Find<Border>("CursorLine").Visibility=Visibility.Collapsed;
        Find<TextBlock>("WaveHint").Text="Forma de onda";
    }
    void ScanWave(string file) {
        Progress(Seek.Value);
        scan=new CancellationTokenSource();
        var token=scan.Token;
        Find<TextBlock>("WaveHint").Text="Lendo áudio…";
        Find<Border>("CursorLine").Visibility=Visibility.Visible;
        // Serialize readers so rapid track changes cannot open many decoders.
        worker=worker.ContinueWith(previous=>{
            if(token.IsCancellationRequested)return;
            try {
                var info=new System.IO.FileInfo(file);
                string key=info.FullName+"|"+info.Length+"|"+info.LastWriteTimeUtc.Ticks;
                float[] cached;
                if(waveCache.TryGetValue(key,out cached)){
                    cacheHits++;
                    PublishWave(token,cached);
                    return;
                }
                var complete=ReadPeaks(file,token,values=>PublishWave(token,values),waveBuffer);
                if(complete!=null && !token.IsCancellationRequested){
                    if(waveOrder.Count>=96)waveCache.Remove(waveOrder.Dequeue());
                    waveCache.Add(key,complete);waveOrder.Enqueue(key);
                }
            } catch(Exception) {
                PublishWave(token,null);
            }
        },TaskScheduler.Default);
    }
    void PublishWave(CancellationToken token,float[] values) {
        if(token.IsCancellationRequested)return;
        wave.Dispatcher.BeginInvoke(new Action(()=>{
            if(token.IsCancellationRequested)return;
            Find<TextBlock>("WaveHint").Text=values==null?"Forma de onda indisponível":"";
            lastPeaks=values;
            DrawWave();
        }));
    }
    float[] lastPeaks,drawnPeaks;
    Size drawnSize;
    StreamGeometry drawnGeometry;
    void DrawWave() {
            var values=lastPeaks;
            if(values==null || wave.ActualWidth<=0)return;
            double pitch=wave.ActualWidth/values.Length;
            Find<Path>("Peaks").StrokeThickness=Find<Path>("Played").StrokeThickness=pitch*.83;
            double mid=wave.ActualHeight/2;
            if(values==drawnPeaks && wave.RenderSize==drawnSize){
                Find<Path>("Peaks").Data=Find<Path>("Played").Data=drawnGeometry;
                return;
            }
            float maximum=0.00001f;
            foreach(float v in values) maximum=Math.Max(maximum,v);
            var geometry=new StreamGeometry();
            using(var context=geometry.Open()) {
                for(int i=0;i<values.Length;i++) {
                    double h= Math.Max(.5,(mid-1)*values[i]/maximum);
                    context.BeginFigure(new Point(pitch*(i+.5),mid-h),false,false);
                    context.LineTo(new Point(pitch*(i+.5),mid+h),true,false);
                }
            }
            geometry.Freeze();
            drawnPeaks=values;drawnSize=wave.RenderSize;drawnGeometry=geometry;
            Find<Path>("Peaks").Data=Find<Path>("Played").Data=geometry;
    }
    static float[] ReadPeaks(string file,CancellationToken token,Action<float[]> publish,float[] buffer=null) {
        bool tracker;
        int reader=Audio.OpenFile(file,BassFlags.Decode|BassFlags.Float,out tracker);
        if(reader==0){publish(null);return null;}
        try {
            long samples=Bass.ChannelGetLength(reader)/sizeof(float);
            if(samples<=0){publish(null);return null;}
            if(buffer==null)buffer=new float[16384];
            var peaks=new float[Columns];
            long offset=0;
            var watch=Stopwatch.StartNew();
            while(offset<samples && !token.IsCancellationRequested) {
                int count=Bass.ChannelGetData(reader,buffer,buffer.Length*sizeof(float))/sizeof(float);
                if(count<=0)break;
                // Aggregate all channels without cancelling opposite phases.
                for(int i=0;i<count && offset<samples;) {
                    int col=(int)(offset*Columns/samples);
                    long end=((col+1)*samples+Columns-1)/Columns;
                    int stop=i+(int)Math.Min(count-i,end-offset);
                    offset+=stop-i;
                    float peak=peaks[col];
                    while(i<stop)peak=Math.Max(peak,Math.Abs(buffer[i++]));
                    peaks[col]=peak;
                }
                if(watch.ElapsedMilliseconds>=160) {
                    publish((float[])peaks.Clone());
                    watch.Restart();
                }
            }
            if(!token.IsCancellationRequested)publish(offset==0?null:peaks);
            return offset>=samples?peaks:null;
        } finally {
            if(tracker)Bass.MusicFree(reader);else Bass.StreamFree(reader);
        }
    }
}




