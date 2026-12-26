using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

partial class Player {
    readonly ObservableCollection<Station> stations=new ObservableCollection<Station>();
    readonly ListBox stationList=new ListBox();
    readonly DockPanel stationPanel=new DockPanel();
    readonly Button stationsTab=new Button{Content="Rádios",ToolTip="Minhas web rádios"};
    readonly TextBlock stationEmpty=new TextBlock{Text="Adicione uma rádio por URL ou abra uma lista.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(15),IsHitTestVisible=false};
    bool stationMode;
    Station liveStation;
    string StationFile {get{return Path.Combine(folder,"radios.json");}}
    void LoadStations(){
        try{foreach(var s in Station.Read(StationFile))stations.Add(s);}
        catch(Exception){Status("Não foi possível ler a lista de rádios.");}
    }
    void SaveStations(){
        try{Station.Save(StationFile,stations);}
        catch(Exception e){MessageBox.Show(main.Win,e.Message,"Não foi possível salvar as rádios");}
    }
    Station SelectedStation {get{return stationList.SelectedItem as Station;}}
    void BuildStations(DockPanel box){
        tabs.Children.Insert(1,stationsTab);
        stationsTab.Click+=(s,e)=>ShowStations();
        stationPanel.Visibility=Visibility.Collapsed;
        var bar=new WrapPanel{Margin=new Thickness(0,0,0,5)};
        bar.Children.Add(EqButton("+ Rádio","Adicionar transmissão ou lista por URL • Ctrl+L",RadioDialog));
        bar.Children.Add(EqButton("Radio Browser","Pesquisar estações na internet",BrowseStations));
        bar.Children.Add(EqButton("Importar","Abrir M3U, M3U8, PLS, ASX ou XSPF local",ImportStations));
        bar.Children.Add(EqButton("Editar","Alterar nome, endereço ou logo",()=>{if(SelectedStation!=null)EditStation(SelectedStation);else RadioDialog();}));
        bar.Children.Add(EqButton("Remover","Remover da lista",RemoveStation));
        bar.Children.Add(EqButton("Ouvir","Tocar a selecionada",PlayStation));
        RecordingControls(bar);
        DockPanel.SetDock(bar,Dock.Top);stationPanel.Children.Add(bar);
        stationList.BorderThickness=new Thickness(0);
        stationList.SetResourceReference(Control.BackgroundProperty,"lcd");
        stationList.SetResourceReference(Control.ForegroundProperty,"ink");
        stationList.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        ScrollViewer.SetHorizontalScrollBarVisibility(stationList,ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetVirtualizationMode(stationList,VirtualizationMode.Recycling);
        stationList.ItemTemplate=(DataTemplate)System.Windows.Markup.XamlReader.Parse(
            @"<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>
              <Grid Margin='5,5,7,5' Height='44'>
                <Grid.ColumnDefinitions><ColumnDefinition Width='48'/><ColumnDefinition/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
                <Border Width='42' Height='42' CornerRadius='6' Background='{DynamicResource hover}'>
                  <Grid><TextBlock HorizontalAlignment='Center' VerticalAlignment='Center' FontSize='20' Foreground='{DynamicResource accent}' Text='♫'/>
                  <Image Source='{Binding Picture}' Stretch='Uniform'/></Grid>
                </Border>
                <StackPanel Grid.Column='1' Margin='6,2,6,0'>
                  <TextBlock Text='{Binding Label}' FontWeight='SemiBold' FontSize='14' TextTrimming='CharacterEllipsis'/>
                  <TextBlock Text='{Binding Detail}' Opacity='.8' TextTrimming='CharacterEllipsis' Margin='0,3,0,0'/>
                </StackPanel>
                <TextBlock Grid.Column='2' VerticalAlignment='Center' Text='{Binding Quality}' FontFamily='Consolas' Foreground='{DynamicResource accent}'/>
              </Grid>
            </DataTemplate>");
        stationList.ItemsSource=stations;
        stationList.MouseDoubleClick+=(s,e)=>{if(ItemsControl.ContainerFromElement(stationList,e.OriginalSource as DependencyObject) is ListBoxItem)PlayStation();};
        stationList.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Enter)PlayStation();
            else if(e.Key==Key.Delete)RemoveStation();
            else return;
            e.Handled=true;
        };
        var view=new Grid();view.Children.Add(stationList);view.Children.Add(stationEmpty);
        stationPanel.Children.Add(view);
        var content=new Grid();content.Children.Add(list);content.Children.Add(stationPanel);
        box.Children.Add(content);
    }
    void StationView(bool enable){
        stationMode=enable;
        searchHint.Text=enable?"Buscar rádio…":"Buscar na fila…";
        search.ToolTip=enable?"Buscar nome, música, formato ou kbps":"Buscar título, artista, álbum, formato ou ano";
        foreach(UIElement t in tabs.Children)
            if(t!=stationsTab && t!=favTab && t!=allTab && !(t is TextBox))t.Visibility=enable?Visibility.Collapsed:Visibility.Visible;
        list.Visibility=enable?Visibility.Collapsed:Visibility.Visible;
        stationPanel.Visibility=enable?Visibility.Visible:Visibility.Collapsed;
        Mark(stationsTab,enable);
        queue.Caption.Text=enable?"RÁDIOS":"PLAYLIST";
        for(int j=0;j<6;j++)queue.Actions.Children[j].Visibility=enable?Visibility.Collapsed:Visibility.Visible;
        if(!enable){search.Clear();return;}
        Mark(allTab,false);Mark(favTab,false);
        foreach(var b in buttons.Values)Mark(b,false);
        stationsTab.BringIntoView();
        StationFilter();
    }
    void ShowStations(){
        if(compact)Mode(0);
        if(hidden[1]){hidden[1]=false;ArrangePanels();}
        StationView(true);
        search.Clear();
        if(liveStation!=null && stations.Contains(liveStation))stationList.SelectedItem=liveStation;
        if(SelectedStation==null && stationList.Items.Count>0)stationList.SelectedIndex=0;
        if(queue.Win.IsVisible && queue.Win.IsEnabled)queue.Win.Activate();
    }
    void StationFilter(){
        var term=search.Text.Trim();
        stationList.Items.Filter=item=>{
            var st=(Station)item;
            return term=="" || (st.Label+" "+st.Detail+" "+st.Quality).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
        };
        count.Text=stationList.Items.Count+" / "+stations.Count;
        stationEmpty.Visibility=stationList.Items.Count==0?Visibility.Visible:Visibility.Collapsed;
        stationEmpty.Text=stations.Count==0?"Encontre estações no Radio Browser, cole um link em + Rádio ou importe uma lista.":"Nenhuma rádio encontrada.";
    }
    void PlayStation(){
        var selected=SelectedStation??stationList.Items.Cast<Station>().FirstOrDefault();
        if(selected==null){RadioDialog();return;}
        stationList.SelectedItem=selected;stationList.ScrollIntoView(selected);
        StartRadio(new Uri(selected.Url),selected);
    }
    void StationStep(int direction){
        if(stationList.Items.Count==0)return;
        int i=liveStation==null?stationList.SelectedIndex:stationList.Items.IndexOf(liveStation);
        int n=stationList.Items.Count;
        stationList.SelectedIndex=i<0?(direction>0?0:n-1):(i+direction+n)%n;
        PlayStation();
    }
    void RemoveStation(){
        var st=SelectedStation;
        if(st==null || MessageBox.Show(main.Win,"Remover "+st.Label+" da lista de rádios?","WOW Player",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        if(st==liveStation)Reset();
        stations.Remove(st);StationFilter();SaveStations();
    }
    void AddStations(List<Station> items,string name,string logo,Station edit,bool play){
        bool restart=edit!=null && edit==liveStation;
        if(edit!=null && items.Count!=1)throw new InvalidDataException("Para incluir várias transmissões, use + Rádio.");
        if(edit!=null && stations.Any(s=>s!=edit && s.Url==items[0].Url))throw new InvalidDataException("Este endereço já está na lista.");
        Station first=null;
        var index=stations.ToDictionary(s=>s.Url,StringComparer.Ordinal);
        for(int i=0;i<items.Count;i++){
            var item=items[i];
            Station st=edit;
            if(st==null && !index.TryGetValue(item.Url,out st)){
                st=item;index[st.Url]=st;stations.Add(st);
            }
            if(first==null)first=st;
            if(st.Url!=item.Url){st.Url=item.Url;st.Codec=st.Kbps=st.Reported=st.Song="";}
            if(item.Reported!="")st.Reported=item.Reported;
            if(edit!=null || name!="")st.Name=name==""?"":name+(items.Count>1?" · "+(i+1):"");
            if(edit!=null || logo!="")st.SetLogo(logo);
            st.Changed();
        }
        ShowStations();
        stationList.SelectedItem=first;
        if(first!=null)stationList.ScrollIntoView(first);
        SaveStations();
        if(play || restart)PlayStation();
    }
    async void ImportStations(){
        var file=new OpenFileDialog{Filter="Listas de rádio|*.m3u;*.m3u8;*.pls;*.asx;*.wax;*.wvx;*.xspf"};
        if(file.ShowDialog(main.Win)!=true)return;
        await ImportStationFile(file.FileName);
    }
    async Task ImportStationFile(string path){
        try{
            var items=await Task.Run(()=>{
                if(new FileInfo(path).Length>1048576)throw new InvalidDataException("A lista excede 1 MB.");
                return Station.Parse(Station.Text(File.ReadAllBytes(path)),null);
            });
            AddStations(items,"","",null,false);
        }catch(Exception ex){MessageBox.Show(main.Win,ex.Message,"Importar rádios");}
    }
    static string EncodeLogo(string path){
        using(var file=File.OpenRead(path)){
            if(file.Length>12582912)throw new InvalidDataException("Use uma imagem de até 12 MB.");
            var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;
            b.StreamSource=file;b.DecodePixelWidth=192;b.EndInit();
            if(b.PixelHeight>1024)throw new InvalidDataException("Escolha uma imagem com proporções próximas de um quadrado.");
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(b));
            using(var result=new MemoryStream()){encoder.Save(result);return Convert.ToBase64String(result.ToArray());}
        }
    }
    void RadioDialog(){EditStation(null);}
    void EditStation(Station edit){
        var dialog=new PanelWindow(edit==null?"Adicionar rádio":"Editar rádio",370);
        var w=dialog.Win;w.Width=538;w.Owner=main.Win;w.ShowInTaskbar=false;w.WindowStartupLocation=WindowStartupLocation.CenterScreen;
        foreach(string key in new[]{"accent","glass","hover","edge","lcd","ink","muted","inkColor","baseColor","windowRadius","buttonRadius"})
            w.Resources[key]=main.Win.Resources[key];
        dialog.Header.MouseLeftButtonDown+=(s,e)=>w.DragMove();
        dialog.Add("\uE8BB","Fechar",w.Close,true);
        var stack=new StackPanel{Margin=new Thickness(10,4,10,0)};
        dialog.Body.Children.Add(stack);
        Func<string,string,TextBox> field=(label,text)=>{
            stack.Children.Add(new TextBlock{Text=label,FontWeight=FontWeights.SemiBold});
            var b=new TextBox{Text=text,Height=28,Padding=new Thickness(6,4,6,2),Margin=new Thickness(0,4,0,8),Background=(Brush)w.Resources["lcd"],Foreground=w.Foreground,BorderBrush=(Brush)w.Resources["edge"]};
            stack.Children.Add(b);return b;
        };
        var url=field("URL de transmissão ou lista • MP3, AAC+, M3U, M3U8, PLS, ASX, XSPF",edit==null?"":edit.Url);
        var name=field("Nome personalizado • opcional",edit==null?"":edit.Name);
        name.MaxLength=100;
        var logo=new Station{Logo=edit==null?"":edit.Logo};
        var preview=new Image{Width=46,Height=46,Source=logo.Picture,Margin=new Thickness(0,0,10,0)};
        var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,1,0,10)};
        row.Children.Add(preview);
        row.Children.Add(EqButton("Escolher logo…","PNG, JPEG ou BMP",()=>{
            var file=new OpenFileDialog{Filter="Imagem|*.png;*.jpg;*.jpeg;*.bmp"};
            if(file.ShowDialog(w)!=true)return;
            try{logo.SetLogo(EncodeLogo(file.FileName));preview.Source=logo.Picture;}
            catch(Exception){MessageBox.Show(w,"Escolha um PNG, JPEG ou BMP válido de até 12 MB.");}
        }));
        row.Children.Add(EqButton("Sem logo","Limpar imagem",()=>{logo.SetLogo("");preview.Source=null;}));
        stack.Children.Add(row);
        var covers=new CheckBox{Content="Buscar capa no iTunes usando artista e título, se faltar imagem",Foreground=w.Foreground,IsChecked=prefs.OnlineCovers};
        stack.Children.Add(covers);
        var notice=new TextBlock{Text="A lista salva os endereços no computador. Evite links com tokens pessoais. Cada transmissão da lista gera uma opção.",TextWrapping=TextWrapping.Wrap,Height=52,Margin=new Thickness(0,7,0,4),Foreground=(Brush)w.Resources["muted"]};
        stack.Children.Add(notice);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=new CancellationTokenSource();
        w.Closed+=(s,e)=>cancel.Cancel();
        Action<bool> save=async play=>{
            string input=url.Text.Trim();
            if(!Station.Valid(input)){notice.Text="Use HTTP ou HTTPS, sem usuário e senha.";return;}
            var uri=new Uri(input);
            if(Regex.IsMatch(uri.AbsolutePath,@"(?i)\.(webp|avif|gif|jpe?g|png|bmp)$")){
                notice.Text="Esse link é de uma imagem. Cole o endereço da transmissão.";return;
            }
            try{
                buttons.IsEnabled=url.IsEnabled=false;
                notice.Text="Lendo endereço…";
                var items=await Station.Resolve(uri,cancel.Token);
                if(cancel.IsCancellationRequested)return;
                prefs.OnlineCovers=covers.IsChecked==true;
                AddStations(items,name.Text.Trim(),logo.Logo,edit,play);
                w.Close();
            }catch(Exception error){
                if(cancel.IsCancellationRequested)return;
                notice.Text=error is TaskCanceledException?"A rádio demorou para responder. Tente novamente.":error.Message;
                buttons.IsEnabled=url.IsEnabled=true;
            }
        };
        buttons.Children.Add(EqButton("Salvar","Guardar na lista",()=>save(false)));
        var go=EqButton("Salvar e ouvir","Guardar e conectar",()=>save(true));
        go.IsDefault=true;buttons.Children.Add(go);stack.Children.Add(buttons);
        w.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)w.Close();};
        w.Loaded+=(s,e)=>url.Focus();
        w.ShowDialog();
        cancel.Dispose();
    }
}
