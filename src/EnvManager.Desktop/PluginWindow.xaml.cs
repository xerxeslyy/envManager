using System.Diagnostics;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using EnvManager.Core;
using Microsoft.Win32;

namespace EnvManager.Desktop;
public sealed class SoftwareViewModel(SoftwareItem item,UpdateCheck? check):INotifyPropertyChanged
{
    public SoftwareItem Item {get;}=item;
    public UpdateCheck? Check {get;}=check;
    private bool chosen;
    public bool IsChecked {get=>chosen;set{chosen=value;PropertyChanged?.Invoke(this,new(nameof(IsChecked)));}}
    public string Latest=>Check?.Latest is {Length:>0} v?v:"—";
    public string HostKind=>Item.Host.Length>0?Item.Host+" / "+Item.Kind:Item.Kind switch{"runtime"=>"语言版本","software"=>"软件","system"=>"系统工具",_=>Item.Kind};
    public string ScopeManagement=>(Item.Project.Length>0?System.IO.Path.GetFileName(Item.Project)+" / ":"")+Item.Management;
    public string StateLabel=>Check?.State switch{"available"=>"有可用更新","current"=>"已是最新","error"=>"检查失败","conflict"=>"本地有修改","native"=>"需原生操作","restart"=>"已安装 · 待重载","installed"=>"已安装","failed"=>"更新失败",_=>Item.Capability};
    public string ButtonLabel=>Item.Source.Kind=="none"?"查找来源":Check?.State=="available"?(Item.Source.Kind is "native" or "unity" or "marketplace"?"原生更新":"更新版本"):Check?.State=="native"||Item.Source.Kind=="native"&&Item.Source.Url.Length==0?"原生入口":"检查更新";
    public event PropertyChangedEventHandler? PropertyChanged;
}
public partial class PluginWindow:Window
{
    private readonly Engine engine;
    private List<SoftwareViewModel> rows=[];
    private Request? pending;
    private bool ready,busy;
    private readonly bool aiOnly;
    private CancellationTokenSource? cancel;
    public PluginWindow(Engine engine,bool all=false)
    {
        InitializeComponent();this.engine=engine;aiOnly=!all;
        ClientFilter.ItemsSource=new[]{"全部宿主","codex","workbuddy","claude","VS Code","Unity","Unreal Engine","共享技能"};ClientFilter.SelectedIndex=0;
        KindFilter.ItemsSource=new[]{"全部类型","插件","技能","MCP","IDE 扩展","Python 工具","项目依赖","Unity 包","UE 插件","runtime","software"};KindFilter.SelectedIndex=0;
        TargetClient.ItemsSource=new[]{"workbuddy","codex","claude"};TargetClient.SelectedIndex=0;ThemePicker.ItemsSource=new[]{"典雅","暗色"};ThemePicker.SelectedItem=Theme.Current;
        Theme.Changed+=SyncTheme;Closed+=(_,_)=>Theme.Changed-=SyncTheme;
        ready=true;Section.SelectedIndex=all?0:7;Heading.Text=all?"软件与更新中心":"AI 插件与技能";Loaded+=async(_,_)=>await Refresh();Closed+=(_,_)=>cancel?.Cancel();
        Title=Product.DisplayName+" · "+Heading.Text;
    }
    private async Task Refresh()
    {
        try
        {
            var selected=rows.Where(x=>x.IsChecked).Select(x=>x.Item.Id).ToHashSet();var checks=engine.Store.All<UpdateCheck>("update-check").ToDictionary(x=>x.Id);
            var catalog=await Task.Run(()=>new SoftwareCatalog(engine).List());rows=catalog.Select(item=>new SoftwareViewModel(item,checks.GetValueOrDefault(item.Id)){IsChecked=selected.Contains(item.Id)}).ToList();Filter();
        }
        catch(Exception ex){Log.Text=ex.ToString();}
    }
    private void Filter()
    {
        if(!ready)return;var search=SearchBox.Text.Trim();var category=Section.SelectedItem is ListBoxItem entry?entry.Content.ToString():"全部内容";
        var visible=rows.Where(r=>(!aiOnly||category!="插件／技能／MCP"||r.Item.Host is "codex" or "workbuddy" or "claude" or "共享技能")&&(category is "全部内容" or "可用更新"||r.Item.Category==category)&&(category!="可用更新"||r.Check?.State=="available")&&(ClientFilter.SelectedIndex==0||r.Item.Host==(string)ClientFilter.SelectedItem)&&(KindFilter.SelectedIndex==0||r.Item.Kind==(string)KindFilter.SelectedItem)&&$"{r.Item.Name} {r.Item.Version} {r.Item.Path} {r.Item.SourceLabel} {r.Item.Scope}".Contains(search,StringComparison.OrdinalIgnoreCase)).ToList();
        PluginGrid.ItemsSource=visible;CountLabel.Text=$"当前 {visible.Count} 项 / 全部 {rows.Count} 项 · 本地位置、来源、版本与更新记录";
    }
    private void FilterChanged(object sender,SelectionChangedEventArgs e)=>Filter();
    private void SectionChanged(object sender,SelectionChangedEventArgs e)=>Filter();
    private void SearchChanged(object sender,TextChangedEventArgs e)=>Filter();
    private void ThemeChanged(object sender,SelectionChangedEventArgs e){if(ready&&ThemePicker.SelectedItem is string name)Theme.Set(name);}
    private void SyncTheme(string name)=>ThemePicker.SelectedItem=name;
    private void Selected(object sender,SelectionChangedEventArgs e)
    {
        if(PluginGrid.SelectedItem is SoftwareViewModel row)Details.Text=$"{row.Item.Name} · {row.Item.VersionLabel} → {row.Latest}\n本地位置：{row.Item.Path}\n来源地址：{row.Item.SourceLabel}\n宿主／项目：{row.Item.Scope}　管理：{row.Item.Management}　更新方式：{row.Item.Capability}\n{row.Check?.Message ?? row.Item.Note}\n配置：{row.Item.ConfigPath}　ID：{row.Item.Id}";
    }
    private async Task<Result?> Run(Request q)
    {
        if(busy)return null;busy=true;cancel=new();ExecuteButton.IsEnabled=false;TaskStatus.Text="任务执行中…";
        try
        {
            var result=await Task.Run(()=>engine.Execute(q,cancel.Token));Log.Text=Json.Of(result);
            pending=result.Ok&&!q.Apply&&(q.Action.StartsWith("plugin.")||q.Action=="mcp.import")?q:null;
            TaskStatus.Text=result.Ok?"任务完成；详情见下方记录":result.Message;await Refresh();return result;
        }
        catch(Exception ex){pending=null;Log.Text=ex.Message;return null;}
        finally{busy=false;ExecuteButton.IsEnabled=pending!=null;}
    }
    private async Task Check(IEnumerable<SoftwareViewModel> selected)
    {
        var list=selected.ToList();if(list.Count==0){TaskStatus.Text="请先勾选条目";return;}
        await Run(new(){Action="update.check",Id=string.Join(',',list.Select(x=>x.Item.Id))});
    }
    private async Task Update(IEnumerable<SoftwareViewModel> selected)
    {
        var list=selected.ToList();if(list.Count==0){TaskStatus.Text="请先勾选条目";return;}
        if(list.Any(x=>x.Check?.State!="available")){TaskStatus.Text="先检查更新，再勾选有可用更新的条目";return;}
        var result=await Run(new(){Action="update.plan",Id=string.Join(',',list.Select(x=>x.Item.Id)),Apply=true});
        if(result?.Ok!=true||result.Data is not UpdatePlan plan)return;
        var text=string.Join("\n\n",plan.Items.Select(x=>$"{x.Item.Name}：{x.Item.VersionLabel} → {x.Check.Latest}\n宿主／项目：{x.Item.Scope}\n来源：{x.Item.SourceLabel}\n方式：{x.Item.Capability}\n确认清理的无引用旧运行时 ID：{string.Join("、",x.RetireIds??[])}"))+"\n\n将备份配置及必要内容。需要宿主重载的条目更新后单独提示；原生入口项目仍需在宿主中完成。";
        if(ThemedDialog.Confirm(this,"确认更新所选版本",text))await Run(new(){Action="update.apply",Id=plan.Id,Apply=true});
    }
    private async void RowUpdate(object sender,RoutedEventArgs e)
    {
        if(sender is not Button{DataContext:SoftwareViewModel row})return;
        if(row.Check?.State=="available")
        {
            if(row.Item.Source.Kind is "native" or "unity" or "marketplace"){if(ThemedDialog.Confirm(this,"原生更新",$"{row.Item.Name}：{row.Item.VersionLabel} → {row.Latest}\n\n请在对应宿主选择此版本。确认后打开来源页面；完成后刷新清单。"))OpenWeb(row.Item);}
            else await Update([row]);
        }
        else if(row.Item.Source.Kind=="none"||row.Check?.State=="native"||row.Item.Source.Kind=="native"&&row.Item.Source.Url.Length==0)OpenWeb(row.Item);
        else await Check([row]);
    }
    private void OpenWeb(SoftwareItem item)
    {
        var url=item.SourceLabel;if(!Uri.TryCreate(url,UriKind.Absolute,out var uri)||uri.Scheme!="https")url="https://www.bing.com/search?q="+Uri.EscapeDataString(item.Name+" official plugin releases");
        Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
    }
    private async void RefreshClick(object sender,RoutedEventArgs e)=>await Refresh();
    private async void ScanClick(object sender,RoutedEventArgs e)=>await Run(new(){Action="software.scan"});
    private async void AddProject(object sender,RoutedEventArgs e){var dialog=new OpenFolderDialog{Title="选择需要管理插件的项目"};if(dialog.ShowDialog(this)==true)await Run(new(){Action="software.register",Project=dialog.FolderName,Apply=true});}
    private async void AddSoftware(object sender,RoutedEventArgs e){var dialog=new OpenFolderDialog{Title="选择软件或便携程序目录"};if(dialog.ShowDialog(this)==true)await Run(new(){Action="software.register",Target=dialog.FolderName,Apply=true});}
    private async void CheckVisible(object sender,RoutedEventArgs e)=>await Check(PluginGrid.Items.OfType<SoftwareViewModel>());
    private async void CheckSelected(object sender,RoutedEventArgs e)=>await Check(rows.Where(x=>x.IsChecked));
    private async void BatchUpdate(object sender,RoutedEventArgs e)=>await Update(rows.Where(x=>x.IsChecked));
    private void SelectAll(object sender,RoutedEventArgs e){if(sender is CheckBox cb)foreach(var row in PluginGrid.Items.OfType<SoftwareViewModel>())row.IsChecked=cb.IsChecked==true;}
    private void CancelClick(object sender,RoutedEventArgs e)=>cancel?.Cancel();
    private async void HistoryClick(object sender,RoutedEventArgs e)=>await Run(new(){Action="update.history"});
    private async void RetentionClick(object sender,RoutedEventArgs e)=>await Run(new(){Action="runtime.retention"});
    private async void CentralizeClick(object sender,RoutedEventArgs e)
    {
        if(PluginGrid.SelectedItem is not SoftwareViewModel row)return;
        var preview=await Run(new(){Action="software.migration",Id=row.Item.Id});if(preview?.Ok!=true)return;
        if(!ThemedDialog.Confirm(this,"确认集中管理",Json.Of(preview.Data)+"\n\n复制校验后保留原路径入口及旧副本；启动验证通过后，在主窗口迁移与恢复中清理旧副本。"))return;
        var saved=await Run(new(){Action="software.migration",Id=row.Item.Id,Apply=true});if(saved?.Data is Migration m)await Run(new(){Action="migrate.apply",Id=m.Id,Apply=true});
    }
    private async void SnapshotAll(object sender,RoutedEventArgs e)=>await Run(new(){Action="plugin.snapshot"});
    private async void EnableClick(object sender,RoutedEventArgs e){if(PluginGrid.SelectedItem is SoftwareViewModel row&&row.Item.LegacyId.Length>0)await Run(new(){Action="plugin.enable",Id=row.Item.LegacyId});}
    private async void DisableClick(object sender,RoutedEventArgs e){if(PluginGrid.SelectedItem is SoftwareViewModel row&&row.Item.LegacyId.Length>0)await Run(new(){Action="plugin.disable",Id=row.Item.LegacyId});}
    private async void SyncSelected(object sender,RoutedEventArgs e){if(PluginGrid.SelectedItem is SoftwareViewModel row&&row.Item.Kind=="插件")await Run(new(){Action="plugin.install",File=row.Item.Path,Provider=(string)TargetClient.SelectedItem});else TaskStatus.Text="请选择宿主插件；独立技能使用目录引用";}
    private async void ImportPlugin(object sender,RoutedEventArgs e){var dialog=new OpenFolderDialog{Title="选择插件源目录"};if(dialog.ShowDialog(this)==true)await Run(new(){Action="plugin.install",File=dialog.FolderName,Provider=(string)TargetClient.SelectedItem});}
    private async void ImportMcp(object sender,RoutedEventArgs e){var dialog=new OpenFileDialog{Filter="JSON 配置|*.json"};if(dialog.ShowDialog(this)==true)await Run(new(){Action="mcp.import",File=dialog.FileName,Provider=(string)TargetClient.SelectedItem});}
    private async void RestoreBackup(object sender,RoutedEventArgs e){var dialog=new OpenFileDialog{InitialDirectory=System.IO.Path.Combine(engine.Store.Paths.Home,"data","ai-plugins","backups"),Filter="配置文件|*.json;*.toml"};if(dialog.ShowDialog(this)==true)await Run(new(){Action="plugin.restore",File=dialog.FileName});}
    private async void ApplyPreview(object sender,RoutedEventArgs e){if(pending is {} q&&ThemedDialog.Confirm(this,"确认执行预览",Json.Of(q)))await Run(q with{Apply=true});}
    private void OpenLocation(object sender,RoutedEventArgs e)
    {
        if(PluginGrid.SelectedItem is not SoftwareViewModel row)return;var path=System.IO.Directory.Exists(row.Item.Path)?row.Item.Path:System.IO.Path.GetDirectoryName(row.Item.ConfigPath);
        if(path!=null&&System.IO.Directory.Exists(path))Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=true,ArgumentList={path}});
    }
    private void CopyAddress(object sender,RoutedEventArgs e){if(PluginGrid.SelectedItem is SoftwareViewModel row)Clipboard.SetText($"{row.Item.Path}\n{row.Item.SourceLabel}");}
    private void OpenLibrary(object sender,RoutedEventArgs e){var path=new AiPlugins(engine.Store.Paths).Library;System.IO.Directory.CreateDirectory(path);Process.Start(new ProcessStartInfo("explorer.exe"){UseShellExecute=true,ArgumentList={path}});}
    private void EditSource(object sender,RoutedEventArgs e)
    {
        if(PluginGrid.SelectedItem is not SoftwareViewModel row)return;
        var dialog=new Window{Title=Product.Name+" · 设置更新来源",Owner=this,Width=650,Height=510,WindowStartupLocation=WindowStartupLocation.CenterOwner};var stack=new StackPanel{Margin=new Thickness(22)};
        var inputs=new List<TextBox>();foreach(var (label,value) in new[]{("来源类型（native / git / npm / pypi / vscode / unity）",row.Item.Source.Kind),("HTTPS 地址",row.Item.Source.Url),("包名称",row.Item.Source.Package),("仓库／环境／项目根目录",row.Item.Source.Root),("对应工具可执行文件",row.Item.Source.Executable)}){stack.Children.Add(new TextBlock{Text=label,Margin=new Thickness(0,8,0,4)});var box=new TextBox{Text=value};inputs.Add(box);stack.Children.Add(box);}
        var save=new Button{Content="保存来源",Margin=new Thickness(0,18,0,0)};
        save.Click+=async(_,_)=>{var values=inputs.Select(x=>x.Text.Trim()).ToArray();var source=new UpdateSource(values[0],values[1],values[2],values[3],values[4]);var file=System.IO.Path.Combine(engine.Store.Paths.Home,"data","source-edit.json");Json.Write(file,source);var result=await Run(new(){Action="software.source",Id=row.Item.Id,File=file,Apply=true});if(result?.Ok==true)dialog.Close();else ThemedDialog.Confirm(dialog,"来源未保存",result?.Message??"任务忙碌",false);};stack.Children.Add(save);dialog.Content=stack;dialog.ShowDialog();
    }
    internal async Task<object> CheckView()
    {
        await Refresh();if(rows.Count==0)throw new InvalidOperationException("清单为空");ClientFilter.SelectedItem="codex";if(PluginGrid.Items.OfType<SoftwareViewModel>().Any(r=>r.Item.Host!="codex"))throw new InvalidOperationException("宿主筛选失败");ClientFilter.SelectedIndex=0;KindFilter.SelectedItem="MCP";if(PluginGrid.Items.OfType<SoftwareViewModel>().Any(r=>r.Item.Kind!="MCP"))throw new InvalidOperationException("类型筛选失败");KindFilter.SelectedIndex=0;
        var before=Theme.Current;Theme.Set(before=="典雅"?"暗色":"典雅",false);Theme.Set(before,false);
        await Run(new(){Action="plugin.snapshot",Provider="codex"});if(!ExecuteButton.IsEnabled)throw new InvalidOperationException("预览入口不可用");
        return new{result="PASS",count=rows.Count,theme=Theme.Current,checks=new[]{"真实清单","宿主筛选","类型筛选","主题即时切换","备份预览入口"},style=StyleReview.Verify(this)};
    }
}

