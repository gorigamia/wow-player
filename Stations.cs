using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using System.ComponentModel;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;

public sealed class Station : INotifyPropertyChanged {
    public string Url="",Name="",Reported="",Codec="",Kbps="",Logo="";
    [ScriptIgnore] public string Song="";
    [ScriptIgnore] public string Label {get{return Name!=""?Name:Reported!=""?Reported:new Uri(Url).Host;}}
    [ScriptIgnore] public string Detail {get{return Song!=""?Song:new Uri(Url).Host;}}
    [ScriptIgnore] public string Quality {get{return (Codec==""?"—":Codec)+(Kbps==""?"":"   "+Kbps+" kbps");}}
    BitmapSource picture;
    [ScriptIgnore] public BitmapSource Picture {
        get{
            if(picture==null && Logo!="")try{
                using(var s=new MemoryStream(Convert.FromBase64String(Logo))){
                    var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.StreamSource=s;b.EndInit();b.Freeze();picture=b;
                }
            }catch(Exception){}
            return picture;
        }
    }
    public void SetLogo(string logo){Logo=logo;picture=null;Changed();}
    public event PropertyChangedEventHandler PropertyChanged;
    public void Changed(){if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs(""));}
    public static bool Valid(string url){
        Uri u;
        return Uri.TryCreate(url,UriKind.Absolute,out u) && (u.Scheme=="http" || u.Scheme=="https") && u.UserInfo=="" && !url.Any(Char.IsControl);
    }
    public static bool Playlist(string path){
        return Regex.IsMatch(path,@"(?i)\.(m3u8?|pls|asx|wax|wvx|xspf)$");
    }
    public static string Text(byte[] data){
        try{return new UTF8Encoding(false,true).GetString(data).TrimStart('\uFEFF');}
        catch(DecoderFallbackException){return Encoding.GetEncoding(1252).GetString(data);}
    }
    public static List<Station> Parse(string input,Uri origin){
        var output=new List<Station>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        Action<string,string> add=(raw,title)=>{
            Uri address;
            string path=raw.Trim().Trim('"','\'');
            if(path=="" || output.Count>=1000)return;
            if(!Uri.TryCreate(path,UriKind.Absolute,out address) && (origin==null || !Uri.TryCreate(origin,path,out address)))return;
            if(!Valid(address.AbsoluteUri) || !seen.Add(address.AbsoluteUri))return;
            output.Add(new Station{Url=address.AbsoluteUri,Reported=title.Trim()});
        };
        if(Regex.IsMatch(input,@"(?im)^\s*#EXT-X-")){
            if(origin==null)throw new InvalidDataException("Para HLS, cole a URL original da lista M3U8.");
            add(origin.AbsoluteUri,"");
            return output;
        }
        if(input.TrimStart().StartsWith("<")){
            foreach(Match entry in Regex.Matches(input,@"(?is)<(?:entry|track)\b[^>]*>(.*?)</(?:entry|track)\s*>")){
                var title=Regex.Match(entry.Value,@"(?is)<title[^>]*>([^<]+)</title>").Groups[1].Value;
                foreach(Match m in Regex.Matches(entry.Value,@"(?is)<ref\s+[^>]*?href\s*=\s*[""']([^""']+)|<location[^>]*>([^<]+)"))
                    add(System.Net.WebUtility.HtmlDecode(m.Groups[1].Value+m.Groups[2].Value),System.Net.WebUtility.HtmlDecode(title));
            }
            if(output.Count==0)foreach(Match m in Regex.Matches(input,@"(?is)<(?:ref|entryref)\s+[^>]*?href\s*=\s*[""']([^""']+)"))
                add(System.Net.WebUtility.HtmlDecode(m.Groups[1].Value),"");
        }else{
            var titles=new Dictionary<string,string>();
            foreach(Match t in Regex.Matches(input,@"(?im)^\s*Title(\d+)\s*=(.*)$"))titles[t.Groups[1].Value]=t.Groups[2].Value.Trim();
            string next="";
            foreach(string raw in input.Split('\n')){
                string line=raw.Trim();
                if(line.StartsWith("#EXTINF",StringComparison.OrdinalIgnoreCase)){
                    int i=line.IndexOf(',');next=i<0?"":line.Substring(i+1);continue;
                }
                if(line=="" || line.StartsWith("#") || line.StartsWith("["))continue;
                var file=Regex.Match(line,@"(?i)^File(\d+)\s*=(.+)$");
                if(file.Success){
                    string title;titles.TryGetValue(file.Groups[1].Value,out title);
                    add(file.Groups[2].Value,title??"");
                }else if(Valid(line) || (origin!=null && !Regex.IsMatch(line,@"^\w+\s*=") && !line.Contains(" ")))add(line,next);
                next="";
            }
        }
        if(output.Count==0)throw new InvalidDataException("A lista não contém transmissões HTTP ou HTTPS.");
        return output;
    }
    static readonly HttpClient client=new HttpClient(new HttpClientHandler{UseCookies=false,MaxAutomaticRedirections=6}){
        Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=1048576};
    public static async Task<List<Station>> Resolve(Uri url,CancellationToken token){
        if(!Playlist(url.AbsolutePath))return new List<Station>{new Station{Url=url.AbsoluteUri}};
        using(var response=await client.GetAsync(url,token).ConfigureAwait(false)){
            response.EnsureSuccessStatusCode();
            var bytes=await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            return Parse(Text(bytes),response.RequestMessage.RequestUri);
        }
    }
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=33554432};}
    public static List<Station> Read(string path){
        if(!File.Exists(path))return new List<Station>();
        return Json().Deserialize<List<Station>>(File.ReadAllText(path)).Where(x=>x!=null && Valid(x.Url)).ToList();
    }
    public static void Save(string path,IEnumerable<Station> stations){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp=path+"."+Guid.NewGuid().ToString("N");
        File.WriteAllText(tmp,Json().Serialize(stations));
        if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
    }
}
