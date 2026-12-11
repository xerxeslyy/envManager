using System.Windows;
namespace EnvManager.Desktop;
public partial class App:Application
{
 private static void SaveScreenshot(FrameworkElement content,string path)
 {
  content.UpdateLayout();var dpi=System.Windows.Media.VisualTreeHelper.GetDpi(content);
  var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth*dpi.DpiScaleX),(int)Math.Ceiling(content.ActualHeight*dpi.DpiScaleY),dpi.PixelsPerInchX,dpi.PixelsPerInchY,System.Windows.Media.PixelFormats.Pbgra32);
  var visual=new System.Windows.Media.DrawingVisual();using(var context=visual.RenderOpen())context.DrawRectangle(new System.Windows.Media.VisualBrush(content),null,new Rect(0,0,content.ActualWidth,content.ActualHeight));bitmap.Render(visual);
  var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));using var file=System.IO.File.Create(path);encoder.Save(file);
 }
 protected override void OnStartup(StartupEventArgs e)
 {
  base.OnStartup(e);
  var themeArg=Array.IndexOf(e.Args,"--theme");Theme.Initialize(themeArg>=0&&themeArg+1<e.Args.Length?e.Args[themeArg+1]:null);
  var pluginCheck=Array.IndexOf(e.Args,"--check-plugins");
  var pluginShot=Array.IndexOf(e.Args,"--screenshot-plugins");
  if(pluginCheck>=0||pluginShot>=0)
  {
   var plugins=new PluginWindow(new EnvManager.Core.Engine(),e.Args.Contains("--software"));MainWindow=plugins;
   if(e.Args.Contains("--compact")){plugins.Width=plugins.MinWidth;plugins.Height=plugins.MinHeight;}
   plugins.Loaded+=async(_,_)=>
   {
    try
    {
     await Task.Delay(500);var result=await plugins.CheckView();
     if(pluginCheck>=0)EnvManager.Core.Json.Write(e.Args[pluginCheck+1],result);
     if(pluginShot>=0)SaveScreenshot((FrameworkElement)plugins.Content,e.Args[pluginShot+1]);
     plugins.Close();Shutdown(0);
    }
    catch(Exception ex){if(pluginCheck>=0)EnvManager.Core.Json.Write(e.Args[pluginCheck+1],new{result="FAIL",error=ex.Message});plugins.Close();Shutdown(1);}
   };plugins.Show();return;
  }
  DispatcherUnhandledException+=(s,a)=>
  {
   a.Handled=true;
   var diagnostic=Array.IndexOf(e.Args,"--screenshot");
   if(diagnostic>=0&&diagnostic+1<e.Args.Length)
   {
    System.IO.File.WriteAllText(e.Args[diagnostic+1]+".error.txt",a.Exception.ToString());Shutdown(1);return;
   }
   MessageBox.Show(a.Exception.Message,EnvManager.Core.Product.Name,MessageBoxButton.OK,MessageBoxImage.Error);
  };
  var window=new MainWindow();MainWindow=window;
  if(e.Args.Contains("--compact")){window.Width=window.MinWidth;window.Height=window.MinHeight;}
  var check=Array.IndexOf(e.Args,"--check-ui");
  if(check>=0&&check+1<e.Args.Length)window.Loaded+=async(s,a)=>
  {
   try{await Task.Delay(500);var result=await window.CheckInventoryView();EnvManager.Core.Json.Write(e.Args[check+1],result);window.Close();Shutdown(0);}
   catch(Exception ex){EnvManager.Core.Json.Write(e.Args[check+1],new{result="FAIL",error=ex.Message});window.Close();Shutdown(1);}
  };
  if(e.Args.Contains("--smoke"))window.Loaded+=async(s,a)=>{await Task.Delay(1500);window.Close();Shutdown();};
  var screenshot=Array.IndexOf(e.Args,"--screenshot");
  if(screenshot>=0&&screenshot+1<e.Args.Length)window.Loaded+=async(s,a)=>
  {
   await Task.Delay(2000);
   var category=Array.IndexOf(e.Args,"--category");if(category>=0&&category+1<e.Args.Length){window.CategoryFilter.SelectedItem=e.Args[category+1];await Task.Delay(600);}
   window.UpdateLayout();
   var content=(FrameworkElement)window.Content;
   SaveScreenshot(content,e.Args[screenshot+1]);window.Close();Shutdown();
  };
  window.Show();
 }
}
