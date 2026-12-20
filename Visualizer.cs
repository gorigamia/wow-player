using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using ManagedBass;

partial class Audio {
    public int SampleRate {get{return frequency;}}
    public int Channels {get;private set;}
    public int Capture(float[] buffer,int frames){
        if(!Loaded || Channels<=0 || Channels>16)return 0;
        int bytes=4*Channels;
        return Bass.ChannelGetData(channel,buffer,Math.Min(buffer.Length*4,frames*bytes))/bytes;
    }
    public bool SpectrumData(float[] buffer,int size){
        var flag=size==8192?DataFlags.FFT8192:size==4096?DataFlags.FFT4096:DataFlags.FFT2048;
        return Loaded && Bass.ChannelGetData(channel,buffer,(int)flag)>0;
    }
}

class ScopeView:FrameworkElement {
    public readonly float[] Samples=new float[4096*16];
    public int Count,Channels,Mode,Start;
    public double Gain=1;
    public static int Trigger(float[] values,int count,int stride){
        for(int i=1;i<count/3;i++)if(values[(i-1)*stride]<=0 && values[i*stride]>0)return i;
        return 0;
    }
    protected override void OnRender(DrawingContext dc){
        double w=ActualWidth,h=ActualHeight;
        if(w<2 || h<2)return;
        var accent=(Brush)FindResource("accent");
        var ink=(Brush)FindResource("ink");
        var grid=new Pen((Brush)FindResource("edge"),.7);
        dc.DrawLine(grid,new Point(0,h/2),new Point(w,h/2));
        if(Count<3)return;
        int tracks=Mode==2?2:1;
        int length=Math.Min(Count-Start,Count*2/3);
        int steps=Math.Min(length,Math.Max(160,(int)w*2));
        if(Mode==3)steps=length;
        for(int c=0;c<tracks;c++){
            var shape=new StreamGeometry();
            using(var path=shape.Open()){
                for(int i=0;i<steps;i++){
                    int offset=(Start+i*(length-1)/(steps-1))*Channels;
                    double l=Samples[offset]*Gain,r=Channels>1?Samples[offset+1]*Gain:l;
                    double x=w*i/(steps-1),y;
                    if(Mode==3){
                        double size=.34*Math.Min(w,h);
                        x=w/2+(l-r)*size;y=h/2-(l+r)*size;
                    }else{
                        double v=Mode==1?(l+r)*.5:Mode==4?(l-r)*.5:c==0?l:r;
                        y=h/tracks*(c+.5-.48*v);
                    }
                    if(i==0)path.BeginFigure(new Point(x,y),false,false);
                    else path.LineTo(new Point(x,y),true,false);
                }
            }
            shape.Freeze();
            dc.DrawGeometry(null,new Pen(c==0?accent:ink,h>100?1.7:1.15),shape);
        }
    }
}
partial class Player {
    static readonly string[] styles={"Espectro","Osciloscópio • soma","Estéreo • L/R","Fase • XY","Diferença • L−R"};
    Window visualizer;
    TextBlock visualTitle;
    Border[] bigBars;
    ScopeView smallScope,largeScope,radioScope;
    UniformGrid fullSpectrum,miniSpectrum;
    readonly float[] fft=new float[4096];
    int lastRate,lastResolution;
    bool rendering;
    long deadline,seekDue;
    void SetupScopes(){
        miniSpectrum=Find<UniformGrid>("Spectrum");
        var parent=(Grid)miniSpectrum.Parent;
        smallScope=new ScopeView{Height=29,VerticalAlignment=VerticalAlignment.Bottom,ClipToBounds=true};
        parent.Children.Add(smallScope);
        radioScope=new ScopeView{ClipToBounds=true,IsHitTestVisible=false};wave.Children.Add(radioScope);
        parent.MouseLeftButtonDown+=(s,e)=>{if(e.GetPosition(parent).Y>=parent.ActualHeight-30)SelectScope(prefs.Scope+1);};
        parent.MouseRightButtonUp+=(s,e)=>ScopeMenu();
        UpdateScope();
    }
    void ScopeMenu(){
        var menu=new ContextMenu();
        for(int i=0;i<styles.Length;i++){
            int index=i;
            var item=new MenuItem{Header=styles[i],IsChecked=prefs.Scope==i};
            item.Click+=(s,e)=>SelectScope(index);menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        foreach(int size in new[]{2048,4096,8192}){
            int n=size;
            var item=new MenuItem{Header="FFT "+size+" • "+size/2+" amostras",IsChecked=prefs.Resolution==size};
            item.Click+=(s,e)=>prefs.Resolution=n;menu.Items.Add(item);
        }
        foreach(int gain in new[]{1,2,4}){
            int value=gain;
            var item=new MenuItem{Header="Amplitude ×"+gain,IsChecked=prefs.ScopeGain==gain};
            item.Click+=(s,e)=>prefs.ScopeGain=value;menu.Items.Add(item);
        }
        var full=new MenuItem{Header="Tela cheia • F11"};
        full.Click+=(s,e)=>ToggleVisualizer();menu.Items.Add(full);menu.IsOpen=true;
    }
    void SelectScope(int index){
        prefs.Scope=index%styles.Length;prefs.Spectrum=true;
        UpdateScope();RefreshCadence();
    }
    void UpdateScope(){
        radioScope.Visibility=radioActive && prefs.Wave && prefs.Spectrum?Visibility.Visible:Visibility.Collapsed;
        miniSpectrum.Visibility=prefs.Spectrum && (prefs.Scope==0 || radioScope.Visibility==Visibility.Visible)?Visibility.Visible:Visibility.Hidden;
        smallScope.Visibility=prefs.Spectrum && prefs.Scope!=0 && radioScope.Visibility!=Visibility.Visible?Visibility.Visible:Visibility.Hidden;
        if(visualizer!=null){
            fullSpectrum.Visibility=prefs.Scope==0?Visibility.Visible:Visibility.Hidden;
            largeScope.Visibility=prefs.Scope==0?Visibility.Hidden:Visibility.Visible;
        }
    }
    void SetRendering(bool on){
        if(rendering==on)return;
        rendering=on;deadline=seekDue=0;
        if(on)CompositionTarget.Rendering+=RenderFrame;
        else CompositionTarget.Rendering-=RenderFrame;
    }
    void RenderFrame(object sender,EventArgs args){
        long now=((RenderingEventArgs)args).RenderingTime.Ticks;
        if(now+TimeSpan.TicksPerMillisecond<deadline)return;
        long step=TimeSpan.TicksPerSecond/Math.Max(1,prefs.Fps);
        if(resizing || (visualizer==null && !prefs.Spectrum))step=Math.Max(step,TimeSpan.TicksPerSecond/24);
        deadline=deadline==0 || now-deadline>step?now+step:deadline+step;
        if(visualizer==null && !radioActive && now>=seekDue){
            seekDue=now+TimeSpan.TicksPerMillisecond*30;
            UpdateProgress(audio.Position);
        }
        UpdateSpectrum();
    }
    void UpdateProgress(double position){
        if(visualizer==null && !Seek.IsMouseCaptureWithin && !wave.IsMouseCaptured){
            updating=true;Seek.Value=position;updating=false;
        }
    }
    void UpdateSpectrum(){
        if(!audio.Loaded || (!prefs.Spectrum && visualizer==null))return;
        int size=prefs.Resolution;
        bool liveGraph=visualizer==null && radioScope.Visibility==Visibility.Visible;
        if(prefs.Scope!=0 || liveGraph){
            var scope=liveGraph?radioScope:largeScope??smallScope;
            int n=audio.Capture(scope.Samples,size/2);
            if(n<8)return;
            scope.Count=n;scope.Channels=audio.Channels;scope.Mode=Math.Max(1,prefs.Scope);scope.Gain=prefs.ScopeGain;
            scope.Start=ScopeView.Trigger(scope.Samples,n,scope.Channels);
            scope.InvalidateVisual();if(!liveGraph)return;
        }
        if(!audio.SpectrumData(fft,size))return;
        if(lastRate!=audio.SampleRate || lastResolution!=size){
            lastRate=audio.SampleRate;lastResolution=size;
            for(int i=0;i<bars.Length;i++){
                double hz=20*Math.Pow(Math.Min(20000,lastRate*.5)/20,(i+1.0)/bars.Length);
                binEnds[i]=Math.Min(size/2,Math.Max(i==0?2:binEnds[i-1]+1,(int)(hz*size/lastRate)));
            }
        }
        int start=1;
        for(int i=0;i<bars.Length;i++){
            double peak=0;
            while(start<binEnds[i])peak=Math.Max(peak,fft[start++]);
            double level=Math.Max(levels[i]-120.0/prefs.Fps,Math.Min(29,2+Math.Log10(1+peak*200)*14));
            levels[i]=level;
            if(bigBars!=null)((ScaleTransform)bigBars[i].RenderTransform).ScaleY=Math.Max(.005,(level-2)/27);
            else if(Math.Abs(bars[i].ScaleY*29-level)>.1)bars[i].ScaleY=level/29;
        }
    }
    void ToggleVisualizer(){
        if(visualizer!=null){visualizer.Close();return;}
        var window=visualizer=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
            Background=(Brush)main.Win.Resources["lcd"],Owner=main.Win,WindowState=WindowState.Maximized,Topmost=true};
        foreach(string key in new[]{"ink","accent","edge"})window.Resources[key]=main.Win.Resources[key];
        var root=new DockPanel{Margin=new Thickness(55)};
        visualTitle=new TextBlock{Text=current<0&&!radioActive?"WOW Player":main.Win.Title,FontSize=32,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=(Brush)main.Win.Resources["ink"]};
        DockPanel.SetDock(visualTitle,Dock.Top);root.Children.Add(visualTitle);
        var help=new TextBlock{Text="WOW PLAYER    /    V alterna o visor    •    Botão direito para ajustes    •    Esc para voltar",Margin=new Thickness(0,20,0,0),
            FontSize=14,Foreground=(Brush)main.Win.Resources["muted"]};
        DockPanel.SetDock(help,Dock.Bottom);root.Children.Add(help);
        fullSpectrum=new UniformGrid{Rows=1};
        bigBars=new Border[bars.Length];
        for(int i=0;i<bars.Length;i++){
            bigBars[i]=new Border{Background=(Brush)main.Win.Resources["accent"],Margin=new Thickness(2,0,2,0),
                RenderTransformOrigin=new Point(.5,1),RenderTransform=new ScaleTransform(1,.005)};
            fullSpectrum.Children.Add(bigBars[i]);
        }
        var plots=new Grid{Margin=new Thickness(0,40,0,0)};
        largeScope=new ScopeView{ClipToBounds=true};
        plots.Children.Add(fullSpectrum);plots.Children.Add(largeScope);root.Children.Add(plots);window.Content=root;
        window.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Escape || e.Key==Key.F11)window.Close();
            else if(e.Key==Key.Space)PlayPause();
            else if(e.Key==Key.V)SelectScope(prefs.Scope+1);
            else if(e.Key==Key.Right)Step(1);
            else if(e.Key==Key.Left)Step(-1);
        };
        window.MouseRightButtonUp+=(s,e)=>ScopeMenu();
        window.MouseDoubleClick+=(s,e)=>window.Close();
        window.Closed+=(s,e)=>{visualizer=null;visualTitle=null;bigBars=null;fullSpectrum=null;largeScope=null;RefreshCadence();};
        UpdateScope();window.Show();RefreshCadence();
    }
}


