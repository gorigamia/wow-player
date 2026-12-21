using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

partial class Player {
    readonly PanelWindow library=new PanelWindow("Biblioteca",392);
    readonly Grid modules=new Grid();
    readonly Grid layout=new Grid();
    PanelWindow[] panels;
    readonly bool[] hidden=new bool[3],floating=new bool[3];
    readonly double[] widths={178,730,302};
    readonly Button[] toggles=new Button[3];
    readonly FrameworkElement[] hosts=new FrameworkElement[3];
    readonly Button[] detach=new Button[3];
    int mode;
    double fullWidth, fullHeight,fullX,fullY,fade=.82;
    Image cardImage;
    Viewbox cardRecord;
    TextBlock cardTitle,cardArtist;
    StackPanel card;
    Button palette;
    static Color Parse(string hex){return (Color)ColorConverter.ConvertFromString(hex);}
    static Color Mix(Color a,Color b,double k) {
        return Color.FromRgb((byte)(a.R+(b.R-a.R)*k),(byte)(a.G+(b.G-a.G)*k),(byte)(a.B+(b.B-a.B)*k));
    }
    static LinearGradientBrush Gloss(Color top,Color middle,Color bottom) {
        var g=new LinearGradientBrush(top,bottom,90);
        g.GradientStops.Add(new GradientStop(middle,.44));
        g.GradientStops.Add(new GradientStop(Mix(middle,bottom,.45),.46));
        return g;
    }
    void Colorize(){theme=(theme+1)%3;ApplyTheme();}
    void ApplyTheme(){
        string[][] colors={
            new[]{"#F329557F","#071729","#55E0FF","#F1F9FF"},
            new[]{"#F3424535","#101809","#A9F769","#FFDE99"},
            new[]{"#F34B4746","#19181A","#FF973E","#FFF7F1"}};
        var c=colors[theme].Select(Parse).ToArray();
        palette.ToolTip=new[]{"Azul Aero","Verde e âmbar","Grafite laranja"}[theme]+"  ·  Trocar tema";
        foreach(var panel in panels.Concat(new[]{main})){
            var r=panel.Win.Resources;
            r["windowRadius"]=new CornerRadius(prefs.Retro?1:10);
            r["buttonRadius"]=new CornerRadius(prefs.Retro?1:13);
            r["accent"]=new SolidColorBrush(c[2]);
            r["baseColor"]=c[0];r["lcdColor"]=c[1];r["ledColor"]=c[2];r["inkColor"]=c[3];
            r[SystemColors.InactiveSelectionHighlightBrushKey]=new SolidColorBrush(Mix(c[0],c[2],.16));
            r[SystemColors.InactiveSelectionHighlightTextBrushKey]=new SolidColorBrush(c[3]);
            r[SystemColors.HighlightBrushKey]=new SolidColorBrush(Mix(c[0],c[2],.16));
            r[SystemColors.HighlightTextBrushKey]=new SolidColorBrush(c[3]);
            r["ink"]=new SolidColorBrush(c[3]);r["lcd"]=new SolidColorBrush(c[1]);
            r["edge"]=new SolidColorBrush(Mix(c[0],c[3],.23));
            r["muted"]=new SolidColorBrush(Mix(c[1],c[3],.69));
            r["hover"]=new SolidColorBrush(Mix(c[1],c[0],.79));
            r["glass"]=Gloss(Mix(c[0],c[3],.19),c[0],Mix(c[0],c[1],.68));
            r["display"]=Gloss(Mix(c[1],c[0],.55),Mix(c[1],c[0],.25),c[1]);
            if(prefs.Retro){
                r["glass"]=new SolidColorBrush(Mix(c[0],c[1],.55));
                r["display"]=r["lcd"];
            }
        }
    }
    void BuildLayout() {
        var area=SystemParameters.WorkArea;
        scale=Math.Min(prefs.Size/100.0,Math.Min((area.Width-16)/920,(area.Height-16)/580));
        fullWidth=Math.Min(1290*scale,area.Width-16);
        fullHeight=Math.Min(676*scale,area.Height-16);
        ((FrameworkElement)main.Win.Content).LayoutTransform=new ScaleTransform(scale,scale);
        main.Win.Width=fullWidth;main.Win.Height=fullHeight;
        main.Win.Left=Math.Round(area.Left+(area.Width-fullWidth)/2);
        main.Win.Top=Math.Round(area.Top+(area.Height-fullHeight)/2);
        panels=new[]{library,queue,eq};
        layout.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        layout.RowDefinitions.Add(new RowDefinition());
        layout.Children.Add(deck);Grid.SetRow(modules,1);layout.Children.Add(modules);
        main.Body.Children.Add(layout);
        main.Body.SizeChanged+=(s,e)=>{if(e.WidthChanged)FitColumns(e.NewSize.Width);};
        main.DoubleClick=Zoom;
        palette=main.Add("\uE790","Tema",Colorize,true);
        for(int j=0;j<3;j++){
            int i=j;
            var p=panels[i];
            toggles[i]=main.Add(new[]{"Biblioteca","Fila","EQ"}[i],"Exibir ou ocultar",()=>{hidden[i]=!hidden[i];ArrangePanels();});
            p.Win.Width=widths[i]*scale;
            p.Win.ShowInTaskbar=false;
            p.Win.Closing+=(s,e)=>{if(main.Win.IsVisible){e.Cancel=true;hidden[i]=true;main.Win.Dispatcher.BeginInvoke(new Action(ArrangePanels));}};
            p.DoubleClick=()=>Float(i);
            hosts[i]=(FrameworkElement)p.Win.Content;

            p.Win.Content=null;
            if(j>0)modules.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(6)});
            modules.ColumnDefinitions.Add(new ColumnDefinition());
        }
        var all=panels.Concat(new[]{main}).ToArray();
        foreach(var p in all){
            EnableDrag(p);EnableSizing(p);
            p.Win.PreviewKeyDown+=Keys;
            p.Win.Drop+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop)) AddPaths((string[])e.Data.GetData(DataFormats.FileDrop));};
        }
        BuildList();BuildLibrary();BuildEq();
        for(int j=0;j<3;j++){
            int i=j;
            detach[i]=panels[i].Add("\uE8A7","Destacar painel",()=>Float(i),true);
        }
        BuildMini();
        radioButton=main.Add("Rádios","Minhas rádios • Adicionar com Ctrl+L",ShowStations);
        scopeButton=main.Add("Visor","Escolher visualização • V",ScopeMenu);
        settingsButton=main.Add("\uE713","Preferências • Ctrl+P",Preferences,true);
        layoutButton=main.Add("\uE8A9","Organizar janelas • F7",SwitchLayout,true);
        main.Add("\uE921","Minimizar",()=>main.Win.WindowState=WindowState.Minimized,true);
        zoomButton=main.Add("\uE922","Maximizar ou restaurar • F10",Zoom,true);
        main.Add("\uE92C","Barra fina • F8",Shade,true);
        main.Add("\uE8BB","Fechar",main.Win.Close,true);
        ApplyTheme();ArrangePanels();
    }
    void Float(int i){
        if(maximized)Zoom();
        floating[i]=!floating[i];
        var p=panels[i];
        p.Win.Left=Math.Max(0,Math.Min(SystemParameters.WorkArea.Right-p.Win.Width,main.Win.Left+40+150*i));
        p.Win.Top=main.Win.Top+180;
        ArrangePanels();
    }
    void FitColumns(double available){
        if(compact || available<=0)return;
        var cols=modules.ColumnDefinitions;
        int fixedSides=0;
        double spare=available;
        for(int i=0;i<3;i++){
            var col=cols[i*2];
            if(col.MinWidth==0 || col.Width.IsStar)continue;
            spare-=col.MinWidth+6;
            fixedSides++;
        }
        for(int i=0;i<3;i++){
            var col=cols[i*2];
            if(col.Width.IsStar)spare-=col.MinWidth;
        }
        for(int i=0;i<3;i++){
            var col=cols[i*2];
            if(col.MinWidth==0 || col.Width.IsStar){col.MaxWidth=Double.PositiveInfinity;continue;}
            double other=0;
            if(fixedSides==2){
                var opposite=cols[i==0?4:0];
                other=Math.Min(Math.Max(0,opposite.Width.Value-opposite.MinWidth),Math.Max(0,spare*.5));
            }
            col.MaxWidth=col.MinWidth+Math.Max(0,spare-other);
        }
    }
    void ArrangePanels(){
        for(int i=0;i<3;i++){
            double w=modules.ColumnDefinitions[2*i].ActualWidth;
            if(w>0 && i!=1 && !modules.ColumnDefinitions[2*i].Width.IsStar && modules.ColumnDefinitions[2*i].Width.Value>0)
                widths[i]=modules.ColumnDefinitions[2*i].Width.Value;
        }
        modules.Children.Clear();
        int last=-1;
        for(int i=0;i<3;i++)if(!hidden[i]&&!floating[i])last=i;
        int prev=-1;
        for(int i=0;i<3;i++){
            var p=panels[i]; var col=modules.ColumnDefinitions[2*i];
            bool visible=!hidden[i]&&!compact, embedded=visible&&!floating[i];
            Mark(toggles[i],!hidden[i]);
            hosts[i].LayoutTransform=floating[i]?new ScaleTransform(scale,scale):Transform.Identity;
            detach[i].ToolTip=floating[i]?"Encaixar no console":"Destacar painel";
            detach[i].Content=floating[i]?"\uE73F":"\uE8A7";

            if(!floating[i]||!visible){if(p.Win.IsVisible)p.Win.Hide();p.Win.Content=null;}
            else {p.Win.Content=hosts[i];if(!p.Win.IsVisible)p.Win.Show();}
            bool flex=i==1 || (last==i && (hidden[1]||floating[1]));
            col.MinWidth=embedded?new[]{170,320,280}[i]:0;
            col.Width=embedded?(flex?new GridLength(1,GridUnitType.Star):new GridLength(widths[i])):new GridLength(0);
            if(i>0)modules.ColumnDefinitions[2*i-1].Width=new GridLength(0);
            if(!embedded)continue;
            if(prev>=0){
                int slot=2*i-1;
                modules.ColumnDefinitions[slot].Width=new GridLength(6);
                var split=new GridSplitter{Width=6,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch,Background=Brushes.Transparent,ResizeDirection=GridResizeDirection.Columns,ResizeBehavior=GridResizeBehavior.PreviousAndNext};
                Grid.SetColumn(split,slot);modules.Children.Add(split);
            }
            Grid.SetColumn(hosts[i],2*i);modules.Children.Add(hosts[i]);prev=i;
        }
        FitColumns(main.Body.ActualWidth);
        if(!compact && !maximized)main.Win.Height=last<0?ConsoleHeight:fullHeight;
        SizeDeck();
        layoutButton.ToolTip=floating.Any(x=>x)?"Unificar painéis • F7":"Separar janelas • F7";
    }
    void BuildMini(){
        smallPlay=main.Add("\uE768","Reproduzir ou pausar",PlayPause,true);
        main.Add("\uE893","Próxima",()=>Step(1),true);
        main.Add("\uE81E","Opacidade fora do ponteiro",()=>{
            fade=fade>.9?.64:fade>.7?1:.82;
            main.Win.Opacity=main.Win.IsMouseOver?1:fade;
            ((Button)main.Actions.Children[6]).ToolTip="Opacidade fora do ponteiro • "+fade.ToString("P0");
        },true);
        for(int i=4;i<7;i++)main.Actions.Children[i].Visibility=Visibility.Collapsed;
        main.Add("\uE91B","Card de capa • F9",()=>Mode(mode==2?0:2),true);
        main.Win.MouseLeave+=(s,e)=>{if(compact)main.Win.Opacity=fade;};
        main.Win.MouseEnter+=(s,e)=>main.Win.Opacity=compact?1:prefs.Opacity/100.0;
        card=new StackPanel{Visibility=Visibility.Collapsed};
        cardImage=new Image{Height=244,Width=244,Stretch=Stretch.UniformToFill,ClipToBounds=true};
        cardTitle=new TextBlock{FontSize=18,Margin=new Thickness(0,8,0,2),FontWeight=FontWeights.SemiBold,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        cardArtist=new TextBlock{TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        cardArtist.SetResourceReference(TextBlock.ForegroundProperty,"accent");
        var record=(Grid)PanelWindow.Read("Deck").FindName("Record");
        ((Grid)record.Parent).Children.Remove(record);
        cardRecord=new Viewbox{Width=244,Height=244,Child=record};
        cardImage.Visibility=Visibility.Collapsed;
        cardTitle.Text="WOW Player";
        card.Children.Add(cardRecord);card.Children.Add(cardImage);card.Children.Add(cardTitle);card.Children.Add(cardArtist);
        main.Body.Children.Add(card);
    }
    void Shade(){Mode(mode==1?0:1);}
    void Mode(int next){
        if(maximized)Zoom();
        if(!compact){fullX=main.Win.Left;fullY=main.Win.Top;}
        mode=next;compact=next!=0;RefreshCadence();
        layout.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
        main.Caption.Text=compact && current>=0?rows[current].Title:"WOW PLAYER";
        layoutButton.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
        main.Win.Opacity=compact?1:prefs.Opacity/100.0;main.Win.Topmost=compact||prefs.Top;
        radioButton.Visibility=zoomButton.Visibility=scopeButton.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
        settingsButton.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
        main.Win.Width=next==1?458*scale:next==2?368*scale:fullWidth;
        main.Win.Height=next==1?32*scale:next==2?350*scale:fullHeight;
        main.Caption.Width=next==2?88:154;
        ((Grid)main.Win.FindName("Header")).Height=next==1?30:32;
        main.Body.Visibility=next==1?Visibility.Collapsed:Visibility.Visible;
        card.Visibility=next==2?Visibility.Visible:Visibility.Collapsed;
        for(int i=0;i<7;i++)main.Actions.Children[i].Visibility=(i>=4)==compact?Visibility.Visible:Visibility.Collapsed;
        if(!compact){main.Win.Left=fullX;main.Win.Top=fullY;}
        else if(next==1)main.Win.Top=SystemParameters.WorkArea.Top;
        for(int i=0;i<3;i++)if(floating[i]&&!hidden[i]){
            if(compact)panels[i].Win.Hide();else panels[i].Win.Show();
        }
        if(!compact && !Enumerable.Range(0,3).Any(i=>!hidden[i]&&!floating[i]))main.Win.Height=ConsoleHeight;
        SizeDeck();
    }
}









