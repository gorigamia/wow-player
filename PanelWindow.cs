using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

class PanelWindow {
    public Window Win;
    public Grid Body;
    public StackPanel Actions;
    public TextBlock Caption;
    public SolidColorBrush Accent;
    public Action DoubleClick;
    public Grid Header;
    public static FrameworkElement Read(string name) {
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name+".xaml"))
            return (FrameworkElement)XamlReader.Load(stream);
    }
    public PanelWindow(string name,int height) {
        Win=(Window)Read("Shell");
        Win.Height=height;
        Win.Title=name;
        string icon=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"wow-player.ico");
        if(File.Exists(icon))try{Win.Icon=new System.Windows.Media.Imaging.BitmapImage(new Uri(icon,UriKind.Absolute));}catch(Exception){}
        Body=(Grid)Win.FindName("Body");
        Actions=(StackPanel)Win.FindName("Actions");
        Caption=(TextBlock)Win.FindName("Caption");
        Caption.Text=name;
        Accent=new SolidColorBrush(Color.FromRgb(97,229,255));
        Win.Resources["accent"]=Accent;
        Header=(Grid)Win.FindName("Header");
        Header.Cursor=Cursors.SizeAll;
    }
    public Button Add(string title,string tip,Action click,bool icon=false) {
        var button=new Button {Content=title, ToolTip=tip,Cursor=Cursors.Hand};
        if(icon) button.Style=(Style)Win.FindResource("icon");
        button.Click+=(s,e)=>click();
        Actions.Children.Add(button);
        return button;
    }
}
