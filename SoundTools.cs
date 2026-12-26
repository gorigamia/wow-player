using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Threading;
using System.Threading.Tasks;

partial class Player {
    Button mono,reverse,analyze,compare;
    Slider bassSlider,trebleSlider,widthSlider,speedSlider;
    ComboBox phones;
    TextBlock pitchValue,eqMessage;
    RotateTransform dial;
    int[] recommendation;
    bool listening;
    CancellationTokenSource analysis;
    Task analysisTask=Task.FromResult(0);
    Action drawEq;
    readonly TextBlock[] gainsText=new TextBlock[10];
    Headphones model=Headphones.All[0];
    void UpdateCurve(int changed=-1){
        int boost=0;
        for(int i=0;i<10;i++){
            int extra=listening?recommendation[i]:0;
            int tone=i<2?prefs.Bass:i>=8?prefs.Treble:0;
            boost=Math.Max(boost,extra);
            if(changed>=0 && changed!=i)continue;
            float gain=(float)Math.Max(-15,Math.Min(15,model.Bands[i]+eqSliders[i].Value+extra+tone));
            bool ok=audio.Band(i,gain);
            gainsText[i].Text=ok?Math.Round(gain,MidpointRounding.AwayFromZero).ToString("+0;-0;0"):"!";
            eqSliders[i].ToolTip=String.Format("{0} Hz • Total {1:0.0} dB\nManual {2} • Fone {3:0.0} • Faixa {4} • {5}",Audio.Hz[i],gain,eqSliders[i].Value,model.Bands[i],extra,i<2?"Graves "+tone+" dB":i>=8?"Agudos "+tone+" dB":"Tom 0 dB");
        }
        double compensation=model.Preamp-boost;
        if(compensation!=audio.Compensation){audio.Compensation=compensation;audio.Volume(Volume.Value);}
        if(changed<0)phones.ToolTip=model.Name+" • Compensação "+compensation.ToString("0.0")+" dB"+(model.Name.StartsWith("KZ Sonata")?"\nChaves 1 a 4 • 0 desligada, 1 ligada":"");
        drawEq();
    }
    void SetPitch(int value){
        value=Math.Max(-12,Math.Min(12,value));
        if(!audio.ChangePitch(value,Volume.Value)){eqMessage.Text="Pitch indisponível nesta faixa.";return;}
        PaintDial();
    }
    void PaintDial(){
        dial.Angle=prefs.Pitch*11.25;
        pitchValue.Text=prefs.Pitch.ToString("+0;-0;0")+" st";
    }
    static Button EqButton(string label,string help,Action pressed){
        var b=new Button{Content=label,ToolTip=help,Margin=new Thickness(2,0,2,0)};
        b.SetResourceReference(FrameworkElement.StyleProperty,"chip");
        b.Click+=(s,e)=>pressed();return b;
    }
    Grid PitchDial(){
        var knob=new Grid{Width=48,Height=48,Cursor=Cursors.SizeNS,Focusable=true,
            ToolTip="Pitch em semitons • Arraste, use a roda ou as setas. Dois cliques para zerar."};
        var face=new System.Windows.Shapes.Ellipse{Margin=new Thickness(2),StrokeThickness=2};
        face.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"edge");
        face.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,"glass");
        knob.Children.Add(face);
        var pointer=new Grid{RenderTransformOrigin=new Point(.5,.5),RenderTransform=dial=new RotateTransform()};
        var led=new Border{Width=3,Height=13,CornerRadius=new CornerRadius(1.5),VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,5,0,0)};
        led.SetResourceReference(Border.BackgroundProperty,"accent");
        pointer.Children.Add(led);knob.Children.Add(pointer);
        double y=0;int start=0;
        knob.MouseLeftButtonDown+=(s,e)=>{
            e.Handled=true;knob.Focus();
            if(e.ClickCount==2){SetPitch(0);return;}
            start=prefs.Pitch;y=e.GetPosition(knob).Y;knob.CaptureMouse();
        };
        knob.MouseMove+=(s,e)=>{
            if(!knob.IsMouseCaptured)return;
            int next=start+(int)Math.Round((y-e.GetPosition(knob).Y)/6);
            if(next!=prefs.Pitch)SetPitch(next);
        };
        knob.MouseLeftButtonUp+=(s,e)=>knob.ReleaseMouseCapture();
        knob.MouseWheel+=(s,e)=>{SetPitch(prefs.Pitch+Math.Sign(e.Delta));e.Handled=true;};
        knob.KeyDown+=(s,e)=>{
            if(e.Key==Key.Up || e.Key==Key.Right)SetPitch(prefs.Pitch+1);
            else if(e.Key==Key.Down || e.Key==Key.Left)SetPitch(prefs.Pitch-1);
            else if(e.Key==Key.Home)SetPitch(0);else return;
            e.Handled=true;
        };
        return knob;
    }
    Slider SoundControl(StackPanel stack,string label,int min,int max,int value,int tick,Func<int,string> format,Action<int> change){
        var row=new DockPanel{Height=32,Margin=new Thickness(0,1,0,1)};
        row.Children.Add(new TextBlock{Text=label,Width=66,VerticalAlignment=VerticalAlignment.Center,FontSize=10,FontWeight=FontWeights.SemiBold});
        var valueText=new TextBlock{Text=format(value),Width=48,TextAlignment=TextAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
        valueText.SetResourceReference(TextBlock.ForegroundProperty,"accent");
        DockPanel.SetDock(valueText,Dock.Right);row.Children.Add(valueText);
        var slider=new Slider{Minimum=min,Maximum=max,Value=value,TickFrequency=tick,IsSnapToTickEnabled=true,VerticalAlignment=VerticalAlignment.Center};
        slider.ValueChanged+=(s,e)=>{int next=(int)Math.Round(e.NewValue);valueText.Text=format(next);change(next);};
        row.Children.Add(slider);stack.Children.Add(row);return slider;
    }
    void SetSpeed(int value){
        value=Math.Max(50,Math.Min(1200,value));
        if(audio.Live){prefs.Speed=value;if(eqMessage!=null)eqMessage.Text="Velocidade salva para a próxima faixa local.";return;}
        int previous=prefs.Speed;
        if(!audio.ChangeSpeed(value,Volume.Value)){
            if(eqMessage!=null)eqMessage.Text="Velocidade indisponível neste formato.";
            prefs.Speed=previous;
            if(speedSlider!=null && speedSlider.Value!=previous)speedSlider.Value=previous;
            return;
        }
        prefs.Speed=value;
    }
    void SetReverse(bool value){
        if(value==prefs.Reverse)return;
        if(audio.Live){prefs.Reverse=value;Mark(reverse,value);if(eqMessage!=null)eqMessage.Text="Reverso salvo para a próxima faixa local.";return;}
        if(!audio.ChangeReverse(value,Volume.Value)){
            if(eqMessage!=null)eqMessage.Text="Reverso indisponível neste formato.";
            return;
        }
        prefs.Reverse=value;Mark(reverse,value);
    }
    void BuildSoundTools(StackPanel stack){
        bassSlider=SoundControl(stack,"GRAVES",-12,12,prefs.Bass,1,v=>v.ToString("+0;-0;0")+" dB",v=>{prefs.Bass=v;UpdateCurve();});
        trebleSlider=SoundControl(stack,"AGUDOS",-12,12,prefs.Treble,1,v=>v.ToString("+0;-0;0")+" dB",v=>{prefs.Treble=v;UpdateCurve();});
        widthSlider=SoundControl(stack,"ESTÉREO",0,200,prefs.StereoWidth,10,v=>v+"%",v=>{prefs.StereoWidth=v;audio.ApplyChannelMode();});
        speedSlider=SoundControl(stack,"VELOCIDADE",50,1200,prefs.Speed,25,v=>(v/100.0).ToString("0.00")+"×",SetSpeed);
        var direction=new DockPanel{Margin=new Thickness(0,0,0,7)};
        direction.Children.Add(new TextBlock{Text="DIREÇÃO",Width=66,VerticalAlignment=VerticalAlignment.Center,FontSize=10,FontWeight=FontWeights.SemiBold});
        reverse=EqButton("REVERSO","Alternar reprodução normal e reversa",()=>SetReverse(!prefs.Reverse));
        direction.Children.Add(reverse);stack.Children.Add(direction);
        var pitch=new DockPanel{Margin=new Thickness(0,6,0,5)};
        mono=EqButton("Mono","Misturar os canais em mono",()=>{
            prefs.Mono=!prefs.Mono;Mark(mono,prefs.Mono);
            if(audio.Loaded)audio.ApplyChannelMode();
        });
        DockPanel.SetDock(mono,Dock.Right);pitch.Children.Add(mono);
        var caption=new StackPanel{Width=47,VerticalAlignment=VerticalAlignment.Center};
        caption.Children.Add(new TextBlock{Text="PITCH",FontSize=10,FontWeight=FontWeights.SemiBold});
        pitchValue=new TextBlock{FontWeight=FontWeights.SemiBold,FontSize=14};
        pitchValue.SetResourceReference(TextBlock.ForegroundProperty,"accent");caption.Children.Add(pitchValue);
        pitch.Children.Add(caption);
        var adjust=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        adjust.Children.Add(EqButton("−","Descer um semitom",()=>SetPitch(prefs.Pitch-1)));
        adjust.Children.Add(PitchDial());
        adjust.Children.Add(EqButton("+","Subir um semitom",()=>SetPitch(prefs.Pitch+1)));
        pitch.Children.Add(adjust);stack.Children.Add(pitch);
        var row=new DockPanel{Margin=new Thickness(0,0,0,7)};
        row.Children.Add(new TextBlock{Text="FONE",Width=44,FontSize=10,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
        phones=new ComboBox{Height=26,MaxDropDownHeight=330,IsTextSearchEnabled=true,ItemsSource=Headphones.All.Select(x=>x.Name).ToArray(),VerticalContentAlignment=VerticalAlignment.Center};
        row.Children.Add(phones);stack.Children.Add(row);
        var actions=new UniformGrid{Rows=1};
        analyze=EqButton("Analisar faixa","Análise local de até 16 trechos",AnalyzeTrack);
        compare=EqButton("Ouvir ajuste","Alternar a sugestão sem alterar os controles manuais",Compare);
        compare.IsEnabled=false;compare.Opacity=.55;
        actions.Children.Add(analyze);actions.Children.Add(compare);stack.Children.Add(actions);
        eqMessage=new TextBlock{Text="Ajuste por faixa • até +2 / −3 dB",FontSize=11,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(2,4,0,0)};
        eqMessage.SetResourceReference(TextBlock.ForegroundProperty,"muted");stack.Children.Add(eqMessage);
        phones.SelectionChanged+=(s,e)=>{
            if(phones.SelectedIndex<0)return;
            model=Headphones.All[phones.SelectedIndex];
            prefs.Headphone=model.Name;
            UpdateCurve();
        };
        SyncTools();
    }
    void SyncTools(){
        phones.SelectedIndex=Math.Max(0,Array.FindIndex(Headphones.All,x=>x.Name==prefs.Headphone));
        PaintDial();Mark(mono,prefs.Mono);Mark(reverse,prefs.Reverse);UpdateCurve();
    }
    void ClearSuggestion(){
        if(analysis!=null){analysis.Cancel();analysis=null;}
        bool active=listening;
        listening=false;recommendation=null;
        compare.IsEnabled=false;compare.Opacity=.55;compare.Content="Ouvir ajuste";compare.ToolTip="Alternar a sugestão desta faixa";
        analyze.IsEnabled=true;analyze.Content="Analisar faixa";
        eqMessage.Text="Ajuste por faixa • até +2 / −3 dB";
        if(active)UpdateCurve();
    }
    void Compare(){
        if(recommendation==null)return;
        listening=!listening;
        compare.Content=listening?"Desfazer ajuste":"Ouvir ajuste";
        eqMessage.Text=listening?"Sugestão ativa apenas nesta faixa":"Sugestão desligada";
        UpdateCurve();
    }
    async void AnalyzeTrack(){
        if(current<0 || !audio.Loaded){eqMessage.Text="Abra uma faixa para analisar.";return;}
        ClearSuggestion();
        var job=analysis=new CancellationTokenSource();
        string file=temporary??files[current];
        analyze.IsEnabled=false;analyze.Content="Analisando…";
        eqMessage.Text="Comparando o equilíbrio das frequências…";
        try{
            var task=analysisTask.ContinueWith(t=>TrackBalance.Analyze(file,job.Token),TaskScheduler.Default);
            analysisTask=task;
            var values=await task;
            if(job.IsCancellationRequested)return;
            if(values==null){eqMessage.Text="Sem informação suficiente para sugerir.";return;}
            if(values.All(x=>x==0)){eqMessage.Text="Nenhum ajuste sugerido.";return;}
            recommendation=values;compare.IsEnabled=true;compare.Opacity=1;
            string summary=String.Join("  ",values.Select((x,i)=>x==0?"":Audio.Hz[i]+" Hz "+x.ToString("+0;-0")+" dB").Where(x=>x!=""));
            eqMessage.Text=summary;compare.ToolTip=summary;
        }catch(Exception){if(!job.IsCancellationRequested)eqMessage.Text="Não foi possível analisar a faixa.";}
        finally{
            if(analysis==job){analysis=null;analyze.IsEnabled=true;analyze.Content="Analisar faixa";}
            job.Dispose();
        }
    }
}



