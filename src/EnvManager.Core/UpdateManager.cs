using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.IO.Compression;

namespace EnvManager.Core;

public sealed record UpdateCheck(string Id,string Current,string Latest,string State,string Message,string TargetRef,string Fingerprint,DateTimeOffset CheckedAt);
public sealed record UpdatePlan(string Id,DateTimeOffset Created,List<UpdateEntry> Items,string State="planned");
public sealed record UpdateEntry(SoftwareItem Item,UpdateCheck Check,string[]? RetireIds=null);
public sealed record UpdateOutcome(string Id,string Name,string State,string Message,string Backup="");
public sealed record UpdateRun(string Id,string PlanId,DateTimeOffset Started,List<UpdateOutcome> Items);

public sealed class UpdateManager(Engine engine,HttpClient? client=null)
{
    private Store Store=>engine.Store;
    private static readonly HttpClient Http=CreateHttp();
    private static HttpClient CreateHttp(){var c=new HttpClient{Timeout=TimeSpan.FromSeconds(18)};c.DefaultRequestHeaders.UserAgent.ParseAdd("YueYangEnv/0.3");return c;}
    private async Task<JsonObject> Get(string url,CancellationToken ct)
    {using var response=await (client??Http).GetAsync(url,ct);response.EnsureSuccessStatusCode();return JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))?.AsObject()??new();}
    public static bool Stable(string value)=>Regex.IsMatch(value,@"^v?\d+(?:\.\d+){1,3}$");
    public static int Compare(string? a,string? b)
    {
        var av=Regex.Match(a??"",@"\d+(?:\.\d+){0,3}").Value;var bv=Regex.Match(b??"",@"\d+(?:\.\d+){0,3}").Value;
        if(Version.TryParse(av.Contains('.')?av:av+".0",out var x)&&Version.TryParse(bv.Contains('.')?bv:bv+".0",out var y))return x.CompareTo(y);
        return string.Compare(a,b,StringComparison.OrdinalIgnoreCase);
    }
    public static string Series(string name,string version)
    {var m=Regex.Match(version,@"\d+(?:\.\d+)+").Value.Split('.');return string.Join('.',m.Take(name.ToLowerInvariant() is "python" or "go"?2:1));}
    public static string Family(Resource resource)
    {
        var vendor=resource.Provider;var architecture=System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString();
        if(resource.Name is "java" or "jdk")
        {
            var release=System.IO.Path.Combine(resource.Path,"release");var content=File.Exists(release)?File.ReadAllText(release):"";
            var found=Regex.Match(content,"(?m)^IMPLEMENTOR\\s*=\\s*\"([^\"]+)\"").Groups[1].Value;
            vendor=found.Length>0?found:"unknown:"+resource.Path;
            var arch=Regex.Match(content,"(?m)^OS_ARCH\\s*=\\s*\"([^\"]+)\"").Groups[1].Value;if(arch.Length>0)architecture=arch;
        }
        return string.Join(':',resource.Name,Series(resource.Name,resource.Version),resource.Platform,vendor,architecture);
    }
    public static string Fingerprint(SoftwareItem item)
    {
        var parts=new List<string>{item.Id,item.Version,item.PhysicalKey,Json.Of(item.Source)};
        foreach(var file in new[]{item.ConfigPath,System.IO.Path.Combine(item.Path,"SKILL.md"),System.IO.Path.Combine(item.Path,"package.json"),System.IO.Path.Combine(item.Source.Root,"package.json"),System.IO.Path.Combine(item.Source.Root,"package-lock.json"),System.IO.Path.Combine(item.Source.Root,"pnpm-lock.yaml"),System.IO.Path.Combine(item.Source.Root,"yarn.lock"),System.IO.Path.Combine(item.Source.Root,".git","HEAD")}.Where(File.Exists).Distinct())
            parts.Add(file+":"+Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n',parts))));
    }
    public async Task<object> Execute(Request q,CancellationToken ct)
    {
        if(q.Action=="update.history")return Store.All<UpdateRun>("update-run").OrderByDescending(x=>x.Started).Take(100).ToList();
        if(q.Action=="runtime.retention")return Retention();
        if(q.Action=="update.apply")
        {
            var plan=Store.All<UpdatePlan>("update-plan").SingleOrDefault(x=>x.Id==q.Id)??throw new ArgumentException("指定已保存的更新计划 ID");
            if(!q.Apply)return plan;
            if(plan.State!="planned")throw new InvalidOperationException("计划已执行；失败项请重新检查并生成计划");
            return await Apply(plan,ct);
        }
        var catalog=new SoftwareCatalog(engine);var all=catalog.List();
        var ids=(q.Id??"").Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        var selected=ids.Length==0?all.Where(x=>x.Kind!="software").ToList():all.Where(x=>ids.Contains(x.Id)).ToList();
        if(ids.Any(id=>selected.All(x=>x.Id!=id)))throw new ArgumentException("条目已变化，请刷新清单");
        if(q.Action=="update.check")
        {
            var checks=new System.Collections.Concurrent.ConcurrentBag<UpdateCheck>();
            await Parallel.ForEachAsync(selected,new ParallelOptions{MaxDegreeOfParallelism=4,CancellationToken=ct},async(item,token)=>{var c=await Check(item,token);Store.Put("update-check",item.Id,c);checks.Add(c);engine.Runner.Report(item.Name+"："+c.State+" "+c.Message);});
            return checks.OrderBy(x=>x.Id).ToList();
        }
        if(q.Action!="update.plan")throw new ArgumentException("未知更新操作");
        if(ids.Length==0)throw new ArgumentException("更新计划需要明确选择 --id，可用逗号分隔");
        var cached=Store.All<UpdateCheck>("update-check");var entries=new List<UpdateEntry>();
        foreach(var item in selected)
        {
            var check=cached.SingleOrDefault(x=>x.Id==item.Id)??throw new ArgumentException("先检查更新："+item.Name);
            if(check.Fingerprint!=Fingerprint(item))throw new InvalidOperationException("本地状态变化，请重新检查："+item.Name);
            if(check.State!="available")throw new InvalidOperationException(item.Name+"："+check.Message+"；仅可更新有确定新版的条目");
            var retire=item.Source.Kind=="runtime"?Store.All<Resource>("resource").Where(r=>r.Kind=="runtime"&&r.Name==item.Source.Package&&Series(r.Name,r.Version)==Series(r.Name,check.Latest)&&Compare(r.Version,check.Latest)<0&&CanRetire(r)).Select(r=>r.Id).ToArray():[];
            entries.Add(new(item,check,retire));
        }
        var result=new UpdatePlan(Guid.NewGuid().ToString("N")[..12],DateTimeOffset.UtcNow,entries);
        if(q.Apply)Store.Put("update-plan",result.Id,result);return result;
    }
    public async Task<UpdateCheck> Check(SoftwareItem item,CancellationToken ct=default)
    {
        var latest="";var target="";var state="unknown";var message="没有可靠版本来源，请配置来源或通过宿主检查";
        try
        {
            ct.ThrowIfCancellationRequested();var s=item.Source;
            switch(s.Kind)
            {
                case "runtime":
                    var versions=await Run(new(engine.Tool("mise"),["ls-remote",s.Package]),ct,60,quiet:true);
                    latest=versions.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).Where(Stable).Where(v=>Series(s.Package,v)==Series(s.Package,item.Version)).OrderByDescending(v=>v,Comparer<string>.Create(Compare)).FirstOrDefault()??"";target=latest;break;
                case "npm":
                    var npm=await Get("https://registry.npmjs.org/"+Uri.EscapeDataString(s.Package),ct);latest=SoftwareCatalog.Text(npm["dist-tags"]?["latest"]);target=latest;break;
                case "pypi":
                    var pip=await Get("https://pypi.org/pypi/"+Uri.EscapeDataString(s.Package)+"/json",ct);latest=SoftwareCatalog.Text(pip["info"]?["version"]);target=latest;break;
                case "unity":
                    var unity=await Get(s.Url.TrimEnd('/')+"/"+Uri.EscapeDataString(s.Package),ct);latest=SoftwareCatalog.Text(unity["dist-tags"]?["latest"]);target=latest;message="在对应 Unity 编辑器中更新到所列版本并验证项目";break;
                case "git":
                    if(s.Url.Length==0)throw new IOException("本地仓库未配置 HTTPS origin");
                    var dirty=await Run(new(engine.Tool("git"),["-C",s.Root,"status","--porcelain"]),ct,30);
                    if(dirty.Trim().Length>0)return new(item.Id,item.Version,"","conflict","本地仓库有修改或未跟踪文件，保留原内容","",Fingerprint(item),DateTimeOffset.UtcNow);
                    var tags=await Run(new(engine.Tool("git"),["ls-remote","--tags",s.Url]),ct,45);
                    var rows=tags.Split('\n',StringSplitOptions.RemoveEmptyEntries).Select(line=>line.Trim().Split('\t')).Where(a=>a.Length==2).Select(a=>new{sha=a[0],tag=a[1].Replace("refs/tags/","").Replace("^{}","")}).Where(x=>Stable(x.tag)).OrderByDescending(x=>x.tag,Comparer<string>.Create(Compare)).ToList();
                    if(rows.Count>0){latest=rows[0].tag.TrimStart('v');var chosen=rows.FirstOrDefault(x=>x.tag==rows[0].tag&&tags.Contains(x.sha+"\trefs/tags/"+x.tag+"^{}"))??rows[0];target=chosen.sha;}
                    if(target.Length>0)
                    {
                        var head=(await Run(new(engine.Tool("git"),["-C",s.Root,"rev-parse","HEAD"]),ct,20)).Trim();
                        var known=await engine.Runner.Run(new(engine.Tool("git"),["-C",s.Root,"cat-file","-e",target+"^{commit}"]),ct,20,reportOutput:false);
                        var ancestor=known.ExitCode==0?await engine.Runner.Run(new(engine.Tool("git"),["-C",s.Root,"merge-base","--is-ancestor",target,head]),ct,20,reportOutput:false):null;
                        if(head==target||ancestor?.ExitCode==0)return new(item.Id,item.Version,latest,"current","当前提交已包含最新发布，保留已有提交",target,Fingerprint(item),DateTimeOffset.UtcNow);
                    }
                    break;
                case "vscode":
                    var data=new JsonObject{["filters"]=new JsonArray(new JsonObject{["criteria"]=new JsonArray(new JsonObject{["filterType"]=7,["value"]=s.Package}),["pageNumber"]=1,["pageSize"]=1}),["flags"]=17};
                    using(var request=new HttpRequestMessage(HttpMethod.Post,"https://marketplace.visualstudio.com/_apis/public/gallery/extensionquery"))
                    {
                        request.Headers.TryAddWithoutValidation("Accept","application/json;api-version=7.2-preview.1");request.Content=new StringContent(data.ToJsonString(),Encoding.UTF8,"application/json");
                        using var response=await (client??Http).SendAsync(request,ct);response.EnsureSuccessStatusCode();var gallery=JsonNode.Parse(await response.Content.ReadAsStringAsync(ct));
                        var platform="win32-"+System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();
                        latest=gallery?["results"]?[0]?["extensions"]?[0]?["versions"]?.AsArray().Where(v=>SoftwareCatalog.Text(v?["targetPlatform"]) is "" or "universal"||SoftwareCatalog.Text(v?["targetPlatform"])==platform).Where(v=>v?["properties"] is not JsonArray props||!props.Any(p=>SoftwareCatalog.Text(p?["key"])=="Microsoft.VisualStudio.Code.PreRelease"&&SoftwareCatalog.Text(p?["value"])=="true")).Select(v=>SoftwareCatalog.Text(v?["version"])).Where(Stable).OrderByDescending(v=>v,Comparer<string>.Create(Compare)).FirstOrDefault()??"";target=latest;
                    }break;
                case "native":
                    var github=Regex.Match(s.Url,@"^https://github\.com/([^/]+)/([^/]+)");
                    if(github.Success){var release=await Get("https://api.github.com/repos/"+github.Groups[1].Value+"/"+github.Groups[2].Value.Replace(".git","")+"/releases/latest",ct);latest=SoftwareCatalog.Text(release["tag_name"]).TrimStart('v');target=latest;}
                    else{state="native";message="通过原生客户端或官方网站检查更新";}break;
                case "marketplace":
                    var bytes=await (client??Http).GetByteArrayAsync(s.Url,ct);
                    using(var zip=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read))
                    {
                        foreach(var manifest in zip.Entries.Where(x=>x.FullName.EndsWith("/marketplace.json",StringComparison.OrdinalIgnoreCase)))
                        {
                            using var reader=new StreamReader(manifest.Open());var market=JsonNode.Parse(await reader.ReadToEndAsync(ct));
                            var plugin=market?["plugins"]?.AsArray().FirstOrDefault(x=>SoftwareCatalog.Text(x?["name"])==s.Package);
                            if(plugin!=null){latest=SoftwareCatalog.Text(plugin["version"]);break;}
                        }
                    }
                    target=Convert.ToHexString(SHA256.HashData(bytes));if(latest.Length==0){state="native";message="市场未提供此插件的独立版本，请在宿主检查";}break;
            }
            if(latest.Length>0)
            {
                if(!Stable(latest)){state="unknown";message="来源未返回可比较的稳定版本";}
                else if(item.Version.Length==0){state="unknown";message="当前版本未知，请先确认已安装版本";}
                else if(Compare(latest,item.Version)>0||s.Kind=="git"&&!Stable(item.Version)){state="available";message=s.Kind is "native" or "unity" or "marketplace"?"有新版；需要通过宿主／来源入口完成更新":"有稳定新版，确认后更新";}
                else{state="current";message="当前已是该系列的最新稳定版本";}
            }
        }
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){state="error";message="版本查询超时，可重试";}
        catch(Exception ex) when(ex is not OperationCanceledException){state="error";message=Files.Redact(ex.Message);}
        return new(item.Id,item.Version,latest,state,message,target,Fingerprint(item),DateTimeOffset.UtcNow);
    }
    private async Task<string> Run(CommandSpec command,CancellationToken ct,int timeout=600,bool quiet=false)
    {var result=await engine.Runner.Run(command,ct,timeout,reportOutput:!quiet);if(result.ExitCode!=0)throw new IOException(result.Error+result.Output);return result.Output;}
    private async Task<UpdateRun> Apply(UpdatePlan plan,CancellationToken ct)
    {
        var run=new UpdateRun(Guid.NewGuid().ToString("N")[..12],plan.Id,DateTimeOffset.UtcNow,[]);
        // Validate the complete selection before any installer runs.
        var current=new SoftwareCatalog(engine).List();
        foreach(var entry in plan.Items)
        {
            var item=current.SingleOrDefault(x=>x.Id==entry.Item.Id)??throw new IOException("条目消失，请重新预览");
            if(Fingerprint(item)!=entry.Check.Fingerprint)throw new IOException("本地状态变化，请重新生成计划："+item.Name);
            var fresh=await Check(item,ct);
            if(fresh.State!="available"||fresh.Latest!=entry.Check.Latest||fresh.TargetRef!=entry.Check.TargetRef)throw new IOException("更新来源或目标版本变化，请重新生成计划："+item.Name);
        }
        Store.Put("update-plan",plan.Id,plan with{State="running"});
        var done=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var entry in plan.Items.OrderBy(x=>x.Item.Kind=="runtime"?0:x.Item.Project.Length==0?1:2))
        {
            var item=entry.Item;var key=item.Source.Kind=="git"?item.Source.Root:item.PhysicalKey+":"+item.Source.Package;
            if(ct.IsCancellationRequested){run.Items.Add(new(item.Id,item.Name,"cancelled","已取消后续任务"));continue;}
            if(!done.Add(key)){run.Items.Add(new(item.Id,item.Name,"shared","共享实体已在本批次处理"));continue;}
            var backup=System.IO.Path.Combine(Store.Paths.Home,"data","updates",run.Id,Resource.Key(item.Id.Replace(':','_').Replace('/','_')));
            try
            {
                var owner=Store.All<Resource>("resource").FirstOrDefault(r=>r.Path.Equals(item.Source.Root,StringComparison.OrdinalIgnoreCase)||r.Path.Equals(item.Path,StringComparison.OrdinalIgnoreCase));
                using var resourceLease=await Store.Lock(ct,owner?.Id??item.Id.Replace("skill:",""));
                var actualItem=new SoftwareCatalog(engine).List().SingleOrDefault(x=>x.Id==item.Id)??throw new IOException("条目在执行前消失");
                if(Fingerprint(actualItem)!=entry.Check.Fingerprint)throw new IOException("执行前状态变化，请重新预览");
                Directory.CreateDirectory(backup);Json.Write(System.IO.Path.Combine(backup,"entry.json"),entry);
                foreach(var f in new[]{item.ConfigPath,System.IO.Path.Combine(item.Project,"package.json"),System.IO.Path.Combine(item.Project,"package-lock.json"),System.IO.Path.Combine(item.Project,"pnpm-lock.yaml"),System.IO.Path.Combine(item.Project,"yarn.lock")}.Where(File.Exists).Distinct())File.Copy(f,System.IO.Path.Combine(backup,System.IO.Path.GetFileName(f)),true);
                var outcome=await Install(entry,backup,ct);run.Items.Add(outcome);
                Store.Put("update-check",item.Id,entry.Check with{Current=outcome.State is "installed" or "restart"?entry.Check.Latest:entry.Check.Current,State=outcome.State,Message=outcome.Message});
            }
            catch(Exception ex){run.Items.Add(new(item.Id,item.Name,ex is OperationCanceledException?"cancelled":"failed",Files.Redact(ex.Message),backup));}
            Store.Put("update-run",run.Id,run);engine.Runner.Report(item.Name+"："+run.Items[^1].State+" "+run.Items[^1].Message);
        }
        Store.Put("update-run",run.Id,run);Store.Put("update-plan",plan.Id,plan with{State="finished"});return run;
    }
    private async Task<UpdateOutcome> Install(UpdateEntry entry,string backup,CancellationToken ct)
    {
        var item=entry.Item;var source=item.Source;var target=entry.Check.Latest;
        switch(source.Kind)
        {
            case "native":case "unity":case "marketplace":return new(item.Id,item.Name,"native","请在原生入口选择 "+target+"；尚未执行安装",backup);
            case "runtime":
                await engine.InstallRuntime(new(){Name=source.Package,Version=target,Apply=true},ct);
                var retired=new List<string>();
                foreach(var id in entry.RetireIds??[])
                {
                    var old=Store.Get<Resource>("resource",id);if(old==null||!CanRetire(old))continue;
                    await Run(new(engine.Tool("mise"),["uninstall",old.Name+"@"+old.Version]),ct);if(Directory.Exists(old.Path))throw new IOException("旧版本目录仍存在，保留登记："+old.Path);Store.Remove("resource",old.Id);retired.Add(old.Version);
                }
                return new(item.Id,item.Name,"installed","已安装 "+target+"；清理无引用旧版："+string.Join("、",retired)+"。仍有引用的版本保留，见 runtime.retention。",backup);
            case "git":
                if((await Run(new(engine.Tool("git"),["-C",source.Root,"status","--porcelain"]),ct)).Trim().Length>0)throw new IOException("执行前检测到本地修改，已停止");
                var head=(await Run(new(engine.Tool("git"),["-C",source.Root,"rev-parse","HEAD"]),ct)).Trim();File.WriteAllText(System.IO.Path.Combine(backup,"previous-head.txt"),head);
                await Run(new(engine.Tool("git"),["-C",source.Root,"bundle","create",System.IO.Path.Combine(backup,"repository.bundle"),"HEAD"]),ct);
                await Run(new(engine.Tool("git"),["-C",source.Root,"fetch",source.Url,entry.Check.TargetRef]),ct);
                await Run(new(engine.Tool("git"),["-C",source.Root,"checkout","--detach",entry.Check.TargetRef]),ct);
                if((await Run(new(engine.Tool("git"),["-C",source.Root,"rev-parse","HEAD"]),ct)).Trim()!=entry.Check.TargetRef)throw new IOException("Git 实际提交与确认目标不符");
                if(Store.Get<Resource>("resource",item.Id) is {} gitResource)Store.Put("resource",gitResource.Id,gitResource with{Version=target});
                return new(item.Id,item.Name,"restart","已安装发布提交 "+target+"；宿主重载后生效，原提交与 bundle 已备份",backup);
            case "vscode":
                if(!File.Exists(source.Executable))throw new IOException("未发现 VS Code CLI，使用原生扩展入口");
                if(Directory.Exists(item.Path)){var snapshot=System.IO.Path.Combine(backup,"extension");await Task.Run(()=>Migrator.CopyTree(item.Path,snapshot,ct),ct);await Task.Run(()=>Migrator.CheckCopy(item.Path,snapshot,ct),ct);}
                await Run(new(source.Executable,["--install-extension",source.Package+"@"+target,"--force"]),ct);
                var extensions=await Run(new(source.Executable,["--list-extensions","--show-versions"]),ct);
                if(!extensions.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).Contains(source.Package+"@"+target,StringComparer.OrdinalIgnoreCase))throw new IOException("VS Code 尚未报告目标版本，请刷新检查实际状态");
                return new(item.Id,item.Name,"restart","已核实安装版本 "+target+"；重新加载 VS Code 后生效",backup);
            case "npm":
                var root=source.Root;var manager=File.Exists(System.IO.Path.Combine(root,"pnpm-lock.yaml"))?"pnpm":File.Exists(System.IO.Path.Combine(root,"yarn.lock"))?"yarn":"npm";
                var executable=Runner.Find(manager)??throw new IOException("未发现项目原包管理器："+manager);
                if(!Regex.IsMatch(source.Package,@"^(?:@[a-z0-9_.-]+/)?[a-z0-9_.-]+$"))throw new IOException("包名无效");
                try
                {
                    var dev=SoftwareCatalog.ReadObject(System.IO.Path.Combine(root,"package.json"))["devDependencies"]?[source.Package]!=null;
                    var args=manager=="npm"?new[]{"install",source.Package+"@"+target,"--save-exact",dev?"--save-dev":"--save-prod"}:manager=="pnpm"?new[]{"add",source.Package+"@"+target,"--save-exact",dev?"--save-dev":"--save-prod"}:dev?new[]{"add",source.Package+"@"+target,"--exact","--dev"}:new[]{"add",source.Package+"@"+target,"--exact"};
                    await Run(new(executable,args,root),ct);
                    var actual=SoftwareCatalog.Text(SoftwareCatalog.ReadObject(System.IO.Path.Combine(root,"node_modules",source.Package.Replace('/',System.IO.Path.DirectorySeparatorChar),"package.json"))["version"]);
                    if(actual!=target)throw new IOException("实际包版本与目标不符："+actual);
                    if(SoftwareCatalog.ReadObject(System.IO.Path.Combine(root,"package.json"))["scripts"]?["build"]!=null)await Run(new(executable,["run","build"],root),ct);
                    return new(item.Id,item.Name,"installed","已安装 "+target+"；"+(SoftwareCatalog.ReadObject(System.IO.Path.Combine(root,"package.json"))["scripts"]?["build"]!=null?"项目构建通过":"未配置 build 脚本，仍需项目运行验收"),backup);
                }
                catch(Exception installError)
                {
                    foreach(var name in new[]{"package.json","package-lock.json","pnpm-lock.yaml","yarn.lock"}){var saved=System.IO.Path.Combine(backup,name);if(File.Exists(saved))File.Copy(saved,System.IO.Path.Combine(root,name),true);else if(name!="package.json"&&File.Exists(System.IO.Path.Combine(root,name)))File.Delete(System.IO.Path.Combine(root,name));}
                    var restoreArgs=manager=="npm"?File.Exists(System.IO.Path.Combine(root,"package-lock.json"))?new[]{"ci"}:new[]{"install"}:manager=="pnpm"?new[]{"install","--frozen-lockfile"}:File.Exists(System.IO.Path.Combine(root,".yarnrc.yml"))?new[]{"install","--immutable"}:new[]{"install","--frozen-lockfile"};
                    try{await Run(new(executable,restoreArgs,root),CancellationToken.None);}catch(Exception restore){File.WriteAllText(System.IO.Path.Combine(backup,"restore-error.txt"),restore.Message);throw new IOException("更新失败，清单已恢复但依赖还原未完成。备份："+backup+"；"+restore.Message,installError);}
                    throw new IOException("更新未完成，清单及依赖已恢复。"+installError.Message,installError);
                }
            case "pypi":
                return await InstallPythonTool(entry,backup,ct);
            default:throw new IOException("该来源尚无自动更新方式，请使用原生入口");
        }
    }
    private async Task<UpdateOutcome> InstallPythonTool(UpdateEntry entry,string backup,CancellationToken ct)
    {
        var item=entry.Item;var s=item.Source;var old=Store.All<Resource>("resource").SingleOrDefault(r=>r.Path.Equals(s.Root,StringComparison.OrdinalIgnoreCase)&&r.Kind=="venv")??throw new IOException("仅更新已登记的专用 Python 工具虚拟环境");
        if(engine.References(old.Id).Count>0||Engine.Occupants(old.Path).Count>0)throw new IOException("工具环境有项目引用或正在使用，请退出并先验证引用");
        if(Files.IsLink(old.Path))throw new IOException("该环境通过兼容链接引用；请先在环境管理中处理现有迁移");
        var uv=engine.Tool("uv");var freeze=await Run(new(uv,["pip","freeze","--python",old.Executable]),ct);File.WriteAllText(System.IO.Path.Combine(backup,"requirements-before.txt"),freeze);
        if(freeze.Split('\n').Any(x=>x.Trim().Length>0&&!Regex.IsMatch(x.Trim(),@"^[A-Za-z0-9_.-]+==[^\s]+$")))throw new IOException("含 editable／URL 依赖，保留环境并使用项目迁移流程");
        var cfg=File.ReadAllText(System.IO.Path.Combine(old.Path,"pyvenv.cfg"));var home=Regex.Match(cfg,@"(?m)^home\s*=\s*(.+)$").Groups[1].Value.Trim();var python=System.IO.Path.Combine(home,"python.exe");if(!File.Exists(python))throw new IOException("未找到原基础解释器");
        var candidate=System.IO.Path.Combine(Store.Paths.Root,"environments","python",old.Name+"-update-"+Guid.NewGuid().ToString("N")[..8]);
        await Run(new(uv,["venv","--python",python,candidate]),ct);var exe=System.IO.Path.Combine(candidate,"Scripts","python.exe");
        var requirements=freeze.Split('\n').Where(x=>!x.Split("==")[0].Trim().Replace('_','-').Equals(s.Package.Replace('_','-'),StringComparison.OrdinalIgnoreCase));var file=System.IO.Path.Combine(backup,"requirements-candidate.txt");File.WriteAllLines(file,requirements.Append(s.Package+"=="+entry.Check.Latest));
        await Run(new(uv,["pip","install","--python",exe,"-r",file]),ct);await Run(new(uv,["pip","check","--python",exe]),ct);
        if(!Scanner.Packages(candidate).TryGetValue(s.Package,out var actual)||actual!=entry.Check.Latest)throw new IOException("候选工具版本校验失败，原环境保留");
        var saved=old.Path+".envmanager-update-"+Guid.NewGuid().ToString("N")[..8];Directory.Move(old.Path,saved);
        try{await Run(new("powershell.exe",["-NoProfile","-Command","$ErrorActionPreference='Stop'; New-Item -ItemType Junction -Path "+Files.Ps(old.Path)+" -Target "+Files.Ps(candidate)+" | Out-Null"]),ct);}
        catch{Directory.Move(saved,old.Path);throw;}
        Store.Put("resource",old.Id,old with{Path=candidate,Executable=exe,Packages=Scanner.Packages(candidate)});File.WriteAllText(System.IO.Path.Combine(backup,"environment-backup.txt"),saved);
        return new(item.Id,item.Name,"restart","新候选依赖校验通过，兼容入口已接入；旧环境保留于 "+saved+"，宿主重载后验收",backup);
    }
    public List<object> Retention()
    {
        var runtimes=Store.All<Resource>("resource").Where(r=>r.Kind=="runtime").ToList();
        return runtimes.Select(r=>
        {
            var series=Series(r.Name,r.Version);var family=Family(r);var newer=runtimes.Where(x=>x.Id!=r.Id&&Family(x)==family&&x.Status=="ready"&&Compare(x.Version,r.Version)>0).OrderByDescending(x=>x.Version,Comparer<string>.Create(Compare)).FirstOrDefault();
            var refs=engine.References(r.Id);var dependents=Store.All<Resource>("resource").Where(x=>x.DependsOn.Contains(r.Id)).ToList();
            var reason=newer==null?"当前兼容系列保留版本":r.Protected||Scanner.Packaged(r.Path)?"软件／SDK 自带，保留完整性":r.Provider!="mise"||!r.Managed?"外部安装器或未接管版本，保留原管理方式":refs.Count>0||dependents.Count>0?"项目或虚拟环境仍引用旧版，验证迁移后清理":Engine.Occupants(r.Path).Count>0?"进程正在使用":"可通过 remove 预览并清理";
            return (object)new{r.Id,r.Name,r.Version,r.Path,series,family,newer=newer?.Version,references=refs.Select(x=>x.Project),dependents=dependents.Select(x=>x.Id),reason};
        }).ToList();
    }
    private bool CanRetire(Resource r)=>r.Managed&&r.Provider=="mise"&&!r.Protected&&!Scanner.Packaged(r.Path)&&Files.Within(r.Path,Store.Paths.Root)&&engine.References(r.Id).Count==0&&Engine.Occupants(r.Path).Count==0;
}

