using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

static class RadioBrowser {
    const string gateway="all.api.radio-browser.info";
    static readonly HttpClient api=new HttpClient(new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false}){
        Timeout=TimeSpan.FromSeconds(6),MaxResponseContentBufferSize=1500000};
    static async Task<string> Fetch(string host,string path,CancellationToken token){
        using(var req=new HttpRequestMessage(HttpMethod.Get,"https://"+host+"/json/"+path)){
            req.Headers.UserAgent.ParseAdd("WOWPlayer/0.2.0 (+https://github.com/gorigamia/wow-player)");
            using(var response=await api.SendAsync(req,token).ConfigureAwait(false)){
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
        }
    }
    static string Field(Dictionary<string,object> obj,string key){
        object value;
        return obj.TryGetValue(key,out value) && value!=null?value.ToString().Trim():"";
    }
    static Dictionary<string,object>[] Rows(string json){
        return new JavaScriptSerializer().Deserialize<Dictionary<string,object>[]>(json);
    }
    public static List<Station> Results(string json){
        var result=new List<Station>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var row in Rows(json)){
            string url=Field(row,"url_resolved");
            if(!Station.Valid(url))url=Field(row,"url");
            if(!Station.Valid(url) || new Uri(url).IsLoopback || !seen.Add(url))continue;
            var uri=new Uri(url);
            int rate;
            result.Add(new Station{Url=uri.AbsoluteUri,Name=Field(row,"name"),Codec=Field(row,"codec"),
                Kbps=Int32.TryParse(Field(row,"bitrate"),out rate) && rate>0?rate.ToString():"",
                Song=String.Join("   •   ",new[]{Field(row,"countrycode"),uri.Host,Field(row,"tags")}.Where(x=>x!=""))});
            if(result.Count>=50)break;
        }
        return result;
    }
    public static async Task<List<Station>> Search(string term,string country,bool genre,CancellationToken token){
        var hosts=new List<string>();
        try{
            foreach(var entry in Rows(await Fetch(gateway,"servers",token).ConfigureAwait(false))){
                var name=Field(entry,"name").ToLowerInvariant();
                if(name.EndsWith(".api.radio-browser.info",StringComparison.Ordinal) &&
                    Uri.CheckHostName(name)==UriHostNameType.Dns)hosts.Add(name);
            }
        }catch(Exception){token.ThrowIfCancellationRequested();}
        var path="stations/search?hidebroken=true&limit=50&order=clickcount&reverse=true";
        if(term!="")path+=(genre?"&tag=":"&name=")+Uri.EscapeDataString(term);
        if(country!="")path+="&countrycode="+Uri.EscapeDataString(country);
        foreach(var host in hosts.Distinct().OrderBy(x=>Guid.NewGuid()).Take(2).Concat(new[]{gateway})){
            try{return Results(await Fetch(host,path,token).ConfigureAwait(false));}
            catch(Exception){token.ThrowIfCancellationRequested();}
        }
        throw new IOException("O diretório não respondeu. Tente novamente ou use + Rádio para colar um link.");
    }
}

