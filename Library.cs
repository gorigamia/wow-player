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
    public int Subtracks=1,Subtrack;
    static readonly HashSet<string> gameTypes=new HashSet<string>((Player.GameFormats+";"+Player.TrackerFormats).Split(';').Select(s=>s.Substring(2)),StringComparer.OrdinalIgnoreCase);
    public static string Pattern="%title%";
    public string Label {get{return Options.Format(Pattern,this);}}
    public double Db;
    string searchIndex;
    public bool Matches(string term){
        if(Original.searchIndex==null)Original.searchIndex=Title+" "+Artist+" "+Album+" "+Codec+" "+Year;
        return Original.searchIndex.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
    }
    public string FileName {get;set;}
    public string Folder {get;private set;}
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
        Folder=Path.GetDirectoryName(path)??"";
        Codec=Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        if(Path.GetFileName(path).StartsWith("mod.",StringComparison.OrdinalIgnoreCase)){
            Title=Path.GetFileName(path).Substring(4);Codec="MOD";
        }
        Original=this;
        Year=Number=Artist=Album=Bits=Rate=Kbps=Gain=Length="—";
    }
    public void Read(System.Threading.CancellationToken token,LibraryScanCache cache=null){
        if(cache!=null && cache.TryRead(this,token))return;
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
        if(gameTypes.Contains(Codec) || Decoder.Atrac(FileName) || (Length=="—" && (Codec=="WAVE" || Codec=="M4A" || Codec=="OGA"))){
            try{Decoder.Probe(this,token);}catch(OperationCanceledException){throw;}catch(Exception){}
        }
        if(cache!=null)cache.Store(this);
    }
}

