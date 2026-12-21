using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;

partial class Player {
    // Many pointer events can arrive between two displayed frames.
    // Keep only the newest geometry, including the final mouse-up position.
    sealed class PointerFrame<T> {
        readonly Action<T> apply;
        bool waiting;
        T value;
        public PointerFrame(Action<T> action){apply=action;}
        public void Queue(T next){
            value=next;
            if(waiting)return;
            waiting=true;
            CompositionTarget.Rendering+=OnFrame;
        }
        void OnFrame(object sender,EventArgs e){Flush();}
        public void Flush(){
            if(!waiting)return;
            waiting=false;
            CompositionTarget.Rendering-=OnFrame;
            apply(value);
        }
    }
    bool maximized,resizing;
    Button zoomButton,radioButton,scopeButton;
    bool[] previousFloats;
    Rect normalBounds;
    double consoleExtra;
    void SizeDeck(){
        if(compact)return;
        double excess=main.Win.Height/scale-269;
        double extra=AllOutside()?Math.Max(0,excess):0;
        Find<Border>("WaveFrame").Height=64+extra;
    }
    bool AllOutside(){for(int i=0;i<3;i++)if(!floating[i]&&!hidden[i])return false;return true;}
    void Zoom(){
        if(compact)Mode(0);
        if(!maximized){
            normalBounds=Bounds(main.Win);
            previousFloats=(bool[])floating.Clone();
            maximized=true;
            for(int i=0;i<3;i++)floating[i]=false;
            ArrangePanels();
            var screen=System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(main.Win).Handle).WorkingArea;
            Matrix dip=main.Win.IsVisible?PresentationSource.FromVisual(main.Win).CompositionTarget.TransformFromDevice:Matrix.Identity;
            main.Win.Left=screen.Left*dip.M11;main.Win.Top=screen.Top*dip.M22;
            main.Win.Width=screen.Width*dip.M11;main.Win.Height=screen.Height*dip.M22;
            zoomButton.Content="\uE923";
        }else{
            maximized=false;Array.Copy(previousFloats,floating,3);
            main.Win.Left=normalBounds.Left;main.Win.Top=normalBounds.Top;
            main.Win.Width=normalBounds.Width;main.Win.Height=normalBounds.Height;
            zoomButton.Content="\uE922";ArrangePanels();
        }
        SizeDeck();
    }
    static int Edge(Point point,double width,double height){
        return (point.X<6?1:point.X>width-6?2:0)|(point.Y<6?4:point.Y>height-6?8:0);
    }
    static Rect Resized(Rect start,Vector delta,int edge,double minW,double minH){
        double width=Math.Max(minW,start.Width+((edge&1)!=0?-delta.X:(edge&2)!=0?delta.X:0));
        double height=Math.Max(minH,start.Height+((edge&4)!=0?-delta.Y:(edge&8)!=0?delta.Y:0));
        return new Rect((edge&1)!=0?start.Right-width:start.X,(edge&4)!=0?start.Bottom-height:start.Y,width,height);
    }
    void EnableSizing(PanelWindow p){
        var w=p.Win;
        int edge=0;
        Rect origin=Rect.Empty;Point pointer=new Point();
        Matrix dip=Matrix.Identity;
        Func<bool> enabled=()=>!compact && !maximized && w.IsVisible;
        var frame=new PointerFrame<Rect>(r=>{
            if(!enabled())return;
            if(w.Left!=r.X)w.Left=r.X;
            if(w.Top!=r.Y)w.Top=r.Y;
            if(w.Width!=r.Width)w.Width=r.Width;
            if(w.Height!=r.Height)w.Height=r.Height;
            if(p==main){
                fullWidth=r.Width;
                if(AllOutside()){
                    consoleExtra=Math.Max(0,r.Height-269*scale);
                    SizeDeck();
                }else fullHeight=r.Height;
            }
        });
        w.PreviewMouseMove+=(s,e)=>{
            if(!enabled())return;
            var point=e.GetPosition(w);
            if(edge==0){
                if(Mouse.Captured!=null)return;
                int near=Edge(point,w.ActualWidth,w.ActualHeight);
                w.ForceCursor=near!=0;
                w.Cursor=near==0?null:near<3?Cursors.SizeWE:near==4||near==8?Cursors.SizeNS:
                    near==5||near==10?Cursors.SizeNWSE:Cursors.SizeNESW;
                return;
            }
            if(e.LeftButton!=MouseButtonState.Pressed){w.ReleaseMouseCapture();return;}
            Vector delta=dip.Transform(w.PointToScreen(point)-pointer);
            double minW=p==main?820:p==eq?280:p==queue?390:170;
            double minH=p!=main?156:AllOutside()?269:445;
            frame.Queue(Resized(origin,delta,edge,minW*scale,minH*scale));
            e.Handled=true;
        };
        w.PreviewMouseLeftButtonDown+=(s,e)=>{
            if(!enabled())return;
            Point point=e.GetPosition(w);
            int hit=Edge(point,w.ActualWidth,w.ActualHeight);
            if(hit==0 || !w.CaptureMouse())return;
            edge=hit;origin=Bounds(w);pointer=w.PointToScreen(point);
            dip=PresentationSource.FromVisual(w).CompositionTarget.TransformFromDevice;
            resizing=true;e.Handled=true;
        };
        w.PreviewMouseLeftButtonUp+=(s,e)=>{if(edge!=0){w.ReleaseMouseCapture();e.Handled=true;}};
        w.LostMouseCapture+=(s,e)=>{
            if(edge==0)return;
            frame.Flush();
            edge=0;resizing=false;w.ForceCursor=false;w.Cursor=null;
            if(p==main)DrawWave();
        };
    }
}
