import numpy as np
from PyQt6.QtCore import Qt, QPointF, QRectF, pyqtSignal
from PyQt6.QtGui import QColor, QPainter, QPen, QPolygonF
from PyQt6.QtWidgets import QWidget

class Wave(QWidget):
    seek=pyqtSignal(float)
    def __init__(self):
        super().__init__()
        self.setMinimumHeight(56)
        self.setCursor(Qt.CursorShape.PointingHandCursor)
        self.x=None
        self.pos=0
        self.key=None
        self.msg='Adicione uma música para ver a forma de onda'

    def mousePressEvent(self,e):
        if e.button()==Qt.MouseButton.LeftButton:
            self.seek.emit(e.position().x()/self.width())

    def paintEvent(self,e):
        p=QPainter(self)
        p.fillRect(self.rect(),QColor('#070f1a'))
        w,h=self.width(),self.height()
        if self.x is None:
            p.setPen(QColor('#82a0b7'))
            p.drawText(self.rect(),Qt.AlignmentFlag.AlignCenter,self.msg)
            return
        if self.key!=(id(self.x),w,h):
            self.key=(id(self.x),w,h)
            idx=np.linspace(0,len(self.x)-1,max(1,w//2)).astype(int)
            self.peaks=np.maximum.reduceat(self.x,idx)*(.46*h)
        cut=int(w*self.pos)
        for j,a in enumerate(self.peaks):
            if j==0 or j==(cut+1)//2:
                p.setPen(QColor('#45ebff' if j*2<cut else '#426a89'))
            p.drawLine(2*j,int(h/2-a),2*j,int(h/2+a))
        p.setPen(QColor('#dafcff'))
        p.drawLine(cut,0,cut,h)

class Scope(QWidget):
    modes=['Espectro','Osciloscópio','Estéreo','Fase XY','Diferença L−R']
    change=pyqtSignal()
    def __init__(self,audio):
        super().__init__()
        self.audio=audio
        self.mode=0
        self.n=4096
        self.zoom=1
        self.windows={n:np.hanning(n) for n in (2048,4096,8192)}
        self.setMinimumSize(135,80)
        self.setToolTip('Clique para mudar • F11 para tela cheia')

    def mousePressEvent(self,e):
        self.change.emit()

    def paintEvent(self,e):
        p=QPainter(self)
        p.fillRect(self.rect(),QColor('#06111b'))
        w,h=self.width(),self.height()
        p.setPen(QColor('#132b3a'))
        for i in range(1,8):
            p.drawLine(0,i*h//8,w,i*h//8)
            p.drawLine(i*w//8,0,i*w//8,h)
        x=self.audio.samples[-self.n:]
        c=QColor('#44e1ff')
        if self.mode==0:
            v=np.abs(np.fft.rfft(x*self.windows[self.n][:,None],axis=0)).max(axis=1)*4/self.n
            idx=np.unique(np.geomspace(1,len(v)-1,max(12,min(130,w//5))).astype(int))
            levels=np.clip(1+np.log10(1e-6+np.maximum.reduceat(v,idx)*self.zoom)/3.6,0,1)
            step=w/len(levels)
            for i,t in enumerate(levels):
                p.fillRect(QRectF(i*step,h*(1-t),step-1,t*h),c)
            return
        x=x[-self.n//2:]
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        def line(xs,ys,col):
            p.setPen(QPen(col,1.35))
            p.drawPolyline(QPolygonF([QPointF(a,b) for a,b in zip(xs,ys)]))
        if self.mode==3:
            scale=min(w,h)*.46*self.zoom
            line(w/2+x[:,0]*scale,h/2-x[:,1]*scale,c)
            return
        ys=[x.mean(axis=1)] if self.mode==1 else [x[:,0],x[:,1]] if self.mode==2 else [(x[:,0]-x[:,1])*.5]
        y=ys[0]
        rising=np.flatnonzero((y[:-1]<=0)&(y[1:]>0))
        start=int(rising[0]) if len(rising) and rising[0]<len(y)//4 else 0
        count=len(y)*3//4
        # Keep min and max samples per pixel for narrow views.
        for i,a in enumerate(ys):
            a=a[start:start+count]
            stride=max(1,count//max(1,w))
            idx=np.arange(0,count,stride)
            if stride>1:
                a=np.column_stack((np.minimum.reduceat(a,idx),np.maximum.reduceat(a,idx))).ravel()
            line(np.linspace(0,w,len(a)),(i+.5-a*.46*self.zoom)*h/len(ys),c if not i else QColor('#ffbd73'))