partial class Player {
    void BrowseStations(){
        var dialog=new PanelWindow("Radio Browser",510);
        var w=dialog.Win;w.Width=665;w.Owner=main.Win;w.ShowInTaskbar=false;
        w.WindowStartupLocation=WindowStartupLocation.CenterScreen;
        foreach(string key in new[]{"accent","glass","hover","edge","lcd","ink","muted","inkColor","baseColor","windowRadius","buttonRadius"})
            w.Resources[key]=main.Win.Resources[key];
        dialog.Header.MouseLeftButtonDown+=(s,e)=>w.DragMove();
        dialog.Add("\uE8BB","Fechar",w.Close,true);
        var panel=new DockPanel{Margin=new Thickness(6)};
        dialog.Body.Children.Add(panel);
        var hint=new TextBlock{Text="Digite o nome ou gênero. Para filtrar por país, use uma sigla como BR ou PT.",
            Margin=new Thickness(2,3,0,8)};
        DockPanel.SetDock(hint,Dock.Top);panel.Children.Add(hint);
        var line=new DockPanel{Margin=new Thickness(0,0,0,8)};
        DockPanel.SetDock(line,Dock.Top);panel.Children.Add(line);
        var type=new ComboBox{ItemsSource=new[]{"Nome","Gênero"},SelectedIndex=0,Width=94,Margin=new Thickness(0,0,6,0)};
        line.Children.Add(type);
        Func<int,TextBox> input=max=>new TextBox{MaxLength=max,Padding=new Thickness(6,4,6,2),Height=30,
            Background=(Brush)w.Resources["lcd"],Foreground=w.Foreground,BorderBrush=(Brush)w.Resources["edge"]};
        var term=input(90);var country=input(2);
        country.Width=48;country.CharacterCasing=CharacterCasing.Upper;
        var searchButton=new Button{Content="Pesquisar",IsDefault=true,Margin=new Thickness(8,0,0,0)};
        var caption=new TextBlock{Text="País",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,5,0)};
        foreach(var control in new FrameworkElement[]{searchButton,country,caption}){
            DockPanel.SetDock(control,Dock.Right);line.Children.Add(control);
        }
        line.Children.Add(term);
        var footer=new DockPanel{Margin=new Thickness(0,10,0,0)};
        DockPanel.SetDock(footer,Dock.Bottom);panel.Children.Add(footer);
        var info=new TextBlock{Text="Ao pesquisar, os filtros são enviados ao Radio Browser. Escolha uma estação para adicioná-la.",
            TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,Foreground=(Brush)w.Resources["muted"]};
        var results=new ListBox{ItemTemplate=stationList.ItemTemplate,BorderThickness=new Thickness(0),
            HorizontalContentAlignment=HorizontalAlignment.Stretch,Background=(Brush)w.Resources["lcd"],Foreground=w.Foreground};
        ScrollViewer.SetHorizontalScrollBarVisibility(results,ScrollBarVisibility.Disabled);
        panel.Children.Add(results);
        Action<bool> choose=play=>{
            var item=results.SelectedItem as Station;
            if(item==null){info.Text="Escolha uma estação na lista.";return;}
            item.Song="";
            w.Close();
            AddStations(new List<Station>{item},"","",null,play);
        };
        foreach(var button in new[]{EqButton("Adicionar e ouvir","Salvar e conectar",()=>choose(true)),EqButton("Adicionar","Salvar sem tocar",()=>choose(false))}){
            DockPanel.SetDock(button,Dock.Right);footer.Children.Add(button);
        }
        footer.Children.Add(info);
        results.MouseDoubleClick+=(s,e)=>{
            if(ItemsControl.ContainerFromElement(results,e.OriginalSource as DependencyObject) is ListBoxItem)choose(true);
        };
        var cancel=new CancellationTokenSource();
        w.Closed+=(s,e)=>cancel.Cancel();
        w.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)w.Close();};
        searchButton.Click+=async (s,e)=>{
            string text=term.Text.Trim(),code=country.Text.Trim();
            if(code!="" && !System.Text.RegularExpressions.Regex.IsMatch(code,"^[A-Z]{2}$")){
                info.Text="Informe duas letras para o país ou deixe o campo vazio.";return;
            }
            results.ItemsSource=null;line.IsEnabled=false;info.Text="Buscando estações…";
            try{
                var found=await RadioBrowser.Search(text,code,type.SelectedIndex==1,cancel.Token);
                if(cancel.IsCancellationRequested)return;
                results.ItemsSource=found;
                info.Text=found.Count==0?"Nenhuma rádio encontrada. Tente outro filtro.":found.Count+" resultado(s) • dois cliques para adicionar e ouvir";
            }catch(Exception ex){if(!cancel.IsCancellationRequested)info.Text=ex.Message;}
            finally{line.IsEnabled=true;}
        };
        w.Loaded+=(s,e)=>term.Focus();w.ShowDialog();cancel.Dispose();
    }
}
