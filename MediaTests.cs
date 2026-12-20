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
        for(int i=1;i<=4;i++){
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
            radioActive=true;stationHost="localhost";prefs.OnlineCovers=false;nextPoll=DateTime.MinValue;
            PrepareLivePanel();
            Find<TextBlock>("Total").Text="LIVE";Find<TextBlock>("WaveHint").Text="";
            PollRadio();Check(radioLabel==song.Label,"radio UI");
            SelectScope(1);UpdateSpectrum();Render(main,"radio");SelectScope(0);
            Reset();feed.Wait(3500);
            feed=Task.Run(()=>Feed(listener,music));
            radioPipe=RadioPipe.Open(url,Bass.CurrentDevice);
            audio.Adopt(radioPipe.Handle,40);
            Check(audio.Play(),"stream fallback");
            bool ready=System.Threading.SpinWait.SpinUntil(()=>audio.State==PlaybackState.Playing && audio.Position>.02,6000);
            Check(ready,"network PCM "+audio.State);
        }finally{Reset();listener.Stop();feed.Wait(3500);}
    }
}