partial class Player {
    readonly ObservableCollection<TrackRow> rows=new ObservableCollection<TrackRow>();
    readonly HashSet<string> favorites=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly DataGrid list=new DataGrid();
    readonly TreeView tree=new TreeView();
    readonly TextBox search=new TextBox();
    readonly TextBlock searchHint=new TextBlock{Text="Buscar na fila…",Opacity=.7,Margin=new Thickness(8,5,0,0),IsHitTestVisible=false};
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
        search.Padding=new Thickness(6,3,6,3);search.ToolTip="Buscar título, artista, álbum, formato ou ano";
        searchDelay.Tick+=(s,e)=>Filter();
        search.TextChanged+=(s,e)=>{
            if(rows.Count<500 || search.Text.Length==0)Filter();
            else {searchDelay.Stop();searchDelay.Start();}
        };
        var field=new Grid{MaxWidth=235,HorizontalAlignment=HorizontalAlignment.Right,Width=182};
        box.SizeChanged+=(s,e)=>{
            if(!e.WidthChanged)return;
            double width=e.NewSize.Width;
            field.Width=Math.Max(105,Math.Min(182,width-190));
            count.Visibility=width<455?Visibility.Collapsed:Visibility.Visible;
            queue.Caption.Visibility=width<340?Visibility.Collapsed:Visibility.Visible;
        };
        var hint=searchHint;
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
            if(!(ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) is DataGridRow)
                || list.CurrentColumn==list.Columns[0])return;
            int selected=SelectedIndex();
            if(selected==current && audio.Loaded && !radioActive && audio.State!=ManagedBass.PlaybackState.Playing)
                PlayPause();
            else Start(selected);
        };
        list.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Delete)Remove();
            else if(e.Key==Key.Enter)Start(SelectedIndex());
            else return;
            e.Handled=true;
        };
        BuildStations(box);queue.Body.Children.Add(box);
        Tab(false);
    }
    void Tab(bool fav,string title=null){
        if(stationMode)StationView(false);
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
        if(stationMode){StationFilter();return;}
        string term=search.Text.Trim();
        if(!onlyFav && group==null && term=="")list.Items.Filter=null;
        else list.Items.Filter=item=>{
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
        if(activeList!=null){
            int index=entries.IndexOf((TrackRow)list.SelectedItem);
            int occurrence=entries.Take(index).Count(r=>String.Equals(r.FileName,files[i],StringComparison.OrdinalIgnoreCase));
            var paths=playlists[activeList];
            for(int j=0;j<paths.Count;j++){
                if(String.Equals(paths[j],files[i],StringComparison.OrdinalIgnoreCase) && occurrence--==0){paths.RemoveAt(j);break;}
            }
            BindPlaylist();Filter();return;
        }
        if(i==current)Reset();else if(i<current)current--;
        files.RemoveAt(i);rows.RemoveAt(i);
        BuildTree();Filter();
    }
    // Let the virtualizing TreeView create containers only for visible rows.
    sealed class LibraryNode {
        public string Name {get;set;}
        public string Tip {get;set;}
        public List<LibraryNode> Children {get;set;}
        public Predicate<TrackRow> Match;
        public void Add(LibraryNode child){
            if(Children==null)Children=new List<LibraryNode>();
            Children.Add(child);
        }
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
        var label=new FrameworkElementFactory(typeof(TextBlock));
        label.SetBinding(TextBlock.TextProperty,new Binding("Name"));
        label.SetBinding(FrameworkElement.ToolTipProperty,new Binding("Tip"));
        var template=new HierarchicalDataTemplate(typeof(LibraryNode)){
            ItemsSource=new Binding("Children"),VisualTree=label,ItemContainerStyle=style};
        tree.Resources.Add(template.DataTemplateKey,template);
        tree.SelectedItemChanged+=(s,e)=>{
            var node=e.NewValue as LibraryNode;
            var n=e.NewValue as TreeViewItem;
            if(stationMode && (node!=null || n!=null))Tab(false);
            if(node!=null){
                if(list.Items.SortDescriptions.Any(d=>d.PropertyName=="Plays"))list.Items.SortDescriptions.Clear();
                group=node.Match;Filter();return;
            }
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
            if(term.Length>0)tree.Items.Add(Node(term,r=>r.Matches(term)));
        }
        tree.Items.Add(Node("Sem perdas",r=>new[]{"FLAC","WAV","WAVE","ALAC","APE","WV","AIFF","AIF"}.Contains(r.Codec)));
        var folders=Node("Pastas");tree.Items.Add(folders);
        var map=new Dictionary<string,LibraryNode>(StringComparer.OrdinalIgnoreCase);
        var roots=new List<LibraryNode>();
        foreach(var path in rows.Select(r=>r.Folder).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase)){
            string prefix=path.TrimEnd('\\')+"\\";
            string name=Path.GetFileName(path);
            var item=new LibraryNode{Name=name==""?path:name,Tip=path,
                Match=r=>r.FileName.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)};
            var parent=Path.GetDirectoryName(path);
            while(!String.IsNullOrEmpty(parent) && !map.ContainsKey(parent))parent=Path.GetDirectoryName(parent);
            if(String.IsNullOrEmpty(parent))roots.Add(item);else map[parent].Add(item);
            map[path]=item;
        }
        folders.ItemsSource=roots;
        foreach(string key in new[]{"Artistas","Formatos"}){
            var root=Node(key);tree.Items.Add(root);
            Func<TrackRow,string> field=key=="Artistas"?(Func<TrackRow,string>)(r=>r.Artist):r=>r.Codec;
            root.ItemsSource=rows.Select(field).Distinct().OrderBy(x=>x).Select(value=>
                new LibraryNode{Name=value,Tip=value,Match=r=>field(r)==value}).ToArray();
            root.IsExpanded=key=="Formatos";
        }
        folders.IsExpanded=true;
    }
    bool AcceptsFile(string path){
        return extensions.Contains(Path.GetExtension(path)) || Path.GetFileName(path).StartsWith("mod.",StringComparison.OrdinalIgnoreCase);
    }
    IEnumerable<string> Walk(string path,System.Threading.CancellationToken token){
        token.ThrowIfCancellationRequested();
        if(!Directory.Exists(path)){if(AcceptsFile(path) && File.Exists(path))yield return path;yield break;}
        FileSystemInfo[] paths;
        try{paths=new DirectoryInfo(path).GetFileSystemInfos();}
        catch(IOException){yield break;}catch(UnauthorizedAccessException){yield break;}
        foreach(var child in paths){
            token.ThrowIfCancellationRequested();
            if((child.Attributes&FileAttributes.ReparsePoint)!=0)continue;
            if(child is DirectoryInfo){
                foreach(string f in Walk(child.FullName,token))yield return f;
            }else if(AcceptsFile(child.Name))yield return child.FullName;
        }
    }
    void DisplayTrack(){
        if(current<0)return;
        var r=rows[current];
        Find<TextBlock>("Song").Text=cardTitle.Text=r.Title;
        Find<TextBlock>("Info").Text=r.Codec+"     /     "+r.Bits+"     /     "+r.Rate+" kHz     /     "+r.Kbps+" kbps";
        Status(cardArtist.Text=r.Artist=="—"?Path.GetFileName(Path.GetDirectoryName(r.FileName)):r.Artist+(r.Album=="—"?"":"   •   "+r.Album)+(r.Year=="—"?"":"   •   "+r.Year)+(r.Number=="—"?"":"   •   Nº "+r.Number));
        main.Caption.Text=compact?r.Title:"WOW PLAYER";
        UpdateTitle();UpdateDiscordPresence();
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













