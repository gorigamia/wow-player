using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

class TrackRow:INotifyPropertyChanged {
    public static string Pattern="%title%";
    public string Label {get{return Options.Format(Pattern,this);}}
    public double Db;
    string searchIndex;
    public bool Matches(string term){
        if(Original.searchIndex==null)Original.searchIndex=Title+" "+Artist+" "+Album;
        return Original.searchIndex.IndexOf(term,StringComparison.CurrentCultureIgnoreCase)>=0;
    }
    public string FileName {get;set;}
    public string Title {get;set;}
    public string Artist {get;set;}
    public string Album {get;set;}
    public int Plays {get;set;}
    public string Year {get;set;}
    public string Number {get;set;}
    public TrackRow Original {get;private set;}
    public TrackRow Entry(){
        var copy=(TrackRow)MemberwiseClone();
        copy.Original=this;
        copy.PropertyChanged=null;
        return copy;
    }
    public string Codec {get;set;}
    public string Bits {get;set;}
    public string Rate {get;set;}
    public string Kbps {get;set;}
    public string Gain {get;set;}
    public string Length {get;set;}
    public string Star {get;set;}
    public event PropertyChangedEventHandler PropertyChanged;
    public void Update(){if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs(""));}
    public TrackRow(string path) {
        FileName=path;Title=Path.GetFileNameWithoutExtension(path);
        Codec=Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        Original=this;
        Year=Number=Artist=Album=Bits=Rate=Kbps=Gain=Length="—";
    }
    public void Read(System.Threading.CancellationToken token){
        try {
            using(var f=Codec=="WAVE"?TagLib.File.Create(FileName,"taglib/wav",TagLib.ReadStyle.Average):TagLib.File.Create(FileName)){
                var p=f.Properties;var t=f.Tag;
                if(!String.IsNullOrWhiteSpace(t.Title))Title=t.Title;
                Artist=t.FirstPerformer??t.FirstAlbumArtist??"—";Album=t.Album??"—";
                if(t.Year>0)Year=t.Year.ToString();
                if(t.Track>0)Number=t.Track.ToString("00");
                if(p.AudioBitrate>0)Kbps=p.AudioBitrate.ToString();
                if(p.BitsPerSample>0)Bits=p.BitsPerSample+"-bit";
                if(p.AudioSampleRate>0)Rate=(p.AudioSampleRate/1000.0).ToString("0.###");
                if(p.Duration.TotalSeconds>0)Length=((int)p.Duration.TotalMinutes)+":"+p.Duration.Seconds.ToString("00");
                if(!double.IsNaN(t.ReplayGainTrackGain))Db=t.ReplayGainTrackGain;
                if(!double.IsNaN(t.ReplayGainTrackGain))Gain=t.ReplayGainTrackGain.ToString("+0.0;-0.0;0.0")+" dB";
                var desc=p.Description.ToUpperInvariant();
                if(desc.Contains("OPUS"))Codec="OPUS";
                else if(desc.Contains("ALAC")||desc.Contains("APPLE LOSSLESS"))Codec="ALAC";
                else if(desc.Contains("AAC"))Codec="AAC";
                else if(desc.Contains("VORBIS"))Codec="Vorbis";
            }
        } catch(Exception){}
        if(Decoder.Atrac(FileName) || (Length=="—" && (Codec=="WAVE" || Codec=="M4A" || Codec=="OGA"))){
            try{Decoder.Probe(this,token);}catch(OperationCanceledException){throw;}catch(Exception){}
        }
    }
}

