using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace EnvManager.Core;

public sealed record UpdateSource(string Kind="native",string Url="",string Package="",string Root="",string Executable="");
public sealed record SoftwareItem
{
    public string Id {get;init;}="";
    public string LegacyId {get;init;}="";
    public string Name {get;init;}="";
    public string Version {get;init;}="";
    public string Path {get;init;}="";
    public string Category {get;init;}="";
    public string Kind {get;init;}="";
    public string Host {get;init;}="";
    public string Project {get;init;}="";
    public string ConfigPath {get;init;}="";
    public string Website {get;init;}="";
    public string Management {get;init;}="登记复用";
    public string Note {get;init;}="";
    public bool Enabled {get;init;}=true;
    public UpdateSource Source {get;init;}=new();
    public string PhysicalKey=>Directory.Exists(Path)?SoftwareCatalog.Physical(Path):Path;
    public string VersionLabel=>Version.Length==0?"未知":Version;
    public string Scope=>Project.Length>0?Project:Host;
    public string SourceLabel=>Source.Url.Length>0?Source.Url:Website;
    public string Capability=>Source.Kind is "native" or "unity" or "marketplace"?"原生入口":Source.Kind=="none"?"待配置来源":"可确认更新";
}

public sealed class SoftwareCatalog(Engine engine)
{
    private Store Store=>engine.Store;
    public static string Physical(string path)
    {try{return Files.PhysicalPath(path);}catch(UnauthorizedAccessException){return System.IO.Path.GetFullPath(path);}}
    public static JsonObject ReadObject(string file)
    {
        if(!File.Exists(file))return new();
        try{return JsonNode.Parse(File.ReadAllText(file).TrimStart('\uFEFF')) as JsonObject??new();}
        catch(Exception ex) when(ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException){return new();}
    }
    public static string Text(JsonNode? node)=>node is JsonValue?node.ToString():"";
    private static IEnumerable<string> Dirs(string path)
    {try{return Directory.Exists(path)?Directory.GetDirectories(path).Where(p=>!System.IO.Path.GetFileName(p).Contains(".envmanager-",StringComparison.OrdinalIgnoreCase)).ToArray():[];}catch(UnauthorizedAccessException){return [];}}
    public static string Web(string? value)=>Uri.TryCreate(value,UriKind.Absolute,out var u)&&u.Scheme=="https"?u.GetComponents(UriComponents.SchemeAndServer|UriComponents.PathAndQuery,UriFormat.UriEscaped):"";
    private static string VersionOf(string file)
    {try{return File.Exists(file)?FileVersionInfo.GetVersionInfo(file).ProductVersion??"":"";}catch{return "";}}
    public object Execute(Request q)=>q.Action switch
    {
        "software.list"=>List(),
        "software.scan"=>Discover(),
        "software.register"=>Register(q),
        "software.source"=>SetSource(q),
        "software.migration"=>MigrationPlan(q),
        "software.forget"=>Forget(q),
        _=>throw new ArgumentException("未知软件操作")
    };
    private object Forget(Request q)
    {
        var r=Store.Get<Resource>("resource",q.Id??"")??throw new ArgumentException("资源未登记");
        if(engine.References(r.Id).Count>0||Store.All<Migration>("migration").Any(m=>m.ResourceId==r.Id&&m.State is "copying" or "switched" or "verified"))throw new InvalidOperationException("资源仍被引用或有未完成迁移");
        if(q.Apply)Store.Remove("resource",r.Id);return new{r.Id,applied=q.Apply,note="仅移除登记，不删除软件文件"};
    }
    private object MigrationPlan(Request q)
    {
        var selected=List().SingleOrDefault(x=>x.Id==q.Id)??throw new ArgumentException("选择一个软件或独立技能");
        var r=Store.Get<Resource>("resource",selected.Id);
        if(selected.Kind=="技能")
        {
            if(selected.Source.Kind=="git"||selected.Path.Contains("\\.system\\",StringComparison.OrdinalIgnoreCase)||Files.Within(Physical(selected.Path),Store.Paths.Home))throw new InvalidOperationException("宿主系统技能、Git 仓库内或管理程序自身的技能保留原目录引用");
            var physical=Physical(selected.Path);var id=selected.Id[6..];r=Store.Get<Resource>("resource",id)??new Resource{Id=id,Name=selected.Name,Kind="skill",Path=physical,Category="插件／技能／MCP",Installation="portable",Reason="独立技能目录；保留所有客户端兼容入口"};
            if(q.Apply)Store.Put("resource",r.Id,r);
            if(!q.Apply)return new{resource=r,target=System.IO.Path.Combine(Store.Paths.Root,"skills",r.Name+"-"+r.Id),bytes=Files.Size(r.Path),applied=false};
        }
        if(r==null)throw new ArgumentException("该条目由宿主／项目管理，不支持单独迁移");
        return new Migrator(engine).Execute(new(){Action="migrate.plan",Id=r.Id,Apply=q.Apply},default).GetAwaiter().GetResult();
    }
    private object Register(Request q)
    {
        if(q.Project is {} project)
        {
            project=System.IO.Path.GetFullPath(project);if(!Directory.Exists(project))throw new DirectoryNotFoundException(project);
            if(q.Apply)Store.Put("software-project",Resource.Key(project),new RegisteredProject(project));
            return new{project,applied=q.Apply};
        }
        var path=System.IO.Path.GetFullPath(q.Target??q.File??throw new ArgumentException("提供 --target 软件目录，或 --project 项目目录"));
        if(!Directory.Exists(path))throw new DirectoryNotFoundException(path);
        var executable=Directory.GetFiles(path,"*.exe").FirstOrDefault()??"";
        var portable=File.Exists(System.IO.Path.Combine(path,"portable.txt"));
        var resource=new Resource{Id=Resource.Key(path),Name=q.Name??System.IO.Path.GetFileName(path),Path=path,Executable=executable,Version=VersionOf(executable),Kind="software",Category="其他工具与平台",Installation=portable?"portable":"unknown",Protected=!portable,Reason=portable?"存在 portable.txt；迁移前需启动验证":"手动登记；便携性尚未确认"};
        if(q.Apply)Store.Put("resource",resource.Id,resource);return resource;
    }
    private object SetSource(Request q)
    {
        var item=List().SingleOrDefault(x=>x.Id==q.Id)??throw new ArgumentException("条目不存在");
        var source=q.File!=null?Json.Read<UpdateSource>(File.ReadAllText(q.File)):new UpdateSource(q.Provider??"native",Web(q.Target),q.Name??"",item.Source.Root,item.Source.Executable);
        if(!new[]{"native","none","git","npm","pypi","vscode","unity","runtime","marketplace"}.Contains(source.Kind))throw new ArgumentException("不支持的来源类型");
        if(source.Url.Length>0&&Web(source.Url).Length==0)throw new ArgumentException("更新来源必须是 HTTPS 地址");
        if(source.Kind=="git"&&(!Directory.Exists(System.IO.Path.Combine(source.Root,".git"))&&!File.Exists(System.IO.Path.Combine(source.Root,".git"))))throw new ArgumentException("Git 来源需要本地仓库根目录");
        if(source.Kind is "npm" or "pypi"&&source.Package.Length==0)throw new ArgumentException("包来源需要包名称");
        if(source.Kind=="runtime"&&item.Kind!="runtime")throw new ArgumentException("运行时来源只能用于运行时条目");
        if(q.Apply)Store.Put("update-source",item.Id,new SourceOverride(item.Id,source));
        return new{item.Id,source,applied=q.Apply};
    }
    public List<Resource> Discover()
    {
        var found=new List<Resource>();
        void Add(string name,string version,string path,string exe,string category,string website,bool installed,string reason="")
        {
            path=path.Trim('"').TrimEnd('\\');if(!Directory.Exists(path))return;
            var physical=Physical(path);var old=Store.All<Resource>("resource").FirstOrDefault(x=>x.Path.Equals(path,StringComparison.OrdinalIgnoreCase)||Directory.Exists(x.Path)&&Physical(x.Path).Equals(physical,StringComparison.OrdinalIgnoreCase));
            var portable=!installed&&(File.Exists(System.IO.Path.Combine(path,"portable.txt"))||System.IO.Path.GetFileName(path).Contains("portable",StringComparison.OrdinalIgnoreCase));
            var java=System.IO.Path.Combine(path,"bin","java.exe");var javaRuntime=name.StartsWith("Java",StringComparison.OrdinalIgnoreCase)&&File.Exists(java);
            var preserve=old?.Kind is "runtime" or "system" or "tool" or "sdk";
            var r=(old??new Resource{Id=Resource.Key(path),Path=path}) with{Name=javaRuntime?"java":preserve?old!.Name:name,Kind=javaRuntime?"runtime":preserve?old!.Kind:"software",Version=javaRuntime?Scanner.Version(java):version.Length>0?version:VersionOf(exe),Executable=javaRuntime?java:preserve&&File.Exists(old!.Executable)?old.Executable:exe,Category=category,Website=website,Protected=installed||!portable,Installation=installed?"installed":portable?"portable":"unknown",Reason=reason.Length>0?reason:installed?"由原安装器维护，保留原址":portable?"便携程序候选，迁移需验证关联数据":"未确认便携性，保留原址",Status="ready"};
            Store.Put("resource",r.Id,r);found.Add(r);
        }
        foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine})foreach(var prefix in new[]{@"Software\Microsoft\Windows\CurrentVersion\Uninstall",@"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"})
        {
            using var root=hive.OpenSubKey(prefix);if(root==null)continue;
            foreach(var key in root.GetSubKeyNames())
            {
                using var entry=root.OpenSubKey(key);var name=entry?.GetValue("DisplayName")?.ToString()??"";var details=Classify(name);if(details==null)continue;
                var location=(entry?.GetValue("InstallLocation")?.ToString()??"").Trim('"');
                var icon=entry?.GetValue("DisplayIcon")?.ToString()??"";var iconPath=Regex.Match(icon,"^\"([^\"]+)\"|^(.+?)(?:,\\d+)?$");var exe=iconPath.Groups[1].Success?iconPath.Groups[1].Value:iconPath.Groups[2].Value;
                if(location.Length==0&&File.Exists(exe))location=System.IO.Path.GetDirectoryName(exe)!;
                if(location.Length>0)Add(name,entry?.GetValue("DisplayVersion")?.ToString()??"",location,File.Exists(exe)?exe:"",details.Value.category,details.Value.web,true);
            }
        }
        foreach(var r in Store.All<Resource>("resource").Where(x=>x.Name=="Visual Studio"))
        {Store.Put("resource",r.Id,r with{Category="软件开发",Website="https://visualstudio.microsoft.com/",Installation="installed"});}
        var user=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach(var mcp in new AiPlugins(Store.Paths).List("codex").Where(x=>x.Kind=="MCP"))
        {
            var exe=mcp.Path.Trim('"','\'');if(exe.Contains("WindowsApps",StringComparison.OrdinalIgnoreCase)&&File.Exists(exe))Add("Codex / ChatGPT",Regex.Match(exe,@"OpenAI\.Codex_([\d.]+)_").Groups[1].Value,System.IO.Path.GetDirectoryName(exe)!,exe,"AI 客户端","https://chatgpt.com/",true,"Microsoft Store 安装，保留包目录");
        }
        foreach(var (name,path,exe,category,web,installed) in new[]{
            ("DBX",@"E:\soft\DBX","dbx.exe","数据库","",true),
            ("DBX Portable",@"E:\soft\DBX\DBX_0.6.17_x64-portable","dbx.exe","数据库","",false),
            ("岳阳 PS",@"E:\soft\YueYangPS","岳阳PS.exe","三维与图像","",false),
            ("Android SDK",System.IO.Path.Combine(Store.Paths.Root,"tools","android-sdk"),@"cmdline-tools\latest\bin\sdkmanager.bat","安卓工具链","https://developer.android.com/tools",true),
            ("VS Code",System.IO.Path.Combine(user,@"AppData\Local\Programs\Microsoft VS Code"),"Code.exe","软件开发","https://code.visualstudio.com/",true)})
            if(Directory.Exists(path)&&!found.Any(x=>x.Path.Equals(path,StringComparison.OrdinalIgnoreCase)))Add(name,"",path,System.IO.Path.Combine(path,exe),category,web,installed);
        foreach(var sdk in new[]{System.IO.Path.Combine(Store.Paths.Root,"tools","android-sdk"),Environment.GetEnvironmentVariable("ANDROID_HOME")??"",System.IO.Path.Combine(user,"AppData","Local","Android","Sdk")}.Where(Directory.Exists).Distinct())
        foreach(var ndk in Dirs(System.IO.Path.Combine(sdk,"ndk")))Add("Android NDK",System.IO.Path.GetFileName(ndk),ndk,System.IO.Path.Combine(ndk,"ndk-build.cmd"),"安卓工具链","https://developer.android.com/ndk",true,"项目按完整 NDK 版本引用；不自动清理其他版本");
        using(var epic=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\EpicGames\Unreal Engine"))if(epic!=null)foreach(var v in epic.GetSubKeyNames())
        {using var k=epic.OpenSubKey(v);var p=k?.GetValue("InstalledDirectory")?.ToString()??"";if(p.Length>0)Add("Unreal Engine",v,p,System.IO.Path.Combine(p,@"Engine\Binaries\Win64\UnrealEditor.exe"),"游戏开发","https://www.unrealengine.com/",true);}
        var editorFile=System.IO.Path.Combine(user,@"AppData\Roaming\UnityHub\editors-v2.json");
        if(File.Exists(editorFile))try{var n=JsonNode.Parse(File.ReadAllText(editorFile));var entries=n as JsonArray??n?["data"] as JsonArray;foreach(var e in entries??new JsonArray()){var exe=Text(e?["location"]);if(File.Exists(exe))Add("Unity",Text(e?["version"]),System.IO.Path.GetDirectoryName(exe)!,exe,"游戏开发","https://unity.com/",true);}}catch(System.Text.Json.JsonException){}
        return found;
    }
    private static (string category,string web)? Classify(string name)
    {
        if(Regex.IsMatch(name,@"^(Codex|ChatGPT|WorkBuddy|Claude)(\b|\+)",RegexOptions.IgnoreCase))return("AI 客户端",name.StartsWith("WorkBuddy")?"https://www.workbuddy.cn/":name.StartsWith("Claude")?"https://claude.ai/":"https://chatgpt.com/");
        if(name.StartsWith("Microsoft Visual Studio Code"))return("软件开发","https://code.visualstudio.com/");
        if(name=="DBX")return("数据库","");
        if(name.StartsWith("Blender"))return("三维与图像","https://www.blender.org/");
        if(Regex.IsMatch(name,@"^Unity(?: Hub| \d)"))return("游戏开发","https://unity.com/");
        if(name.StartsWith("Unreal Engine"))return("游戏开发","https://www.unrealengine.com/");
        if(Regex.IsMatch(name,@"^(Java|JDK|Eclipse Temurin|Microsoft Build of OpenJDK|Android Studio)"))return("安卓工具链","https://developer.android.com/studio");
        return null;
    }
    public List<SoftwareItem> List()
    {
        var items=new List<SoftwareItem>();var resources=Store.All<Resource>("resource");
        foreach(var r in resources.Where(x=>x.Kind=="software"||x.Kind=="runtime"||x.Name is "Visual Studio" or "docker" or "java" or "jdk"))
        {
            var managedRuntime=r.Kind=="runtime"&&r.Provider=="mise"&&!r.Protected;
            items.Add(new(){Id=r.Id,Name=r.Name,Version=r.Version,Path=r.Path,Category=r.Category.Length>0?r.Category:EnvironmentInventory.Category(r),Kind=r.Kind,Website=r.Website,Management=r.Protected?"原址引用":r.Managed||r.Installation=="portable"&&Files.Within(r.Path,Store.Paths.Root)?"集中管理":"登记复用",Note=r.Reason,Source=managedRuntime?new("runtime","https://mise.jdx.dev/",r.Name,r.Path,r.Executable):new("native",r.Website)});
        }
        try{foreach(var plugin in new AiPlugins(Store.Paths).List())items.Add(FromPlugin(plugin));}catch(Exception ex) when(ex is IOException or System.Text.Json.JsonException){items.Add(new(){Id="scan-error:ai",Name="AI 插件读取提示",Note=ex.Message,Category="插件／技能／MCP",Source=new("none")});}
        var user=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach(var p in Dirs(System.IO.Path.Combine(user,".agents","skills")))if(File.Exists(System.IO.Path.Combine(p,"SKILL.md")))items.Add(LocalSkill(p,"共享技能"));
        foreach(var dir in Dirs(System.IO.Path.Combine(user,".vscode","extensions")))
        {
            var m=ReadObject(System.IO.Path.Combine(dir,"package.json"));var package=Text(m["publisher"])+"."+Text(m["name"]);if(package==".")continue;
            var link="https://marketplace.visualstudio.com/items?itemName="+Uri.EscapeDataString(package);
            items.Add(new(){Id="vscode:"+package,Name=package,Version=Text(m["version"]),Path=dir,Kind="IDE 扩展",Category="插件／技能／MCP",Host="VS Code",Website=link,Source=new("vscode",link,package,"",FindCode(resources))});
        }
        var blenderRoot=System.IO.Path.Combine(user,"AppData","Roaming","Blender Foundation","Blender");
        foreach(var version in Dirs(blenderRoot))
        {
            foreach(var repo in Dirs(System.IO.Path.Combine(version,"extensions")))foreach(var addon in Dirs(repo))
            {
                var manifest=System.IO.Path.Combine(addon,"blender_manifest.toml");if(!File.Exists(manifest))continue;var t=File.ReadAllText(manifest);
                string Field(string name)=>Regex.Match(t,"(?m)^\\s*"+name+"\\s*=\\s*[\"']([^\"']+)").Groups[1].Value;
                items.Add(new(){Id="blender:"+Resource.Key(addon),Name=Field("name"),Version=Field("version"),Path=addon,Host="Blender "+System.IO.Path.GetFileName(version),Kind="Blender 扩展",Category="插件／技能／MCP",Website=Web(Field("website")),Source=new("native",Web(Field("website"))),Note="通过 Blender 扩展管理器更新并验证加载"});
            }
            foreach(var addon in Dirs(System.IO.Path.Combine(version,"scripts","addons")))
            {var init=System.IO.Path.Combine(addon,"__init__.py");if(!File.Exists(init))continue;var t=File.ReadAllText(init);var v=Regex.Match(t,"[\"']version[\"']\\s*:\\s*\\(([^)]+)\\)").Groups[1].Value.Replace(" ","").Replace(',','.').Trim('.');items.Add(new(){Id="blender:"+Resource.Key(addon),Name=System.IO.Path.GetFileName(addon),Version=v,Path=addon,Host="Blender "+System.IO.Path.GetFileName(version),Kind="Blender 插件",Category="插件／技能／MCP",Source=GitSource(addon),Note="旧式 Blender 插件；更新后需要宿主验证"});}
        }
        foreach(var r in resources.Where(r=>r.Kind is "venv" or "conda"&&r.Name.Contains("mcp",StringComparison.OrdinalIgnoreCase)))
        foreach(var pkg in Scanner.Packages(r.Path).Where(p=>p.Key.Contains("mcp",StringComparison.OrdinalIgnoreCase)))
            items.Add(new(){Id="pypi:"+r.Id+":"+pkg.Key,Name=pkg.Key,Version=pkg.Value,Path=r.Path,Host=r.Name,Kind="Python 工具",Category="插件／技能／MCP",Source=new("pypi","https://pypi.org/project/"+pkg.Key+"/",pkg.Key,r.Path,r.Executable),Note="更新指定工具环境，不改动其他共享环境"});
        var projects=Store.All<Binding>("binding").Select(x=>x.Project).Concat(Store.All<RegisteredProject>("software-project").Select(x=>x.Path)).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach(var project in projects.Where(Directory.Exists))try{items.AddRange(ProjectItems(project));}catch(Exception ex) when(ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException){items.Add(new(){Id="project-error:"+Resource.Key(project),Name="项目读取提示",Project=project,Note=ex.Message,Category="插件／技能／MCP",Source=new("none")});}
        var overrides=Store.All<SourceOverride>("update-source").ToDictionary(x=>x.Id,x=>x.Source);
        return items.GroupBy(x=>x.Id).Select(g=>g.OrderByDescending(x=>x.Version,Comparer<string>.Create(UpdateManager.Compare)).First()).Select(x=>overrides.TryGetValue(x.Id,out var s)?x with{Source=s}:x).OrderBy(x=>x.Category).ThenBy(x=>x.Host).ThenBy(x=>x.Name).ToList();
    }
    private static string FindCode(List<Resource> rs)
    {
        var p=rs.FirstOrDefault(x=>x.Category=="软件开发"&&x.Name.Contains("Code"))?.Path;
        return p!=null&&File.Exists(System.IO.Path.Combine(p,"bin","code.cmd"))?System.IO.Path.Combine(p,"bin","code.cmd"):Runner.Find("code")??"";
    }
    public static UpdateSource GitSource(string path)
    {
        if(!Directory.Exists(path))return new("none");
        var current=Files.PhysicalPath(path);
        for(var depth=0;depth<5&&current.Length>3;depth++,current=System.IO.Path.GetDirectoryName(current)??"")
        {
            var config=System.IO.Path.Combine(current,".git","config");if(!File.Exists(config))continue;
            var content=File.ReadAllText(config);var remote=Regex.Match(content,"(?ms)\\[remote \"origin\"\\]\\s*(.*?)(?=\\[|$)");var url=Regex.Match(remote.Groups[1].Value,@"(?m)^\s*url\s*=\s*(.+)$").Groups[1].Value.Trim();
            if(url.StartsWith("git@github.com:"))url="https://github.com/"+url[15..];url=Web(url);return new("git",url,"",current);
        }
        return new("none");
    }
    private static string GitHead(string root)
    {
        var head=System.IO.Path.Combine(root,".git","HEAD");if(!File.Exists(head))return "";var t=File.ReadAllText(head).Trim();if(t.StartsWith("ref: ")){var file=System.IO.Path.Combine(root,".git",t[5..].Replace('/',System.IO.Path.DirectorySeparatorChar));if(File.Exists(file))t=File.ReadAllText(file).Trim();else return "";}return t.Length>=7?t[..Math.Min(12,t.Length)]:"";
    }
    private static string SkillDisplayName(string path, string fallback)
    {
        var file = System.IO.Path.Combine(path, "agents", "openai.yaml");
        if (!File.Exists(file)) return fallback;
        var yaml = File.ReadAllText(file);
        var fields = Regex.Match(yaml, @"(?ms)^interface:[ \t]*(?:#[^\r\n]*)?\r?\n(.*?)(?=^[^ \t\r\n#]|\z)").Groups[1].Value;
        var scalar = Regex.Match(fields, """(?m)^[ \t]+display_name:[ \t]*("(?:\\.|[^"\\\r\n])*")[ \t]*(?:#[^\r\n]*)?\r?$""");
        if (!scalar.Success) return fallback;
        try
        {
            var label = System.Text.Json.JsonSerializer.Deserialize<string>(scalar.Groups[1].Value);
            return string.IsNullOrWhiteSpace(label) ? fallback : label;
        }
        catch (System.Text.Json.JsonException) { return fallback; }
    }
    private SoftwareItem LocalSkill(string path,string host)
    {
        var skill=System.IO.Path.Combine(path,"SKILL.md");var t=File.ReadAllText(skill);var version=Regex.Match(t,@"(?m)^\s*version:\s*[""']?([^\r\n""']+)").Groups[1].Value.Trim();var source=GitSource(path);
        var known=Store.All<Resource>("resource").FirstOrDefault(r=>r.Kind=="skill"&&Physical(r.Path).Equals(Physical(path),StringComparison.OrdinalIgnoreCase));
        var name=Regex.Match(t,"(?m)^name:\\s*[\"']?([^\r\n\"']+)").Groups[1].Value.Trim();
        return new(){Id="skill:"+(known?.Id??Resource.Key(Physical(path))),Name=SkillDisplayName(path, name.Length>0?name:System.IO.Path.GetFileName(path)),Version=version.Length>0?version:source.Kind=="git"?GitHead(source.Root):"",Path=path,Kind="技能",Host=host,Category="插件／技能／MCP",Source=source,Management=Files.Within(Physical(path),Store.Paths.Root)?"集中管理":"目录引用",Note="独立技能；保留本地修改和宿主入口"};
    }
    private SoftwareItem FromPlugin(AiPlugin p)
    {
        if(p.Kind=="技能")return LocalSkill(p.Path,p.Client) with{LegacyId=p.Id,ConfigPath=p.ConfigPath};
        var m=ReadObject(new[]{".codex-plugin",".claude-plugin",".codebuddy-plugin",".workbuddy-plugin",""}.Select(x=>System.IO.Path.Combine(p.Path,x,"plugin.json")).FirstOrDefault(File.Exists)??"");
        var website=Web(Text(m["homepage"]));var repo=Web(Text(m["repository"]));if(repo.Length==0&&m["repository"] is JsonObject repository)repo=Web(Text(repository["url"]));
        var source=GitSource(p.Path);if(source.Kind!="git")source=new("native",repo.Length>0?repo:website);
        if(p.Kind=="插件"&&source.Kind=="native"&&source.Url.Length==0)
        {
            var key=p.Id[(p.Client.Length+1)..p.Id.LastIndexOf(':')];var market=key.Contains('@')?key[(key.LastIndexOf('@')+1)..]:"";
            var home=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"."+p.Client);
            var known=ReadObject(System.IO.Path.Combine(home,"plugins","known_marketplaces.json"))[market];
            var archive=Web(Text(known?["source"]?["url"]));if(archive.Length==0)archive=Web(Text(known?["source"]?["path"]));
            var github=Text(known?["source"]?["repo"]);
            if(archive.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))source=new("marketplace",archive,p.Name);
            else if(github.Length>0)source=new("native","https://github.com/"+github);
            else source=new("native",p.Client=="workbuddy"?"https://www.codebuddy.cn/docs/workbuddy/Plugins":p.Client=="claude"?"https://code.claude.com/docs/en/discover-plugins":"https://chatgpt.com/");
        }
        if(p.Kind=="MCP")
        {
            var command=p.Path.Trim('"','\'');var resource=Store.All<Resource>("resource").FirstOrDefault(r=>r.Executable.Equals(command,StringComparison.OrdinalIgnoreCase)||File.Exists(command)&&File.Exists(r.Executable)&&Physical(r.Executable).Equals(Physical(command),StringComparison.OrdinalIgnoreCase));
            if(resource!=null)
            {
                var packages=resource.Kind is "venv" or "conda"?Scanner.Packages(resource.Path):new Dictionary<string,string>();var package=packages.FirstOrDefault(x=>x.Key.Contains("mcp",StringComparison.OrdinalIgnoreCase)&&x.Key.Contains(p.Name,StringComparison.OrdinalIgnoreCase));
                var version=package.Key!=null?package.Value:VersionOf(command);if(version.Length==0)version=resource.Version;
                if(package.Key!=null)source=new("pypi","https://pypi.org/project/"+package.Key+"/",package.Key,resource.Path,resource.Executable);
                return new(){Id=p.Id,LegacyId=p.Id,Name=p.Name,Version=version,Path=resource.Path,Host=p.Client,ConfigPath=p.ConfigPath,Kind=p.Kind,Category="插件／技能／MCP",Source=source,Note=p.Compatibility};
            }
            if(File.Exists(command))p=p with{Version=VersionOf(command)};
        }
        var stable=p.Kind=="MCP"?p.Id:p.Id[..p.Id.LastIndexOf(':')];
        return new(){Id=stable,LegacyId=p.Id,Name=p.Name,Version=p.Version,Path=p.Path,Host=p.Client,ConfigPath=p.ConfigPath,Enabled=p.Enabled,Kind=p.Kind,Category="插件／技能／MCP",Website=website,Source=source,Management="宿主管理",Note=p.Compatibility};
    }
    public IEnumerable<SoftwareItem> ProjectItems(string project)
    {
        var packageFile=System.IO.Path.Combine(project,"package.json");var m=ReadObject(packageFile);
        foreach(var group in new[]{"dependencies","devDependencies"})if(m[group] is JsonObject deps)foreach(var dep in deps.Where(x=>x.Key=="three"||Regex.IsMatch(x.Key,"mcp|claude|codex|ai-sdk",RegexOptions.IgnoreCase)))
        {
            var installed=System.IO.Path.Combine(project,"node_modules",dep.Key.Replace('/',System.IO.Path.DirectorySeparatorChar));var version=Text(ReadObject(System.IO.Path.Combine(installed,"package.json"))["version"]);
            var lockPkg=ReadObject(System.IO.Path.Combine(project,"package-lock.json"))["packages"]?["node_modules/"+dep.Key];if(version.Length==0)version=Text(lockPkg?["version"]);
            yield return new(){Id="npm:"+Resource.Key(project)+":"+dep.Key,Name=dep.Key,Version=version,Path=installed,ConfigPath=packageFile,Project=project,Kind="项目依赖",Category="插件／技能／MCP",Source=new("npm","https://www.npmjs.com/package/"+dep.Key,dep.Key,project),Note="声明："+Text(dep.Value)+"；使用原包管理器和锁文件，仅更新所选包"};
        }
        var unity=System.IO.Path.Combine(project,"Packages","manifest.json");var unityLock=ReadObject(System.IO.Path.Combine(project,"Packages","packages-lock.json"))["dependencies"];
        if(ReadObject(unity)["dependencies"] is JsonObject unityDeps)foreach(var dep in unityDeps)
        {
            var declared=Text(dep.Value);var registry=Text(unityLock?[dep.Key]?["url"]);if(registry.Length==0)registry="https://packages.unity.com";
            yield return new(){Id="unity:"+Resource.Key(project)+":"+dep.Key,Name=dep.Key,Version=Text(unityLock?[dep.Key]?["version"]) is {Length:>0} v?v:declared,Path=System.IO.Path.Combine(project,"Packages"),ConfigPath=unity,Project=project,Host="Unity",Kind="Unity 包",Category="插件／技能／MCP",Source=Regex.IsMatch(declared,@"^\d+\.\d+\.\d+$")?new("unity",Web(registry),dep.Key,project):new("native",Web(declared)),Note="由项目对应 Unity 编辑器解析依赖并验证；Git／本地依赖保留原声明"};
        }
        foreach(var plugin in Dirs(System.IO.Path.Combine(project,"Plugins")))foreach(var file in Directory.GetFiles(plugin,"*.uplugin"))
        {
            var d=ReadObject(file);yield return new(){Id="ue:"+Resource.Key(plugin),Name=Text(d["FriendlyName"]) is {Length:>0} n?n:System.IO.Path.GetFileName(plugin),Version=Text(d["VersionName"]),Path=plugin,ConfigPath=file,Project=project,Host="Unreal Engine",Kind="UE 插件",Category="插件／技能／MCP",Website=Web(Text(d["DocsURL"])),Source=new("native",Web(Text(d["MarketplaceURL"]))),Note="引擎兼容："+Text(d["EngineVersion"])+"；通过对应引擎／插件来源更新并编译验证"};
        }
    }
}
public sealed record RegisteredProject(string Path);
public sealed record SourceOverride(string Id,UpdateSource Source);
