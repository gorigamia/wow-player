using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;

// Only the UI thread owns the bitmap. If the compositor is still reading,
// skip the stale frame rather than waiting in input or audio callbacks.
sealed class ScopeView:FrameworkElement {
    public readonly float[] Samples=new float[4096*16];
    public int Count,Channels,Mode,Start,Span;
    public double Gain=1;
    public bool GridLines=true;
    WriteableBitmap surface;
    int width,height;
    readonly int[] primary=new int[256],secondary=new int[256];
    static readonly int[] blank=new int[1280*720];
    Color first,second;
    public static int Trigger(float[] values,int count,int stride){
        int fallback=0;
        for(int i=1;i<count/3;i++){
            if(values[(i-1)*stride]>0 || values[i*stride]<=0)continue;
            if(fallback==0)fallback=i;
            if(values[i*stride]-values[(i-1)*stride]>.012f)return i;
        }
        return fallback;
    }
    static void Palette(int[] palette,Color color){
        for(int i=0;i<256;i++)
            palette[i]=(i<<24)|((color.R*i/255)<<16)|((color.G*i/255)<<8)|(color.B*i/255);
    }
    static unsafe void Dot(int* dst,int alpha,int[] palette){
        if((uint)*dst>>24<(uint)alpha)*dst=palette[alpha];
    }
    // Interpolate along the dominant axis with sub-pixel coverage.
    unsafe void Line(int* pixels,int x,int y,int endX,int endY,int[] palette){
        int dx=endX-x,dy=endY-y;
        int ax=Math.Abs(dx),ay=Math.Abs(dy);
        int length=Math.Max(ax,ay);
        if(length==0){pixels[y*width+x]=palette[255];return;}
        int major=ax>=ay?(dx>=0?1:-1):(dy>=0?width:-width);
        int minor=ax>=ay?(dy>=0?width:-width):(dx>=0?1:-1);
        int fraction=0, step=(Math.Min(ax,ay)<<16)/length;
        int* pos=pixels+y*width+x;
        for(int j=0;j<length;j++){
            int f=fraction>>8;
            Dot(pos,255-f,palette);
            if(f!=0)Dot(pos+minor,f,palette);
            pos+=major;
            fraction+=step;
            if(fraction>=65536){fraction-=65536;pos+=minor;}
        }
        pixels[endY*width+endX]=palette[255];
    }
    static int Clamp(double v,int limit){
        if(!(v>1))return 1;
        return v>=limit-2?limit-2:(int)(v+.5);
    }
    static double Signal(int mode,int channel,double l,double r){
        switch(mode){
            case 1:return (l+r)*.5;
            case 4:return (l-r)*.5;
            case 6:return channel==0?(l+r)*.5:(l-r)*.5;
            case 7:return l;
            case 8:return r;
            default:return channel==0?l:r;
        }
    }
    unsafe void Trace(int* pixels,int count,int channel){
        int[] palette=channel==0?primary:secondary;
        bool split=Mode==2 || Mode==6;
        double unit=split?height*.5:height;
        double center=unit*(split?channel+.5:.5);
        double scale=unit*.46*Gain,xy=Math.Min(width,height)*.34*Gain;
        int prevX=0,prevY=0;
        for(int i=0;i<count;i++){
            int index=(Start+i)*Channels;
            double l=Samples[index],r=Channels==1?l:Samples[index+1];
            int x,y;
            if(Mode==3){
                x=Clamp(width*.5+(l-r)*xy,width);
                y=Clamp(height*.5-(l+r)*xy,height);
            }else{
                x=1+i*(width-3)/(count-1);
                double signal=Signal(Mode,channel,l,r);
                y=Clamp(center-Math.Max(-unit*.48,Math.Min(unit*.48,signal*scale)),height);
            }
            if(i!=0)Line(pixels,prevX,prevY,x,y,palette);
            prevX=x;prevY=y;
        }
    }
    public unsafe bool Refresh(){
        if(ActualWidth<4 || ActualHeight<4 || Channels<1 || Count<8)return false;
        int w=Math.Min(1280,(int)ActualWidth),h=Math.Min(720,(int)ActualHeight);
        if(Count>Samples.Length/Channels || Start<0 || Start>=Count)return false;
        if(surface==null || w!=width || h!=height){
            width=w;height=h;
            surface=new WriteableBitmap(w,h,96,96,PixelFormats.Pbgra32,null);
            InvalidateVisual();
        }
        Color a=((SolidColorBrush)FindResource("accent")).Color;
        Color b=((SolidColorBrush)FindResource("ink")).Color;
        if(first!=a){first=a;Palette(primary,a);}
        if(second!=b){second=b;Palette(secondary,b);}
        if(!surface.TryLock(new Duration(TimeSpan.Zero)))return false;
        try{
            int* pixels=(int*)surface.BackBuffer;
            Marshal.Copy(blank,0,surface.BackBuffer,w*h);
            if(GridLines){
                if(h>=100){
                    for(int x=w/10;x<w;x+=Math.Max(1,w/10))
                        for(int y=0;y<h;y++)pixels[y*w+x]=primary[24];
                    for(int i=1;i<8;i++)
                        for(int x=0;x<w;x++)pixels[(i*h/8)*w+x]=primary[24];
                }
                for(int x=0;x<w;x++){
                    pixels[(h/2)*w+x]=primary[72];
                    if(Mode==2 || Mode==6){
                        pixels[(h/4)*w+x]=primary[54];
                        pixels[(3*h/4)*w+x]=secondary[54];
                    }
                }
            }
            int n=Math.Min(Count-Start,Span>0?Span:Count*2/3);
            if(n>1){
                Trace(pixels,n,0);
                if(Mode==2 || Mode==5 || Mode==6)Trace(pixels,n,1);
            }
            surface.AddDirtyRect(new Int32Rect(0,0,w,h));
        }finally{surface.Unlock();}
        return true;
    }
    protected override void OnRender(DrawingContext dc){
        if(surface==null && Count>=8)Refresh();
        if(surface!=null)dc.DrawImage(surface,new Rect(RenderSize));
    }
    public void Clear(){Count=0;surface=null;InvalidateVisual();}
}
