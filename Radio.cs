using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using ManagedBass;

class NowPlaying {
    public string Station,Artist,Title,Image;
    public byte[] Embedded;
    public string Label {get{return String.IsNullOrWhiteSpace(Artist)?Title:Artist+" — "+Title;}}
    public static NowPlaying Parse(string headers,string meta,string tags,string segment){
        var song=new NowPlaying();
        foreach(string line in headers.Split('\n')){
            if(line.StartsWith("icy-name:",StringComparison.OrdinalIgnoreCase))song.Station=line.Substring(9).Trim();
        }
        string candidate=null;
        foreach(Match m in Regex.Matches(meta,@"(?i)(StreamTitle|StreamUrl|artwork|cover|image)='(.*?)'(?:;|$)")){
            string key=m.Groups[1].Value.ToLowerInvariant(),value=m.Groups[2].Value.Trim();
            if(key=="streamtitle")candidate=value;
            else if(key!="streamurl" || Regex.IsMatch(value,@"(?i)\.(jpg|jpeg|png|webp)(\?|$)"))song.Image=value;
        }
        foreach(string line in tags.Split('\n')){
            int split=line.IndexOf('=');if(split<=0)continue;
            string value=line.Substring(split+1).Trim();
            switch(line.Substring(0,split).ToUpperInvariant()){
                case "ARTIST":case "AUTHOR":song.Artist=value;break;
                case "TITLE":song.Title=value;break;
                case "COVERARTURL":case "ARTWORK":case "IMAGE":case "COVER":song.Image=value;break;
                case "METADATA_BLOCK_PICTURE":
                    try{if(value.Length<3000000)song.Embedded=new TagLib.Flac.Picture(new TagLib.ByteVector(Convert.FromBase64String(value))).Data.Data;}catch(Exception){}
                    break;
                case "ORGANIZATION":if(String.IsNullOrEmpty(song.Station))song.Station=value;break;
            }
        }
        if(string.IsNullOrEmpty(candidate) && segment.Contains(","))candidate=segment.Substring(segment.IndexOf(',')+1).Trim();
        if(!String.IsNullOrWhiteSpace(candidate)){
            var pair=new Regex(@"\s+[-–—]\s+").Split(candidate,2);
            if(pair.Length==2){song.Artist=pair[0];song.Title=pair[1];}
            else song.Title=candidate;
        }
        return song;
    }
}
partial class Audio {
    public bool Live {get;private set;}
    public static int Connect(string url,int device){
        Bass.CurrentDevice=device;
        Bass.NetTimeOut=7000;Bass.NetReadTimeOut=10000;Bass.NetPlaylist=1;
        return Bass.CreateStream(url,0,BassFlags.Float|BassFlags.StreamDownloadBlocks,null,IntPtr.Zero);
    }
    public void Adopt(int stream,double volume){
        Clear();id3=null;streamTag=null;module=false;pitched=false;channel=stream;Live=true;
        InitializeChannel(volume);Duration=0;Effects(0,volume);
    }
    string Tags(TagType type,bool many){
        IntPtr data=Bass.ChannelGetTags(channel,type);
        if(data==IntPtr.Zero)return "";
        var text=new StringBuilder();
        for(int offset=0;offset<65536;){
            int start=offset;
            while(offset<65536 && Marshal.ReadByte(data,offset)!=0)offset++;
            if(start==offset || offset>=65536)break;
            byte[] bytes=new byte[offset-start];
            Marshal.Copy(IntPtr.Add(data,start),bytes,0,bytes.Length);
            string s;
            try{s=new UTF8Encoding(false,true).GetString(bytes);}
            catch(DecoderFallbackException){s=Encoding.GetEncoding(1252).GetString(bytes);}
            if(text.Length!=0)text.Append('\n');
            text.Append(s);
            if(!many)break;
            offset++;
        }
        return text.ToString();
    }
    byte[] id3;
    TagLib.Id3v2.Tag streamTag;
    public NowPlaying RadioTags(){
        var song=NowPlaying.Parse(Tags(TagType.ICY,true)+"\n"+Tags(TagType.HTTP,true),
            Tags(TagType.META,false),Tags(TagType.OGG,true)+"\n"+Tags(TagType.WmaMeta,true),Tags(TagType.HlsExtInf,false));
        if(String.IsNullOrEmpty(song.Title)){
            IntPtr ptr=Bass.ChannelGetTags(channel,TagType.ID3v2);
            if(ptr!=IntPtr.Zero)try{
                int size=0;
                for(int i=6;i<10;i++)size=(size<<7)|(Marshal.ReadByte(ptr,i)&127);
                if(size>0 && size<3000000){
                    var data=new byte[size+10];Marshal.Copy(ptr,data,0,data.Length);
                    if(id3==null || !id3.SequenceEqual(data)){
                        id3=data;streamTag=new TagLib.Id3v2.Tag(new TagLib.ByteVector(data));
                    }
                    song.Title=streamTag.Title;song.Artist=streamTag.FirstPerformer;
                    var picture=streamTag.Pictures.FirstOrDefault();
                    if(picture!=null)song.Embedded=picture.Data.Data;
                }
            }catch(Exception){}
        }
        return song;
    }
    public void RadioQuality(Station st,RadioPipe pipe){
        if(pipe!=null){
            st.Codec=pipe.Codec;st.Kbps=pipe.Kbps;
            return;
        }
        string headers=Tags(TagType.HTTP,true)+"\n"+Tags(TagType.ICY,true);
        string kind=Bass.ChannelGetInfo(channel).ChannelType.ToString();
        string mime=Regex.Match(headers,@"(?im)^content-type:\s*audio/([\w.+-]+)").Groups[1].Value.ToLowerInvariant();
        if(mime=="aacp" || mime=="x-aacp")kind="AAC+";
        else if(kind=="MF" || kind=="Stream" || kind=="Unknown"){
            kind=mime=="mpeg"?"MP3":mime.ToUpperInvariant();
        }
        st.Codec=kind;
        double rate=Bass.ChannelGetAttribute(channel,ChannelAttribute.Bitrate);
        string br=Regex.Match(headers,@"(?im)^icy-br:\s*(\d+)").Groups[1].Value;
        st.Kbps=br!="" && br!="0"?br:rate>0?Math.Round(rate).ToString():"";
    }
}
partial class Player {
    RadioPipe radioPipe;
    bool radioActive;
    Task radioWorker=Task.FromResult(0);
    int radioVersion;
    string stationHost,radioLabel,radioImage;
    DateTime nextPoll;
    CancellationTokenSource artSearch;
    readonly System.Windows.Threading.DispatcherTimer connectTimer=new System.Windows.Threading.DispatcherTimer{
        Interval=TimeSpan.FromSeconds(22)};
    void ConnectionTimeout(object sender,EventArgs args){
        connectTimer.Stop();
        if(!radioActive || audio.Live)return;
        var st=liveStation;
        Reset();
        st.Song="Tempo esgotado • clique em Ouvir para tentar de novo";st.Changed();
        Status("Conexão demorou demais. Verifique a rede ou tente outra estação.");
    }
    void StopRadio(){
        EndRecording();
        recordButton.IsEnabled=false;
        connectTimer.Stop();
        radioVersion++;
        if(liveStation!=null){liveStation.Song="";liveStation.Changed();liveStation=null;}
        if(radioPipe!=null){radioPipe.Dispose();radioPipe=null;}
        radioActive=false;radioLabel=radioImage=null;
        wave.Cursor=Cursors.Hand;
        UpdateScope();
        if(artSearch!=null){artSearch.Cancel();artSearch=null;}
        Find<Button>("Play").ToolTip="Reproduzir ou pausar";
        smallPlay.ToolTip="Reproduzir ou pausar";
    }
    void PrepareLivePanel(){
        Find<TextBlock>("WaveHint").Text="";
        Find<Button>("Play").Content=smallPlay.Content="\uE71A";
        Find<Button>("Play").ToolTip=smallPlay.ToolTip="Desconectar rádio";
        wave.Cursor=Cursors.Arrow;
        UpdateScope();
    }
    void StartRadio(Uri uri,Station selected){
        Reset();
        if(!audio.Ready){Status("Saída de áudio indisponível.");return;}
        liveStation=selected;
        radioActive=true;stationHost=uri.Host;
        selected.Song="Conectando…";selected.Changed();
        ShowCover(selected.Picture);
        Find<TextBlock>("Info").Text="RÁDIO WEB";
        Find<TextBlock>("Song").Text=selected.Label;
        PrepareLivePanel();
        Status("Conectando…");
        connectTimer.Start();
        int version=radioVersion,device=Bass.CurrentDevice;
        bool usePipe=prefs.FFmpeg && File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ffmpeg.exe"));
        var connect=Task.Run(()=>{
            if(version!=Volatile.Read(ref radioVersion))return;
            int handle=0;RadioPipe pipe=null;
            if(usePipe){
                try{
                    pipe=RadioPipe.Open(uri.AbsoluteUri,device);
                    var watch=System.Diagnostics.Stopwatch.StartNew();
                    while(!pipe.Ready && !pipe.Pump.IsCompleted && watch.ElapsedMilliseconds<13500 &&
                        version==Volatile.Read(ref radioVersion))Thread.Sleep(25);
                    if(pipe.Ready)handle=pipe.Handle;
                    else{pipe.Dispose();Bass.StreamFree(pipe.Handle);pipe=null;}
                }catch(Exception){if(pipe!=null){pipe.Dispose();Bass.StreamFree(pipe.Handle);pipe=null;}}
            }
            if(handle==0 && version==Volatile.Read(ref radioVersion))
                try{handle=Audio.Connect(uri.AbsoluteUri,device);}catch(Exception){}
            if(version!=Volatile.Read(ref radioVersion)){
                if(pipe!=null)pipe.Dispose();
                if(handle!=0)Bass.StreamFree(handle);return;
            }
            main.Win.Dispatcher.BeginInvoke(new Action(()=>{
                if(version!=radioVersion){if(pipe!=null)pipe.Dispose();if(handle!=0)Bass.StreamFree(handle);return;}
                connectTimer.Stop();
                if(handle==0){
                    Reset();selected.Song="Falha na conexão • tente novamente";selected.Changed();
                    Status("Falha na conexão. Confira o link direto e o formato.");return;
                }
                radioPipe=pipe;
                audio.Adopt(handle,Volume.Value);
                if(!audio.Play()){Reset();Status("Não foi possível tocar esta rádio.");return;}
                RecordingState();
                Find<TextBlock>("Total").Text="LIVE";
                nextPoll=DateTime.MinValue;timer.Start();RefreshCadence();PollRadio();
            }));
        });
        radioWorker=radioWorker.IsCompleted?connect:Task.WhenAll(radioWorker,connect);
    }
    void PollRadio(){
        if(!audio.Live || DateTime.UtcNow<nextPoll)return;
        nextPoll=DateTime.UtcNow.AddSeconds(1);
        if(recording!=null)RecordingState();
        if(audio.State==PlaybackState.Stopped || (radioPipe!=null && radioPipe.Pump.IsCompleted && audio.State==PlaybackState.Stalled)){Reset();Status("Transmissão encerrada. Ctrl+L para reconectar.");return;}
        Find<TextBlock>("Elapsed").Text=Clock(audio.Position);
        var song=radioPipe==null?audio.RadioTags():NowPlaying.Parse("icy-name:"+radioPipe.StationName,radioPipe.Meta,"","");
        var selected=liveStation??new Station{Url="http://localhost/",Reported=stationHost};
        var oldQuality=selected.Quality;
        var oldName=selected.Label;
        audio.RadioQuality(selected,radioPipe);
        if(!String.IsNullOrWhiteSpace(song.Station))selected.Reported=song.Station;
        string station=selected.Label;
        string label=String.IsNullOrWhiteSpace(song.Title)?station:song.Label;
        string detail=audio.State==PlaybackState.Stalled?"Carregando…":"● Ao vivo"+(label==station?"":"   "+label);
        if(detail!=selected.Song || oldQuality!=selected.Quality || oldName!=station){
            selected.Song=detail;selected.Changed();
        }
        string rate=radioPipe==null?(audio.SampleRate/1000.0).ToString("0.##")+" kHz":radioPipe.Rate;
        Find<TextBlock>("Info").Text="AO VIVO   /   "+selected.Quality+(rate==""?"":"   /   "+rate);
        if(radioLabel==label && radioImage==song.Image && oldName==station)return;
        radioLabel=label;radioImage=song.Image;
        UpdateDiscordPresence();
        cardTitle.Text=Find<TextBlock>("Song").Text=String.IsNullOrWhiteSpace(song.Title)?station:song.Title;
        cardArtist.Text=String.IsNullOrWhiteSpace(song.Artist)?station:song.Artist+"   •   "+station;
        Status(cardArtist.Text);
        main.Win.Title=label+" • WOW Player";main.Caption.Text=compact?label:"WOW PLAYER";
        if(visualTitle!=null)visualTitle.Text=label;
        ShowCover(selected.Picture);FetchArtwork(song);
    }
    static readonly HttpClient coverClient=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){Timeout=TimeSpan.FromSeconds(8),MaxResponseContentBufferSize=3000000};
    DateTime lastLookup;
    static string LookupUrl(string artist,string title){
        return "https://itunes.apple.com/search?term="+Uri.EscapeDataString(artist+" "+title)+"&entity=song&limit=5";
    }
    static string MatchCover(string json,string artist,string title){
        var serializer=new System.Web.Script.Serialization.JavaScriptSerializer();
        var obj=serializer.Deserialize<Dictionary<string,object>>(json);
        Func<string,string> normalize=s=>Regex.Replace(s.ToLowerInvariant(),@"[^\p{L}\p{N}]","");
        foreach(Dictionary<string,object> entry in (System.Collections.IEnumerable)obj["results"]){
            if(!entry.ContainsKey("artworkUrl100") || !entry.ContainsKey("artistName") || !entry.ContainsKey("trackName"))continue;
            if(normalize((string)entry["artistName"])!=normalize(artist) || normalize((string)entry["trackName"])!=normalize(title))continue;
            return ((string)entry["artworkUrl100"]).Replace("/100x100bb.","/300x300bb.");
        }
        return null;
    }
    static async Task<BitmapSource> DownloadCover(string address,CancellationToken token){
        Uri url;
        if(!Uri.TryCreate(address,UriKind.Absolute,out url)||url.Scheme!="https"||url.IsLoopback||url.UserInfo!=""||url.HostNameType!=UriHostNameType.Dns||!url.Host.Contains("."))return null;
        using(var response=await coverClient.GetAsync(url,token).ConfigureAwait(false)){
            if(!response.IsSuccessStatusCode || response.Content.Headers.ContentType==null || !response.Content.Headers.ContentType.MediaType.StartsWith("image/"))return null;
            byte[] data=await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            using(var stream=new MemoryStream(data))return Decode(stream);
        }
    }
    async void FetchArtwork(NowPlaying song){
        if(artSearch!=null)artSearch.Cancel();
        var job=artSearch=new CancellationTokenSource();
        int version=artVersion;
        try{
            BitmapSource art=null;
            if(song.Embedded!=null)try{using(var input=new MemoryStream(song.Embedded))art=Decode(input);}catch(Exception){}
            if(art==null)try{art=await DownloadCover(song.Image,job.Token);}catch(Exception){}
            if(job.IsCancellationRequested)return;
            if(art==null && prefs.OnlineCovers && !String.IsNullOrWhiteSpace(song.Artist) && !String.IsNullOrWhiteSpace(song.Title)
                && song.Label.Length<=240 && DateTime.UtcNow-lastLookup>TimeSpan.FromSeconds(4)){
                lastLookup=DateTime.UtcNow;
                using(var response=await coverClient.GetAsync(LookupUrl(song.Artist,song.Title),job.Token)){
                    var json=await response.Content.ReadAsStringAsync();
                    art=await DownloadCover(MatchCover(json,song.Artist,song.Title),job.Token);
                }
            }
            if(!job.IsCancellationRequested && version==artVersion && art!=null)ShowCover(art);
        }catch(Exception){/* A missing image must never interrupt playback. */}
        finally{if(artSearch==job)artSearch=null;job.Dispose();}
    }
}



