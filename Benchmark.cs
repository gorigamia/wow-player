using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;

partial class Player {
    // Off-screen CPU and allocation comparison, not a real-time FPS measurement.
    void Benchmark(){
        AppDomain.MonitoringIsEnabled=true;
        var domain=AppDomain.CurrentDomain;
        string file=Path.GetFullPath("bench.wav");
        const int frames=44100*30;
        using(var w=new BinaryWriter(File.Create(file))){
            w.Write(0x46464952);w.Write(36+frames*4);w.Write(0x45564157);
            w.Write(0x20746D66);w.Write(16);w.Write(131073);w.Write(44100);
            w.Write(176400);w.Write(1048580);w.Write(0x61746164);w.Write(frames*4);
            for(int n=0;n<frames;n++){short v=(short)(12000*Math.Sin(.13*n)*Math.Sin(.0008*n));w.Write(v);w.Write((short)-v);}
        }
        Import(new[]{file});
        worker.Wait();coverTask.Wait();
        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
        Render(main,"benchmark");
        timer.Stop();
        var root=(FrameworkElement)main.Win.Content;
        Action frame=()=>{
            Tick();
            updating=true;
            Seek.Value=(Seek.Value+.016)%30;
            updating=false;
            root.UpdateLayout();
        };
        for(int i=0;i<30;i++)frame();
        using(var log=new StreamWriter("benchmark.txt")){
            Action<string,int,Action> measure=(label,count,run)=>{
                var process=Process.GetCurrentProcess();
                var clock=Stopwatch.StartNew();
                var cpu=process.TotalProcessorTime;
                long bytes=domain.MonitoringTotalAllocatedMemorySize;
                for(int i=0;i<count;i++)run();
                process.Refresh();
                log.WriteLine("{0}: {1} loops, {2} ms elapsed, {3} ms process CPU, {4} bytes allocated",label,count,clock.ElapsedMilliseconds,
                    (int)(process.TotalProcessorTime-cpu).TotalMilliseconds,domain.MonitoringTotalAllocatedMemorySize-bytes);
                process.Dispose();
            };
            measure("UI",600,frame);
            foreach(int width in new[]{720,1280}){
                int height=width==720?32:540;
                var scope=new ScopeView{Channels=2,Mode=2,Count=4096,ClipToBounds=true};
                foreach(var key in new[]{"accent","ink","edge"})scope.Resources[key]=main.Win.Resources[key];
                scope.Measure(new Size(width,height));
                scope.Arrange(new Rect(0,0,width,height));
                var target=new System.Windows.Media.Imaging.RenderTargetBitmap(width,height,96,96,System.Windows.Media.PixelFormats.Pbgra32);
                for(int n=0;n<scope.Count;n++){
                    scope.Samples[2*n]=(float)(.72*Math.Sin(.07*n)+.21*Math.Sin(.31*n));
                    scope.Samples[2*n+1]=(float)(.83*Math.Cos(.04*n));
                }
                Action draw=()=>{
                    scope.Start=(scope.Start+7)%256;
                    Check(scope.Refresh(),"scope refresh");
                    scope.UpdateLayout();
                    target.Render(scope);
                };
                for(int n=0;n<4;n++)draw();
                measure("Stereo "+width+"x"+height,100,draw);
            }
            measure("Repeat waveform",12,()=>{
                StopWave();ScanWave(file);worker.Wait();
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            });
            Check(lastPeaks!=null && lastPeaks.Length==Columns && lastPeaks[50]>.1,"wave benchmark");
            Reset();
            for(int n=0;n<5000;n++)rows.Add(new TrackRow(Path.Combine(Path.GetDirectoryName(file),"album-"+(n/5),"song-"+n+".wav")){Artist="Example",Album="Collection"});
            measure("Tree 1000 folders",5,BuildTree);
            measure("EQ changes",200,()=>eqSliders[4].Value=eqSliders[4].Value==2?3:2);
            search.Text="song-123";
            Filter();
            measure("Filter 5000",60,Filter);
            Check(list.Items.Count==11,"filter benchmark");
            log.WriteLine("Peak working set: "+Process.GetCurrentProcess().PeakWorkingSet64);
        }
    }
}

