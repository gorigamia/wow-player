using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

partial class Player {
    CancellationTokenSource importing;
    readonly SemaphoreSlim importQueue=new SemaphoreSlim(1);
    void CancelImport(){if(importing!=null)importing.Cancel();}
    void OpenFolder(){
        using(var d=new System.Windows.Forms.FolderBrowserDialog{Description="Adicionar músicas da pasta e subpastas",ShowNewFolderButton=false})
            if(d.ShowDialog()==System.Windows.Forms.DialogResult.OK)AddPaths(new[]{d.SelectedPath});
    }
    void OpenList(){
        var d=new OpenFileDialog{Multiselect=true,Filter="Playlists locais|*.m3u;*.m3u8"};
        if(d.ShowDialog(main.Win)==true)AddPaths(d.FileNames);
    }
    static void WriteList(string path,IEnumerable<TrackRow> items){
        using(var output=new StreamWriter(path,false,new UTF8Encoding(false))){
            output.WriteLine("#EXTM3U");
            foreach(var item in items){
                var parts=item.Length.Split(':');
                int minutes,seconds;
                int duration=parts.Length==2 && int.TryParse(parts[0],out minutes) && int.TryParse(parts[1],out seconds)?minutes*60+seconds:-1;
                string title=(item.Artist=="—"?"":item.Artist+" - ")+item.Title;
                output.WriteLine("#EXTINF:"+duration+","+title.Replace('\n',' ').Replace('\r',' '));
                output.WriteLine(item.FileName);
            }
        }
    }
    void ExportList(){
        if(list.Items.Count==0){Status("A lista está vazia.");return;}
        var d=new SaveFileDialog{FileName=activeList??(onlyFav?"Favoritas":"Fila"),Filter="Playlist UTF-8|*.m3u8|Playlist M3U|*.m3u"};
        if(d.ShowDialog(main.Win)!=true)return;
        try{WriteList(d.FileName,list.Items.Cast<TrackRow>());}
        catch(Exception ex){MessageBox.Show(main.Win,ex.Message,"Erro ao salvar a playlist");}
    }
    static bool IsPlaylist(string path){
        string ext=Path.GetExtension(path).ToLowerInvariant();
        return ext==".m3u" || ext==".m3u8";
    }
    IEnumerable<string> ReadList(string file){
        string[] lines;
        try{lines=File.ReadAllLines(file,new UTF8Encoding(false,true));}
        catch(DecoderFallbackException){lines=File.ReadAllLines(file,Encoding.GetEncoding(1252));}
        foreach(string line in lines){
            string path=line.Trim().Trim('"');
            if(path.Length==0 || path.StartsWith("#"))continue;
            try{
                Uri uri;
                if(Uri.TryCreate(path,UriKind.Absolute,out uri)){
                    if(!uri.IsFile || uri.IsUnc)continue;
                    path=uri.LocalPath;
                }
                path=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file),path));
                if(path.StartsWith(@"\\") || !extensions.Contains(Path.GetExtension(path)) || !File.Exists(path))continue;
            }catch(ArgumentException){continue;}catch(NotSupportedException){continue;}catch(IOException){continue;}
            yield return path;
        }
    }
    string UniqueTitle(string source){
        string name=Path.GetFileNameWithoutExtension(source),title=name;
        for(int i=2;playlists.ContainsKey(title)||title.Equals("Fila",StringComparison.OrdinalIgnoreCase)||title.Equals("Favoritas",StringComparison.OrdinalIgnoreCase);i++)
            title=name+" ("+i+")";
        return title;
    }

    async void AddPaths(string[] paths,bool play=true){
        if(paths.Length==0)return;
        await importQueue.WaitAsync();
        try{
            if(paths.Length==1 && Station.Playlist(paths[0]) && (stationMode || !IsPlaylist(paths[0]))){
                await ImportStationFile(paths[0]);return;
            }
            foreach(string playlist in paths.Where(IsPlaylist))
                await ImportAsync(new[]{playlist},play,true);
            var music=paths.Where(p=>!IsPlaylist(p)).ToArray();
            if(music.Length>0)await ImportAsync(music,play,true);
        }catch(OperationCanceledException){}
        catch(Exception ex){if(main.Win.IsVisible)MessageBox.Show(main.Win,ex.Message,"Falha na importação");}
        finally{importQueue.Release();}
    }

    async Task ImportAsync(string[] input,bool play,bool show,Action<Window,int> progress=null,bool background=false){
        var source=importing=new CancellationTokenSource();
        var token=source.Token;
        var window=new Window{Width=398,Height=156,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            ShowInTaskbar=false,ShowActivated=false,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Background=(Brush)main.Win.Resources["lcd"],Foreground=(Brush)main.Win.Resources["ink"],Title="Leitura da biblioteca"};
        var box=new StackPanel{Margin=new Thickness(18,13,18,10)};
        var title=new TextBlock{Text="Contando arquivos…",FontSize=16,FontWeight=FontWeights.SemiBold};
        var bar=new ProgressBar{Height=8,IsIndeterminate=true,Foreground=(Brush)main.Win.Resources["accent"],Background=(Brush)main.Win.Resources["hover"],BorderThickness=new Thickness(0),Margin=new Thickness(0,11,0,9)};
        var detail=new TextBlock{Text=Path.GetFileName(input[0]),TextTrimming=TextTrimming.CharacterEllipsis};
        var cancel=new Button{Content="Cancelar",HorizontalAlignment=HorizontalAlignment.Right,Width=90,Height=26,Margin=new Thickness(0,12,0,0)};
        cancel.Style=(Style)main.Win.FindResource(typeof(Button));
        foreach(string key in new[]{"accent","ink","lcd","hover","edge"})window.Resources[key]=main.Win.Resources[key];
        cancel.Background=(Brush)main.Win.Resources["hover"];
        cancel.Click+=(s,e)=>source.Cancel();
        box.Children.Add(title);box.Children.Add(bar);box.Children.Add(detail);box.Children.Add(cancel);
        window.Content=new Border{Child=box,Background=window.Background,BorderBrush=(Brush)main.Win.Resources["edge"],BorderThickness=new Thickness(1)};
        window.MouseLeftButtonDown+=(s,e)=>window.DragMove();
        window.Closing+=(s,e)=>{if(importing==source){source.Cancel();e.Cancel=true;}};
        try {
            if(show){window.Owner=main.Win;window.Show();}
            bool isList=input.Length==1 && IsPlaylist(input[0]);
            var paths=await Task.Run(()=>{
                var results=new List<string>();
                foreach(var path in isList?ReadList(input[0]):input.SelectMany(p=>Walk(p,token))){
                    token.ThrowIfCancellationRequested();results.Add(path);
                }
                return results;
            },token);
            token.ThrowIfCancellationRequested();
            if(paths.Count==0){
                if(isList && File.Exists(input[0]) && new FileInfo(input[0]).Length<=1048576 &&
                    File.ReadLines(input[0]).Any(line=>Station.Valid(line.Trim()))){
                    await ImportStationFile(input[0]);return;
                }
                Status("Nenhum arquivo local compatível encontrado.");return;
            }
            var todo=paths;
            if(isList){
                var existing=new HashSet<string>(files,StringComparer.OrdinalIgnoreCase);
                todo=paths.Where(existing.Add).ToList();
            }
            bool startNew=!background && !isList && (!audio.Loaded || play && input.Length==1 && !Directory.Exists(input[0]));
            bar.IsIndeterminate=false;
            int total=todo.Count;
            if(!isList && !background && (play || !stationMode)){group=null;search.Clear();Tab(false);}
            try{
                for(int pos=0;pos<total;){
                    token.ThrowIfCancellationRequested();
                    title.Text=String.Format("Lendo tags   {0:0}%   ·   {1} de {2}",(int)(pos*100.0/total),pos,total);
                    detail.Text=Path.GetFileName(todo[pos]);
                    var batch=await Task.Run(()=>{
                        var items=new List<TrackRow>();
                        var watch=System.Diagnostics.Stopwatch.StartNew();
                        for(int j=pos;j<total && items.Count<96;j++){
                            token.ThrowIfCancellationRequested();
                            var row=new TrackRow(todo[j]);row.Read(token);items.Add(row);
                            if(watch.ElapsedMilliseconds>=80)break;
                        }
                        return items;
                    },token);
                    token.ThrowIfCancellationRequested();
                    int first=rows.Count;
                    foreach(var row in batch){
                        row.Star=favorites.Contains(row.FileName)?"★":"";
                        files.Add(row.FileName);rows.Add(row);
                    }
                    if(pos==0 && startNew && (play || !radioActive))Start(first,play);
                    pos+=batch.Count;bar.Value=100.0*pos/total;
                    title.Text=String.Format("Lendo tags   {0}%   ·   {1} de {2}",(int)bar.Value,pos,total);
                    if(progress!=null)progress(window,(int)bar.Value);
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    token.ThrowIfCancellationRequested();
                }
            }finally{BuildTree();Filter();}
            if(isList){
                string name=UniqueTitle(input[0]);
                AddPlaylist(name,paths);group=null;search.Clear();Tab(false,name);
                if(list.Items.Count>0)Start(SelectedIndex(),play);
            }
            title.Text="100%   ·   "+paths.Count+" arquivo(s)";
            bar.Value=100;detail.Text=isList?"Playlist carregada":"Leitura concluída";
            cancel.Visibility=Visibility.Collapsed;
            // Finish immediately so opening another file doesn't wait behind this dialog.
            if(show)await Dispatcher.Yield(DispatcherPriority.Background);
        }finally{
            importing=null;
            if(show)window.Close();

            source.Dispose();
        }
    }
}






