using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using EnvManager.Core;
using Binding=EnvManager.Core.Binding;

namespace EnvManager.Desktop;
public partial class MainWindow:Window
{
    private Engine engine=null!;private List<Resource> resources=[];private CancellationTokenSource? cancel;private bool ready,busy;private readonly Dictionary<string,TextBox> fields=new();private string? selectedId;private long revision=-1;
    private List<EnvironmentRow> inventory=[];private List<Binding> bindings=[];private bool refreshing;private int selectionGeneration;
    public sealed record UiAction(string Label,string Command,string[] Fields,string Hint);
    private static readonly UiAction[] Actions=[
        new("查看已安装包","env.packages",["id"],"选中一个 Python 环境。"),
        new("查找可安装版本","runtime.versions",["name"],"语言填写 python、node 或 go。"),
        new("安装 / 更新语言版本","runtime.install",["name","version"],"填写完整版本。已有版本会复用；新版本不会替换项目绑定。"),
        new("创建 Python 环境","env.create",["name","id","file"],"选择 Python 解释器；依赖文件可选。请先在项目页面检查能否复用。"),
        new("创建 Conda 环境","env.create",["name","version","provider","file"],"管理器填写 micromamba；可导入 environment.yml。"),
        new("导出环境依赖","env.export",["id","file"],"选择输出 requirements.txt 或 environment.yml。"),
        new("删除已接管环境","remove",["id"],"先预览使用方。被项目绑定或正在运行的环境会保留。"),
        new("解析项目环境","resolve",["project"],"检查已有依赖，查找可以共用的环境。"),
        new("绑定项目环境","bind",["project","id"],"将选中的资源写入项目本地配置，多个资源ID用逗号分隔。"),
        new("解除项目绑定","unbind",["project","id"],"清空资源ID表示解除该项目的全部绑定。"),
        new("打开项目终端","shell",["project","id"],"终端加载项目绑定。可选 VS 资源ID以加载编译工具链。"),
        new("容器列表","container.list",[],"读取现有 Docker 引擎；未启动时显示连接错误。"),
        new("镜像列表","container.images",[],"查看已有镜像。"),
        new("构建镜像","container.build",["project","name"],"项目目录中需要 Dockerfile；名称填写镜像标签。"),
        new("启动容器","container.start",["id"],"输入容器名称或ID。"),
        new("停止容器","container.stop",["id"],"仅停止选定容器。"),
        new("查看容器日志","container.logs",["id"],"显示最近200行。"),
        new("删除镜像","container.image-remove",["id"],"只删除指定镜像，不强制删除使用中的镜像。"),
        new("Compose 启动","compose.up",["project","file"],"使用项目的 Compose 文件，文件路径可留空。"),
        new("Compose 停止","compose.down",["project","file"],"保留数据卷。"),
        new("Compose 构建","compose.build",["project","file"],"使用原项目配置构建。"),
        new("生成 Dev Container","devcontainer.generate",["project","name"],"名称填写带固定版本的镜像，例如 mcr.microsoft.com/devcontainers/python:1-3.12-bookworm。"),
        new("启动 Dev Container","devcontainer.up",["project"],"使用官方 Dev Container CLI。"),
        new("生成 Nix 配置","nix.generate",["project","name"],"语言填写 python、node、go。启用后生成真正的 flake.lock。"),
        new("首次启用 Nix / WSL","nix.enable",[],"按需在 F 盘建立开发发行版，复用现有 WSL。"),
        new("锁定 Nix 依赖","nix.lock",["project"],"需要已启用 Nix。"),
        new("允许项目 direnv","nix.allow",["project"],"仅允许当前项目的 .envrc 自动加载。"),
        new("导出环境巡检","doctor",["file"],"输出路径可选 .html 或 .json；敏感变量值会隐藏。"),
        new("清理候选 / 执行","cleanup",["name","id"],"先查询候选；名称可填 uv、pnpm、docker-dangling，或选定闲置环境ID。"),
        new("保存迁移计划","migrate.plan",["id","target"],"选中原资源。目标可留空使用统一目录。执行只保存计划，不移动数据。"),
        new("执行已保存迁移","migrate.apply",["id"],"此处填写迁移ID。复制校验后切换路径，旧副本保留。"),
        new("验证迁移项目","migrate.verify",["id","project","args"],"填写迁移ID。验证参数使用JSON数组，例如 [\"python.exe\",\"-m\",\"unittest\"]。"),
        new("清理已验证旧副本","migrate.commit",["id"],"仅允许清理验证通过的迁移旧副本。"),
        new("恢复迁移前目录","migrate.rollback",["id"],"旧副本未清理时可恢复，先退出使用目标环境的进程。"),
        new("检查语言版本更新","runtime.outdated",[],"查询 mise 已登记工具的可用更新；不会自动升级。"),
        new("统计环境文件大小","measure",["id"],"按文件逻辑大小统计；硬链接会影响实际磁盘占用，实际释放量以清理报告为准。"),
        new("已清理迁移恢复原目录","migrate.restore",["id"],"从共享目录复制回原盘并校验；目标副本暂时保留。"),
        new("清理已恢复 / 失败暂存","migrate.discard-stage",["id"],"原目录完整且目标未使用时才允许清理本次迁移暂存。"),
        new("在 Nix 环境执行命令","nix.run",["project","args"],"需先启用 Nix；命令填写 JSON 数组。"),
        new("Compose 日志","compose.logs",["project","file"],"查看所选 Compose 项目的近期日志。"),
        new("继续尚未切换的迁移","migrate.resume",["id"],"退出占用程序后重新核验暂存副本，再切换路径。"),
        new("打开 Nix 开发终端","nix.shell",["project"],"在已启用的专用 WSL 中打开该项目的 Nix 环境。"),
        new("重建失效环境候选","env.recover",["id","version"],"原环境保持不动。版本可填写已安装的同主次版本 Python；候选还需通过项目验收。"),
        new("接入已验证恢复环境","migrate.adopt",["id","target"],"选原失效环境，填写 F 盘恢复候选路径。保留旧副本，原项目路径转向恢复环境；继续项目验证后才能清理。"),
        new("查看最近操作记录","operations",[],"读取最近100条修改记录，包含结果、时间和失败原因。")
    ];
    public MainWindow()
    {
        InitializeComponent();engine=new();RootLabel.Text=engine.Store.Paths.Root;ActionBox.ItemsSource=Actions;ActionBox.SelectedIndex=0;
        engine.Runner.Output+=line=>Dispatcher.BeginInvoke(()=>{Output.AppendText(line+Environment.NewLine);Output.ScrollToEnd();});
        CategoryFilter.ItemsSource=new[]{"全部语言与平台"}.Concat(EnvironmentInventory.Categories.Where(c=>c is not ("项目" or "迁移记录")));CategoryFilter.SelectedIndex=0;
        ThemePicker.ItemsSource=new[]{"典雅","暗色"};ThemePicker.SelectedItem=Theme.Current;
        Theme.Changed+=SyncTheme;Closed+=(_,_)=>Theme.Changed-=SyncTheme;
        ready=true;Loaded+=async(_,_)=>await RefreshData();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};timer.Tick+=async(_,_)=>{if(!busy&&engine.Store.Revision!=revision)await RefreshData(false);};timer.Start();Closed+=(_,_)=>{timer.Stop();cancel?.Cancel();};
    }
    private async Task RefreshData(bool scanState=true)
    {
        if(refreshing)return;refreshing=true;
        try
        {
            var snapshot=await Task.Run(()=>{var rs=engine.SnapshotResources();var bs=engine.Store.All<Binding>("binding");var ms=engine.Store.All<Migration>("migration");return (rs,bs,ms,rows:EnvironmentInventory.Build(rs,bs,ms),rev:engine.Store.Revision);});
            resources=snapshot.rs;bindings=snapshot.bs;inventory=snapshot.rows;revision=snapshot.rev;
            ResourceCount.Text=resources.Count(EnvironmentInventory.IsEnvironment).ToString();ProjectCount.Text=bindings.Count.ToString();IssueCount.Text=(resources.Count(r=>r.Status is not ("ready" or "container-unverified"))+snapshot.ms.Count(m=>m.State is "planned" or "failed" or "switched")).ToString();DiskFree.Text=$"{new System.IO.DriveInfo(System.IO.Path.GetPathRoot(engine.Store.Paths.Root)!).AvailableFreeSpace/1073741824.0:F1} GB";
            var file=System.IO.Path.Combine(engine.Store.Paths.Registry,"scan-state.json");
            ScanSummary.Text="重新扫描会发现外部新增、更新和删除；扫描共享目录、工作目录及已知工具安装位置。";
            if(System.IO.File.Exists(file))try{using var state=JsonDocument.Parse(System.IO.File.ReadAllText(file));ScanSummary.Text=$"上次扫描：{state.RootElement.GetProperty("completedAt").GetDateTimeOffset().ToLocalTime():yyyy-MM-dd HH:mm:ss}  ·  {state.RootElement.GetProperty("scope").GetString()}  ·  {state.RootElement.GetProperty("errors").GetArrayLength()} 项读取提示";}catch(JsonException){}
            Filter();if(!busy)Status.Text=$"已刷新 · {resources.Count} 条登记记录 · 修订 {revision}";
        }
        finally{refreshing=false;}
    }
    private void Filter()
    {
        if(!ready)return;var text=Search.Text.Trim();IEnumerable<EnvironmentRow> list=inventory;
        if(Navigation.SelectedIndex==0&&ShowAuxiliary.IsChecked!=true)list=list.Where(r=>EnvironmentInventory.IsEnvironment(r.Resource));
        if(Navigation.SelectedIndex==1)list=list.Where(r=>r.Resource.Kind is "tool" or "system" or "sdk");
        if(Navigation.SelectedIndex==3)list=list.Where(r=>r.Category=="Docker / WSL / Nix"||r.Resource.Platform=="linux");
        if(Navigation.SelectedIndex==4)list=list.Where(r=>r.Resource.Kind is "cache" or "model-cache"||r.Resource.Status is not ("ready" or "container-unverified"));
        if(Navigation.SelectedIndex==2)list=bindings.Select(b=>new EnvironmentRow(new Resource{Id=b.Project,Name=System.IO.Path.GetFileName(b.Project),Kind="project",Path=b.Project,Version=$"{b.Resources.Count} 项绑定"},"项目",System.IO.Path.GetFileName(b.Project),[b.Project],[]));
        if(Navigation.SelectedIndex==5)list=engine.Store.All<Migration>("migration").Select(m=>new EnvironmentRow(new Resource{Id=m.Id,Kind="migration",Path=m.Source+" → "+m.Target,Status=m.State,Reason=m.Validation,Bytes=m.Bytes},"迁移记录",System.IO.Path.GetFileName(m.Source),[],[]));
        if(Navigation.SelectedIndex is not (2 or 5)&&CategoryFilter.SelectedIndex>0)list=list.Where(r=>r.Category==(string)CategoryFilter.SelectedItem);
        if(text.Length>0)list=list.Where(r=>r.SearchText.Contains(text,StringComparison.OrdinalIgnoreCase));
        var rows=list.ToList();var previous=selectedId;var view=CollectionViewSource.GetDefaultView(rows);view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(EnvironmentRow.Category)));ResourcesGrid.ItemsSource=view;
        ListCount.Text=$"显示 {rows.Count} 项";ResourcesGrid.SelectedItem=rows.FirstOrDefault(r=>r.Id==previous)??rows.FirstOrDefault();if(rows.Count==0)ClearDetails();
    }
    private void Navigate(object sender,SelectionChangedEventArgs e)
    {
        if(!ready)return;PageTitle.Text=((ListBoxItem)Navigation.SelectedItem).Content.ToString();
        PageDescription.Text=Navigation.SelectedIndex switch{2=>"记录项目使用的实际环境，切换 AI 时继续复用。",3=>"容器使用现有 Docker；Linux 环境在所属容器内验证。",4=>"先查看影响范围，再清理不再使用的资源。",5=>"复制、校验、切换、验证，最后清理旧副本。",_=>"按语言与平台查看安装位置、版本、开发包和引用项目。"};
        CategoryFilter.SelectedIndex=0;
        ActionBox.SelectedIndex=Navigation.SelectedIndex switch{2=>7,3=>11,4=>27,5=>30,_=>0};Filter();
        if(Navigation.SelectedIndex==2)Output.Text=Json.Of(engine.Store.All<Binding>("binding"));
        if(Navigation.SelectedIndex==5)Output.Text=Json.Of(engine.Store.All<Migration>("migration"));
    }
    private void FilterChanged(object sender,TextChangedEventArgs e)=>Filter();
    private void CategoryChanged(object sender,SelectionChangedEventArgs e)=>Filter();
    private void AuxiliaryChanged(object sender,RoutedEventArgs e)=>Filter();
    private void ClearDetails(){selectionGeneration++;SelectionTitle.Text="选择环境查看开发包与引用项目";PackagesGrid.ItemsSource=null;ProjectsList.ItemsSource=null;EnvironmentDetails.Clear();PackageHint.Text="";PackageTab.Header="已安装开发包";ProjectTab.Header="引用项目";}
    private async void SelectedResource(object sender,SelectionChangedEventArgs e)
    {
        if(ResourcesGrid.SelectedItem is not EnvironmentRow row)return;var r=row.Resource;var generation=++selectionGeneration;
        selectedId=r.Id;SelectionTitle.Text=row.DisplayName+"  ·  "+row.VersionLabel;ProjectsList.ItemsSource=row.Projects;ProjectTab.Header=$"引用项目（{row.Projects.Length}）";PackagesGrid.ItemsSource=null;PackageTab.Header="已安装开发包";PackageHint.Text="正在读取当前包清单…";
        EnvironmentDetails.Text=$"分类：{row.Category}\n名称：{row.DisplayName}\n版本：{row.VersionLabel}\n安装位置：{r.Path}\n启动文件：{r.Executable}\n状态：{row.StatusLabel}\n管理方式：{row.ScopeLabel} / {r.Provider}\n平台：{r.Platform}\n资源 ID：{r.Id}\n{r.Reason}";
        if(r.Kind=="project"){if(fields.TryGetValue("project",out var project))project.Text=r.Path;EnvironmentDetails.Text=Json.Of(engine.Store.Get<Binding>("binding",r.Path));PackageHint.Text="在环境列表中选择具体环境查看开发包。";return;}
        if(fields.TryGetValue("id",out var input))input.Text=r.Id;
        try{var packages=await Task.Run(()=>EnvironmentInventory.ReadPackages(r,resources,bindings));if(generation!=selectionGeneration)return;PackagesGrid.ItemsSource=packages.Packages;PackageTab.Header=$"已安装开发包（{packages.Packages.Count}）";PackageHint.Text=packages.Notes.Count>0?string.Join("；",packages.Notes):"读取实际安装文件；基础解释器同时展示其关联虚拟环境的包。";}
        catch(Exception ex){if(generation==selectionGeneration)PackageHint.Text="包清单读取失败："+ex.Message;}
    }
    private void ActionChanged(object sender,SelectionChangedEventArgs e)
    {
        if(ActionBox.SelectedItem is not UiAction action||Fields==null)return;Fields.Children.Clear();fields.Clear();Hint.Text=action.Hint;
        var labels=new Dictionary<string,string>{{"id","资源 / 容器 / 迁移 ID"},{"project","项目目录"},{"name","语言 / 名称 / 镜像"},{"version","版本"},{"provider","管理器"},{"file","文件路径（可选）"},{"target","迁移目标（可选）"},{"args","验证命令 JSON 数组"}};
        foreach(var key in action.Fields)
        {
            var panel=new StackPanel{Width=key is "project" or "file" or "target" or "args"?310:210,Margin=new Thickness(0,0,12,8)};panel.Children.Add(new TextBlock{Text=labels[key],Margin=new Thickness(0,0,0,5)});
            var box=new TextBox{Text=key=="id"?selectedId??"":key=="provider"?"micromamba":""};panel.Children.Add(box);Fields.Children.Add(panel);fields[key]=box;
        }
    }
    private Request Request(bool apply)
    {
        string? Get(string k)=>fields.TryGetValue(k,out var v)&&!string.IsNullOrWhiteSpace(v.Text)?v.Text.Trim():null;
        return new(){Action=((UiAction)ActionBox.SelectedItem).Command,Id=Get("id"),Project=Get("project"),Name=Get("name"),Version=Get("version"),Provider=Get("provider"),File=Get("file"),Target=Get("target"),Args=Get("args") is {} a?Json.Read<string[]>(a):[],Apply=apply};
    }
    private async Task Perform(Request request)
    {
        if(busy)return;busy=true;cancel=new();PreviewButton.IsEnabled=false;ApplyButton.IsEnabled=false;ScanButton.IsEnabled=false;RefreshButton.IsEnabled=false;Progress.Visibility=Visibility.Visible;StopScanButton.Visibility=Visibility.Visible;OutputPanel.IsExpanded=request.Action!="scan";Output.Clear();Status.Text=request.Action=="scan"?"正在重新扫描安装位置、版本和项目关系…":"正在处理…";
        string message;
        try{var result=await Task.Run(()=>engine.Execute(request,cancel.Token));Output.AppendText("\n"+Json.Of(result));message=result.Ok&&request.Action=="scan"?"扫描完成，安装版本和项目关系已更新。":result.Message;if(!result.Ok)OutputPanel.IsExpanded=true;}
        catch(Exception ex){Output.AppendText(ex.Message);message="操作未完成："+ex.Message;}
        finally{busy=false;Progress.Visibility=Visibility.Collapsed;StopScanButton.Visibility=Visibility.Collapsed;PreviewButton.IsEnabled=true;ApplyButton.IsEnabled=true;ScanButton.IsEnabled=true;RefreshButton.IsEnabled=true;cancel?.Dispose();cancel=null;await RefreshData(false);}
        Status.Text=message;
    }
    private async void PreviewClick(object sender,RoutedEventArgs e){try{await Perform(Request(false));}catch(Exception ex){ThemedDialog.Confirm(this,"操作提示",ex.Message,false);}}
    private async void ApplyClick(object sender,RoutedEventArgs e)
    {
        try{var q=Request(true);if(q.Action is "remove" or "cleanup" or "migrate.commit" or "container.image-remove")if(!ThemedDialog.Confirm(this,"确认所选操作","执行所选清理或删除操作？被引用或受保护的资源会保留。"))return;await Perform(q);}catch(Exception ex){ThemedDialog.Confirm(this,"操作提示",ex.Message,false);}
    }
    private async void RefreshClick(object sender,RoutedEventArgs e)=>await RefreshData();
    private async void ScanClick(object sender,RoutedEventArgs e)=>await Perform(new(){Action="scan"});
    private void CancelClick(object sender,RoutedEventArgs e)=>cancel?.Cancel();
    private void OpenRoot(object sender,RoutedEventArgs e)=>Process.Start(new ProcessStartInfo("explorer.exe",engine.Store.Paths.Root){UseShellExecute=true});
    private void OpenPlugins(object sender,RoutedEventArgs e)=>new PluginWindow(engine){Owner=this}.Show();
    private void OpenSoftware(object sender,RoutedEventArgs e)=>new PluginWindow(engine,true){Owner=this}.Show();
    private void ThemeChanged(object sender,SelectionChangedEventArgs e){if(ready&&ThemePicker.SelectedItem is string name)Theme.Set(name);}
    private void SyncTheme(string name)=>ThemePicker.SelectedItem=name;
    internal async Task<object> CheckInventoryView()
    {
        await RefreshData();var checks=new List<string>();
        List<EnvironmentRow> Visible()=>ResourcesGrid.Items.OfType<EnvironmentRow>().ToList();
        void Check(bool pass,string label){if(!pass)throw new InvalidOperationException(label);checks.Add(label);}
        Navigation.SelectedIndex=0;CategoryFilter.SelectedIndex=0;Search.Clear();ShowAuxiliary.IsChecked=false;
        Check(Visible().Count>0&&Visible().All(r=>EnvironmentInventory.IsEnvironment(r.Resource)),"首页优先列出环境与工具");
        CategoryFilter.SelectedItem="Python";Check(Visible().Count>1&&Visible().All(r=>r.Category=="Python"),"Python 分类筛选");
        Check(Visible().Where(r=>r.Resource.Kind=="runtime").Select(r=>r.VersionLabel).Distinct().Count()>1,"多个 Python 版本分别列出");
        var row=Visible().First(r=>r.Projects.Length>0&&r.Resource.Kind=="runtime");ResourcesGrid.SelectedItem=row;
        for(var i=0;i<100&&PackagesGrid.ItemsSource==null;i++)await Task.Delay(100);
        Check(ProjectsList.Items.Count==row.Projects.Length&&ProjectsList.Items.Count>0,"选中环境显示引用项目");
        Check(PackagesGrid.Items.Count>0,"选中解释器显示已安装及关联环境开发包");
        CategoryFilter.SelectedItem="Node.js";var primary=Visible().Count;ShowAuxiliary.IsChecked=true;
        Check(Visible().Count>primary&&Visible().Any(r=>r.Resource.Kind=="node_modules"),"项目依赖目录按需显示");
        CategoryFilter.SelectedItem=".NET";ShowAuxiliary.IsChecked=false;
        Check(Visible().Count(r=>r.Resource.Name==".NET SDK")>=2,".NET 多个 SDK 版本独立展示");
        var path=Visible().First().Path;Search.Text=path;Check(Visible().Count>0&&Visible().All(r=>r.SearchText.Contains(path,StringComparison.OrdinalIgnoreCase)),"安装路径搜索");
        Search.Clear();CategoryFilter.SelectedIndex=0;
        return new{result="PASS",checks,environmentRows=Visible().Count,resources=resources.Count,style=StyleReview.Verify(this)};
    }
}

