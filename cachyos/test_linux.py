import sys, os, time, subprocess as sp, tempfile
from pathlib import Path
import numpy as np
from PyQt6.QtTest import QTest
from wow import *
from audio import probe,expand

def until(fn,timeout=12):
    deadline=time.monotonic()+timeout
    while not fn():
        QTest.qWait(20)
        assert time.monotonic()<deadline, w.statusBar().currentMessage()

with tempfile.TemporaryDirectory() as root:
    os.environ.update(XDG_CONFIG_HOME=root,XDG_DATA_HOME=root)
    app=QApplication(['wow-player'])
    app.setStyle('Fusion')
    app.setStyleSheet(STYLE)
    w=Player()
    w.show()
    QTest.qWait(100)
    for ext in ['wav','mp3','flac','m4a','ogg','opus']:
        src=Path(root)/('Teste.'+ext)
        sp.run(['ffmpeg','-loglevel','error','-f','lavfi','-i','sine=frequency=1000:duration=8','-metadata','artist=WOW','-metadata','title=Som de teste',str(src)],check=True)
        d=probe(str(src))
        assert d['seconds']>=7.9 and d['artist']=='WOW',d
    m=Path(root)/'test.m3u8'
    m.write_text('#EXTM3U\nTeste.flac\nTeste.mp3\n')
    w.load([str(m)])
    until(lambda:not w.busy)
    assert len(w.model.items)==2
    assert len(PROFILES)==26
    for name,values in PROFILES.items():
        w.preset(name)
        assert [s.value() for s in w.sliders]==[round(g*10) for g in values]
        assert np.isfinite(w.audio.process(np.ones((1024,2),np.float32)*.1)).all()
    w.preset('AKG K52')
    w.mono.setChecked(True)
    w.pitch.setValue(1)
    w.open(0)
    until(lambda:w.wave.x is not None and w.audio.position()>.3 and np.max(w.audio.samples)>.005)
    print('Audio',w.audio.position(),w.audio.samples.max(),flush=True)
    for i in range(5):
        w.mode(i)
        w.scope.grab()
    w.mode(2)
    w.grab().save('/tmp/wow.png')
    w.toggle()
    assert w.audio.paused
    w.seek(.51)
    assert w.audio.paused
    w.toggle()
    until(lambda:w.audio.position()>4.4)
    w.equalizer.setFloating(True)
    w.equalizer.setFloating(False)
    w.mini()
    w.mini()
    w.fullscreen()
    w.escape()
    w.step(1)
    until(lambda:w.audio.position()>.2)
    w.seek(.97)
    until(lambda:w.audio.sink is None)
    for path in Path(root).glob('Teste.*'):
        w.audio.play(str(path))
        until(lambda:w.audio.position()>.1 and np.max(w.audio.samples)>.005)
        w.audio.stop()
    w.close()
    QTest.qWait(100)
    w=Player()
    assert len(w.model.items)==2 and w.mono.isChecked() and w.pitch.value()==1
    from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer
    class Radio(BaseHTTPRequestHandler):
        def do_GET(self):
            self.send_response(200)
            self.send_header('Content-Type','audio/mpeg')
            self.send_header('icy-name','WOW Test')
            self.send_header('icy-metaint','4096')
            self.end_headers()
            data=(Path(root)/'Teste.mp3').read_bytes()
            for i in range(0,len(data)-4095,4096):
                self.wfile.write(data[i:i+4096]+bytes([2])+b"StreamTitle='WOW - Som';".ljust(32,b'\0'))
    server=ThreadingHTTPServer(('127.0.0.1',0),Radio)
    run(server.serve_forever)
    w.model.add([probe('http://127.0.0.1:%d/test'%server.server_port)])
    w.open(2)
    until(lambda:w.audio.position()>.1)
    print('ICY',w.radio_title)
    assert w.radio_title=='WOW - Som'
    server.shutdown()
    server.server_close()
    w.close()
    QTest.qWait(400)
    w.deleteLater()
    QTest.qWait(100)
    print('PASS: audio, 6 formats, wave, EQ, controls, layouts, persistence')
