using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EnvManager.Core;
public sealed record Request
{
    public string Action {get;init;}="list";
    public string? Id {get;init;}
    public string? Project {get;init;}
    public string? Name {get;init;}
    public string? Version {get;init;}
    public string? Provider {get;init;}
    public string? File {get;init;}
    public string? Target {get;init;}
    public string? Reference {get;init;}
    public string? Language {get;init;}
    public string? Tone {get;init;}
    public string[] Args {get;init;}=[];
    public bool Apply {get;init;}
}
public sealed class Engine
{
    public Store Store {get;}
    public Runner Runner {get;}
    public Projects Projects {get;}
    public Func<string,long> AvailableSpace {get;init;} = path=>new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace;
    public Engine(string? root=null){Store=new(new Paths(root));Runner=new(Store.Paths);Projects=new(Store,Runner);}
    public string Tool(string name)
    {
        var p=Path.Combine(Store.Paths.Bin,name+".exe");if(System.IO.File.Exists(p))return p;
        if(name=="devcontainer") {p=Path.Combine(Store.Paths.Root,"tools","devcontainers","devcontainer.cmd");if(System.IO.File.Exists(p))return p;}
        return Runner.Find(name)??throw new InvalidOperationException("工具未安装："+name+"。请先运行 scripts/Install-Backends.ps1。");
    }
    public async Task<Result> Execute(Request q,CancellationToken ct=default)
    {
        if(q.Action=="list")return new(true,"已读取当前环境",new{revision=Store.Revision,resources=SnapshotResources(),projects=Store.All<Binding>("binding")});
        if(q.Action=="operations")return new(true,"操作记录",Store.All<Operation>("operation").OrderByDescending(o=>o.Started).Take(100).ToList());
        if(q.Action=="migrations")return new(true,"迁移记录",Store.All<Migration>("migration"));
        if(q.Action is "voiceover" or "run" or "software.list" or "software.scan" or "software.register" or "software.source" or "update.plan" or "update.history" or "update.check" or "runtime.retention" or "plugin.list")
        {
            try{return new(true,"命令完成",await Dispatch(q,ct));}
            catch(Exception ex){return new(false,Files.Redact(ex.Message));}
        }
        var migrationCommand=q.Action.StartsWith("migrate.")||q.Action is "software.migration" or "remove";
        var lockScope=migrationCommand?(Store.Get<Migration>("migration",q.Id??"")?.ResourceId??q.Id?.Replace("skill:","")??"migration-plan"):q.Action=="update.apply"?"update-batch":null;
        using var gate=await Store.Lock(ct,lockScope);
        var logArgs=q.Args.Select(Files.Redact).ToArray();for(var i=0;i+1<logArgs.Length;i++)if(Regex.IsMatch(logArgs[i],@"(?i)^--?(?:api[-_]?key|token|password|secret|authorization)$"))logArgs[++i]="***";
        var op=new Operation(Guid.NewGuid().ToString("N"),q.Action,"running",DateTimeOffset.UtcNow,null,Files.Redact(Json.Of(q with{Args=logArgs})));
        if(q.Apply)Store.Put("operation",op.Id,op);
        try
        {
            var data=await Dispatch(q,ct);
            if(data is UpdateRun update&&update.Items.Any(x=>x.State is "failed" or "cancelled"))
            {
                if(q.Apply)Store.Put("operation",op.Id,op with{State="partial",Finished=DateTimeOffset.UtcNow});
                Store.Publish();return new(false,"部分条目失败或取消，请查看逐项结果",data);
            }
            if(q.Apply)Store.Put("operation",op.Id,op with{State="succeeded",Finished=DateTimeOffset.UtcNow});
            Store.Publish();return new(true,q.Apply?"操作完成":"查询 / 预览完成",data);
        }
        catch(Exception ex)
        {
            if(q.Apply)Store.Put("operation",op.Id,op with{State=ex is OperationCanceledException?"interrupted":"failed",Finished=DateTimeOffset.UtcNow,Detail=Files.Redact(ex.Message)});
            Store.Publish();return new(false,Files.Redact(ex.Message));
        }
    }
    public List<Resource> SnapshotResources() => Store.All<Resource>("resource").Select(r=>
    {
        if(!Directory.Exists(r.Path)&&!System.IO.File.Exists(r.Path))return r with{Status="missing",Reason="登记路径不存在"};
        if(r.Kind=="runtime"&&!System.IO.File.Exists(r.Executable))return r with{Status="broken",Reason="运行时可执行文件不存在"};
        if(r.Kind=="runtime"&&r.Name is "python" or "node"&&System.IO.File.Exists(r.Executable)){var version=Scanner.Version(r.Executable);return r with{Version=version.Length>0?version:r.Version,Status="ready"};}
        if(r.Kind=="venv")
        {
            var cfg=Path.Combine(r.Path,"pyvenv.cfg");
            if(!System.IO.File.Exists(cfg))return r with{Status="broken",Reason="pyvenv.cfg 不存在"};
            try{var fresh=new Scanner(Store).PythonEnv(r.Path,readPackages:false);return r with{Status=fresh.Status,Reason=fresh.Reason,Version=fresh.Version,Executable=fresh.Executable,Platform=fresh.Platform,Protected=r.Protected||fresh.Protected};}catch(IOException){return r with{Status="busy",Reason="文件暂时无法读取"};}
        }
        return r.Status=="missing"?r with{Status="ready",Reason=""}:r;
    }).ToList();
    private static string Required(string? s,string field)=>string.IsNullOrWhiteSpace(s)?throw new ArgumentException("需要参数 --"+field):s;
    private Resource Resource(string? id)=>Store.Get<Resource>("resource",Required(id,"id"))??throw new ArgumentException("资源不存在，请先刷新清单");
    private async Task<CommandResult> RunChecked(CommandSpec spec,CancellationToken ct,int timeout=1800)
    {
        var r=await Runner.Run(spec,ct,timeout);if(r.ExitCode!=0)throw new InvalidOperationException($"{Path.GetFileName(spec.File)} 退出码 {r.ExitCode}\n{r.Error}\n{r.Output}");return r;
    }
    private async Task<object> Dispatch(Request q,CancellationToken ct)
    {
        if(q.Action=="voiceover")return await new Voiceover(Store,Runner).Execute(q,ct);
        if(q.Action.StartsWith("software."))return new SoftwareCatalog(this).Execute(q);
        if(q.Action.StartsWith("update.")||q.Action=="runtime.retention")return await new UpdateManager(this).Execute(q,ct);
        if(q.Action.StartsWith("plugin.")||q.Action=="mcp.import")return new AiPlugins(Store.Paths).Execute(q);
        switch(q.Action)
        {
            case "scan":
            {
                var scanner=new Scanner(Store);var found=scanner.Scan(q.Project==null?null:[q.Project],q.Args.Contains("--sizes"),ct);new SoftwareCatalog(this).Discover();found=Store.All<Resource>("resource");
                Json.Write(Path.Combine(Store.Paths.Registry,"scan-state.json"),new{completedAt=DateTimeOffset.UtcNow,scope=q.Project??"共享环境、E盘工作目录、已知工具安装位置",resources=found.Count,errors=scanner.Errors});return found;
            }
            case "list":new Scanner(Store).Refresh();return new{revision=Store.Revision,resources=Store.All<Resource>("resource"),projects=Store.All<Binding>("binding")};
            case "operations":return Store.All<Operation>("operation").OrderByDescending(o=>o.Started).Take(100).ToList();
            case "measure":{var r=Resource(q.Id);var updated=r with{Bytes=Files.Size(r.Path)};Store.Put("resource",r.Id,updated);return updated;}
            case "resolve":new Scanner(Store).Refresh();return await Projects.Resolve(Required(q.Project,"project"),ct);
            case "bind":
            {
                var project=Required(q.Project,"project");var ids=Required(q.Id,"id").Split(',');
                if(q.Apply)foreach(var id in ids){var check=await Compatibility.Check(Resource(id),project,Runner,ct);if(!check.Ok)throw new InvalidOperationException("版本或依赖不兼容："+check.Reason);}
                return Projects.Bind(project,ids,q.Apply);
            }
            case "unbind":return Projects.Unbind(Required(q.Project,"project"),q.Id,q.Apply);
            case "run":
            {
                var project=Required(q.Project,"project");if(q.Args.Length==0)throw new ArgumentException("run --project 路径 -- 程序 参数");
                var env=Projects.EnvironmentFor(project);var file=q.Args[0];
                if(!Path.IsPathRooted(file))foreach(var d in env["PATH"].Split(';')){var found=(Path.HasExtension(file)?new[]{file}:new[]{file+".exe",file+".cmd",file}).Select(n=>Path.Combine(d,n)).FirstOrDefault(System.IO.File.Exists);if(found!=null){file=found;break;}}
                var bound=Store.Get<Binding>("binding",Path.GetFullPath(project));
                foreach(var id in bound?.Resources.Values??Enumerable.Empty<string>())if(Store.Get<Resource>("resource",id) is {} used)Store.Put("resource",id,used with{LastUsed=DateTimeOffset.UtcNow});
                var selectedVs=Store.All<Resource>("resource").FirstOrDefault(r=>r.Name=="Visual Studio"&&bound?.Resources.Values.Contains(r.Id)==true);
                var nativeName=Path.GetFileNameWithoutExtension(q.Args[0]).ToLowerInvariant();
                if(selectedVs==null&&new[]{"cl","cmake","ninja","msbuild"}.Contains(nativeName))selectedVs=Store.All<Resource>("resource").FirstOrDefault(r=>r.Name=="Visual Studio"&&r.Version=="2022");
                if(selectedVs!=null)
                {
                    if(nativeName=="cmake")file=Path.Combine(selectedVs.Path,@"Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe");
                    if(nativeName=="ninja")file=Path.Combine(selectedVs.Path,@"Common7\IDE\CommonExtensions\Microsoft\CMake\Ninja\ninja.exe");
                    var ps="$ErrorActionPreference='Stop'; & "+Files.Ps(selectedVs.Executable)+" -Arch amd64 -HostArch amd64 -SkipAutomaticLocation | Out-Null; & "+Files.Ps(file)+" "+string.Join(" ",q.Args[1..].Select(Files.Ps))+"; exit $LASTEXITCODE";
                    return await RunChecked(new("powershell.exe",["-NoProfile","-Command",ps],project,env),ct);
                }
                return await RunChecked(new(file,q.Args[1..],project,env),ct);
            }
            case "shell":
            {
                var project=Required(q.Project,"project");var env=Projects.EnvironmentFor(project);
                if(!q.Apply)return new{project,environment=env};
                var si=new ProcessStartInfo("powershell.exe"){UseShellExecute=false,WorkingDirectory=project};si.ArgumentList.Add("-NoExit");si.ArgumentList.Add("-NoProfile");
                foreach(var pair in env)si.Environment[pair.Key]=pair.Value;
                var binding=Store.Get<Binding>("binding",Path.GetFullPath(project));
                var selected=q.Id!=null?Resource(q.Id):Store.All<Resource>("resource").FirstOrDefault(r=>r.Name=="Visual Studio"&&binding?.Resources.Values.Contains(r.Id)==true);
                if(selected!=null){if(selected.Name=="Visual Studio"){si.ArgumentList.Add("-Command");si.ArgumentList.Add("& "+Files.Ps(selected.Executable)+" -Arch amd64 -HostArch amd64 -SkipAutomaticLocation");}else if(selected.Kind is "venv" or "conda"){si.Environment[selected.Kind=="conda"?"CONDA_PREFIX":"VIRTUAL_ENV"]=selected.Path;si.Environment["PATH"]=Path.GetDirectoryName(selected.Executable)+";"+(selected.Kind=="conda"?Path.Combine(selected.Path,"Scripts")+";"+Path.Combine(selected.Path,"Library","bin")+";":"")+si.Environment["PATH"];}}
                Process.Start(si);return new{opened=true};
            }
            case "runtime.versions":return await RunChecked(new(Tool("mise"),["ls-remote",Required(q.Name,"name")]),ct);
            case "runtime.outdated":return await RunChecked(new(Tool("mise"),["outdated","--inactive","--bump","--json"]),ct);
            case "runtime.install":case "runtime.update":return await InstallRuntime(q,ct);
            case "runtime.use":{var project=Required(q.Project,"project");var check=await Compatibility.Check(Resource(q.Id),project,Runner,ct);if(!check.Ok)throw new InvalidOperationException(check.Reason);return Projects.Bind(project,[Required(q.Id,"id")],q.Apply);}
            case "env.create":return await CreateEnvironment(q,ct);
            case "env.recover":return await RecoverEnvironment(q,ct);
            case "env.packages":{var r=Resource(q.Id);if(r.Kind=="conda")return await RunChecked(new(Tool("micromamba"),["list","-p",r.Path,"--json"]),ct);var fresh=r with{Packages=Scanner.Packages(r.Path)};Store.Put("resource",r.Id,fresh);return fresh.Packages;}
            case "env.export":return await ExportEnvironment(q,ct);
            case "remove":return await Remove(q,ct);
            case "container.list":return await RunChecked(new(Tool("docker"),["ps","-a","--format","json"]),ct,30);
            case "container.images":return await RunChecked(new(Tool("docker"),["image","ls","--format","json"]),ct,30);
            case "container.info":return await RunChecked(new(Tool("docker"),["info","--format","{{json .}}"]),ct,30);
            case "container.start":case "container.stop":case "container.logs":case "container.build":case "compose.up":case "compose.down":case "compose.build":case "compose.logs":case "container.image-remove":case "devcontainer.up":case "devcontainer.build":return await Container(q,ct);
            case "devcontainer.generate":return GenerateDevcontainer(q);
            case "nix.generate":return GenerateNix(q);
            case "nix.enable":return await EnableNix(q,ct);
            case "nix.lock":case "nix.run":case "nix.allow":case "nix.shell":return await Nix(q,ct);
            case "doctor":return await Audit(q,ct);
            case "cleanup":return await Cleanup(q,ct);
            case "migrate.adopt":case "migrate.plan":case "migrate.apply":case "migrate.verify":case "migrate.commit":case "migrate.rollback":case "migrate.repair-node":case "migrate.restore":case "migrate.discard-stage":case "migrate.resume":return await new Migrator(this).Execute(q,ct);
            default:throw new ArgumentException("未知操作："+q.Action);
        }
    }
    internal async Task<object> InstallRuntime(Request q,CancellationToken ct)
    {
        new Scanner(Store).Refresh();
        var name=Required(q.Name,"name");if(!new[]{"python","node","go"}.Contains(name))throw new ArgumentException("支持 python、node、go");
        var version=Required(q.Version,"version");if(!Regex.IsMatch(version,@"^\d+\.\d+\.\d+$"))throw new ArgumentException("请选定完整版本号，例如 3.12.9；先用 runtime.versions 查询");
        var existing=Store.All<Resource>("resource").FirstOrDefault(r=>r.Name==name&&r.Version.TrimStart('v')==version&&r.Status=="ready");if(existing!=null)return new{reused=true,resource=existing};
        var spec=new CommandSpec(Tool("mise"),["install",name+"@"+version]);if(!q.Apply)return spec;
        await RunChecked(spec,ct);
        var where=await RunChecked(new(Tool("mise"),["where",name+"@"+version]),ct);
        var path=where.Output.Trim();var exe=Path.Combine(path,name=="go"?@"bin\go.exe":name+".exe");if(!System.IO.File.Exists(exe))throw new IOException("安装后未找到可执行文件："+exe);
        var actual=await RunChecked(new(exe,name=="go"?["version"]:["--version"]),ct,30);
        if(Regex.Match(actual.Output+actual.Error,@"\d+\.\d+\.\d+").Value!=version)throw new IOException("实际运行时版本与请求不符，不登记成功："+actual.Output);
        var resource=new Resource{Id=EnvManager.Core.Resource.Key(path),Name=name,Kind="runtime",Provider="mise",Version=version,Path=path,Executable=exe,Managed=true};Store.Put("resource",resource.Id,resource);return resource;
    }
    private async Task<object> CreateEnvironment(Request q,CancellationToken ct)
    {
        var name=Required(q.Name,"name");if(!Regex.IsMatch(name,@"^[A-Za-z0-9_.-]{1,64}$")||name is "." or "..")throw new ArgumentException("环境名称仅允许字母、数字、点、横线、下划线");
        var conda=q.Provider=="micromamba";var target=Path.Combine(Store.Paths.Root,"environments",conda?"conda-envs":"python",name);
        if(Directory.Exists(target))throw new InvalidOperationException("目标环境已存在；请直接绑定复用，不能覆盖共享环境："+target);
        var runtime=conda?null:Resource(q.Id);if(runtime!=null&&(runtime.Name!="python"||runtime.Status!="ready"))throw new ArgumentException("--id 必须是可用的 Python 解释器");
        var commands=new List<CommandSpec>();
        if(conda)
        {
            var args=new List<string>{"create","-p",target,"-y"};if(q.File!=null)args.AddRange(["-f",Path.GetFullPath(q.File)]);else args.AddRange(["-c","conda-forge","python="+Required(q.Version,"version")]);commands.Add(new(Tool("micromamba"),args.ToArray()));
        }
        else
        {
            commands.Add(new(Tool("uv"),["venv","--seed","--python",runtime!.Executable,target]));
            if(q.File!=null)commands.Add(new(Tool("uv"),["pip","install","--python",Path.Combine(target,"Scripts","python.exe"),"-r",Path.GetFullPath(q.File)]));
        }
        if(!q.Apply)return commands;
        foreach(var command in commands)await RunChecked(command,ct);
        var exe=conda?Path.Combine(target,"python.exe"):Path.Combine(target,"Scripts","python.exe");await RunChecked(new(exe,["-B","-c","import sys;print(sys.version)"]),ct,30);
        if(!conda)await RunChecked(new(Tool("uv"),["pip","check","--python",exe]),ct,60);
        var resource=new Resource{Id=EnvManager.Core.Resource.Key(target),Name=name,Kind=conda?"conda":"venv",Provider=conda?"micromamba":"uv",Path=target,Executable=exe,Version=runtime?.Version??q.Version??"",Managed=true,Packages=Scanner.Packages(target),DependsOn=runtime==null?[]:[runtime.Id]};
        Store.Put("resource",resource.Id,resource);return resource;
    }
    private async Task<object> ExportEnvironment(Request q,CancellationToken ct)
    {
        var r=Resource(q.Id);var file=Path.GetFullPath(Required(q.File,"file"));var spec=r.Kind=="conda"?new CommandSpec(Tool("micromamba"),["env","export","-p",r.Path]):new(Tool("uv"),["pip","freeze","--python",r.Executable]);
        if(!q.Apply)return new{file,command=spec};
        var result=await Runner.Run(spec,ct,redactResult:false);if(result.ExitCode!=0)throw new IOException(result.Error);var content=Regex.Replace(result.Output,@"(?m)^prefix:.*\r?\n?","");Files.AtomicWrite(file,content);return new{file};
    }
    private async Task<object> RecoverEnvironment(Request q,CancellationToken ct)
    {
        var old=Resource(q.Id);if(old.Kind!="venv"||old.Status!="broken")throw new InvalidOperationException("仅为基础解释器失效的虚拟环境创建恢复候选，不改动原目录");
        var runtime=Store.All<Resource>("resource").FirstOrDefault(r=>r.Name=="python"&&r.Kind=="runtime"&&!r.Protected&&r.Status=="ready"&&r.Version==(q.Version??old.Version));
        if(runtime==null)throw new InvalidOperationException("缺少匹配解释器；指定已有兼容补丁版本 --version 或通过 mise 增加所需版本");
        if(runtime.Version.Split('.')[..2].SequenceEqual(old.Version.Split('.')[..2])==false)throw new InvalidOperationException("恢复候选需保持 Python 主次版本");
        if(Directory.EnumerateDirectories(Path.Combine(old.Path,"Lib","site-packages"),"*.dist-info").Any(d=>System.IO.File.Exists(Path.Combine(d,"direct_url.json"))))throw new InvalidOperationException("含本地 / URL 安装记录，需先审查来源，不凭包名重建");
        var recipe=string.Join("\n",old.Packages.OrderBy(p=>p.Key).Select(p=>p.Key+"=="+p.Value))+"\n";
        var file=Path.Combine(Store.Paths.Registry,"recover-"+old.Id+"-requirements.txt");
        if(!q.Apply)return new{source=old.Path,runtime,recipe,file,note="重建候选后仍保留原目录；通过项目验收才切换和清理"};
        Files.AtomicWrite(file,recipe);
        var created=await CreateEnvironment(new(){Action="env.create",Name="recovered-"+old.Id,Id=runtime.Id,File=file,Apply=true},ct);
        return new{source=old.Path,created,note="候选已建立，原失效目录保留；请先运行项目验证再绑定"};
    }
    public List<Binding> References(string id)
    {
        var bindings=Store.All<Binding>("binding").Where(b=>b.Resources.Values.Contains(id)).ToList();
        var resource=Store.Get<Resource>("resource",id);
        if(resource?.Kind is "venv" or "node_modules")foreach(var m in Store.All<Migration>("migration").Where(m=>m.ResourceId==id&&Files.IsLink(m.Source)))
        {
            if(!Files.PhysicalPath(m.Source).Equals(Files.PhysicalPath(resource.Path),StringComparison.OrdinalIgnoreCase))continue;
            var project=Path.GetDirectoryName(m.Source)!;if(!bindings.Any(b=>b.Project.Equals(project,StringComparison.OrdinalIgnoreCase)))bindings.Add(new(project,new(){{"compatibility-link",id}},m.Updated));
        }
        foreach(var dependent in Store.All<Resource>("resource").Where(r=>r.DependsOn.Contains(id)&&Directory.Exists(r.Path)))bindings.Add(new("环境："+dependent.Path,new(){{"interpreter",id}},dependent.LastUsed));
        return bindings;
    }
    public static List<object> Occupants(string path)
    {
        var list=new List<object>();foreach(var p in Process.GetProcesses()){try{var exe=p.MainModule?.FileName;if(exe!=null&&(exe.Equals(path,StringComparison.OrdinalIgnoreCase)||Files.Within(exe,path)))list.Add(new{p.Id,p.ProcessName,executable=exe});}catch{}finally{p.Dispose();}}return list;
    }
    private async Task<object> Remove(Request q,CancellationToken ct)
    {
        var r=Resource(q.Id);var refs=References(r.Id);var busy=Occupants(r.Path);
        if(!q.Apply)return new{resource=r,projects=refs,processes=busy,allowed=r.Managed&&!r.Protected&&refs.Count==0&&busy.Count==0};
        if(r.Protected||!r.Managed||refs.Count>0||busy.Count>0)throw new InvalidOperationException("环境受保护、未接管、被项目引用或正在运行；先处理使用方。"+Json.Of(new{refs,busy}));
        if(!Files.Within(r.Path,Store.Paths.Root))throw new InvalidOperationException("仅允许删除 F 盘管理目录中明确接管的环境");
        if(r.Provider=="mise")await RunChecked(new(Tool("mise"),["uninstall",r.Name+"@"+r.Version]),ct);
        else if(r.Kind=="conda")await RunChecked(new(Tool("micromamba"),["remove","-p",r.Path,"--all","-y"]),ct);
        else if(r.Kind=="venv")Files.DeleteTree(r.Path,Store.Paths.Root);
        else throw new InvalidOperationException("该资源类型不支持直接删除，请使用所属工具管理");
        if(Directory.Exists(r.Path))throw new IOException("删除后目录仍存在，未从清单移除");Store.Remove("resource",r.Id);return new{removed=r.Id};
    }
    private async Task<object> Container(Request q,CancellationToken ct)
    {
        CommandSpec spec;
        if(q.Action.StartsWith("compose."))
        {
            var project=Required(q.Project,"project");var args=new List<string>{"compose"};if(q.File!=null)args.AddRange(["-f",Path.GetFullPath(q.File)]);
            args.Add(q.Action[8..]);if(q.Action=="compose.up")args.Add("-d");if(q.Action=="compose.logs")args.AddRange(["--tail","200"]);spec=new(Tool("docker"),args.ToArray(),project);
        }
        else if(q.Action.StartsWith("devcontainer."))spec=new(Tool("devcontainer"),[q.Action[13..],"--workspace-folder",Required(q.Project,"project")]);
        else spec=q.Action switch
        {
            "container.start"=>new(Tool("docker"),["start",Required(q.Id,"id")]),
            "container.stop"=>new(Tool("docker"),["stop",Required(q.Id,"id")]),
            "container.logs"=>new(Tool("docker"),["logs","--tail","200",Required(q.Id,"id")]),
            "container.image-remove"=>new(Tool("docker"),["image","rm",Required(q.Id,"id")]),
            _=>new(Tool("docker"),["build","-t",Required(q.Name,"name"),Required(q.Project,"project")])
        };
        if(!q.Apply&&!q.Action.EndsWith("logs"))return spec;return await RunChecked(spec,ct);
    }
    private object GenerateDevcontainer(Request q)
    {
        var project=Path.GetFullPath(Required(q.Project,"project"));var image=Required(q.Name,"name");
        if(image.EndsWith(":latest")||!image.Contains(':'))throw new ArgumentException("请指定固定镜像标签或 digest");
        var file=Path.Combine(project,".devcontainer","devcontainer.json");var content=new { name=Path.GetFileName(project), image, customizations=new{vscode=new{settings=new Dictionary<string,object>()}} };
        if(q.Apply){if(System.IO.File.Exists(file))throw new IOException("devcontainer.json 已存在，保留现有配置");Json.Write(file,content);}return new{file,content,preview=!q.Apply};
    }
    private object GenerateNix(Request q)
    {
        var project=Path.GetFullPath(Required(q.Project,"project"));var language=q.Name??"python";var package=language switch{"python"=>"python312","node"=>"nodejs_22","go"=>"go",_=>throw new ArgumentException("支持 python/node/go")};
        var content="{\n  description = \"YueYangEnv development shell\";\n  inputs.nixpkgs.url = \"github:NixOS/nixpkgs/nixos-unstable\";\n  outputs = { self, nixpkgs }: let\n    system = \"x86_64-linux\";\n    pkgs = import nixpkgs { inherit system; };\n  in { devShells.${system}.default = pkgs.mkShell { packages = [ pkgs."+package+" pkgs.git pkgs.direnv ]; }; };\n}\n";
        if(q.Apply){foreach(var name in new[]{"flake.nix",".envrc"})if(System.IO.File.Exists(Path.Combine(project,name)))throw new IOException(name+" 已存在，保留原文件");Files.AtomicWrite(Path.Combine(project,"flake.nix"),content);Files.AtomicWrite(Path.Combine(project,".envrc"),"watch_file flake.nix\nwatch_file flake.lock\nif ! _envmanager_nix=$(nix print-dev-env); then return 1; fi\neval \"$_envmanager_nix\"\nunset _envmanager_nix\n");}
        return new{project,flake=content,status="生成后启用 Nix 并运行 nix.lock 固定 flake.lock；不伪造锁文件",preview=!q.Apply};
    }
    private async Task<object> EnableNix(Request q,CancellationToken ct)
    {
        var distro="EnvManager-Ubuntu";var location=Path.Combine(Store.Paths.Root,"wsl",distro);
        var install=new CommandSpec("wsl.exe",["--install","Ubuntu-24.04","--name",distro,"--location",location,"--no-launch"]);
        if(!q.Apply)return new{distro,location,command=install,note="使用现有 WSL 内核；首次创建专用开发发行版，保留 Docker 专用发行版"};
        var registered=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
        var exists=(registered?.GetSubKeyNames()??[]).Any(k=>registered!.OpenSubKey(k)?.GetValue("DistributionName")?.ToString()==distro);
        if(!exists)await RunChecked(install,ct,3600);
        var setup="set -eu; apt-get update; apt-get install -y curl xz-utils direnv git sudo; id -u envmanager >/dev/null 2>&1 || useradd -m -s /bin/bash envmanager; install -d -m 0755 /nix; chown envmanager /nix; su - envmanager -c 'command -v nix >/dev/null 2>&1 || (curl -fsSL https://nixos.org/nix/install -o /tmp/envmanager-nix-install && sh /tmp/envmanager-nix-install --no-daemon)'; printf '[user]\\ndefault=envmanager\\n' > /etc/wsl.conf; mkdir -p /home/envmanager/.config/nix; printf 'experimental-features = nix-command flakes\\n' > /home/envmanager/.config/nix/nix.conf; chown -R envmanager:envmanager /home/envmanager/.config; grep -q 'direnv hook' /home/envmanager/.bashrc || echo 'eval \"$(direnv hook bash)\"' >> /home/envmanager/.bashrc";
        await RunChecked(new("wsl.exe",["-d",distro,"-u","root","--exec","bash","-lc",setup]),ct,3600);
        var check=await RunChecked(new("wsl.exe",["-d",distro,"-u","envmanager","--exec","bash","-lc",". ~/.nix-profile/etc/profile.d/nix.sh; nix --version; direnv --version"]),ct);
        new Scanner(Store).Scan();return check;
    }
    private async Task<object> Nix(Request q,CancellationToken ct)
    {
        var project=Path.GetFullPath(Required(q.Project,"project"));var linux="/mnt/"+char.ToLowerInvariant(project[0])+project[2..].Replace('\\','/');
        var command=q.Action switch{"nix.lock"=>"nix flake lock","nix.allow"=>"direnv allow .","nix.shell"=>"exec nix develop",_=>"nix develop --command "+string.Join(" ",q.Args.Select(Files.Sh))};
        if(q.Action=="nix.run"&&q.Args.Length==0)throw new ArgumentException("nix.run 需要 -- 后的命令");
        var spec=new CommandSpec("wsl.exe",["-d","EnvManager-Ubuntu","-u","envmanager","--exec","bash","-lc",". ~/.nix-profile/etc/profile.d/nix.sh; cd "+Files.Sh(linux)+" && "+command]);
        if(!q.Apply)return spec;
        if(q.Action=="nix.shell")
        {
            if(!Store.All<Resource>("resource").Any(r=>r.Name=="EnvManager-Ubuntu"))throw new InvalidOperationException("Nix 尚未启用，请先使用 nix.enable");
            var start=new ProcessStartInfo(spec.File){UseShellExecute=true};foreach(var arg in spec.Args)start.ArgumentList.Add(arg);Process.Start(start);return new{opened=true};
        }
        return await RunChecked(spec,ct);
    }
    private async Task<object> Audit(Request q,CancellationToken ct)
    {
        new Scanner(Store).Refresh();var resources=Store.All<Resource>("resource");
        foreach(var r in resources.Where(r=>r.Status=="ready"&&r.Version.Length==0&&r.Kind is "tool" or "runtime" or "system"&&System.IO.File.Exists(r.Executable)&&new[]{"python","node","go","uv","mise","micromamba","pnpm","npm","git","docker","dotnet","java","rustc","cargo"}.Contains(r.Name)))
        {
            var version=await Runner.Run(new(r.Executable,r.Name=="java"?["-version"]:r.Name=="go"?["version"]:["--version"]),ct,20);
            var match=Regex.Match(version.Output+version.Error,@"\d+\.\d+(?:\.\d+)?");if(version.ExitCode==0&&match.Success)Store.Put("resource",r.Id,r with{Version=match.Value});
        }
        resources=Store.All<Resource>("resource");
        var known=Store.Paths.EnvironmentVariables().Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var env=Environment.GetEnvironmentVariables().Keys.Cast<string>().Order().ToDictionary(k=>k,k=>Regex.IsMatch(k,"(?i)TOKEN|KEY|SECRET|PASSWORD|CREDENTIAL|AUTH")?"***":known.Contains(k)||Regex.IsMatch(k,@"(?i)^(PATH|PATHEXT|SYSTEMROOT|WINDIR|APPDATA|LOCALAPPDATA|TEMP|TMP|USERPROFILE|PROGRAMFILES(?:\(X86\))?|VSINSTALLDIR|VCINSTALLDIR|VISUALSTUDIOVERSION|VSCMD_ARG_.*|WINDOWSSDKDIR|CUDA_PATH(?:_V\d+_\d+)?|JAVA_HOME|DOTNET_ROOT)$")?Files.Redact(Environment.GetEnvironmentVariable(k)??""):"[非开发变量，已隐藏]");
        var ports=await Runner.Run(new("netstat.exe",["-ano"]),ct,30);
        var processes=Process.GetProcesses().Select(p=>{try{return new{pid=p.Id,name=p.ProcessName,executable=p.MainModule?.FileName};}catch{return new{pid=p.Id,name=p.ProcessName,executable=(string?)null};}finally{p.Dispose();}}).ToList();
        var data=new{generated=DateTimeOffset.UtcNow,revision=Store.Revision,resources,projects=Store.All<Binding>("binding"),environment=env,ports=ports.Output,processes,drives=DriveInfo.GetDrives().Where(d=>d.IsReady).Select(d=>new{d.Name,d.AvailableFreeSpace,d.TotalSize}),issues=resources.Where(r=>r.Status!="ready"),operations=Store.All<Operation>("operation").OrderByDescending(o=>o.Started).Take(20)};
        if(q.File!=null){var file=Path.GetFullPath(q.File);if(file.EndsWith(".html",StringComparison.OrdinalIgnoreCase))Files.AtomicWrite(file,"<!doctype html><meta charset='utf-8'><title>洋创AI环境 · 环境巡检</title><style>body{font:15px Segoe UI, sans-serif;max-width:1200px;margin:40px auto;background:#f4f6fa;color:#17223b}pre{white-space:pre-wrap;background:white;padding:24px;border-radius:12px}</style><h1>洋创AI环境 · 环境巡检</h1><pre>"+WebUtility.HtmlEncode(Json.Of(data))+"</pre>");else Json.Write(file,data);}return data;
    }
    private async Task<object> Cleanup(Request q,CancellationToken ct)
    {
        var candidates=Store.All<Resource>("resource").Where(r=>r.Managed&&!r.Protected&&r.Kind is "venv" or "conda"&&DateTimeOffset.UtcNow-r.LastUsed>TimeSpan.FromDays(90)&&References(r.Id).Count==0&&Occupants(r.Path).Count==0).ToList();
        if(!q.Apply)return new{environments=candidates,cacheActions=new[]{"uv","pnpm","docker-dangling"},note="模型和 Docker 数据卷不在普通清理范围。缓存工具自行计算清理量；以执行后磁盘变化为准。"};
        if(q.Id!=null){if(!candidates.Any(r=>r.Id==q.Id))throw new InvalidOperationException("资源不符合闲置清理条件");return await Remove(q,ct);}
        var spec=q.Name switch{"uv"=>new CommandSpec(Tool("uv"),["cache","prune"]),"pnpm"=>new(Tool("pnpm"),["store","prune","--store-dir",Path.Combine(Store.Paths.Root,"cache","pnpm")]),"docker-dangling"=>new(Tool("docker"),["image","prune","-f"]),_=>throw new ArgumentException("指定 --id 或 --name uv/pnpm/docker-dangling")};
        var drive=new DriveInfo(Path.GetPathRoot(Store.Paths.Root)!);var before=drive.AvailableFreeSpace;var result=await RunChecked(spec,ct);return new{result,freeSpaceDelta=new DriveInfo(drive.Name).AvailableFreeSpace-before};
    }
}


