import sys, os, random, threading, json
from pathlib import Path
from PyQt6.QtCore import *
from PyQt6.QtGui import *
from PyQt6.QtWidgets import *
from audio import Audio, Scan, PROFILES, BANDS, run, live
from visual import Wave,Scope

STYLE="""
QWidget {background:#101a28;color:#d8e8f4;font:10pt "DejaVu Sans"}
QMainWindow::separator {background:#21364b;width:4px;height:4px}
QLabel {background:transparent}
QLabel#brand {color:#62ebff;font:bold 14pt "DejaVu Sans";letter-spacing:2px}
QLabel#song {font:bold 15pt "DejaVu Sans";color:white}
QLabel#time {color:#57e2ff;font:bold 11pt "DejaVu Sans Mono"}
QFrame#deck {border:1px solid #405d77;border-radius:13px;background:qlineargradient(x1:0,y1:0,x2:0,y2:1,stop:0 #354d64,stop:.47 #1c3045,stop:.5 #152537,stop:1 #102031)}
QPushButton,QComboBox,QLineEdit,QToolButton {padding:6px 9px;border:1px solid #39516b;border-radius:6px;background:#1b3046}
QPushButton:hover,QToolButton:hover,QPushButton:checked {background:#244c63;border-color:#59dcff;color:white}
QPushButton#play {border:2px solid #75ecff;border-radius:25px;color:white;font:bold 16pt "DejaVu Sans";background:qradialgradient(cx:.45,cy:.25,radius:.75,fx:.44,fy:.15,stop:0 #8ef3ff,stop:.42 #149bc9,stop:1 #044b80)}
QPushButton#play:hover {background:#1086b0}
QDockWidget::title,QHeaderView::section {padding:6px;background:#1b2d40;color:#9cc2db;border:0;text-align:left}
QTableView {background:#0b1420;alternate-background-color:#0f1b29;selection-background-color:#194461;selection-color:white;border:0}
QSlider::groove:vertical {width:5px;background:#030e19;border-radius:2px}
QSlider::handle:vertical {height:9px;margin:0 -6px;background:#6cddfa;border:1px solid #b1f6ff;border-radius:3px}
QSlider::sub-page:horizontal {background:#32cdec;border-radius:2px}
QSlider::groove:horizontal {height:4px;background:#08121c}
QSlider::handle:horizontal {background:#bcefff;width:12px;margin:-4px 0;border-radius:6px}
QMenu::item:selected {background:#24506c}
"""
def stamp(t):
    t=int(t)
    return f'{t//60:02}:{t%60:02}'

def button(text,slot,tip=''):
    b=QPushButton(text)
    b.clicked.connect(lambda:slot())
    b.setToolTip(tip)
    return b

def row(*items):
    l=QHBoxLayout()
    for x in items:
        if x is None: l.addStretch()
        elif isinstance(x,QLayout): l.addLayout(x)
        else: l.addWidget(x)
    return l

def label(name,text):
    q=QLabel(text)
    q.setTextFormat(Qt.TextFormat.PlainText)
    q.setObjectName(name)
    return q

class List(QAbstractTableModel):
    fields=['track','title','artist','album','year','seconds','codec','rate','bits','kbps','gain']
    headers=['Nº','Título','Artista','Álbum','Ano','Tempo','Codec','Taxa','Bits','kbps','Ganho']
    def __init__(self):
        super().__init__()
        self.items=[]
        self.current=-1
    def rowCount(self,parent=QModelIndex()): return 0 if parent.isValid() else len(self.items)
    def columnCount(self,parent=QModelIndex()): return len(self.fields)
    def headerData(self,i,ori,role):
        if role==0 and ori==Qt.Orientation.Horizontal: return self.headers[i]
    def data(self,idx,role):
        if not idx.isValid(): return
        d=self.items[idx.row()]
        if role==0:
            f=self.fields[idx.column()]
            if f=='seconds': return stamp(d[f]) if d[f] else '—'
            return d.get(f,'')
        if role==9 and self.current==idx.row(): return QColor('#54ebff')
        if role==3: return d['src']
    def add(self,items):
        if not items: return
        self.beginInsertRows(QModelIndex(),len(self.items),len(self.items)+len(items)-1)
        self.items.extend(items)
        self.endInsertRows()
    def select(self,n):
        old=self.current
        self.current=n
        for i in (n,old):
            if 0<=i<len(self.items): self.dataChanged.emit(self.index(i,0),self.index(i,10))

