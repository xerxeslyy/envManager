using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace EnvManager.Core;
public sealed class Scanner(Store store)
{
    public static readonly string[] DefaultRoots = [@"E:\WorkAI10\envManager",@"E:\WorkZZEdu\CADAI",@"E:\WorkAI",@"E:\WorkAI4",@"E:\WorkAI5",@"E:\WorkAI6",@"E:\WorkAI7",@"E:\WorkAI8",@"E:\WorkAI9",@"E:\WorkCMAT",@"E:\WorkDingPan",@"E:\WorkDongXP",@"E:\WorkElec",@"E:\WorkMeikuang",@"E:\WorkOpenClaw",@"D:\WorkStrata"];
    private static readonly HashSet<string> Skip = new(StringComparer.OrdinalIgnoreCase) { ".git",".svn",".hg","__pycache__",".next",".nuxt",".turbo","obj","bin","Library","Lib","site-packages","datasets","dataset","checkpoints","weights","models",".codex",".docs","logs",".pnpm","vendor","third_party","Saved","Intermediate",".agents",".claude" };
    public List<string> Errors {get;}=[];
    private Dictionary<string,Resource> Known = new(StringComparer.OrdinalIgnoreCase);
    private CancellationToken scanCancellation;
    public List<Resource> Scan(IEnumerable<string>? roots=null,bool sizes=false,CancellationToken ct=default)
    {
        scanCancellation=ct;Known=store.All<Resource>("resource").ToDictionary(r=>r.Id,StringComparer.OrdinalIgnoreCase);
        var queue=new Queue<(string,int)>();
        var scanRoots=roots??DefaultRoots.Concat(Directory.Exists(@"E:\")?Directory.EnumerateDirectories(@"E:\","Work*"):[]).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach(var r in scanRoots)if(Directory.Exists(r))queue.Enqueue((Path.GetFullPath(r),0));
        if(roots==null)
        {
            var user=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach(var p in new[]{store.Paths.Root,Path.Combine(user,"AppData","Local","Programs","Python"),Path.Combine(user,"AppData","Roaming","uv","python"),Path.Combine(user,".workbuddy","binaries"),Path.Combine(user,".cache","codex-runtimes")})if(Directory.Exists(p))queue.Enqueue((p,0));
            ScanTools();ScanInstalledVersions();ScanCaches(user);
        }
        var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var incomplete=store.All<Migration>("migration").Where(m=>m.State is "failed" or "copying" or "checking" or "staged").Select(m=>m.Target).ToArray();
        while(queue.TryDequeue(out var item))
        {
            ct.ThrowIfCancellationRequested();var (dir,depth)=item;
            if(!visited.Add(dir)||Files.IsLink(dir))continue;
            if(incomplete.Any(p=>dir.Equals(p,StringComparison.OrdinalIgnoreCase)||Files.Within(dir,p)))continue;
            try
            {
                var cfg=Path.Combine(dir,"pyvenv.cfg");
                if(File.Exists(cfg)) { Add(PythonEnv(dir,sizes));continue; }
                if(Directory.Exists(Path.Combine(dir,"conda-meta"))) { Add(Make(dir,"conda","conda",sizes) with {Executable=Path.Combine(dir,"python.exe"),Packages=Packages(dir),Provider="micromamba"});continue; }
                if(Path.GetFileName(dir).StartsWith("node_modules",StringComparison.OrdinalIgnoreCase)) {Add(Make(dir,"node_modules","Node 依赖",sizes));continue;}
                if(File.Exists(Path.Combine(dir,"node.exe")))
                {
                    var exe=Path.Combine(dir,"node.exe");Add(Make(dir,"runtime","node",sizes) with{Executable=exe,Version=Version(exe)});continue;
                }
                if(File.Exists(Path.Combine(dir,"python.exe"))&&(Directory.Exists(Path.Combine(dir,"Lib"))||Directory.GetFiles(dir,"*._pth").Length>0))
                {
                    var exe=Path.Combine(dir,"python.exe");Add(Make(dir,"runtime","python",sizes) with {Executable=exe,Version=Version(exe),Packages=Packages(dir)});continue;
                }
                if(depth>=12)continue;
                foreach(var child in Directory.EnumerateDirectories(dir))
                {
                    var name=Path.GetFileName(child);
                    if(Skip.Contains(name)||Files.IsLink(child)||name.Contains(".envmanager-backup-"))continue;
                    if(Files.Within(child,store.Paths.Root)&&new[]{"cache","models","registry","reports","logs","skills","manager","mise"}.Contains(name))continue;
                    queue.Enqueue((child,depth+1));
                }
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){Errors.Add(dir+": "+ex.Message);}
        }
        foreach(var m in store.All<Migration>("migration").Where(m=>m.State is "switched" or "verified" or "committed"))
        {
            var resource=store.Get<Resource>("resource",m.ResourceId);
            if(resource!=null&&resource.Bytes==0&&m.Bytes>0)store.Put("resource",resource.Id,resource with{Bytes=m.Bytes});
            if(resource!=null&&!Packaged(m.Source))RegisterProject(resource,m.Source);
        }
        LinkInterpreters();Refresh();return store.All<Resource>("resource");
    }
    public void Refresh()
    {
        foreach(var r in store.All<Resource>("resource"))
        {
            var exists=Directory.Exists(r.Path)||File.Exists(r.Path);
            if(!exists&&r.Status!="missing") store.Put("resource",r.Id,r with{Status="missing",Reason="登记路径已不存在"});
            else if(exists&&r.Kind=="runtime"&&!File.Exists(r.Executable))store.Put("resource",r.Id,r with{Status="broken",Reason="运行时可执行文件不存在"});
            else if(exists&&r.Kind=="venv")
            {
                if(!File.Exists(Path.Combine(r.Path,"pyvenv.cfg"))){store.Put("resource",r.Id,r with{Status="broken",Reason="pyvenv.cfg 缺失"});continue;}
                var fresh=PythonEnv(r.Path,false);if(fresh.Status!=r.Status||fresh.Platform!=r.Platform||fresh.Version!=r.Version||fresh.Reason!=r.Reason)store.Put("resource",r.Id,r with{Status=fresh.Status,Reason=fresh.Reason,Packages=fresh.Packages,Platform=fresh.Platform,Protected=r.Protected||fresh.Protected,Executable=fresh.Executable,Version=fresh.Version});
            }
            else if(exists&&r.Status=="missing")store.Put("resource",r.Id,r with{Status="ready",Reason=""});
            if(exists&&r.Kind=="runtime"&&r.Name is "python" or "node"&&File.Exists(r.Executable))
            {
                var version=Version(r.Executable);if(version.Length>0&&version!=r.Version)store.Put("resource",r.Id,r with{Version=version,Status="ready"});
            }
        }
        store.Publish();
    }
    private void LinkInterpreters()
    {
        var all=store.All<Resource>("resource");
        foreach(var env in all.Where(r=>r.Kind=="venv"&&File.Exists(Path.Combine(r.Path,"pyvenv.cfg"))))
        {
            var home=Regex.Match(File.ReadAllText(Path.Combine(env.Path,"pyvenv.cfg")),@"(?m)^home\s*=\s*(.+)$").Groups[1].Value.Trim();
            if(!Directory.Exists(home))continue;
            var interpreter=all.FirstOrDefault(r=>r.Kind=="runtime"&&r.Name=="python"&&Files.PhysicalPath(r.Path).Equals(Files.PhysicalPath(home),StringComparison.OrdinalIgnoreCase));
            if(interpreter!=null&&!env.DependsOn.Contains(interpreter.Id))store.Put("resource",env.Id,env with{DependsOn=[interpreter.Id]});
        }
    }
    private void Add(Resource r)
    {
        var old=Known.GetValueOrDefault(r.Id)??Known.Values.FirstOrDefault(x=>x.Kind==r.Kind&&(r.Kind!="tool"||x.Name==r.Name)&&Files.PhysicalPath(x.Path).Equals(Files.PhysicalPath(r.Path),StringComparison.OrdinalIgnoreCase));
        if(old!=null) r=r with{Id=old.Id,Name=old.Name,Version=r.Version.Length>0?r.Version:old.Version,Discovered=old.Discovered,LastUsed=old.LastUsed,Managed=old.Managed,Provider=old.Provider=="external"?r.Provider:old.Provider,Bytes=r.Bytes>0?r.Bytes:old.Bytes};
        store.Put("resource",r.Id,r);Known[r.Id]=r;
        if(!r.Protected&&!Files.Within(r.Path,store.Paths.Root))RegisterProject(r,r.Path);
    }
    private void RegisterProject(Resource r,string source)
    {
        if(r.Kind is "venv" or "node_modules")
        {
            var project=Path.GetDirectoryName(source)!;var leaf=Path.GetFileName(source);
            if(r.Kind=="node_modules"&&!leaf.Equals("node_modules",StringComparison.OrdinalIgnoreCase))return;
            var key=r.Kind=="node_modules"?"node-dependencies":leaf is ".venv" or "venv"?"python":"detected:python:"+leaf;
            var binding=store.Get<Binding>("binding",project);var map=binding?.Resources.ToDictionary()??new Dictionary<string,string>();
            var staleBackup=r.Kind=="node_modules"&&map.TryGetValue(key,out var existing)&&store.Get<Resource>("resource",existing) is {} previous&&!Path.GetFileName(previous.Path).Equals("node_modules",StringComparison.OrdinalIgnoreCase);
            if(!map.ContainsKey(key)||staleBackup){map[key]=r.Id;store.Put("binding",project,new Binding(project,map,DateTimeOffset.UtcNow));}
        }
    }
    public static bool Packaged(string path) => Regex.IsMatch(path.TrimEnd('\\')+"\\",@"(?i)(\\(?:win-unpacked|StreamingAssets|AppBuild|dist-desktop|dist|build|out|release|releases|交付包|发布包|\.stage|runtime)\\|\\[^\\]*(?:oneclick|portable|便携版)[^\\]*\\|\\打包[^\\]*\\|\\docker\\volumes\\|\\tools\\(?:node|python)\\|\\runB\\python\\)");
    private Resource Make(string path,string kind,string name,bool size=false) => new()
    {
        Id=Resource.Key(path),Path=path,Kind=kind,Name=name,Protected=Packaged(path),Status="ready",Reason=Packaged(path)?"成品内部运行时，保留完整性":"",Bytes=size?Files.Size(path):0
    };
    public Resource PythonEnv(string dir,bool size=false,bool readPackages=true)
    {
        var text=File.ReadAllText(Path.Combine(dir,"pyvenv.cfg"));
        var version=Regex.Match(text,@"(?m)^(?:version|version_info)\s*=\s*(.+)$").Groups[1].Value.Trim();
        var home=Regex.Match(text,@"(?m)^home\s*=\s*(.+)$").Groups[1].Value.Trim();
        if(home.StartsWith('/'))return Make(dir,"venv",Path.GetFileName(Path.GetDirectoryName(dir))??"Python",size) with{Version=version,Platform="linux",Status="container-unverified",Protected=true,Executable="",Reason="Linux 虚拟环境，需在所属容器或 WSL 内验证；不按 Windows 路径判断失效",Provider=text.Contains("uv =")?"uv":"venv"};
        var exe=Path.Combine(dir,"Scripts","python.exe");var broken=!File.Exists(exe)||!Directory.Exists(home);
        return Make(dir,"venv",(Path.GetFileName(Path.GetDirectoryName(dir))??"Python"),size) with {Version=version,Executable=exe,Status=broken?"broken":"ready",Reason=broken?"基础解释器或环境启动文件不存在："+home:"",Provider=text.Contains("uv =")?"uv":"venv",Packages=readPackages?Packages(dir):[]};
    }
    public static Dictionary<string,string> Packages(string root)
    {
        var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);var lib=Path.Combine(root,"Lib","site-packages");
        if(!Directory.Exists(lib))return result;
        foreach(var p in Directory.EnumerateDirectories(lib,"*.dist-info"))
        {
            var metadata=Path.Combine(p,"METADATA");if(!File.Exists(metadata))continue;
            string? name=null,version=null;
            foreach(var line in File.ReadLines(metadata)){if(line.StartsWith("Name: "))name=line[6..].Trim();if(line.StartsWith("Version: "))version=line[9..].Trim();if(name!=null&&version!=null)break;}
            if(name!=null&&version!=null)result[name.ToLowerInvariant().Replace('_','-')]=version;
        }
        return result;
    }
    private static readonly FileVersionCache Versions=new(exe=>(FileVersionInfo.GetVersionInfo(exe).ProductVersion??"").Split(' ')[0]);
    public static string Version(string exe)=>Versions.Read(exe);
    private void ScanTools()
    {
        var candidates=new List<Resource>();
        var commands=new List<CommandSpec>();
        var commandIndexes=new List<int>();
        foreach(var name in new[]{"node","uv","git","docker","dotnet","java","go","rustc","cargo","mise","micromamba","pnpm","npm","devcontainer"})
        {
            var exe=new[]{Path.Combine(store.Paths.Bin,name+".exe"),name=="devcontainer"?Path.Combine(store.Paths.Root,"tools","devcontainers","devcontainer.cmd"):null,Runner.Find(name)}.FirstOrDefault(p=>p!=null&&File.Exists(p));if(exe==null)continue;
            exe=Files.PhysicalPath(exe);var dir=Path.GetDirectoryName(exe)!;
            var system=name is "docker" or "dotnet" or "java";
            var version=Version(exe);
            if(name is "uv" or "docker" or "micromamba" or "npm" or "pnpm" or "go" or "devcontainer")
            {
                commandIndexes.Add(candidates.Count);
                commands.Add(new(exe,name=="go"?["version"]:["--version"],Environment:new(){{"COREPACK_ENABLE_NETWORK","0"},{"COREPACK_ENABLE_AUTO_PIN","0"},{"COREPACK_DEFAULT_TO_LATEST","0"}}));
            }
            candidates.Add(new(){Id=Resource.Key(exe),Kind=system?"system":name is "node" or "go"?"runtime":"tool",Name=name,Path=dir,Executable=exe,Version=version,Protected=system,Reason=system?"由系统安装器管理，登记复用":""});
        }
        var runner=new Runner(store.Paths);
        var results=VersionProbe.Query(commands,(command,token)=>runner.Run(command,token,10,reportOutput:false),scanCancellation).GetAwaiter().GetResult();
        for(var i=0;i<results.Length;i++)
        {
            candidates[commandIndexes[i]]=candidates[commandIndexes[i]] with{Version=results[i].Version};
            if(results[i].Error is {} error)Errors.Add(error);
        }
        // Only probes run concurrently; catalog updates remain ordered on this thread.
        foreach(var candidate in candidates){scanCancellation.ThrowIfCancellationRequested();Add(candidate);}
        foreach(var vs in new[]{@"D:\Program Files\Microsoft Visual Studio\2022\Community",@"D:\Program Files\Microsoft Visual Studio\18\Community"})
        {
            var shell=Path.Combine(vs,"Common7","Tools","Launch-VsDevShell.ps1");if(!File.Exists(shell))continue;
            Add(new(){Id=Resource.Key(vs),Kind="system",Name="Visual Studio",Version=vs.Contains("2022")?"2022":"2026",Path=vs,Executable=shell,Protected=true,Reason="复用现有 VS 编译环境"});
        }
        var cudaRoot=@"C:\Program Files\NVIDIA GPU Computing Toolkit\CUDA";
        foreach(var cuda in Directory.Exists(cudaRoot)?Directory.EnumerateDirectories(cudaRoot,"v*"):[])
            Add(new(){Id=Resource.Key(cuda),Kind="system",Name="CUDA",Version=Path.GetFileName(cuda).TrimStart('v'),Path=cuda,Executable=Path.Combine(cuda,"bin","nvcc.exe"),Protected=true,Reason="系统 CUDA 组件"});
        using var lx=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
        foreach(var key in lx?.GetSubKeyNames()??[])
        {
            using var sub=lx!.OpenSubKey(key);var name=sub?.GetValue("DistributionName")?.ToString()??"";var path=sub?.GetValue("BasePath")?.ToString()?.Replace(@"\\?\","")??"";if(path.Length==0)continue;
            Add(new(){Id=Resource.Key(path),Kind="wsl",Name=name,Path=path,Platform="wsl",Protected=name.StartsWith("docker-"),Reason=name.StartsWith("docker-")?"Docker 专用发行版":""});
        }
    }
    private string CommandVersion(string exe,string[] args)
    {
        try
        {
            var result=new Runner(store.Paths).Run(new(exe,args,Environment: new(){{"COREPACK_ENABLE_NETWORK","0"},{"COREPACK_ENABLE_AUTO_PIN","0"},{"COREPACK_DEFAULT_TO_LATEST","0"}}),scanCancellation,10).GetAwaiter().GetResult();
            if(result.ExitCode==0)return Regex.Match(result.Output+" "+result.Error,@"\d+\.\d+(?:\.\d+)?(?:[.\-][A-Za-z0-9]+)*").Value;
        }
        catch(Exception ex) when(ex is IOException or System.ComponentModel.Win32Exception or OperationCanceledException){scanCancellation.ThrowIfCancellationRequested();Errors.Add("无法读取工具版本："+exe);}
        return Version(exe);
    }
    private void ScanInstalledVersions()
    {
        void Runtime(string path,string name,string relative)
        {
            path=Files.PhysicalPath(path);var exe=Path.Combine(path,relative);if(!File.Exists(exe))return;
            var version=name is "python" or "node"?Version(exe):CommandVersion(exe,name=="go"?["version"]:["--version"]);
            Add(Make(path,"runtime",name) with{Executable=exe,Version=version,Packages=name=="python"?Packages(path):[]});
        }
        var user=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach(var language in new[]{"python","node","go"})
        {
            var roots=new[]{Path.Combine(store.Paths.Root,"mise","installs",language),Path.Combine(user,".local","share","mise","installs",language),Path.Combine(user,"AppData","Local","mise","installs",language)};
            foreach(var root in roots.Where(Directory.Exists))foreach(var path in Directory.EnumerateDirectories(root))Runtime(path,language,language=="go"?@"bin\go.exe":language+".exe");
        }
        foreach(var nodeRoot in new[]{Environment.GetEnvironmentVariable("NVM_HOME"),Path.Combine(user,"AppData","Roaming","nvm"),Path.Combine(user,"AppData","Local","nvm")}.Where(p=>p!=null&&Directory.Exists(p)))
            foreach(var path in Directory.EnumerateDirectories(nodeRoot!,"v*"))Runtime(path,"node","node.exe");
        foreach(var javaRoot in new[]{@"C:\Program Files\Java",@"D:\Program Files\Java",@"C:\Program Files\Eclipse Adoptium"}.Where(Directory.Exists))foreach(var path in Directory.EnumerateDirectories(javaRoot))Runtime(path,"java",@"bin\java.exe");
        var rust=Path.Combine(store.Paths.Root,"runtimes","rustup","toolchains");
        if(Directory.Exists(rust))foreach(var path in Directory.EnumerateDirectories(rust))Runtime(path,"rustc",@"bin\rustc.exe");
        foreach(var r in store.All<Resource>("resource").Where(r=>r.Name=="dotnet"&&File.Exists(r.Executable)))DiscoverDotnet(r.Path,r.Executable);
    }
    public void DiscoverDotnet(string root,string host)
    {
        var sdk=Path.Combine(root,"sdk");
        if(Directory.Exists(sdk))foreach(var path in Directory.EnumerateDirectories(sdk))
            if(File.Exists(Path.Combine(path,"dotnet.dll")))Add(new(){Id=Resource.Key(path),Kind="sdk",Name=".NET SDK",Version=Path.GetFileName(path),Path=path,Executable=host,Protected=true,Reason="由 .NET 安装器管理；独立列出每个已安装 SDK"});
        var shared=Path.Combine(root,"shared");
        if(Directory.Exists(shared))foreach(var family in Directory.EnumerateDirectories(shared))foreach(var path in Directory.EnumerateDirectories(family))
            Add(new(){Id=Resource.Key(path),Kind="sdk",Name=Path.GetFileName(family),Version=Path.GetFileName(path),Path=path,Executable=host,Protected=true,Reason=".NET 共享运行库"});
    }
    private void ScanCaches(string user)
    {
        var paths=new Dictionary<string,string>
        {
            ["uv"]=@"AppData\Local\uv\cache",["pip"]=@"AppData\Local\pip\Cache",["npm"]=@"AppData\Local\npm-cache",["playwright"]=@"AppData\Local\ms-playwright",["cargo"]=@".cargo",["rustup"]=@".rustup",["nuget"]=@".nuget\packages",["gradle"]=@".gradle",["maven"]=@".m2",["huggingface"]=@".cache\huggingface",["torch"]=@".cache\torch",["modelscope"]=@".cache\modelscope",["codex-runtimes"]=@".cache\codex-runtimes",["workbuddy-binaries"]=@".workbuddy\binaries"
        };
        foreach(var pair in paths)
        {
            var p=Path.Combine(user,pair.Value);if(!Directory.Exists(p)||Files.IsLink(p))continue;
            var kind=pair.Key.Contains("binaries")||pair.Key=="codex-runtimes"?"application":pair.Key is "huggingface" or "torch" or "modelscope"?"model-cache":"cache";
            Add(Make(p,kind,pair.Key));
        }
        if(Directory.Exists(@"E:\.pnpm-store")&&!Files.IsLink(@"E:\.pnpm-store"))Add(Make(@"E:\.pnpm-store","cache","pnpm"));
    }
}

