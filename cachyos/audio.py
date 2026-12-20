import json, subprocess as sp, threading, queue, re, math, sys
from pathlib import Path
from urllib.parse import urljoin, urlparse, urlencode
from urllib.request import urlopen
import numpy as np
from PyQt6.QtCore import QObject, pyqtSignal, QTimer
from PyQt6.QtMultimedia import QAudioFormat, QAudioSink, QMediaDevices
try:
    from PyQt6.QtMultimedia import QtAudio
except ImportError:
    from PyQt6.QtMultimedia import QAudio as QtAudio

RATE = 48000
def tool(name):
    if sys.platform == 'darwin' and getattr(sys, 'frozen', False):
        return str(Path(sys.executable).parent / name)
    return name

BANDS = [31,63,125,250,500,1000,2000,4000,8000,16000]
PROFILES = json.loads(Path(__file__).with_name('profiles.json').read_text())
EXT = set('flac wav wave mp3 m4a mp4 aac alac opus ogg oga vorbis wma oma aa3 at3 atrac aif aiff ape wv mpc ac3 dts webm mka caf tak tta dsf dff amr mod xm it s3m'.split())

def live(src):
    return src.lower().startswith(('http://','https://'))

def probe(src):
    item = dict(src=src, title=Path(src).stem, seconds=0)
    if live(src):
        return dict(item, title=urlparse(src).hostname, codec='RÁDIO')
    try:
        data = json.loads(sp.check_output([tool('ffprobe'),'-v','error','-protocol_whitelist','file',
            '-select_streams','a:0','-show_streams','-show_format','-of','json',src],
            stderr=sp.DEVNULL,timeout=10))
        f, a = data['format'], data['streams'][0]
        tags = {k.lower():v for d in (a,f) for k,v in d.get('tags',{}).items()}
        bits = int(a.get('bits_per_raw_sample') or a.get('bits_per_sample') or 0)
        item.update(title=tags.get('title') or item['title'], artist=tags.get('artist',''),
            album=tags.get('album',''), year=tags.get('date',tags.get('year',''))[:4],
            track=tags.get('track','').split('/')[0], seconds=float(f.get('duration',0)),
            codec=a['codec_name'].upper(), rate='%g kHz'%(int(a['sample_rate'])/1000),
            bits=str(bits)+' bit' if bits else '', kbps=str(int(f.get('bit_rate',0))//1000),
            gain=tags.get('replaygain_track_gain',''))
    except (ValueError,KeyError,IndexError,sp.SubprocessError):
        item['codec']='?'
    return item

def expand(paths, stop):
    for src in paths:
        if stop.is_set(): return
        if live(src):
            yield src
            continue
        p=Path(src).absolute()
        if p.is_dir():
            yield from expand((str(x) for x in p.rglob('*') if x.suffix.lower()[1:] in EXT and x.is_file()),stop)
        elif p.suffix.lower() in ('.m3u','.m3u8','.pls') and p.is_file():
            for s in p.read_text(encoding='utf-8-sig',errors='replace').splitlines():
                if p.suffix.lower()=='.pls':
                    if not re.match(r'(?i)^file\d+=',s): continue
                    s=s.partition('=')[2]
                s=s.strip()
                if not s or s.startswith('#'): continue
                if live(s): yield s
                elif (p.parent/s).is_file(): yield str((p.parent/s).resolve())
        elif p.is_file():
            yield str(p)

def station(src):
    if urlparse(src).path.lower().endswith(('.m3u','.m3u8','.pls')):
        with urlopen(src,timeout=6) as response:
            data=response.read(262144).decode('utf-8-sig','replace')
            if '#EXT-X-' in data: return src
            for s in data.splitlines():
                s=re.sub(r'(?i)^file\d+=','',s.strip())
                if s and not s.startswith(('#','[')) and (live(s) or '=' not in s):
                    url=urljoin(response.url,s)
                    if live(url): return url
    return src

def artwork(title):
    if ' - ' not in title: return
    artist,song=title.split(' - ',1)
    url='https://itunes.apple.com/search?'+urlencode(dict(entity='song',term=title,limit=8))
    norm=lambda s: re.sub(r'\W','',s.casefold())
    with urlopen(url,timeout=5) as r:
        for t in json.loads(r.read(500000))['results']:
            if norm(artist)==norm(t['artistName']) and norm(song)==norm(t['trackName']):
                cover=t['artworkUrl100']
                if cover.startswith('https://'):
                    with urlopen(cover,timeout=5) as pic: return pic.read(2000000)

def run(fn,*args):
    threading.Thread(target=fn,args=args,daemon=True).start()

def ff(*args):
    return [tool('ffmpeg'),'-nostdin','-hide_banner','-threads','1',*args]

class Scan(QObject):
    progress=pyqtSignal(int,int)
    batch=pyqtSignal(list)
    done=pyqtSignal(str)
    preview=pyqtSignal(int,object,object)
    cover=pyqtSignal(str,bytes)
    def import_files(self,paths,stop):
        try:
            files=list(expand(paths,stop))
            batch=[]
            for i,src in enumerate(files,1):
                if stop.is_set(): break
                batch.append(probe(src))
                if i%15==0 or i==len(files) or i==1:
                    self.batch.emit(batch)
                    batch=[]
                self.progress.emit(i,len(files))
            self.done.emit('Importação cancelada' if stop.is_set() else 'Leitura concluída')
        except Exception as e: self.done.emit(str(e))

    def lookup(self,title):
        try: self.cover.emit(title,artwork(title) or b'')
        except Exception: pass

    def analyze(self,src,key,stop):
        def extract(args):
            with sp.Popen(ff('-v','error','-protocol_whitelist','file','-i',src,*args,'pipe:1'),
                          stdout=sp.PIPE,stderr=sp.DEVNULL) as p:
                while True:
                    try: return p.communicate(timeout=.2)[0]
                    except sp.TimeoutExpired:
                        if stop.is_set():
                            p.kill()
                            return b''
        pic=extract(['-map','0:v:0','-frames:v','1','-vf','scale=320:320:force_original_aspect_ratio=decrease','-f','image2','-c:v','mjpeg'])
        if not pic:
            for name in ('cover.jpg','folder.jpg','cover.png','Folder.jpg'):
                f=Path(src).with_name(name)
                if f.is_file() and f.stat().st_size<10000000:
                    pic=f.read_bytes()
                    break
        if stop.is_set(): return
        self.preview.emit(key,pic,None)
        # Reduce peaks in blocks, keeping bounded memory even for long sets.
        peaks=[]
        with sp.Popen(ff('-v','error','-protocol_whitelist','file','-i',src,'-vn','-ac','1','-ar','8000','-f','s16le','pipe:1'),
                      stdout=sp.PIPE,stderr=sp.DEVNULL) as p:
            while not stop.is_set():
                chunk=p.stdout.read(64000)
                if not chunk: break
                x=np.frombuffer(chunk,dtype='<i2').astype(float)
                peaks.extend(np.maximum.reduceat(abs(x),np.arange(0,len(x),160)))
            if stop.is_set():
                p.kill()
                return
        x=np.array(peaks)
        if len(x): self.preview.emit(key,None,x/max(1,x.max()))

def filters(gains):
    rows=[]
    for hz,g in zip(BANDS,gains):
        if not g: continue
        w=2*math.pi*hz/RATE
        a=10**(g/40)
        alpha=math.sin(w)/math.sqrt(2)
        b=-2*math.cos(w)
        rows.append(np.array([1+alpha*a,b,1-alpha*a,1+alpha/a,b,1-alpha/a])/(1+alpha/a))
    return np.array(rows)

class Audio(QObject):
    title=pyqtSignal(int,str)
    end=pyqtSignal(str)
    def __init__(self):
        super().__init__()
        self.sink=None
        self.serial=0
        self.clock=QTimer(self)
        self.clock.timeout.connect(self.pump)
        self.samples=np.zeros((8192,2),np.float32)
        self.paused=False
        self.volume=.5
        self.mono=False
        self.pitch=0
        self.eq([0]*11)

    def eq(self,values):
        self.pre=10**(values[0]/20)
        self.sos=filters(values[1:])
        if len(self.sos):
            from scipy.signal import sosfilt
            self.filt=sosfilt
            self.zi=np.zeros((len(self.sos),2,2))

    def process(self,x):
        if self.mono: x=np.repeat(x.mean(axis=1,keepdims=True),2,axis=1)
        if len(self.sos): x,self.zi=self.filt(self.sos,x,axis=0,zi=self.zi)
        x=np.clip(x*self.pre,-1,1).astype('<f4')
        self.samples[:-len(x)]=self.samples[len(x):]
        self.samples[-len(x):]=x
        return x

    def stop(self):
        self.serial+=1
        self.clock.stop()
        self.paused=False
        if self.sink:
            self.cancel.set()
            self.sink.stop()
            self.io=None
            self.sink.deleteLater()
            self.sink=None
        self.samples.fill(0)

    def play(self,src,start=0):
        self.stop()
        fmt=QAudioFormat()
        fmt.setSampleRate(RATE)
        fmt.setChannelCount(2)
        fmt.setSampleFormat(QAudioFormat.SampleFormat.Float)
        dev=QMediaDevices.defaultAudioOutput()
        if dev.isNull() or not dev.isFormatSupported(fmt):
            self.end.emit('Saída de áudio 48 kHz indisponível')
            return
        self.cancel=threading.Event()
        self.blocks=queue.Queue(20)
        self.pending=b''
        self.finish=None
        self.start=start
        if len(self.sos): self.zi.fill(0)
        self.sink=QAudioSink(dev,fmt,self)
        self.sink.setBufferSize(38400)
        self.sink.setVolume(self.volume)
        self.io=self.sink.start()
        if not self.io:
            self.stop()
            self.end.emit('Falha ao abrir saída de áudio')
            return
        run(self.decode,src,start,self.pitch,self.serial,self.blocks,self.cancel)
        self.clock.start(12)

    def decode(self,src,start,pitch,key,blocks,cancel):
        def put(b):
            while not cancel.is_set():
                try:
                    blocks.put(b,timeout=.15)
                    return
                except queue.Full: pass
        def tags(pipe):
            has_song=False
            for line in pipe:
                if cancel.is_set(): return
                m=re.search(r'(?i)(StreamTitle|icy-title|icy-name)\s*[:=]\s*(.*)',line.decode('utf8','replace'))
                if not m: continue
                if m[1].lower()=='icy-name':
                    if has_song: continue
                else: has_song=True
                self.title.emit(key,m[2].strip(" \r\n';"))
        try:
            opts=['-loglevel','verbose','-protocol_whitelist','http,https,tls,tcp,crypto','-rw_timeout','15000000','-icy','1'] if live(src) else ['-protocol_whitelist','file','-ss',str(start)]
            if live(src): src=station(src)
            if cancel.is_set(): return
            factor=2**(pitch/12)
            cmd=ff('-nostats',*opts,'-i',src,'-map','0:a:0','-vn','-ac','2','-ar',str(RATE))
            if pitch: cmd+=['-af',f'aresample=48000,asetrate={round(RATE*factor)},aresample=48000,atempo={1/factor}']
            with sp.Popen(cmd+['-f','f32le','pipe:1'],stdout=sp.PIPE,stderr=sp.PIPE) as p:
                def terminate():
                    while p.poll() is None:
                        if cancel.wait(.25):
                            p.kill()
                            return
                run(terminate)
                run(tags,p.stderr)
                while not cancel.is_set():
                    b=p.stdout.read(8192)
                    if not b: break
                    put(b)
                put('Falha ao decodificar ou conectar' if p.wait() else '')
        except Exception as e: put(str(e))

    def pause(self):
        if self.sink:
            self.paused=not self.paused
            if self.paused:
                self.clock.stop()
                self.sink.suspend()
            else:
                self.sink.resume()
                self.clock.start()

    def position(self):
        return self.start+self.sink.processedUSecs()/1e6 if self.sink else 0

    def pump(self):
        if self.finish is not None:
            if self.sink.state()==QtAudio.State.IdleState:
                self.stop()
                self.end.emit(self.finish)
            return
        while self.sink.bytesFree()>=min(8192,max(8,self.sink.bufferSize()//2)):
            if not self.pending:
                try: b=self.blocks.get_nowait()
                except queue.Empty: return
                if isinstance(b,str):
                    self.finish=b
                    return
                self.pending=self.process(np.frombuffer(b,'<f4').reshape(-1,2)).tobytes()
            available=self.sink.bytesFree()//8*8
            n=self.io.write(self.pending[:available])
            if n<=0: return
            self.pending=self.pending[n:]
