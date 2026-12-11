using System.Text.Json;

namespace EnvManager.Core;

public sealed record EnvironmentRow(Resource Resource,string Category,string DisplayName,string[] Projects,string[] RelatedEnvironmentIds)
{
    public string Id=>Resource.Id;
    public string Path=>Resource.Path;
    public string KindLabel=>Resource.Kind=="sdk"?"SDK / 运行库":Resource.KindLabel;
    public string VersionLabel=>Resource.Version.Length>0?Resource.Version:Resource.Kind=="node_modules"?"按包分别列出":"未识别";
    public string StatusLabel=>Resource.StatusLabel;
    public string UsageLabel=>Projects.Length==0?"未登记项目引用":string.Join("、",Projects.Select(p=>System.IO.Path.GetFileName(p)));
    public string UsageDetail=>Projects.Length==0?"未登记项目引用；不代表没有程序在使用。":string.Join(Environment.NewLine,Projects);
    public string ScopeLabel=>Resource.Protected?"系统 / 应用自带":Resource.Managed?"共享管理":"登记复用";
    public string SearchText=>Category+" "+DisplayName+" "+VersionLabel+" "+Path+" "+UsageDetail;
}
public sealed record PackageRow(string Name,string Version,string Environment,string Path);
public sealed record PackageInventory(List<PackageRow> Packages,List<string> Notes);

