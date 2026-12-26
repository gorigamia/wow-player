using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

sealed class LibraryScanCache {
    sealed class Entry {
        public long Length,Modified;
        public string[] Values;
    }
    readonly string file;
    readonly object gate=new object();
    readonly Dictionary<string,Entry> entries=new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
    static readonly Encoding Utf8=new UTF8Encoding(false);

    public LibraryScanCache(string path){file=path;Load();}
    static string Encode(string value){return Convert.ToBase64String(Utf8.GetBytes(value??""));}
    static string Decode(string value){return Utf8.GetString(Convert.FromBase64String(value));}

    void Load(){
        try{
            foreach(string line in File.ReadLines(file,Utf8)){
                var parts=line.Split('\t');
                long length,modified;
                if(parts.Length!=17 || !Int64.TryParse(parts[1],out length) || !Int64.TryParse(parts[2],out modified))continue;
                try{
                    string path=Decode(parts[0]);
                    var values=parts.Skip(3).Select(Decode).ToArray();
                    lock(gate)entries[path]=new Entry{Length=length,Modified=modified,Values=values};
                }catch(FormatException){}catch(ArgumentException){}
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public bool TryRead(TrackRow row,CancellationToken token){
        token.ThrowIfCancellationRequested();
        Entry entry;
        lock(gate)if(!entries.TryGetValue(row.FileName,out entry))return false;
        try{
            var info=new FileInfo(row.FileName);
            if(!info.Exists || info.Length!=entry.Length || info.LastWriteTimeUtc.Ticks!=entry.Modified || entry.Values.Length!=14)return false;
            row.Title=entry.Values[0];row.Artist=entry.Values[1];row.Album=entry.Values[2];row.Year=entry.Values[3];
            row.Number=entry.Values[4];row.Codec=entry.Values[5];row.Bits=entry.Values[6];row.Rate=entry.Values[7];
            row.Kbps=entry.Values[8];row.Gain=entry.Values[9];row.Length=entry.Values[10];
            row.Db=Double.Parse(entry.Values[11],System.Globalization.CultureInfo.InvariantCulture);
            row.Subtracks=Int32.Parse(entry.Values[12],System.Globalization.CultureInfo.InvariantCulture);
            row.Subtrack=Int32.Parse(entry.Values[13],System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        catch(FormatException){return false;}catch(OverflowException){return false;}
    }
    public void Store(TrackRow row){
        try{
            var info=new FileInfo(row.FileName);
            if(!info.Exists)return;
            var entry=new Entry{
                Length=info.Length,Modified=info.LastWriteTimeUtc.Ticks,
                Values=new[]{row.Title,row.Artist,row.Album,row.Year,row.Number,row.Codec,row.Bits,row.Rate,row.Kbps,row.Gain,row.Length,
                    row.Db.ToString("R",System.Globalization.CultureInfo.InvariantCulture),row.Subtracks.ToString(System.Globalization.CultureInfo.InvariantCulture),row.Subtrack.ToString(System.Globalization.CultureInfo.InvariantCulture)}
            };
            lock(gate)entries[row.FileName]=entry;
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public void Save(){
        KeyValuePair<string,Entry>[] snapshot;
        lock(gate)snapshot=entries.ToArray();
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string tmp=file+"."+Guid.NewGuid().ToString("N");
            using(var output=new StreamWriter(tmp,false,Utf8)){
                foreach(var pair in snapshot){
                    output.Write(Encode(pair.Key));output.Write('\t');output.Write(pair.Value.Length);output.Write('\t');output.Write(pair.Value.Modified);
                    foreach(string value in pair.Value.Values){output.Write('\t');output.Write(Encode(value));}
                    output.WriteLine();
                }
            }
            if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
