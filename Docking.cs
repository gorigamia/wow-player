using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

partial class Player {
    double ConsoleHeight {get{return 269*scale+consoleExtra;}}
    const double Magnet=14;
    Button layoutButton;

    void TileWindows(){
        main.Win.Height=ConsoleHeight;
        double left=main.Win.Left;
        double[] sizes={widths[0]*scale,fullWidth-(widths[0]+widths[2])*scale,widths[2]*scale};
        if(sizes[1]<320*scale)sizes=new[]{170*scale,Math.Max(320*scale,fullWidth-450*scale),280*scale};
        for(int i=0;i<3;i++){
            floating[i]=true;
            Window win=panels[i].Win;
            win.ShowActivated=false;
            win.Width=sizes[i];win.Height=Math.Max(170*scale,fullHeight-ConsoleHeight);
            win.Left=left;win.Top=main.Win.Top+ConsoleHeight;
            left+=sizes[i];
        }
        ArrangePanels();
    }
    void SwitchLayout(){
        if(maximized)Zoom();
        if(compact)Mode(0);
        var area=SystemParameters.WorkArea;
        main.Win.Left=Math.Max(area.Left,Math.Min(main.Win.Left,area.Right-fullWidth));
        main.Win.Top=Math.Max(area.Top,Math.Min(main.Win.Top,area.Bottom-fullHeight));
        if(!floating.Any(f=>f)){TileWindows();return;}
        for(int i=0;i<3;i++)floating[i]=false;
        ArrangePanels();
    }

    // Only edge contact with a shared span joins windows. Corner contact is free.
    static bool Joined(Rect a,Rect b){
        double x=Math.Min(a.Right,b.Right)-Math.Max(a.Left,b.Left);
        double y=Math.Min(a.Bottom,b.Bottom)-Math.Max(a.Top,b.Top);
        return (Math.Abs(x)<=1 && y>=10)||(Math.Abs(y)<=1 && x>=10);
    }
    static Rect Bounds(Window w){return new Rect(w.Left,w.Top,w.Width,w.Height);}
    static Dictionary<Window,Rect> Group(Window root,IEnumerable<Window> others){
        var group=new Dictionary<Window,Rect>{{root,Bounds(root)}};
        bool found;
        do{
            found=false;
            foreach(var w in others){
                if(group.ContainsKey(w))continue;
                Rect r=Bounds(w);
                if(group.Values.Any(a=>Joined(a,r))){group.Add(w,r);found=true;}
            }
        }while(found);
        return group;
    }
    static void Prefer(ref double best,double candidate){
        if(Math.Abs(candidate)<Math.Abs(best))best=candidate;
    }
    static Vector SnapOffset(IEnumerable<Rect> moving,IEnumerable<Rect> targets,Rect screen){
        double dx=Magnet,dy=Magnet;
        foreach(Rect a in moving){
            Prefer(ref dx,screen.Left-a.Left);Prefer(ref dx,screen.Right-a.Right);
            Prefer(ref dy,screen.Top-a.Top);Prefer(ref dy,screen.Bottom-a.Bottom);
            foreach(Rect b in targets){
                double x=Math.Min(a.Right,b.Right)-Math.Max(a.Left,b.Left);
                double y=Math.Min(a.Bottom,b.Bottom)-Math.Max(a.Top,b.Top);
                if(y>=10 && Math.Abs(x)<Magnet){
                    Prefer(ref dx,b.Right-a.Left);Prefer(ref dx,b.Left-a.Right);
                    Prefer(ref dy,b.Top-a.Top);Prefer(ref dy,b.Bottom-a.Bottom);
                }
                if(x>=10 && Math.Abs(y)<Magnet){
                    Prefer(ref dy,b.Bottom-a.Top);Prefer(ref dy,b.Top-a.Bottom);
                    Prefer(ref dx,b.Left-a.Left);Prefer(ref dx,b.Right-a.Right);
                }
            }
        }
        return new Vector(dx==Magnet?0:dx,dy==Magnet?0:dy);
    }
    static void MoveGroup(Dictionary<Window,Rect> group,Vector delta,Rect[] targets,bool free){
        if(!free){
            var shifted=group.Values.Select(r=>Rect.Offset(r,delta));
            delta+=SnapOffset(shifted,targets,SystemParameters.WorkArea);
        }
        foreach(var pair in group){
            pair.Key.Left=pair.Value.Left+delta.X;
            pair.Key.Top=pair.Value.Top+delta.Y;
        }
    }

    void EnableDrag(PanelWindow p){
        var header=p.Header;
        Point start=new Point();
        Matrix fromPixels=Matrix.Identity;
        Dictionary<Window,Rect> group=null;
        Rect[] targets=null;
        bool dragging=false;
        bool free=false;
        var frame=new PointerFrame<Vector>(delta=>{
            if(group!=null && !maximized)MoveGroup(group,delta,targets,free||!prefs.Snap);
        });
        header.ToolTip=p==main?"Arraste o conjunto • Ctrl para mover só o console":"Arraste para separar • Dois cliques para alternar o encaixe";
        header.MouseLeftButtonDown+=(s,e)=>{
            if(e.ClickCount==2){
                if(p.DoubleClick!=null)p.DoubleClick();
                e.Handled=true;return;
            }
            if(maximized || e.LeftButton!=MouseButtonState.Pressed)return;
            fromPixels=PresentationSource.FromVisual(header).CompositionTarget.TransformFromDevice;
            start=header.PointToScreen(e.GetPosition(header));
            dragging=false;
            e.Handled=header.CaptureMouse();
        };
        header.MouseMove+=(s,e)=>{
            if(!header.IsMouseCaptured)return;
            if(e.LeftButton!=MouseButtonState.Pressed){header.ReleaseMouseCapture();return;}
            // Always use the original pointer position, so snapping never accumulates.
            Vector delta=fromPixels.Transform(header.PointToScreen(e.GetPosition(header))-start);
            free=(Keyboard.Modifiers&ModifierKeys.Control)!=0;
            if(!dragging){
                if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance &&
                   Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
                int index=Array.IndexOf(panels,p);
                if(index>=0 && !floating[index]){
                    var host=hosts[index];
                    var origin=fromPixels.Transform(host.PointToScreen(new Point()));
                    var w=p.Win;
                    w.Left=origin.X;w.Top=origin.Y;
                    w.Width=host.ActualWidth*scale;w.Height=host.ActualHeight*scale;
                    w.ShowActivated=false;
                    header.ReleaseMouseCapture();
                    floating[index]=true;
                    ArrangePanels();
                    w.UpdateLayout();
                    if(!header.CaptureMouse())return;
                }
                var visible=panels.Concat(new[]{main}).Select(x=>x.Win).Where(w=>w.IsVisible).ToArray();
                group=Group(p.Win,p==main&&prefs.Group&&!free?visible:new Window[0]);
                targets=visible.Where(w=>!group.ContainsKey(w)).Select(Bounds).ToArray();
                dragging=true;
            }
            frame.Queue(delta);
            e.Handled=true;
        };
        header.MouseLeftButtonUp+=(s,e)=>{
            if(header.IsMouseCaptured){header.ReleaseMouseCapture();e.Handled=true;}
        };
        header.LostMouseCapture+=(s,e)=>{frame.Flush();dragging=false;group=null;targets=null;};
    }
}


