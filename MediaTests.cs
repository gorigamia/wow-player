using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using ManagedBass;

partial class Player {
    void CheckStationsOnline(){
        prefs.OnlineCovers=false;
        var urls=File.ReadAllLines("station-urls.txt");
        using(var log=new StreamWriter("stations.log")){
            log.AutoFlush=true;
            foreach(string url in urls){
                try{
                    var found=Station.Resolve(new Uri(url),System.Threading.CancellationToken.None).GetAwaiter().GetResult();
                    foreach(var st in found){
                        stations.Add(st);ShowStations();stationList.SelectedItem=st;
                        PlayStation();
                        var watch=System.Diagnostics.Stopwatch.StartNew();
                        while(radioActive && watch.Elapsed.TotalSeconds<21){
                            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
                            if(audio.Live && audio.State==PlaybackState.Playing && audio.Position>.8)break;
                            System.Threading.Thread.Sleep(40);
                        }
                        nextPoll=DateTime.MinValue;PollRadio();
                        bool ok=audio.Live && audio.State==PlaybackState.Playing && audio.Position>.2;
                        log.WriteLine("{0} {1} | {2} | {3} | {4} | {5}",ok?"OK":"FAIL",st.Url,st.Label,st.Quality,st.Detail,radioPipe==null?"BASS":"FFmpeg");
                        if(ok){UpdateSpectrum();Render(main,"web-station-"+stations.Count);}
                        Reset();
                    }
                }catch(Exception e){Reset();log.WriteLine(url+" "+e.GetBaseException().Message);}
            }
        }
    }
    static void Feed(TcpListener listener,byte[] music){
        try{
            using(var client=listener.AcceptTcpClient())
            using(var output=client.GetStream()){
                output.ReadTimeout=3000;output.WriteTimeout=3000;
                var input=new StreamReader(output,Encoding.ASCII);
                while(!String.IsNullOrEmpty(input.ReadLine())){}
                var headers=Encoding.ASCII.GetBytes("HTTP/1.0 200 OK\r\nContent-Type: audio/mpeg\r\nicy-name: WOW FM\r\nicy-metaint: 2048\r\nConnection: close\r\n\r\n");
                output.Write(headers,0,headers.Length);
                var metadata=Encoding.UTF8.GetBytes("StreamTitle='Daft Punk - One More Time';".PadRight(48,'\0'));
                for(int n=0;n<150;n++){
                    output.Write(music,(n%(music.Length/2048))*2048,2048);
                    output.WriteByte(3);output.Write(metadata,0,metadata.Length);
                }
            }
        }catch(IOException){}catch(SocketException){}catch(ObjectDisposedException){}
    }
    static void CatalogTest(){
        string json=coverClient.GetStringAsync(LookupUrl("Daft Punk","One More Time")).GetAwaiter().GetResult();
        var url=MatchCover(json,"Daft Punk","One More Time");
        var image=DownloadCover(url,System.Threading.CancellationToken.None).GetAwaiter().GetResult();
        Check(image!=null && image.IsFrozen,"catalog response");
        File.WriteAllText("catalog.txt","OK • matched title, artist and image");
    }
    void MediaTests(){
        Check(stations.Count==0,"no preset stations");
        var plot=new ScopeView{Channels=2,Count=4096,Gain=4};
        foreach(var key in new[]{"accent","ink"})plot.Resources[key]=main.Win.Resources[key];
        plot.Measure(new Size(1280,540));plot.Arrange(new Rect(0,0,1280,540));
        for(int i=0;i<plot.Count;i++){
            plot.Samples[i*2]=(float)(.3*Math.Sin(i*.046));
            plot.Samples[i*2+1]=(float)(.17*Math.Cos(i*.091));
        }
        for(int i=1;i<styles.Length;i++){
            plot.Mode=i;plot.Span=i%2==0?4096:600;plot.GridLines=i%3!=0;
            Check(plot.Refresh(),"full-size scope "+i);
        }
        plot.Mode=6;plot.Span=1100;plot.GridLines=true;plot.Gain=2;
        Check(plot.Refresh(),"mid side");plot.UpdateLayout();
        var picture=new System.Windows.Media.Imaging.RenderTargetBitmap(1280,540,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        picture.Render(plot);
        var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(picture));
        using(var file=File.Create("mid-side.png"))png.Save(file);
        plot.Clear();
        var found=RadioBrowser.Results(@"[{""name"":""Música"",""url_resolved"":""https://example.org/live"",""codec"":""AAC"",""bitrate"":128},{""url"":""file:///test""},{""url"":""https://example.org/live""}]");
        Check(found.Count==1 && found[0].Kbps=="128" && found[0].Label=="Música","Radio Browser parsing");
        var baseUrl=new Uri("https://example.org/test/list.m3u8");
        var playlist=Station.Parse("#EXTM3U\n#EXTINF:-1,Um\n../stream.mp3\n#EXTINF:-1,Dois\nhttps://example.org/two",baseUrl);
        Check(playlist.Count==2 && playlist[0].Label=="Um" && playlist[0].Url=="https://example.org/stream.mp3","radio M3U8");
        Check(Station.Parse("#EXTM3U\n#EXT-X-TARGETDURATION:6\n1.ts",baseUrl)[0].Url==baseUrl.AbsoluteUri,"HLS");
        Check(Station.Parse("[playlist]\nFile1=http://test.net/r\nTitle1=Radio\nNumberOfEntries=1",baseUrl)[0].Label=="Radio","PLS");
        Check(Station.Parse("https://example.org/direct",baseUrl).Count==1,"plain ASX");
        Check(Station.Parse("<ASX><entry><title>Test</title><ref href='https://test.net/one?a=1&amp;b=2'/></entry></ASX>",baseUrl)[0].Label=="Test","ASX XML");
        Check(Station.Parse("<playlist><trackList><track><location>https://test.net/1</location></track></trackList></playlist>",baseUrl).Count==1,"XSPF");
        var custom=playlist[0];
        custom.Name="Minha rádio";custom.Song="Transitório";
        if(File.Exists("test-art.png"))custom.SetLogo(EncodeLogo("test-art.png"));
        Station.Save(Path.GetFullPath("radio-test.json"),playlist);
        var read=Station.Read("radio-test.json");
        Check(read[0].Label=="Minha rádio" && read[0].Song=="" && (custom.Logo=="" || read[0].Picture!=null),"station persistence");
        stations.Add(read[0]);ShowStations();Render(main,"station-list");Tab(false);
        int calls=0,latest=0;
        var pointer=new PointerFrame<int>(x=>{calls++;latest=x;});
        for(int i=1;i<=500;i++)pointer.Queue(i);
        pointer.Flush();pointer.Flush();
        Check(calls==1 && latest==500,"one update per pointer frame");
        var rect=Resized(new Rect(100,100,800,400),new Vector(40,20),5,100,100);
        Check(rect.Left==140 && rect.Right==900 && rect.Height==380,"resize");
        var previous=Bounds(main.Win);
        Zoom();Check(maximized,"maximize");Zoom();
        Check(Bounds(main.Win)==previous,"restore");
        var ogg=NowPlaying.Parse("","","ARTIST=Ana\nTITLE=Sol\nCOVERARTURL=https://example.org/sol.jpg","");
        Check(ogg.Title=="Sol" && ogg.Artist=="Ana" && ogg.Image.EndsWith(".jpg"),"OGG tags");
        Check(ScopeView.Trigger(new float[]{-.5f,-.4f,.5f,0,0,0,0,0,0},9,1)==2,"trigger");
        Reset();
        Check(audio.Load(Path.GetFullPath("balance.wav"),25)&&audio.Play(),"scope stream");
        System.Threading.Thread.Sleep(160);
        for(int i=1;i<styles.Length;i++){
            SelectScope(i);UpdateSpectrum();
            Check(smallScope.Count>32 && smallScope.Mode==i,"scope");
            if(i==2)Render(main,"stereo");
        }
        SelectScope(0);audio.Clear();
        if(!File.Exists("tone.mp3"))return;
        var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        var music=File.ReadAllBytes("tone.mp3");
        var feed=Task.Run(()=>Feed(listener,music));
        try{
            string url="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port+"/test.mp3";
            int handle=Audio.Connect(url,Bass.CurrentDevice);
            Check(handle!=0,"webcast");
            audio.Adopt(handle,40);
            Check(audio.Play(),"webcast play");
            System.Threading.Thread.Sleep(450);
            var song=audio.RadioTags();
            Check(song.Station=="WOW FM" && song.Artist=="Daft Punk" && song.Title=="One More Time","ICY "+song.Station+" "+song.Label);
            if(File.Exists("../search-test.json")){
                var art=MatchCover(File.ReadAllText("../search-test.json"),song.Artist,song.Title);
                Check(art!=null && art.StartsWith("https://"),"cover match");
                Check(MatchCover(File.ReadAllText("../search-test.json"),"Other",song.Title)==null,"reject wrong artist");
            }
            liveStation=read[0];radioActive=true;stationHost="localhost";prefs.OnlineCovers=false;nextPoll=DateTime.MinValue;
            PrepareLivePanel();
            Find<TextBlock>("Total").Text="LIVE";Find<TextBlock>("WaveHint").Text="";
            PollRadio();Check(radioLabel==song.Label,"radio UI");
            Check(liveStation.Label=="Minha rádio" && liveStation.Codec=="MP3" && liveStation.Song.Contains("Daft Punk"),"station label and tags");
            SelectScope(1);UpdateSpectrum();Render(main,"radio");SelectScope(0);
            Check(RadioCapture.Clean("CON")=="_CON" && RadioCapture.Clean("a/b:c")=="a_b_c","recording names");
            prefs.RecordingFolder=Path.GetFullPath("Gravações teste");
            audio.Volume(0);
            ToggleRecording();
            var session=recording;
            ShowStations();Render(main,"recording");Tab(false);
            System.Threading.Thread.Sleep(800);
            ToggleRecording();
            Check(session.Writer.Wait(8000) && session.Saved!=null && session.Error==null,"FLAC recording "+session.Error);
            Check(Path.GetFileName(Path.GetDirectoryName(session.Saved))==liveStation.Label,"radio folder");
            float[] recorded=null;
            ReadPeaks(session.Saved,System.Threading.CancellationToken.None,p=>recorded=p);
            Check(recorded!=null && System.Linq.Enumerable.Max(recorded)>.01f,"muted capture");
            Reset();feed.Wait(3500);
            feed=Task.Run(()=>Feed(listener,music));
            radioPipe=RadioPipe.Open(url,Bass.CurrentDevice);
            audio.Adopt(radioPipe.Handle,40);
            Check(audio.Play(),"stream fallback");
            bool ready=System.Threading.SpinWait.SpinUntil(()=>audio.State==PlaybackState.Playing && audio.Position>.02,6000);
            Check(ready,"network PCM "+audio.State);
            liveStation=read[0];radioActive=true;
            ToggleRecording();session=recording;System.Threading.Thread.Sleep(800);Reset();
            Check(session.Writer.Wait(8000) && session.Saved!=null && session.Error==null,"close recording with station "+session.Error);
        }finally{Reset();listener.Stop();feed.Wait(3500);}
    }
}



