using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

partial class Player {
    readonly Dictionary<string,List<string>> playlists=new Dictionary<string,List<string>>(StringComparer.CurrentCultureIgnoreCase);
    readonly Dictionary<string,Button> buttons=new Dictionary<string,Button>(StringComparer.CurrentCultureIgnoreCase);
    readonly StackPanel tabs=new StackPanel{Orientation=Orientation.Horizontal};
    string activeList;
    readonly List<TrackRow> entries=new List<TrackRow>();
    TrackRow playingEntry;
    void BindPlaylist(){
        list.ItemsSource=null;
        entries.Clear();
        if(activeList==null){list.ItemsSource=rows;return;}
        var map=rows.ToLookup(r=>r.FileName,StringComparer.OrdinalIgnoreCase);
        foreach(string path in playlists[activeList]){
            var row=map[path].FirstOrDefault();
            if(row!=null)entries.Add(row.Entry());
        }
        list.ItemsSource=entries;
    }
    TrackRow VisibleRow(int index){
        if(index<0)return null;
        if(activeList==null)return rows[index];
        if(playingEntry!=null && playingEntry.Original==rows[index] && entries.Contains(playingEntry))return playingEntry;
        return entries.FirstOrDefault(x=>x.Original==rows[index]);
    }
    void SetupTabs(DockPanel tools){
        var scroller=new ScrollViewer{Content=tabs,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden};
        scroller.PreviewMouseWheel+=(s,e)=>{scroller.ScrollToHorizontalOffset(scroller.HorizontalOffset-e.Delta);e.Handled=true;};
        tools.Children.Add(scroller);
        var add=new Button{Content="+ Nova",ToolTip="Salvar as faixas visíveis como nova playlist"};
        tabs.Children.Add(add);
        var name=new TextBox{Width=144,Padding=new Thickness(4),MaxLength=32,ToolTip="Nome da playlist • Enter para salvar",Visibility=Visibility.Collapsed};
        tabs.Children.Add(name);
        add.Click+=(s,e)=>{name.Visibility=Visibility.Visible;name.Focus();name.SelectAll();name.BringIntoView();};
        name.LostKeyboardFocus+=(s,e)=>name.Visibility=Visibility.Collapsed;
        name.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Escape){name.Visibility=Visibility.Collapsed;e.Handled=true;return;}
            if(e.Key!=Key.Enter)return;
            e.Handled=true;
            string title=name.Text.Trim();
            if(title=="" || playlists.ContainsKey(title) || String.Equals(title,"Fila",StringComparison.OrdinalIgnoreCase) || String.Equals(title,"Favoritas",StringComparison.OrdinalIgnoreCase)){
                name.SelectAll();return;
            }
            AddPlaylist(title,list.Items.Cast<TrackRow>().Select(r=>r.FileName));
            name.Text="";name.Visibility=Visibility.Collapsed;
            Tab(false,title);
        };
        list.ContextMenu=new ContextMenu();
        list.ContextMenuOpening+=(s,e)=>{
            int i=SelectedIndex();if(i<0){e.Handled=true;return;}
            string path=files[i];
            var menu=list.ContextMenu.Items;menu.Clear();
            var row=rows[i];
            if(row.Subtracks>1){
                var tracks=new MenuItem{Header="Escolher trilha do jogo"};
                for(int j=0;j<row.Subtracks;j++){
                    int index=j;
                    var select=new MenuItem{Header="Trilha "+(index+1),IsChecked=index==row.Subtrack};
                    select.Click+=(a,b)=>{
                        int pos=rows.IndexOf(row);if(pos<0)return;
                        row.Subtrack=index;row.Length="—";Start(pos);scanCache.Store(row);
                    };
                    tracks.Items.Add(select);
                }
                menu.Add(tracks);
            }
            var fav=new MenuItem{Header=favorites.Contains(path)?"Remover das favoritas":"Marcar favorita"};
            fav.Click+=(a,b)=>Favorite();menu.Add(fav);
            foreach(var item in playlists){
                bool remove=item.Value.Contains(path);
                var entry=new MenuItem{Header=(remove?"Remover de ":"Adicionar a ")+item.Key};
                entry.Click+=(a,b)=>{if(remove)item.Value.Remove(path);else item.Value.Add(path);if(activeList==item.Key)BindPlaylist();Filter();};
                menu.Add(entry);
            }
        };
    }
    void AddPlaylist(string title,IEnumerable<string> paths){
        playlists[title]=paths.ToList();
        var button=new Button{Content=title,ToolTip=title};
        buttons[title]=button;tabs.Children.Add(button);
        button.Click+=(s,e)=>Tab(false,title);
    }
    void SaveLists(string path){
        File.WriteAllLines(path,playlists.Select(p=>p.Key+"\t"+String.Join("\t",p.Value)));
    }
    void LoadLists(string path){
        if(!File.Exists(path))return;
        foreach(string line in File.ReadLines(path)){
            var fields=line.Split('\t');
            if(fields[0]!="" && !playlists.ContainsKey(fields[0]))AddPlaylist(fields[0],fields.Skip(1).Where(x=>x!=""));
        }
    }
}


