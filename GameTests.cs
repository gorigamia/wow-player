using System;
using System.IO;
using System.Text;
using System.IO.Compression;
using System.Threading;
using System.Collections.Generic;
using ManagedBass;

partial class Player {
    static void Put(byte[] dest,int offset,byte[] value){Array.Copy(value,0,dest,offset,value.Length);}
    static void PutString(byte[] dest,int offset,string value){Put(dest,offset,Encoding.ASCII.GetBytes(value));}
    static void GameFixtures(){
        // GM piano note, then note off after two quarter notes.
        File.WriteAllBytes("dos.mid",new byte[]{
            77,84,104,100,0,0,0,6,0,0,0,1,0,96,77,84,114,107,0,0,0,16,
            0,192,0,0,144,60,100,129,64,128,60,0,0,255,47,0});
        // Single ProTracker instrument with a looping sine wave.
        byte[] mod=new byte[1084+1024+64];
        PutString(mod,0,"WOW Amiga");
        mod[43]=32;mod[45]=56;mod[49]=32;mod[950]=1;
        PutString(mod,1080,"M.K.");
        Put(mod,1084,new byte[]{1,172,16,0});
        Put(mod,1084+16*10,new byte[]{0,0,13,0});
        for(int i=0;i<64;i++)mod[2108+i]=unchecked((byte)(int)(110*Math.Sin(i*Math.PI/32)));
        File.WriteAllBytes("amiga.mod",mod);
        // Mega Drive PSG tone with one second of waits.
        var vgm=new byte[64+11];
        PutString(vgm,0,"Vgm ");
        Put(vgm,4,BitConverter.GetBytes(vgm.Length-4));
        Put(vgm,8,BitConverter.GetBytes(0x150));
        Put(vgm,12,BitConverter.GetBytes(3579545));
        Put(vgm,0x18,BitConverter.GetBytes(44100));
        Put(vgm,0x2c,BitConverter.GetBytes(7670454));
        vgm[0x34]=12;
        Put(vgm,64,new byte[]{80,0x8e,80,0x0f,80,0x90,0x61,0x44,0xac,0x66,0});
        File.WriteAllBytes("mega.vgm",vgm);
        using(var gz=new GZipStream(File.Create("mega.vgz"),CompressionMode.Compress))gz.Write(vgm,0,vgm.Length);
        // Minimal SPC700 program. Configure the DSP and loop a BRR waveform.
        byte[] spc=new byte[0x10200];
        PutString(spc,0,"SNES-SPC700 Sound File Data v0.30");
        Put(spc,0x21,new byte[]{26,26,26,30,0,2,0,0,0,0,0xef});
        PutString(spc,0x2e,"WOW 16-bit");PutString(spc,0x4e,"Console");
        PutString(spc,0xa9,"00200000");
        Put(spc,0x500,new byte[]{0,5,0,5});
        Put(spc,0x600,new byte[]{0xb3,0x13,0x57,0x75,0x31,0xfd,0xb9,0x9b,0xdf});
        int pc=0x300;
        foreach(int reg in new[]{0x6c20,0x5d04,0x0c7f,0x1c7f,0x007f,0x017f,0x0200,0x0304,0x0400,0x0500,0x077f,0x5c00,0x4c01}){
            Put(spc,pc,new byte[]{0x8f,(byte)(reg>>8),0xf2,0x8f,(byte)reg,0xf3});pc+=6;
        }
        Put(spc,pc,new byte[]{0x2f,0xfe});
        File.WriteAllBytes("snes.spc",spc);
    }
    void GameTests(){
        GameFixtures();
        Check(AcceptsFile("mod.intro") && AcceptsFile("track.SPC") && AcceptsFile("music.vgz"),"game filters");
        using(var log=new StreamWriter("games.log")){
            log.AutoFlush=true;
            foreach(string file in new[]{"dos.mid","amiga.mod","mega.vgm","mega.vgz","snes.spc"}){
                string path=Path.GetFullPath(file);
                Check(AcceptsFile(path),"import "+file);
                var row=new TrackRow(path);
                row.Read(CancellationToken.None);
                if(file=="snes.spc")Check(row.Codec=="SPC" && row.Album=="Console" && row.Title=="WOW 16-bit","SPC tags");
                if(file=="amiga.mod")Check(row.Codec=="MOD" && row.Title=="WOW Amiga","ProTracker tags");
                string wav=null;
                try{
                    if(!audio.Load(path,30)){
                        wav=Decoder.ConvertFile(path,CancellationToken.None);
                        Check(audio.Load(wav,30),"game decoder "+file);
                    }
                    Check(audio.Play(),"game playback "+file);
                    Thread.Sleep(230);
                    var data=new float[4096];
                    int count=audio.Capture(data,1024);
                    double peak=0;
                    foreach(float value in data)peak=Math.Max(peak,Math.Abs(value));
                    log.WriteLine("{0} {1} s, peak {2}, {3}",file,audio.Duration,peak,wav==null?"native":"converted");
                    Check(count>0 && peak>.0001,"silent game "+file);
                }finally{audio.Clear();Decoder.Delete(wav);}
            }
        }
        string spc=Path.GetFullPath("snes.spc");
        Import(new[]{spc},false);
        var timeout=System.Diagnostics.Stopwatch.StartNew();
        while(decoding!=null && timeout.ElapsedMilliseconds<5000){
            main.Win.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            Thread.Sleep(10);
        }
        Check(audio.Loaded && rows[current].FileName==spc && Seek.IsEnabled,"SPC preview and seek");
        worker.Wait();
        main.Win.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
        Check(lastPeaks!=null,"SPC waveform");
        Render(main,"game-spc");
        Reset();
    }
}