public static class EnvironmentInventory
{
    public static readonly string[] Categories=["Python","Node.js",".NET","Java","Go","Rust","C / C++ 与 GPU","Docker / WSL / Nix","AI 客户端","软件开发","数据库","三维与图像","安卓工具链","游戏开发","其他工具与平台","缓存与模型","项目","迁移记录"];
    public static string Category(Resource r)
    {
        var name=r.Name.ToLowerInvariant();
        if(r.Category.Length>0)return r.Category;
        if(r.Kind is "cache" or "model-cache")return "缓存与模型";
        if(r.Kind=="project")return "项目";
        if(r.Kind=="migration")return "迁移记录";
        if(r.Kind is "venv" or "conda"||name is "python" or "uv" or "micromamba")return "Python";
        if(r.Kind=="node_modules"||name is "node" or "npm" or "pnpm" or "yarn")return "Node.js";
        if(name.Contains("dotnet")||name.StartsWith(".net")||name.StartsWith("microsoft.net")||name.StartsWith("microsoft.aspnet")||name.StartsWith("microsoft.windowsdesktop"))return ".NET";
        if(name is "java" or "jdk" or "maven" or "gradle")return "Java";
        if(name=="go")return "Go";
        if(name is "rustc" or "rust" or "cargo" or "rustup")return "Rust";
        if(name.Contains("visual studio")||name is "cuda" or "cmake" or "ninja" or "msvc")return "C / C++ 与 GPU";
        if(r.Kind=="wsl"||name.Contains("docker")||name is "nix" or "direnv" or "devcontainer")return "Docker / WSL / Nix";
        return "其他工具与平台";
    }
    public static bool IsEnvironment(Resource r)=>r.Kind is not ("cache" or "model-cache" or "node_modules" or "skill");
    public static List<EnvironmentRow> Build(IReadOnlyList<Resource> resources,IReadOnlyList<Binding> bindings,IReadOnlyList<Migration> migrations)
    {
        var byId=resources.ToDictionary(r=>r.Id);
        var owners=resources.ToDictionary(r=>r.Id,_=>new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        foreach(var binding in bindings)
        {
            var visited=new HashSet<string>();var queue=new Queue<string>(binding.Resources.Values);
            while(queue.TryDequeue(out var id))
            {
                if(!visited.Add(id)||!byId.TryGetValue(id,out var r))continue;
                owners[id].Add(binding.Project);foreach(var parent in r.DependsOn)queue.Enqueue(parent);
            }
        }
        foreach(var m in migrations.Where(m=>m.State is "switched" or "verified" or "committed"))
            if(byId.TryGetValue(m.ResourceId,out var resource)&&resource.Kind is "venv" or "node_modules"&&Files.IsLink(m.Source)&&Files.PhysicalPath(m.Source).Equals(Files.PhysicalPath(resource.Path),StringComparison.OrdinalIgnoreCase))owners[resource.Id].Add(System.IO.Path.GetDirectoryName(m.Source)!);
        return resources.Select(r=>
        {
            var name=r.Name;
            if(r.Kind=="node_modules")name=System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(migrations.LastOrDefault(m=>m.ResourceId==r.Id)?.Source??r.Path))??name;
            if(r.Kind=="runtime")name=r.Name switch{"python"=>"Python 解释器","node"=>"Node.js",_=>r.Name};
            return new EnvironmentRow(r,Category(r),name,owners[r.Id].Order(StringComparer.OrdinalIgnoreCase).ToArray(),resources.Where(x=>x.DependsOn.Contains(r.Id)).Select(x=>x.Id).ToArray());
        }).OrderBy(r=>Array.IndexOf(Categories,r.Category)).ThenBy(r=>r.Resource.Kind switch{"runtime"=>0,"sdk"=>1,"system"=>2,"venv" or "conda"=>3,"tool"=>4,_=>5}).ThenBy(r=>r.DisplayName).ThenByDescending(r=>System.Version.TryParse(r.Resource.Version,out var version)?version:new System.Version()).ThenBy(r=>r.Path).ToList();
    }
    public static PackageInventory ReadPackages(Resource resource,IReadOnlyList<Resource> resources,IReadOnlyList<Binding> bindings)
    {
        var rows=new List<PackageRow>();var notes=new List<string>();var locations=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if(resource.Name=="dotnet")
        {
            foreach(var project in bindings.Where(b=>b.Resources.Values.Contains(resource.Id)).Select(b=>b.Project))
            {
                var queue=new Queue<(string Path,int Depth)>();queue.Enqueue((project,0));
                while(queue.TryDequeue(out var directory))
                {
                    try
                    {
                        if(!Directory.Exists(directory.Path)||Files.IsLink(directory.Path))continue;
                        var assets=System.IO.Path.Combine(directory.Path,"obj","project.assets.json");
                        if(Directory.EnumerateFiles(directory.Path,"*.csproj").Any()&&File.Exists(assets)&&locations.Add(assets))
                        {
                            using var data=JsonDocument.Parse(File.ReadAllText(assets));
                            var folders=data.RootElement.GetProperty("packageFolders").EnumerateObject().Select(p=>p.Name).ToList();
                            foreach(var lib in data.RootElement.GetProperty("libraries").EnumerateObject())
                            {
                                if(lib.Value.GetProperty("type").GetString()!="package")continue;
                                var parts=lib.Name.Split('/');var relative=lib.Value.GetProperty("path").GetString()!;
                                var path=folders.Select(f=>System.IO.Path.Combine(f,relative.Replace('/',System.IO.Path.DirectorySeparatorChar))).FirstOrDefault(Directory.Exists);
                                if(path!=null)rows.Add(new(parts[0],parts[1],System.IO.Path.GetFileName(directory.Path),Files.PhysicalPath(path)));
                                else notes.Add("依赖登记存在但包目录已缺失："+lib.Name);
                            }
                        }
                        if(directory.Depth<4)foreach(var child in Directory.EnumerateDirectories(directory.Path))
                            if(!new[]{".git","bin","obj","node_modules",".venv","data","reports"}.Contains(System.IO.Path.GetFileName(child)))queue.Enqueue((child,directory.Depth+1));
                    }
                    catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException){notes.Add("无法读取 .NET 项目依赖："+directory.Path);}
                }
            }
            notes.Add(".NET 包来自已绑定项目的还原记录；只显示本地仍存在的包目录，不执行还原或下载。");
        }
        var targets=new List<Resource>{resource};
        if(resource.Kind=="runtime"&&resource.Name=="python")targets.AddRange(resources.Where(r=>r.Kind=="venv"&&r.DependsOn.Contains(resource.Id)));
        if(resource.Kind=="runtime"&&resource.Name=="node")
        {
            var ids=bindings.Where(b=>b.Resources.Values.Contains(resource.Id)).SelectMany(b=>b.Resources.Values).ToHashSet();
            targets.AddRange(resources.Where(r=>r.Kind=="node_modules"&&ids.Contains(r.Id)));
            notes.Add("Node.js 显示安装目录内的全局包及明确绑定项目的依赖；未绑定项目不推定其使用的 Node 版本。");
        }
        foreach(var r in targets)
        {
            try
            {
                if(!Directory.Exists(r.Path)){notes.Add("路径已不存在："+r.Path);continue;}
                if(r.Platform=="linux"){notes.Add("Linux 环境的包需在所属容器内读取。");continue;}
                if(r.Kind=="conda"&&Directory.Exists(System.IO.Path.Combine(r.Path,"conda-meta")))
                    foreach(var file in Directory.EnumerateFiles(System.IO.Path.Combine(r.Path,"conda-meta"),"*.json"))
                    {
                        try{using var metadata=JsonDocument.Parse(File.ReadAllText(file));rows.Add(new(metadata.RootElement.GetProperty("name").GetString()!,metadata.RootElement.GetProperty("version").GetString()!,r.Name,r.Path));}
                        catch(Exception ex) when(ex is IOException or JsonException or KeyNotFoundException){notes.Add("无法读取 Conda 包记录："+file);}
                    }
                if(r.Kind=="venv"||r.Name=="python")
                {
                    var lib=System.IO.Path.Combine(r.Path,"Lib","site-packages");
                    if(!locations.Add(lib))continue;
                    foreach(var p in Scanner.Packages(r.Path))rows.Add(new(p.Key,p.Value,r.Name,lib));
                }
                if(r.Kind=="node_modules"||r.Name is "node" or "npm" or "pnpm")
                {
                    var modules=r.Kind=="node_modules"?r.Path:System.IO.Path.Combine(r.Path,"node_modules");
                    if(!Directory.Exists(modules)||!locations.Add(modules))continue;
                    foreach(var dir in Directory.EnumerateDirectories(modules).Where(p=>!System.IO.Path.GetFileName(p).StartsWith('.')))
                    {
                        var paths=System.IO.Path.GetFileName(dir).StartsWith('@')?Directory.EnumerateDirectories(dir):[dir];
                        foreach(var package in paths)
                        {
                            var file=System.IO.Path.Combine(package,"package.json");if(!File.Exists(file))continue;
                            try{using var json=JsonDocument.Parse(File.ReadAllText(file));rows.Add(new(json.RootElement.GetProperty("name").GetString()??System.IO.Path.GetFileName(package),json.RootElement.TryGetProperty("version",out var v)?v.GetString()??"未识别":"未识别",r.Name,package));}
                            catch(Exception ex) when(ex is IOException or JsonException or KeyNotFoundException){notes.Add("无法读取包清单："+file);}
                        }
                    }
                }
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){notes.Add("无法读取 "+r.Path+"："+ex.Message);}
        }
        if(rows.Count==0&&notes.Count==0)notes.Add("此环境没有可直接读取的 Python / Node 包清单。SDK 版本在上方环境列表中分别展示。");
        return new(rows.OrderBy(r=>r.Name).ThenBy(r=>r.Version).ToList(),notes);
    }
}
