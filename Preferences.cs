using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using Microsoft.Win32;
using ManagedBass;

partial class Player {
    Button settingsButton;
    Options prefs {get{return audio.Settings;}}
    string SettingsFile {get{return Path.Combine(folder,"preferencias.xml");}}
    readonly List<Slider> eqSliders=new List<Slider>();
    Window preferences;
    void Preferences(){
        if(preferences!=null){preferences.Activate();return;}
        var dialog=MakePreferences();
        preferences=dialog.Win;
        preferences.Owner=main.Win;
        preferences.WindowStartupLocation=WindowStartupLocation.CenterScreen;
        preferences.ShowDialog();preferences=null;
    }
    PanelWindow MakePreferences(){
        var panel=new PanelWindow("Preferências",Math.Min(590,(int)SystemParameters.WorkArea.Height-10));
        var w=panel.Win;w.Width=736;w.ShowInTaskbar=false;
        foreach(string key in new[]{"accent","glass","hover","edge","lcd","ink","muted","inkColor","baseColor","windowRadius","buttonRadius"})
            w.Resources[key]=main.Win.Resources[key];
        panel.Add("\uE8BB","Fechar",w.Close,true);
        panel.Header.MouseLeftButtonDown+=(s,e)=>{if(e.LeftButton==MouseButtonState.Pressed)w.DragMove();};
        var o=prefs.Copy();o.Theme=theme;o.Mini=(int)Math.Round(fade*100);
        for(int i=0;i<10;i++)o.Bands[i]=(int)eqSliders[i].Value;
        var shell=new DockPanel();panel.Body.Children.Add(shell);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,10,0,0)};
        DockPanel.SetDock(footer,Dock.Bottom);shell.Children.Add(footer);
        var nav=new StackPanel{Width=164,Margin=new Thickness(0,5,10,0)};
        shell.Children.Add(nav);
        var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(19,13,19,12)};
        shell.Children.Add(new Border{Background=(Brush)w.Resources["lcd"],CornerRadius=new CornerRadius(8),Child=scroll});
        var pages=new List<StackPanel>();var links=new List<Button>();
        Action<int> select=i=>{
            for(int j=0;j<links.Count;j++)Mark(links[j],j==i);
            scroll.Content=pages[i];scroll.ScrollToTop();
        };
        StackPanel page=null;
        Action<string> section=label=>{
            int i=pages.Count;
            var link=new Button{Content=label,Height=36,Margin=new Thickness(0,1,0,1),FontSize=13};
            links.Add(link);nav.Children.Add(link);link.Click+=(s,e)=>select(i);
            page=new StackPanel();pages.Add(page);
            page.Children.Add(new TextBlock{Text=label,FontSize=20,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,10)});
        };
        Action<string> note=message=>page.Children.Add(new TextBlock{Text=message,TextWrapping=TextWrapping.Wrap,
            Foreground=(Brush)w.Resources["muted"],Margin=new Thickness(0,5,0,9)});
        Action<string,bool,Action<bool>> check=(label,value,set)=>{
            var box=new CheckBox{Content=label,IsChecked=value,Foreground=w.Foreground,Margin=new Thickness(0,6,0,6)};
            box.Click+=(s,e)=>set(box.IsChecked==true);page.Children.Add(box);
        };
        Action<string,Control> field=(name,control)=>{
            var row=new DockPanel{Margin=new Thickness(0,5,0,5)};
            row.Children.Add(new TextBlock{Text=name,Width=168,VerticalAlignment=VerticalAlignment.Center});
            control.MinHeight=26;row.Children.Add(control);page.Children.Add(row);
        };
        Action<string,string,Action<string>> text=(name,value,set)=>{
            var t=new TextBox{Text=value,Padding=new Thickness(5,3,5,2),MaxLength=240};
            t.TextChanged+=(s,e)=>set(t.Text);field(name,t);
        };
        Action<string,string[],int,Action<int>> choice=(label,items,index,set)=>{
            var box=new ComboBox{ItemsSource=items,SelectedIndex=Math.Max(0,index),VerticalContentAlignment=VerticalAlignment.Center};
            box.SelectionChanged+=(s,e)=>{if(box.SelectedIndex>=0)set(box.SelectedIndex);};field(label,box);
        };
        Action<string,int,int,int,Action<int>> range=(label,lo,hi,value,set)=>{
            var slider=new Slider{Minimum=lo,Maximum=hi,Value=value,TickFrequency=1,IsSnapToTickEnabled=true};
            var valueText=new TextBlock{Text=value.ToString(),Width=42,VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Right,Foreground=(Brush)w.Resources["accent"]};
            slider.ValueChanged+=(s,e)=>{set((int)e.NewValue);valueText.Text=((int)e.NewValue).ToString();};
            var row=new DockPanel{Height=32};row.Children.Add(new TextBlock{Text=label,Width=168,VerticalAlignment=VerticalAlignment.Center});
            DockPanel.SetDock(valueText,Dock.Right);row.Children.Add(valueText);row.Children.Add(slider);page.Children.Add(row);
        };
        Action<Panel,string,Action> action=(container,name,click)=>{
            var b=new Button{Content=name,MinWidth=102,Height=30,Margin=new Thickness(3,4,3,4),Style=(Style)w.FindResource("chip")};
            b.Click+=(s,e)=>click();container.Children.Add(b);
        };
        section("Geral");
        check("Sempre visível sobre as outras janelas",o.Top,v=>o.Top=v);
        check("Mostrar só na bandeja do sistema",o.Tray,v=>o.Tray=v);
        check("Usar uma única instância após reiniciar",o.Single,v=>o.Single=v);
        check("Restaurar a fila ao iniciar",o.Restore,v=>o.Restore=v);
        note("O mini-player fica sempre no topo. Na bandeja, dê dois cliques no ícone para voltar ao console.");
        text("Título da janela",o.Caption,v=>o.Caption=v);
        text("Título na playlist",o.Column,v=>o.Column=v);
        note("Use %artist%, %title%, %album%, %year%, %track% e %codec%.");
        range("Rolagem em pixels/s",0,140,o.Scroll,v=>o.Scroll=v);
        note("Zero mantém o título do visor parado.");
        section("Atalhos globais");
        check("Controlar mesmo em segundo plano",o.Hotkeys,v=>o.Hotkeys=v);
        note("Escolha a tecla que acompanha Ctrl + Alt. Cada ação precisa de uma combinação diferente.");
        var actions=new[]{"Tocar ou pausar","Anterior","Próxima","Aumentar volume","Reduzir volume"};
        var keys=Enumerable.Range(0,26).Select(i=>((char)('A'+i)).ToString()).Concat(new[]{"Up","Down","Left","Right","Space"}).Concat(Enumerable.Range(1,12).Select(i=>"F"+i)).ToArray();
        for(int j=0;j<5;j++){int i=j;choice(actions[i],keys,Array.IndexOf(keys,o.Keys[i]),k=>o.Keys[i]=keys[k]);}
        note("Ctrl + P abre as preferências. F7 organiza os módulos, F8 ativa a barra e F9 abre o card.");
        section("Reprodução");
        check("Normalizar volume com ReplayGain da faixa",o.Replay,v=>o.Replay=v);
        check("Misturar os canais em mono",o.Mono,v=>o.Mono=v);
        check("Reproduzir a faixa ao contrário",o.Reverse,v=>o.Reverse=v);
        range("Largura estéreo (%)",0,200,o.StereoWidth,v=>o.StereoWidth=v);
        range("Velocidade (%)",50,1200,o.Speed,v=>o.Speed=v);
        note("0,50× a 12×. Até 6× o ajuste preserva o pitch; acima de 6× a reprodução também sobe de tom. REVERSO fica disponível no painel EQ.");
        check("Quantizar o sinal em 24 bits após os efeitos",o.Quantize,v=>o.Quantize=v);
        check("Aplicar dither triangular ao quantizar",o.Dither,v=>o.Dither=v);
        note("O processamento interno usa ponto flutuante. A resolução final depende do dispositivo de saída.");
        range("Pré-amplificação (dB)",-12,12,o.Preamp,v=>o.Preamp=v);
        range("Crossfade (segundos)",0,10,o.Crossfade,v=>o.Crossfade=v);
        note("Zero desliga a mistura. A transição automática requer duração conhecida e abertura direta das duas faixas.");
        check("Compressor de dinâmica",o.Compress,v=>o.Compress=v);
        range("Limiar do compressor (dB)",-36,0,o.CompressionThreshold,v=>o.CompressionThreshold=v);
        range("Razão do compressor",1,12,o.CompressionRatio,v=>o.CompressionRatio=v);
        check("Limitador de pico",o.Limiter,v=>o.Limiter=v);
        check("AGC • nivelar volume automaticamente",o.Agc,v=>o.Agc=v);
        note("O limitador reduz picos antes da saída. O AGC sobe trechos baixos com limite de ganho; ReplayGain usa metadados quando disponíveis.");
        check("Reverberação suave",o.Reverb,v=>o.Reverb=v);
        section("Equalizador");
        note("Ajuste cada banda em dB. O arquivo de preset inclui as dez bandas e a pré-amplificação.");
        var bands=new List<Slider>();
        for(int j=0;j<10;j++){
            int i=j;
            range(Audio.Hz[i]+" Hz",-12,12,o.Bands[i],v=>o.Bands[i]=v);
            bands.Add((Slider)((DockPanel)page.Children[page.Children.Count-1]).Children[2]);
        }
        var preset=new StackPanel{Orientation=Orientation.Horizontal};page.Children.Add(preset);
        action(preset,"Salvar preset",()=>{
            var d=new SaveFileDialog{Filter="Preset WOW|*.wowequalizer"};
            if(d.ShowDialog(w)==true)try{File.WriteAllText(d.FileName,String.Join(" ",o.Bands.Concat(new[]{o.Preamp})));}catch(Exception ex){MessageBox.Show(w,ex.Message);}
        });
        var playbackPage=pages[2];
        action(preset,"Carregar preset",()=>{
            var d=new OpenFileDialog{Filter="Preset WOW|*.wowequalizer"};
            if(d.ShowDialog(w)!=true)return;
            try{
                var values=File.ReadAllText(d.FileName).Split(' ').Select(int.Parse).ToArray();
                if(values.Length!=11 || values.Any(x=>x < -12 || x>12))throw new FormatException();
                for(int j=0;j<10;j++)bands[j].Value=values[j];
                ((Slider)playbackPage.Children.OfType<DockPanel>().First().Children[2]).Value=values[10];
            }catch(Exception){MessageBox.Show(w,"Não foi possível ler este preset.");}
        });
        section("Saída de áudio");
        var devices=new List<string>{"Padrão do Windows"};
        for(int i=1;i<Bass.DeviceCount;i++){var dev=Bass.GetDeviceInfo(i);if(dev.IsEnabled)devices.Add(dev.Name);}
        choice("Dispositivo",devices.ToArray(),devices.IndexOf(o.Device),i=>o.Device=i==0?"":devices[i]);
        choice("Driver",new[]{"Padrão do BASS no Windows","DirectSound"},o.DirectSound?1:0,i=>o.DirectSound=i==1);
        int[] rates={44100,48000,88200,96000,192000};
        choice("Taxa solicitada",rates.Select(x=>x+" Hz").ToArray(),Array.IndexOf(rates,o.Rate),i=>o.Rate=rates[i]);
        range("Buffer (ms)",100,2000,o.Buffer,v=>o.Buffer=v);
        note("Reinicie o player para mudar a saída, a taxa e o buffer. O Windows pode usar a taxa configurada no dispositivo.");
        section("Visual e janelas");
        choice("Skin",new[]{"Vidro Aero","Console retrô"},o.Retro?1:0,i=>o.Retro=i==1);
        choice("Tema",new[]{"Azul Aero","Verde e âmbar","Grafite laranja"},o.Theme,i=>o.Theme=i);
        range("Opacidade (%)",40,100,o.Opacity,v=>o.Opacity=v);
        range("Mini sem ponteiro (%)",40,100,o.Mini,v=>o.Mini=v);
        range("Escala ao iniciar (%)",80,125,o.Size,v=>o.Size=v);
        check("Encaixe magnético nas bordas",o.Snap,v=>o.Snap=v);
        check("Mover os módulos conectados junto com o console",o.Group,v=>o.Group=v);
        check("Exibir espectro em tempo real",o.Spectrum,v=>o.Spectrum=v);
        check("Mostrar forma de onda",o.Wave,v=>o.Wave=v);
        range("Atualizações por segundo",15,120,o.Fps,v=>o.Fps=v);
        note("F10 maximiza o player. F11 abre o visor em tela cheia. V alterna os modos.");
        section("Biblioteca");
        check("Registrar reproduções neste computador",o.History,v=>o.History=v);
        note("A árvore mostra as faixas mais tocadas quando o histórico está ativo. As pastas são verificadas ao iniciar e monitoradas por eventos. Novos arquivos entram na fila sem interromper a música.");
        var folders=new ListBox{Height=158};
        foreach(string path in o.Folders.Split('|').Where(x=>x!=""))folders.Items.Add(path);
        page.Children.Add(folders);
        var folderTools=new StackPanel{Orientation=Orientation.Horizontal};page.Children.Add(folderTools);
        action(folderTools,"Adicionar pasta",()=>{
            using(var d=new System.Windows.Forms.FolderBrowserDialog{ShowNewFolderButton=false})
                if(d.ShowDialog()==System.Windows.Forms.DialogResult.OK && !folders.Items.Contains(d.SelectedPath))folders.Items.Add(d.SelectedPath);
        });
        action(folderTools,"Remover",()=>{if(folders.SelectedIndex>=0)folders.Items.RemoveAt(folders.SelectedIndex);});
        note("Remover uma pasta interrompe o monitoramento e preserva as músicas já importadas.");
        note("Listas inteligentes • uma busca por linha. Busque por formato, artista ou ano.");
        var views=new TextBox{AcceptsReturn=true,Text=o.Views,Height=67,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        views.TextChanged+=(s,e)=>o.Views=views.Text;page.Children.Add(views);
        section("Plug-ins de entrada");
        note("As mudanças nos decodificadores e no banco de instrumentos entram em vigor ao reiniciar.");
        var disabled=new HashSet<string>(o.Disabled);
        var names=new[]{"FLAC","Opus","MIDI","WavPack","Monkey’s Audio","Apple Lossless","Windows Media","DSD","HLS • rádio"};
        for(int j=0;j<Audio.Plugins.Length;j++){
            string id=Audio.Plugins[j];
            check(names[j]+"   ·   "+id+".dll",!disabled.Contains(id),v=>{if(v)disabled.Remove(id);else disabled.Add(id);});
        }
        check("Usar FFmpeg quando o BASS não abrir uma faixa",o.FFmpeg,v=>o.FFmpeg=v);
        var font=new TextBlock{Text=o.Soundfont==""?"Automático • default.sf2 ou GeneralUser GS":o.Soundfont,TextTrimming=TextTrimming.CharacterEllipsis};
        page.Children.Add(font);
        action(page,"Selecionar SoundFont MIDI",()=>{
            var d=new OpenFileDialog{Filter="SoundFont|*.sf2;*.sf3"};
            if(d.ShowDialog(w)==true)font.Text=o.Soundfont=d.FileName;
        });
        action(page,"Restaurar MIDI padrão",()=>{o.Soundfont="";font.Text="Automático • default.sf2 ou GeneralUser GS";});
        section("Tipos de arquivo");
        note("Escolha as extensões para as quais o WOW Player deve aparecer como opção. O Windows permite definir o aplicativo padrão nas configurações do sistema.");
        var types=new WrapPanel();page.Children.Add(types);
        var boxes=new List<CheckBox>();
        foreach(string ext in extensions.Concat(new[]{".m3u",".m3u8"}).OrderBy(x=>x)){
            var box=new CheckBox{Content=ext,Foreground=w.Foreground,Width=82,Margin=new Thickness(0,6,0,6)};
            boxes.Add(box);types.Children.Add(box);
        }
        action(page,"Registrar opções e abrir configurações do Windows",()=>{
            try{RegisterTypes(boxes.Where(x=>x.IsChecked==true).Select(x=>(string)x.Content));}
            catch(Exception ex){MessageBox.Show(w,ex.Message);}
        });
        note("Este botão registra imediatamente as opções marcadas para seu usuário e mantém os padrões atuais.");
        section("Discord Rich Presence");
        check("Compartilhar faixa atual no Discord",o.DiscordPresence,v=>o.DiscordPresence=v);
        text("Application ID",o.DiscordClientId,v=>o.DiscordClientId=v);
        note("O Discord para desktop precisa estar aberto. O ID identifica o aplicativo; a presença mostra título e artista/faixa ou estação, sem enviar o áudio.");
        section("Gravações");
        note("Em Rádios, clique em ● Gravar ou use Ctrl+R. Para finalizar, clique em ■ Parar ou pressione Ctrl+R novamente.");
        var destination=new TextBlock{Text=RadioCapture.Root(o.RecordingFolder),TextWrapping=TextWrapping.Wrap,
            FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,6,0,10)};
        page.Children.Add(destination);
        var buttons=new WrapPanel();page.Children.Add(buttons);
        action(buttons,"Escolher pasta…",()=>{
            using(var picker=new System.Windows.Forms.FolderBrowserDialog{ShowNewFolderButton=true,
                Description="Salvar gravações das rádios em",SelectedPath=destination.Text}){
                if(picker.ShowDialog()==System.Windows.Forms.DialogResult.OK)destination.Text=o.RecordingFolder=picker.SelectedPath;
            }
        });
        action(buttons,"Restaurar padrão",()=>{o.RecordingFolder="";destination.Text=RadioCapture.Root("");});
        note("Exemplo de organização dentro da pasta escolhida");
        note(RadioCapture.BasePath("…","Minha Rádio",DateTime.Now)+".flac");
        note("FLAC de 16 bits, capturado antes de volume e efeitos. Trocar de emissora, desconectar ou sair encerra o arquivo. A nova pasta vale para a próxima gravação.");
        action(footer,"Cancelar",w.Close);
        action(footer,"Salvar",()=>{
            if(o.Hotkeys && o.Keys.Distinct().Count()!=5){select(1);MessageBox.Show(w,"Escolha cinco teclas diferentes.");return;}
            o.Folders=String.Join("|",folders.Items.Cast<string>());
            o.Disabled=disabled.ToArray();
            ApplyOptions(o);
            try{o.Save(SettingsFile);}catch(Exception ex){MessageBox.Show(w,ex.Message);return;}
            w.Close();
        });
        panel.Body.Tag=select;
        select(0);return panel;
    }
}






