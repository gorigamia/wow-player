using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows.Threading;

partial class Player {
    readonly List<FileSystemWatcher> watchers=new List<FileSystemWatcher>();
    readonly HashSet<string> changes=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly DispatcherTimer watchDelay=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(2)};
    readonly DispatcherTimer audit=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMinutes(10)};
    CancellationTokenSource watchSession;
    bool rescan,scheduled;

    void StopWatchers(){
        watchDelay.Stop();audit.Stop();
        if(watchSession!=null){watchSession.Cancel();watchSession.Dispose();watchSession=null;}
        foreach(var watcher in watchers)watcher.Dispose();
        watchers.Clear();
        lock(changes){changes.Clear();scheduled=rescan=false;}
    }
    void ConfigureWatchers(){
        StopWatchers();
        if(prefs.Folders=="")return;
        watchSession=new CancellationTokenSource();
        var token=watchSession.Token;
        foreach(string path in prefs.Folders.Split('|').Distinct(StringComparer.OrdinalIgnoreCase)){
            try{
                var watcher=new FileSystemWatcher(path){IncludeSubdirectories=true,
                    NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName};
                watchers.Add(watcher);
                watcher.Created+=(s,e)=>QueueChange(e.FullPath,token);
                watcher.Renamed+=(s,e)=>QueueChange(e.FullPath,token);
                watcher.Error+=(s,e)=>QueueChange(null,token);
                watcher.EnableRaisingEvents=true;
            }catch(Exception ex){Status("Monitoramento periódico • "+ex.Message);}
        }
        // Reconcile missed OS notifications and unavailable drives occasionally.
        audit.Start();
    }
    void QueueChange(string path,CancellationToken token){
        lock(changes){
            if(token.IsCancellationRequested)return;
            if(path==null || changes.Count>=2048){changes.Clear();rescan=true;}
            else if(!rescan)changes.Add(path);
            if(scheduled)return;
            scheduled=true;
        }
        main.Win.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
            if(!token.IsCancellationRequested)watchDelay.Start();
        }));
    }
    void FlushChanges(){
        string[] paths;
        lock(changes){
            paths=rescan?prefs.Folders.Split('|'):changes.ToArray();
            scheduled=rescan=false;changes.Clear();
        }
        if(paths.Length!=0)ReadChanges(paths);
    }
    void ScanWatched(){
        if(watchSession!=null)ReadChanges(prefs.Folders.Split('|'));
    }
    async void ReadChanges(string[] paths){
        if(watchSession==null || !main.Win.IsVisible)return;
        var token=watchSession.Token;
        if(!importQueue.Wait(0)){QueueChange(null,token);return;}
        try{
            var known=new HashSet<string>(files,StringComparer.OrdinalIgnoreCase);
            var found=await Task.Run(()=>paths.Where(p=>{
                try{return (File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;}
                catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
            }).SelectMany(p=>Walk(p,token)).Where(known.Add).ToArray(),token);
            if(found.Length>0 && !token.IsCancellationRequested && main.Win.IsVisible)
                await ImportAsync(found,false,false,null,true);
        }catch(OperationCanceledException){}
        catch(Exception ex){Status("Monitoramento interrompido • "+ex.Message);}
        finally{importQueue.Release();}
    }
}