class Player(QMainWindow):
    def __init__(self):
        super().__init__()
        self.setWindowTitle('WOW Player')
        self.setWindowIcon(QIcon(str(Path(__file__).with_name('wow.svg'))))
        self.setAcceptDrops(True)
        self.resize(1170,705)
        self.cfg=QSettings('WOW','Player')
        self.audio=Audio()
        self.scan=Scan()
        self.model=List()
        self.preview_stop=threading.Event()
        self.import_stop=threading.Event()
        self.key=0
        self.busy=False
        self.compact=False
        self.radio_title=''
        self.lookup=self.cfg.value('lookup',False,bool)
        self.fps=self.cfg.value('fps',60,int)
        self.main=QWidget()
        self.setCentralWidget(self.main)
        outer=QVBoxLayout(self.main)
        self.menu=QMenu(self)
        more=button('Painéis  ▾',lambda:None)
        more.setMenu(self.menu)
        vis=button('Visor  ▾',lambda:None)
        self.vismenu=QMenu(self)
        vis.setMenu(self.vismenu)
        self.top=QWidget()
        self.top.setLayout(row(label('brand','WOW  PLAYER'),None,button('+ Arquivos',self.files),
            button('+ Pasta',self.folder),button('Rádio',self.radio),vis,more,button('Mini',self.mini,'F8')))
        outer.addWidget(self.top)
        self.deck=QFrame()
        self.deck.setObjectName('deck')
        self.art=label('brand','♫')
        self.art.setFixedSize(100,100)
        self.art.setAlignment(Qt.AlignmentFlag.AlignCenter)
        self.art.setStyleSheet('background:#081729;border-radius:8px;font-size:32pt')
        self.song=label('song','Escolha uma música')
        self.artist=label('','Arraste arquivos ou pastas para cá')
        self.info=label('','')
        details=QVBoxLayout()
        for q in (self.song,self.artist,self.info):
            q.setSizePolicy(QSizePolicy.Policy.Ignored,QSizePolicy.Policy.Preferred)
            details.addWidget(q)
        self.scope=Scope(self.audio)
        self.scope.change.connect(self.cycle)
        self.full=Scope(self.audio)
        self.full.change.connect(self.cycle)
        self.full.setWindowTitle('WOW • Visor')
        self.time=label('time','00:00')
        self.play=button('▶',self.toggle,'Reproduzir ou pausar • Espaço')
        self.play.setObjectName('play')
        self.play.setFixedSize(52,52)
        self.vol=QSlider(Qt.Orientation.Horizontal)
        self.vol.setRange(0,100)
        self.vol.valueChanged.connect(self.volume)
        self.vol.setValue(self.cfg.value('volume',50,int))
        self.vol.setFixedWidth(104)
        self.controls=QVBoxLayout()
        self.controls.addLayout(row(button('◀◀',lambda:self.step(-1)),self.play,button('▶▶',lambda:self.step(1)),button('■',self.stop)))
        self.controls.addLayout(row(self.time,None,self.vol))
        self.back=button('↗',self.mini,'Restaurar')
        self.back.hide()
        deck=row(self.art,details,self.scope,self.controls,self.back)
        deck.setStretch(1,4)
        deck.setStretch(2,3)
        deck.setSpacing(14)
        self.deck.setLayout(deck)
        outer.addWidget(self.deck,2)
        self.wave=Wave()
        self.wave.seek.connect(self.seek)
        outer.addWidget(self.wave,1)
        self.queue=self.dock('Lista de reprodução')
        self.equalizer=self.dock('Equalizador  •  10 bandas')
        self.splitDockWidget(self.queue,self.equalizer,Qt.Orientation.Horizontal)
        self.playlist()
        self.build_eq()
        self.resizeDocks([self.queue,self.equalizer],[755,415],Qt.Orientation.Horizontal)
        self.resizeDocks([self.queue],[420],Qt.Orientation.Vertical)
        self.menu.addAction('Preferências   Ctrl+P',self.preferences)
        self.menu.addAction('Maximizar / restaurar   F10',self.maximize)
        for i,name in enumerate(Scope.modes):
            self.vismenu.addAction(name,lambda _,j=i:self.mode(j))
        self.vismenu.addSeparator()
        for n in (2048,4096,8192):
            self.vismenu.addAction(str(n)+' amostras',lambda _,v=n:self.precision(v))
        self.vismenu.addAction('Tela cheia   F11',self.fullscreen)
        self.mode(self.cfg.value('mode',0,int))
        self.precision(self.cfg.value('precision',4096,int))
        self.scan.batch.connect(self.model.add)
        self.scan.progress.connect(self.progress)
        self.scan.done.connect(self.imported)
        self.scan.preview.connect(self.preview)
        self.scan.cover.connect(self.cover)
        self.audio.end.connect(self.ended)
        self.audio.title.connect(self.metadata)
        self.timer=QTimer(self)
        self.timer.timeout.connect(self.tick)
        self.last=-1
        self.statusBar().showMessage('Pronto  •  Arraste o título dos painéis para soltar ou encaixar')
        for k,fn in [('Ctrl+O',self.files),('Ctrl+L',self.radio),('Ctrl+P',self.preferences),
                     ('Ctrl+S',self.save),('Space',self.toggle),('F8',self.mini),('F10',self.maximize),
                     ('F11',self.fullscreen),('V',self.cycle),('Esc',self.escape)]:
            QShortcut(QKeySequence(k),self,activated=fn)
        for k,fn in [('F11',self.fullscreen),('Esc',self.escape),('V',self.cycle),('Space',self.toggle)]:
            QShortcut(QKeySequence(k),self.full,activated=fn)
        self.restoreGeometry(self.cfg.value('geometry',QByteArray()))
        self.restoreState(self.cfg.value('layout',QByteArray()))
        self.cache=Path(QStandardPaths.writableLocation(QStandardPaths.StandardLocation.AppDataLocation))/'queue.json'
        if len(sys.argv)>1: self.load(sys.argv[1:])
        elif self.cache.is_file():
            try: self.model.add(json.loads(self.cache.read_text()))
            except (ValueError,OSError): pass

    def dock(self,title):
        d=QDockWidget(title,self)
        d.setObjectName(title)
        d.setWidget(QWidget())
        self.addDockWidget(Qt.DockWidgetArea.BottomDockWidgetArea,d)
        self.menu.addAction(d.toggleViewAction())
        return d

    def playlist(self):
        v=QVBoxLayout(self.queue.widget())
        self.search=QLineEdit()
        self.search.setPlaceholderText('Filtrar por título, artista, álbum ou formato…')
        self.search.setClearButtonEnabled(True)
        self.proxy=QSortFilterProxyModel(self)
        self.proxy.setSourceModel(self.model)
        self.proxy.setFilterKeyColumn(-1)
        self.proxy.setFilterCaseSensitivity(Qt.CaseSensitivity.CaseInsensitive)
        self.search.textChanged.connect(self.proxy.setFilterFixedString)
        self.repeat=button('↻',lambda:None,'Repetir lista')
        self.shuffle=button('⇄',lambda:None,'Aleatório')
        for b in (self.repeat,self.shuffle): b.setCheckable(True)
        v.addLayout(row(self.search,self.shuffle,self.repeat,button('Nova',self.clear),
                         button('M3U',self.files,'Abrir lista'),button('Salvar',self.save,'Salvar M3U8')))
        self.table=QTableView()
        self.table.setModel(self.proxy)
        self.table.setSelectionBehavior(QAbstractItemView.SelectionBehavior.SelectRows)
        self.table.setSelectionMode(QAbstractItemView.SelectionMode.SingleSelection)
        self.table.setAlternatingRowColors(True)
        self.table.setShowGrid(False)
        self.table.verticalHeader().hide()
        self.table.verticalHeader().setDefaultSectionSize(26)
        for i,w in enumerate([40,205,142,145,55,68,76,85,65,60,98]): self.table.setColumnWidth(i,w)
        self.table.doubleClicked.connect(lambda idx:self.open(self.proxy.mapToSource(idx).row()))
        QShortcut(QKeySequence('Delete'),self.table,activated=self.remove)
        v.addWidget(self.table)

    def build_eq(self):
        v=QVBoxLayout(self.equalizer.widget())
        self.profile=QComboBox()
        self.profile.addItems(['Sem correção',*PROFILES])
        self.profile.setToolTip('KZ Sonata • chaves 1 a 4, 0 desligada e 1 ligada')
        v.addLayout(row(self.profile,button('Zerar',lambda:self.preset('Sem correção'))))
        self.sliders=[]
        bars=QHBoxLayout()
        bars.setSpacing(1)
        for hz in [0,*BANDS]:
            col=QVBoxLayout()
            s=QSlider(Qt.Orientation.Vertical)
            s.setRange(-150,150)
            s.setMinimumHeight(85)
            name=('Pré' if hz==0 else str(hz) if hz<1000 else str(hz//1000)+'k')
            val=label('','0')
            val.setAlignment(Qt.AlignmentFlag.AlignCenter)
            val.setStyleSheet('font-size:8pt;color:#74dfff')
            s.valueChanged.connect(lambda a,q=val:q.setText('%g'%(a/10)))
            s.valueChanged.connect(self.adjust)
            col.addWidget(val)
            col.addWidget(s,1,Qt.AlignmentFlag.AlignHCenter)
            col.addWidget(QLabel(name),0,Qt.AlignmentFlag.AlignCenter)
            bars.addLayout(col)
            self.sliders.append(s)
        v.addLayout(bars)
        self.pitch=QDial()
        self.pitch.setFixedSize(52,52)
        self.pitch.setRange(-12,12)
        self.pitch.setNotchesVisible(True)
        self.pitchtext=label('','Pitch  0 st')
        self.pitch.valueChanged.connect(lambda x:self.pitchtext.setText(f'Pitch  {x:+} st'))
        self.pitch.setTracking(False)
        self.pitch.valueChanged.connect(self.change_pitch)
        self.mono=QCheckBox('Mono')
        self.mono.toggled.connect(lambda b:setattr(self.audio,'mono',b))
        v.addLayout(row(self.pitch,self.pitchtext,button('0',lambda:self.pitch.setValue(0)),None,self.mono))
        self.profile.activated.connect(lambda i:self.preset(self.profile.itemText(i)))
        self.preset(self.cfg.value('profile','Sem correção'))
        self.pitch.setValue(self.cfg.value('pitch',0,int))
        self.mono.setChecked(self.cfg.value('mono',False,bool))
        if self.cfg.contains('curve'):
            for s,n in zip(self.sliders,self.cfg.value('curve')): s.setValue(int(n))

    def preset(self,name):
        self.profile.setCurrentText(name)
        for s,g in zip(self.sliders,PROFILES.get(name,[0]*11)): s.setValue(round(g*10))
        self.adjust()

    def adjust(self):
        self.audio.eq([s.value()/10 for s in self.sliders])

    def change_pitch(self,n):
        self.audio.pitch=n
        if self.audio.sink:
            paused=self.audio.paused
            self.audio.play(self.item()['src'],0 if live(self.item()['src']) else self.audio.position())
            if paused: self.audio.pause()

    def preferences(self):
        dialog=QDialog(self)
        dialog.setWindowTitle('Preferências')
        v=QFormLayout(dialog)
        fps=QComboBox()
        fps.addItems(['24','30','60','90','120'])
        fps.setCurrentText(str(self.fps))
        v.addRow('Quadros por segundo',fps)
        gain=QComboBox()
        gain.addItems(['1','2','4'])
        gain.setCurrentText(str(self.scope.zoom))
        v.addRow('Ampliação do osciloscópio',gain)
        check=QCheckBox('Buscar capa da rádio na Apple usando artista e título')
        check.setChecked(self.lookup)
        v.addRow(check)
        v.addRow(button('Aplicar',dialog.accept))
        if dialog.exec():
            self.lookup=check.isChecked()
            self.fps=int(fps.currentText())
            self.scope.zoom=self.full.zoom=int(gain.currentText())
            if self.timer.isActive(): self.timer.setInterval(round(1000/self.fps))

    def files(self):
        self.load(QFileDialog.getOpenFileNames(self,'Adicionar músicas ou listas')[0])

    def folder(self):
        d=QFileDialog.getExistingDirectory(self,'Adicionar pasta')
        if d: self.load([d])

    def radio(self):
        src,ok=QInputDialog.getText(self,'Web rádio','URL HTTP ou HTTPS da transmissão ou lista')
        src=src.strip()
        if ok and live(src):
            from audio import probe
            self.model.add([probe(src)])
            self.open(len(self.model.items)-1)
        elif ok: self.statusBar().showMessage('Informe uma URL HTTP ou HTTPS')

    def load(self,paths):
        if not paths or self.busy: return
        self.busy=True
        self.import_stop=threading.Event()
        self.dialog=QProgressDialog('Localizando arquivos…','Cancelar',0,0,self)
        self.dialog.setWindowTitle('WOW Player')
        self.dialog.setAutoClose(False)
        self.dialog.setAutoReset(False)
        self.dialog.canceled.connect(self.import_stop.set)
        self.dialog.show()
        run(self.scan.import_files,paths,self.import_stop)

    def progress(self,n,total):
        if self.import_stop.is_set(): return
        self.dialog.setMaximum(total)
        self.dialog.setValue(n)
        self.dialog.setLabelText(f'Lendo músicas  •  {n} de {total}  ({n*100//total}%)')

    def imported(self,msg):
        self.busy=False
        self.dialog.hide()
        self.dialog.deleteLater()
        self.statusBar().showMessage(msg+'  •  '+str(len(self.model.items))+' faixas')

    def save(self):
        name,_=QFileDialog.getSaveFileName(self,'Salvar lista','Playlist.m3u8','Listas (*.m3u8 *.m3u)')
        if name:
            try: Path(name).write_text('#EXTM3U\n'+''.join(d['src']+'\n' for d in self.model.items))
            except OSError as e: QMessageBox.warning(self,'Playlist',str(e))

    def clear(self):
        if self.busy or not self.model.items: return
        if QMessageBox.question(self,'Nova lista','Limpar a lista atual? Os arquivos serão mantidos.')==QMessageBox.StandardButton.Yes:
            self.reset()
            self.model.beginResetModel()
            self.model.items.clear()
            self.model.endResetModel()

    def remove(self):
        n=self.proxy.mapToSource(self.table.currentIndex()).row()
        if n<0: return
        if n==self.model.current: self.reset()
        elif n<self.model.current: self.model.current-=1
        self.model.beginRemoveRows(QModelIndex(),n,n)
        del self.model.items[n]
        self.model.endRemoveRows()

    def item(self):
        return self.model.items[self.model.current]

    def open(self,n):
        if not 0<=n<len(self.model.items): return
        self.reset()
        self.model.select(n)
        d=self.item()
        self.song.setText(d['title'])
        self.song.setToolTip(d['title'])
        self.artist.setText('  •  '.join(filter(None,[d.get('artist'),d.get('album'),d.get('year')])))
        self.info.setText('   '.join(d.get(k,'') for k in ('codec','rate','bits')))
        self.table.selectRow(self.proxy.mapFromSource(self.model.index(n,0)).row())
        self.wave.msg='TRANSMISSÃO AO VIVO' if live(d['src']) else 'Analisando forma de onda…'
        self.wave.update()
        if not live(d['src']):
            self.preview_stop=threading.Event()
            run(self.scan.analyze,d['src'],self.key,self.preview_stop)
        self.start()

    def start(self,t=0):
        self.play.setText('Ⅱ')
        self.timer.start(round(1000/self.fps))
        self.statusBar().showMessage('Conectando…' if live(self.item()['src']) else self.item()['src'])
        self.audio.play(self.item()['src'],t)

    def preview(self,key,pic,x):
        if key!=self.key: return
        if pic: self.setpic(pic)
        if x is not None:
            self.wave.x=x
            self.wave.key=None
            self.wave.update()

    def setpic(self,pic):
        image=QPixmap()
        if image.loadFromData(pic):
            self.art.setPixmap(image.scaled(100,100,Qt.AspectRatioMode.KeepAspectRatio,Qt.TransformationMode.SmoothTransformation))

    def metadata(self,key,title):
        if key!=self.audio.serial or not title or title==self.radio_title: return
        self.radio_title=title
        self.song.setText(title)
        self.artist.setText(self.item()['title'])
        self.art.setText('♫')
        if self.lookup: run(self.scan.lookup,title)

    def cover(self,title,pic):
        if self.lookup and title==self.radio_title and pic: self.setpic(pic)

    def reset(self):
        self.stop()
        self.model.select(-1)
        self.key+=1
        self.preview_stop.set()
        self.radio_title=''
        self.art.setText('♫')
        self.song.setText('Escolha uma música')
        self.artist.clear()
        self.info.clear()
        self.wave.x=None
        self.wave.msg='Adicione uma música para ver a forma de onda'
        self.wave.update()

    def stop(self):
        self.audio.stop()
        self.timer.stop()
        self.play.setText('▶')
        self.time.setText('00:00')
        self.wave.pos=0
        self.wave.update()
        self.scope.update()
        self.full.update()
        self.last=-1

    def toggle(self):
        if not self.audio.sink:
            if self.model.current>=0: self.start()
            elif self.proxy.rowCount():
                idx=self.table.currentIndex()
                self.open(self.proxy.mapToSource(idx if idx.isValid() else self.proxy.index(0,0)).row())
        elif live(self.item()['src']): self.stop()
        else:
            self.audio.pause()
            self.play.setText('▶' if self.audio.paused else 'Ⅱ')
            if self.audio.paused: self.timer.stop()
            else: self.timer.start()

    def step(self,d,auto=False):
        size=len(self.model.items)
        if not size: return
        n=self.model.current+d
        if self.shuffle.isChecked() and size>1: n=(self.model.current+random.randrange(1,size))%size
        if auto and n>=size and not self.repeat.isChecked(): return
        self.open(n%size)

    def ended(self,error):
        self.stop()
        if error: self.statusBar().showMessage(error)
        elif live(self.item()['src']): self.statusBar().showMessage('Transmissão encerrada')
        else: self.step(1,True)

    def seek(self,fraction):
        if self.model.current<0 or not self.item()['seconds']: return
        paused=self.audio.paused
        self.start(fraction*self.item()['seconds'])
        if paused and self.audio.sink:
            self.tick()
            self.toggle()

    def volume(self,v):
        self.audio.volume=v/100
        if self.audio.sink: self.audio.sink.setVolume(v/100)

    def tick(self):
        if self.full.isVisible(): self.full.update()
        elif not self.isMinimized() and not self.compact: self.scope.update()
        t=self.audio.position()
        if int(t*20)==self.last: return
        self.last=int(t*20)
        total=self.item()['seconds']
        if not total and t>0: self.statusBar().showMessage('Ao vivo')
        self.time.setText(stamp(t)+(' / '+stamp(total) if total else ''))
        if total:
            self.wave.pos=min(1,t/total)
            self.wave.update()

    def mode(self,n):
        self.scope.mode=self.full.mode=n
        self.statusBar().showMessage(Scope.modes[n])
        self.scope.update()
        self.full.update()

    def cycle(self): self.mode((self.scope.mode+1)%len(Scope.modes))
    def precision(self,n): self.scope.n=self.full.n=n
    def fullscreen(self):
        if self.full.isVisible(): self.full.hide()
        else: self.full.showFullScreen()
    def maximize(self):
        if self.compact: self.mini()
        if self.isMaximized(): self.showNormal()
        else: self.showMaximized()
    def escape(self):
        if self.full.isVisible(): self.full.hide()
        elif self.compact: self.mini()
        elif self.isMaximized(): self.showNormal()

    def mini(self):
        self.compact=not self.compact
        if self.compact:
            self.geo=self.saveGeometry()
            self.state=self.saveState()
            self.showNormal()
            self.queue.hide()
            self.equalizer.hide()
        for w in (self.top,self.scope,self.wave,self.statusBar(),self.info,self.art):
            w.setVisible(not self.compact)
        self.back.setVisible(self.compact)
        self.setWindowFlag(Qt.WindowType.WindowStaysOnTopHint,self.compact)
        self.show()
        if self.compact: self.resize(525,108)
        else:
            self.restoreState(self.state)
            self.restoreGeometry(self.geo)

    def dragEnterEvent(self,e):
        if e.mimeData().hasUrls(): e.acceptProposedAction()
    def dropEvent(self,e):
        self.load([u.toLocalFile() if u.isLocalFile() else u.toString() for u in e.mimeData().urls()])

    def closeEvent(self,e):
        self.import_stop.set()
        self.preview_stop.set()
        self.stop()
        self.full.close()
        for k,val in dict(geometry=self.geo if self.compact else self.saveGeometry(),
            layout=self.state if self.compact else self.saveState(),profile=self.profile.currentText(),
            curve=[s.value() for s in self.sliders],pitch=self.pitch.value(),mono=self.mono.isChecked(),
            volume=self.vol.value(),fps=self.fps,mode=self.scope.mode,precision=self.scope.n,lookup=self.lookup).items():
            self.cfg.setValue(k,val)
        try:
            self.cache.parent.mkdir(parents=True,exist_ok=True)
            tmp=self.cache.with_suffix('.tmp')
            tmp.write_text(json.dumps(self.model.items,ensure_ascii=False))
            tmp.replace(self.cache)
        except OSError: pass
        super().closeEvent(e)

def check_bundle():
    import tempfile, subprocess
    from audio import probe, ff, tool
    with tempfile.TemporaryDirectory() as folder:
        path=str(Path(folder)/'Teste estéreo.flac')
        subprocess.run(ff('-v','error','-f','lavfi','-i','sine=frequency=440:duration=1',
                          '-metadata','artist=WOW',path),check=True)
        d=probe(path)
        assert d['artist']=='WOW' and d['codec']=='FLAC' and d['seconds']>.9
        frames=subprocess.check_output(ff('-v','error','-i',path,'-ar','48000','-ac','2','-f','f32le','pipe:1'))
        assert len(frames)==48000*8
        w=Player()
        w.show()
        app.processEvents()
        assert len(PROFILES)==26 and not w.grab().isNull()
        w.preset('AKG K52')
        import numpy as np
        assert np.max(w.audio.process(np.frombuffer(frames[:8192],'<f4').reshape(-1,2)))>0
        w.close()
        print('OK',tool('ffmpeg'),d['codec'],flush=True)

if __name__=='__main__':
    app=QApplication(sys.argv)
    app.setApplicationName('WOW Player')
    app.setStyle('Fusion')
    app.setStyleSheet(STYLE)
    if sys.argv[1:]==['--check-bundle']:
        sys.argv[:]=sys.argv[:1]
        QSettings.setDefaultFormat(QSettings.Format.IniFormat)
        QStandardPaths.setTestModeEnabled(True)
        check_bundle()
        sys.exit(0)
    w=Player()
    w.show()
    sys.exit(app.exec())
