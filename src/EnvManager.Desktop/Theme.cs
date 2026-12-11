using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using EnvManager.Core;

namespace EnvManager.Desktop;
public static class Theme
{
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
    private static bool chromeInitialized;
    private static void ApplyChrome(Window window){var handle=new WindowInteropHelper(window).Handle;if(handle!=IntPtr.Zero){var dark=Current=="暗色"?1:0;DwmSetWindowAttribute(handle,20,ref dark,sizeof(int));}}
    public static string Current {get;private set;}="典雅";
    public static event Action<string>? Changed;
    private static string Settings=>System.IO.Path.Combine(Paths.DefaultHome,"data","ui-settings.json");
    public static void Initialize(string? forced=null)
    {
        if(!chromeInitialized){EventManager.RegisterClassHandler(typeof(Window),FrameworkElement.LoadedEvent,new RoutedEventHandler((s,_)=>{if(s is Window window)ApplyChrome(window);}));chromeInitialized=true;}
        var saved="典雅";try{if(System.IO.File.Exists(Settings))saved=Json.Read<Dictionary<string,string>>(System.IO.File.ReadAllText(Settings)).GetValueOrDefault("theme","典雅");}catch{}
        Set(forced??saved,false);
    }
    public static void Set(string name,bool persist=true)
    {
        if(persist&&name==Current)return;
        var previous=Current;
        Current=name=="暗色"?"暗色":"典雅";var dark=Current=="暗色";
        var colors=new Dictionary<string,string>
        {
            ["Canvas"]=dark?"#0D1722":"#F3F7F4",["Surface"]=dark?"#182430":"#FFFFFF",["Sidebar"]=dark?"#141F2A":"#FCFDFC",
            ["Ink"]=dark?"#E4EDF4":"#21332F",["Muted"]=dark?"#A2B8C9":"#64776C",["Accent"]=dark?"#7BD7BD":"#147D64",
            ["AccentText"]=dark?"#10261E":"#FFFFFF",["AccentSoft"]=dark?"#203E37":"#E7F3ED",["Border"]=dark?"#2B3B49":"#DEE7E1",
            ["Subtle"]=dark?"#1D2D3B":"#EEF4F0",["Warning"]=dark?"#FFBF6A":"#B46B19"
        };
        foreach(var (key,value) in colors)Application.Current.Resources[key]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        foreach(Window window in Application.Current.Windows)ApplyChrome(window);
        if(persist)Json.Write(Settings,new Dictionary<string,string>{{"theme",Current}});
        if(previous!=Current)Changed?.Invoke(Current);
    }
}
public static class ThemedDialog
{
    public static bool Confirm(Window owner,string title,string text,bool confirmation=true)
    {
        var window=new Window{Title=Product.Name+" · "+title,Width=760,Height=530,MinHeight=250,WindowStartupLocation=WindowStartupLocation.CenterOwner,Owner=owner};
        var grid=new Grid{Margin=new Thickness(22)};grid.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
        grid.Children.Add(new TextBox{Text=text,Height=double.NaN,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalContentAlignment=VerticalAlignment.Top,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,0,16)});
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};Grid.SetRow(buttons,1);
        var yes=new Button{Content=confirmation?"确认执行":"关闭",IsDefault=true};yes.Click+=(_,_)=>window.DialogResult=true;buttons.Children.Add(yes);
        if(confirmation){var no=new Button{Content="取消",IsCancel=true};buttons.Children.Add(no);}grid.Children.Add(buttons);window.Content=grid;return window.ShowDialog()==true;
    }
}