partial class Player {
    readonly ObservableCollection<TrackRow> rows=new ObservableCollection<TrackRow>();
    readonly HashSet<string> favorites=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly DataGrid list=new DataGrid();
    readonly TreeView tree=new TreeView();
    readonly TextBox search=new TextBox();
    readonly DispatcherTimer searchDelay=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(130)};
    readonly TextBlock count=new TextBlock();
    readonly HashSet<string> extensions=new HashSet<string>(Formats.Split(';').Select(x=>x.Substring(1)),StringComparer.OrdinalIgnoreCase);
    Button allTab,favTab;
    bool onlyFav;
    Predicate<TrackRow> group;

    int artVersion;
    Task coverTask=Task.FromResult(0);
    void BuildList(){
        queue.Caption.Text="PLAYLIST";
        queue.Caption.Width=78;
        queue.Add("Pasta","Adicionar pasta • Ctrl+D",OpenFolder);
        queue.Add("M3U","Carregar playlist",OpenList);
        queue.Add("\uE74E","Exportar playlist • Ctrl+S",ExportList,true);
        queue.Add("\uE710","Adicionar arquivos",Open,true);
        queue.Add("\uE734","Marcar ou desmarcar favorita",Favorite,true);
        queue.Add("\uE74D","Remover da fila",Remove,true);
        var box=new DockPanel();
        var tools=new DockPanel{Margin=new Thickness(0,0,0,7)};
        DockPanel.SetDock(tools,Dock.Top);box.Children.Add(tools);

        allTab=new Button{Content="Fila"};favTab=new Button{Content="Favoritas"};
        allTab.Click+=(s,e)=>Tab(false);favTab.Click+=(s,e)=>Tab(true);
        tabs.Children.Add(allTab);tabs.Children.Add(favTab);
        count.VerticalAlignment=VerticalAlignment.Center;count.Margin=new Thickness(8,0,8,0);
        count.SetResourceReference(TextBlock.ForegroundProperty,"muted");DockPanel.SetDock(count,Dock.Right);
        search.SetResourceReference(Control.BackgroundProperty,"lcd");
        search.SetResourceReference(Control.ForegroundProperty,"ink");
        search.SetResourceReference(Control.BorderBrushProperty,"edge");
        search.Padding=new Thickness(6,3,6,3);search.ToolTip="Buscar título, artista ou álbum";
        searchDelay.Tick+=(s,e)=>Filter();
        search.TextChanged+=(s,e)=>{
            if(rows.Count<500 || search.Text.Length==0)Filter();
            else {searchDelay.Stop();searchDelay.Start();}
        };
        var field=new Grid{MaxWidth=235,HorizontalAlignment=HorizontalAlignment.Right,Width=182};
        var hint=new TextBlock{Text="Buscar na fila…",Opacity=.7,Margin=new Thickness(8,5,0,0),IsHitTestVisible=false};
        search.TextChanged+=(s,e)=>hint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        field.Children.Add(search);field.Children.Add(hint);DockPanel.SetDock(field,Dock.Right);tools.Children.Add(field);tools.Children.Add(count);
        SetupTabs(tools);
        list.IsReadOnly=true;list.AutoGenerateColumns=false;
        list.CanUserAddRows=false;list.CanUserDeleteRows=false;list.CanUserResizeRows=false;
        list.EnableRowVirtualization=list.EnableColumnVirtualization=true;
        VirtualizingPanel.SetVirtualizationMode(list,VirtualizationMode.Recycling);
        list.HeadersVisibility=DataGridHeadersVisibility.Column;
        list.SelectionMode=DataGridSelectionMode.Single;
        list.GridLinesVisibility=DataGridGridLinesVisibility.None;
        list.RowHeight=25;list.ColumnHeaderHeight=27;list.BorderThickness=new Thickness(0);
        list.SetResourceReference(Control.BackgroundProperty,"lcd");
        list.SetResourceReference(Control.ForegroundProperty,"ink");
        list.SetResourceReference(DataGrid.RowBackgroundProperty,"lcd");
        list.SetResourceReference(DataGrid.AlternatingRowBackgroundProperty,"display");
        list.SetResourceReference(Control.BorderBrushProperty,"edge");
        var header=new Style(typeof(DataGridColumnHeader));
        header.Setters.Add(new Setter(Control.BackgroundProperty,new DynamicResourceExtension("hover")));
        header.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension("ink")));
        header.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(5,0,0,0)));
        list.ColumnHeaderStyle=header;
        var text=new Style(typeof(TextBlock));
        text.Setters.Add(new Setter(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis));
        text.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center));
        text.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(4,0,2,0)));
        string[] titles={"★","Nº","Título","Artista","Álbum","Ano","Duração","Codec","Bits","kHz","kbps","ReplayGain"};
        string[] fields={"Star","Number","Label","Artist","Album","Year","Length","Codec","Bits","Rate","Kbps","Gain"};
        int[] sizes={26,34,138,105,108,48,67,70,51,48,48,86};
        for(int i=0;i<titles.Length;i++)list.Columns.Add(new DataGridTextColumn{
            Header=titles[i],Binding=new Binding(fields[i]),ElementStyle=text,MinWidth=i==2?110:Math.Min(sizes[i],new[]{26,34,110,78,76,43,60,48,40,40,43,78}[i]),
            Width=i==2?new DataGridLength(1,DataGridLengthUnitType.Star):new DataGridLength(sizes[i])});
        list.ItemsSource=rows;
        list.PreviewMouseLeftButtonUp+=(s,e)=>{
            if(!(ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) is DataGridRow))return;
            if(list.CurrentColumn==list.Columns[0]){Favorite();return;}
            if(audio.State!=ManagedBass.PlaybackState.Playing && SelectedIndex()!=current)Start(SelectedIndex(),false);
        };
        list.MouseDoubleClick+=(s,e)=>{
            if(ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) is DataGridRow)
                Start(SelectedIndex());
        };
        list.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Delete)Remove();
            else if(e.Key==Key.Enter)Start(SelectedIndex());
            else return;
            e.Handled=true;
        };
        box.Children.Add(list);queue.Body.Children.Add(box);
        Tab(false);
    }
    void Tab(bool fav,string title=null){
        activeList=title;onlyFav=fav;
        BindPlaylist();
        Mark(allTab,!fav && title==null);Mark(favTab,fav);
        foreach(var p in buttons)Mark(p.Value,p.Key==title);
        (title==null?(fav?favTab:allTab):buttons[title]).BringIntoView();
        Filter();
    }
    int SelectedIndex(){
        if(list.Items.Count==0)return -1;
        return rows.IndexOf(((TrackRow)(list.SelectedItem??list.Items[0])).Original);
    }
    void Filter(){
        searchDelay.Stop();
        string term=search.Text.Trim();
        list.Items.Filter=item=>{
            var r=(TrackRow)item;
            return (!onlyFav || favorites.Contains(r.FileName)) && (group==null || group(r)) &&
                (term=="" || r.Matches(term));
        };
        count.Text=list.Items.Count+" / "+rows.Count;
    }
    void LoadFavorites(){
        try {
            LoadLists(Path.Combine(folder,"playlists.tsv"));
            var path=Path.Combine(folder,"favoritas.txt");
            if(File.Exists(path))favorites.UnionWith(File.ReadAllLines(path));
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void Favorite(){
        int i=SelectedIndex();if(i<0)return;
        string path=files[i];
        if(!favorites.Add(path))favorites.Remove(path);
        foreach(var r in rows.Concat(entries).Where(r=>r.FileName==path)){r.Star=favorites.Contains(path)?"★":"";r.Update();}
        Filter();
    }
    void Remove(){
        if(list.SelectedItem==null)return;
        int i=SelectedIndex();
        if(activeList!=null){playlists[activeList].Remove(files[i]);BindPlaylist();Filter();return;}
        if(i==current)Reset();else if(i<current)current--;
        files.RemoveAt(i);rows.RemoveAt(i);
        BuildTree();Filter();
    }
    void BuildLibrary(){
        library.Caption.Width=82;
        library.Add("\uE8DA","Adicionar pasta e subpastas • Ctrl+D",OpenFolder,true);
        ScrollViewer.SetHorizontalScrollBarVisibility(tree,ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(tree,true);
        VirtualizingPanel.SetVirtualizationMode(tree,VirtualizationMode.Recycling);
        tree.Background=Brushes.Transparent;tree.BorderThickness=new Thickness(0);
        tree.SetResourceReference(Control.ForegroundProperty,"ink");
        var style=new Style(typeof(TreeViewItem));
        style.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension("ink")));
        style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(3,5,2,5)));
        tree.ItemContainerStyle=style;
        tree.SelectedItemChanged+=(s,e)=>{
            var n=e.NewValue as TreeViewItem;
            if(n==null)return;
            if((string)n.Header=="Mais tocadas" && n.Parent==tree){
                Tab(false);
                foreach(var r in rows){int plays;history.TryGetValue(r.FileName,out plays);r.Plays=plays;}
                list.Items.SortDescriptions.Clear();
                list.Items.SortDescriptions.Add(new SortDescription("Plays",ListSortDirection.Descending));
            }else if(list.Items.SortDescriptions.Any(d=>d.PropertyName=="Plays"))list.Items.SortDescriptions.Clear();
            group=n.Tag as Predicate<TrackRow>;Filter();
        };
        library.Body.Children.Add(tree);BuildTree();
    }
    TreeViewItem Node(string name,Predicate<TrackRow> filter=null){
        return new TreeViewItem{Header=name,Tag=filter,ToolTip=name,ItemContainerStyle=tree.ItemContainerStyle};
    }
    void BuildTree(){
        tree.Items.Clear();
        tree.Items.Add(Node("Todas as faixas"));
        if(prefs.History)tree.Items.Add(Node("Mais tocadas",r=>history.ContainsKey(r.FileName)));
        foreach(var query in prefs.Views.Split(new[]{(char)10},StringSplitOptions.RemoveEmptyEntries)){
            string term=query.Trim();
            if(term.Length>0)tree.Items.Add(Node(term,r=>(r.Artist+" "+r.Title+" "+r.Album+" "+r.Codec+" "+r.Year).IndexOf(term,StringComparison.CurrentCultureIgnoreCase)>=0));
        }
        tree.Items.Add(Node("Sem perdas",r=>new[]{"FLAC","WAV","WAVE","ALAC","APE","WV","AIFF","AIF"}.Contains(r.Codec)));
        var folders=Node("Pastas");tree.Items.Add(folders);
        var map=new Dictionary<string,TreeViewItem>(StringComparer.OrdinalIgnoreCase);
        foreach(var dir in rows.Select(r=>Path.GetDirectoryName(r.FileName)).Distinct().OrderBy(x=>x)){
            string path=dir;
            var item=Node(Path.GetFileName(path)==""?path:Path.GetFileName(path),r=>Path.GetDirectoryName(r.FileName)==path || r.FileName.StartsWith(path.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase));
            item.ToolTip=path;
            var parent=Directory.GetParent(path);
            while(parent!=null && !map.ContainsKey(parent.FullName))parent=parent.Parent;
            (parent==null?folders:map[parent.FullName]).Items.Add(item);
            map[path]=item;
        }
        foreach(string key in new[]{"Artistas","Formatos"}){
            var root=Node(key);tree.Items.Add(root);
            Func<TrackRow,string> field=key=="Artistas"?(Func<TrackRow,string>)(r=>r.Artist):r=>r.Codec;
            var values=rows.Select(field).Distinct().OrderBy(x=>x).ToArray();
            if(values.Length>0){
                root.Items.Add("…");
                root.Expanded+=(s,e)=>{
                    if(root.Items.Count!=1 || !(root.Items[0] is string))return;
                    root.Items.Clear();
                    foreach(var value in values)root.Items.Add(Node(value,r=>field(r)==value));
                };
            }
            root.IsExpanded=key=="Formatos";
        }
        folders.IsExpanded=true;
    }
    IEnumerable<string> Walk(string path,System.Threading.CancellationToken token){
        token.ThrowIfCancellationRequested();
        if(!Directory.Exists(path)){if(extensions.Contains(Path.GetExtension(path)) && File.Exists(path))yield return path;yield break;}
        FileSystemInfo[] paths;
        try{paths=new DirectoryInfo(path).GetFileSystemInfos();}
        catch(IOException){yield break;}catch(UnauthorizedAccessException){yield break;}
        foreach(var child in paths){
            token.ThrowIfCancellationRequested();
            if((child.Attributes&FileAttributes.ReparsePoint)!=0)continue;
            if(child is DirectoryInfo){
                foreach(string f in Walk(child.FullName,token))yield return f;
            }else if(extensions.Contains(child.Extension))yield return child.FullName;
        }
    }
    void DisplayTrack(){
        if(current<0)return;
        var r=rows[current];
        Find<TextBlock>("Song").Text=cardTitle.Text=r.Title;
        Find<TextBlock>("Info").Text=r.Codec+"     /     "+r.Bits+"     /     "+r.Rate+" kHz     /     "+r.Kbps+" kbps";
        Status(cardArtist.Text=r.Artist=="—"?Path.GetFileName(Path.GetDirectoryName(r.FileName)):r.Artist+(r.Album=="—"?"":"   •   "+r.Album)+(r.Year=="—"?"":"   •   "+r.Year)+(r.Number=="—"?"":"   •   Nº "+r.Number));
        main.Caption.Text=compact?r.Title:"WOW PLAYER";
        UpdateTitle();
    }
    void ShowCover(BitmapSource art){
        artVersion++;
        Find<Image>("Cover").Source=art;
        cardImage.Source=art;
        cardImage.Visibility=art==null?Visibility.Collapsed:Visibility.Visible;
        cardRecord.Visibility=art==null?Visibility.Visible:Visibility.Collapsed;
    }
    static BitmapSource Decode(Stream stream){
        var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.DecodePixelWidth=600;
        b.StreamSource=stream;b.EndInit();b.Freeze();return b;
    }
    void LoadCover(string path){
        int version=artVersion;
        coverTask=coverTask.ContinueWith(previous=>{
            if(version!=System.Threading.Volatile.Read(ref artVersion))return;
            BitmapSource art=null;
            try{
                using(var f=TagLib.File.Create(path)){
                    var pics=f.Tag.Pictures;
                    var pic=pics.FirstOrDefault(x=>x.Type==TagLib.PictureType.FrontCover)??pics.FirstOrDefault();
                    if(pic!=null)using(var stream=new MemoryStream(pic.Data.Data))art=Decode(stream);
                }
            }catch(Exception){}
            if(art==null)foreach(string name in new[]{"cover.jpg","folder.jpg","cover.png","folder.png"}){
                try{
                    string file=Path.Combine(Path.GetDirectoryName(path),name);
                    if(File.Exists(file))using(var stream=File.OpenRead(file)){art=Decode(stream);break;}
                }catch(Exception){}
            }
            main.Win.Dispatcher.BeginInvoke(new Action(()=>{if(version==artVersion)ShowCover(art);}));
        },TaskScheduler.Default);
    }
}













