using System.Security.Cryptography;

namespace EnvManager.Core;
public sealed class Migrator(Engine engine)
{
    private Store Store=>engine.Store;
    public async Task<object> Execute(Request q,CancellationToken ct)
    {
        if(q.Action=="migrate.adopt")return await AdoptRecovered(q,ct);
        if(q.Action=="migrate.plan")
        {
            if(q.Id==null)return Store.All<Resource>("resource").Select(r=>new{resource=r,eligible=!r.Protected&&r.Status=="ready"&&!Files.Within(r.Path,Store.Paths.Root)&&(r.Kind is "venv" or "cache" or "model-cache" or "application" or "node_modules" or "runtime"||r.Kind=="software"&&r.Installation=="portable"),processes=Engine.Occupants(r.Path)}).ToList();
            var r=Store.Get<Resource>("resource",q.Id)??throw new ArgumentException("资源不存在");
            var plan=Plan(r,q.Target);if(q.Apply)Store.Put("migration",plan.Id,plan);return plan;
        }
        var m=Store.Get<Migration>("migration",q.Id??"")??throw new ArgumentException("先用 migrate.plan --id 资源ID --apply 保存计划，然后使用迁移ID");
        if(!q.Apply)return m;
        return q.Action switch
        {
            "migrate.apply"=>await Apply(m,ct,q.Args.Contains("--offline")),
            "migrate.verify"=>await Verify(m,q,ct),
            "migrate.commit"=>Commit(m),
            "migrate.rollback"=>Rollback(m),
            "migrate.repair-node"=>await RepairNode(m,ct),
            "migrate.restore"=>await Restore(m,ct),
            "migrate.discard-stage"=>DiscardStage(m),
            "migrate.resume"=>await Resume(m,ct),
            _=>throw new ArgumentException("未知迁移操作")
        };
    }
    private Migration Plan(Resource r,string? requested)
    {
        if(r.Protected||r.Status!="ready")throw new InvalidOperationException("受保护或失效资源不能直接迁移");
        if(Files.Within(r.Path,Store.Paths.Root)||Files.IsLink(r.Path))throw new InvalidOperationException("资源已经位于管理目录或是链接，无需再次迁移");
        if(r.Kind is not ("venv" or "cache" or "model-cache" or "application" or "node_modules" or "runtime" or "skill")&&!(r.Kind=="software"&&r.Installation=="portable"))throw new InvalidOperationException("该资源类型请通过原安装器管理");
        var folder=r.Kind switch{"venv"=>"environments\\python","model-cache"=>"models","cache"=>"cache","application"=>"app-runtimes","software"=>"tools","skill"=>"skills","node_modules"=>"environments\\node",_=>"runtimes"};
        var leaf=r.Kind is "cache" or "model-cache" or "application"?r.Name:r.Name+"-"+r.Id;
        if(r.Name=="rustup")folder="runtimes";
        var target=Path.GetFullPath(requested??Path.Combine(Store.Paths.Root,folder,leaf));
        if(r.Kind=="node_modules"&&!Path.GetFileName(target).Equals("node_modules",StringComparison.OrdinalIgnoreCase))target=Path.Combine(target,"node_modules");
        if(!Files.Within(target,Store.Paths.Root)||Files.Within(target,r.Path))throw new InvalidOperationException("迁移目标必须位于 F 盘管理目录且不能嵌套在源目录内");
        var id=Guid.NewGuid().ToString("N")[..12];return new(){Id=id,ResourceId=r.Id,Source=r.Path,Target=target,Backup=r.Path+".envmanager-backup-"+id,Bytes=Files.Size(r.Path)};
    }
    private void Save(Migration m)=>Store.Put("migration",m.Id,m with{Updated=DateTimeOffset.UtcNow});
    private async Task<Migration> AdoptRecovered(Request q,CancellationToken ct)
    {
        var original=engine.SnapshotResources().SingleOrDefault(r=>r.Id==q.Id)??throw new ArgumentException("原环境不存在");
        if(original.Kind!="venv"||original.Status!="broken"||original.Protected||original.Platform!="windows"||Files.IsLink(original.Path)||Files.Within(original.Path,Store.Paths.Root))throw new InvalidOperationException("仅能采用恢复候选替换原位置的失效 Windows 虚拟环境");
        var target=Path.GetFullPath(q.Target??throw new ArgumentException("指定已登记恢复候选的 --target 路径"));
        if(!Files.Within(Files.PhysicalPath(target),Store.Paths.Root))throw new InvalidOperationException("恢复候选须在共享资源库内");
        var candidate=engine.SnapshotResources().SingleOrDefault(r=>r.Kind=="venv"&&r.Path.Equals(target,StringComparison.OrdinalIgnoreCase))??throw new ArgumentException("目标不是已登记的虚拟环境");
        if(!candidate.Managed||candidate.Protected||candidate.Status!="ready"||candidate.Platform!="windows")throw new InvalidOperationException("恢复候选不可用");
        if(!original.Version.Split('.').Take(2).SequenceEqual(candidate.Version.Split('.').Take(2)))throw new InvalidOperationException("恢复需保持 Python 主次版本，不能直接跨版本替换");
        if(engine.References(candidate.Id).Count>0)throw new InvalidOperationException("候选已被其他项目引用，不能合并资源ID");
        var packages=Scanner.Packages(candidate.Path);
        foreach(var package in Scanner.Packages(original.Path))if(!packages.TryGetValue(package.Key,out var version)||version!=package.Value)throw new InvalidOperationException("候选未保留原依赖版本："+package.Key);
        var standard=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"Scripts","Lib","Include","include","share","pyvenv.cfg","CACHEDIR.TAG",".gitignore",".lock",".strata-pip.json"};
        if(Directory.EnumerateFileSystemEntries(original.Path).Any(p=>!standard.Contains(Path.GetFileName(p))))throw new IOException("原环境中含额外文件，请先核对，不自动替换");
        if(Engine.Occupants(original.Path).Count>0||Engine.Occupants(candidate.Path).Count>0)throw new IOException("环境正在使用，先退出相关进程");
        var id=Guid.NewGuid().ToString("N")[..12];
        var m=new Migration{Id=id,ResourceId=original.Id,Source=original.Path,Target=target,Backup=original.Path+".envmanager-backup-"+id,Bytes=Files.Size(original.Path),OriginalResource=original,AdoptedResource=candidate};
        if(!q.Apply)return m;
        var check=await engine.Runner.Run(new(engine.Tool("uv"),["pip","check","--python",candidate.Executable]),ct,60);
        if(check.ExitCode!=0)throw new IOException("恢复候选依赖检查失败："+check.Error);
        var interpreter=await engine.Runner.Run(new(candidate.Executable,["-B","-c","import sys,ssl; print(sys.version)"]),ct,30);
        if(interpreter.ExitCode!=0)throw new IOException("恢复候选解释器启动失败："+interpreter.Error);
        if(Engine.Occupants(original.Path).Count>0||Engine.Occupants(candidate.Path).Count>0)throw new IOException("验证期间环境被启动，暂未切换");
        Save(m);
        try
        {
            Directory.Move(original.Path,m.Backup);
            try{await Junction(original.Path,target,ct);}catch{Directory.Move(m.Backup,original.Path);throw;}
            m=m with{State="switched",Validation="已接入恢复候选；原失效副本保留，等待项目验证"};Save(m);
            Store.Put("resource",original.Id,candidate with{Id=original.Id,Name=original.Name,Discovered=original.Discovered,Packages=packages,Bytes=Files.Size(target)});
            Store.Remove("resource",candidate.Id);
            foreach(var binding in Store.All<Binding>("binding").Where(b=>b.Resources.Values.Contains(original.Id)))engine.Projects.WriteBinding(binding);
            return m;
        }
        catch(Exception ex){var actual=Store.Get<Migration>("migration",m.Id)!;Save(actual with{State=actual.State=="switched"?"switched":"failed",Validation=ex.Message});throw;}
    }
    private async Task<Migration> Apply(Migration m,CancellationToken ct,bool offline=false)
    {
        if(m.State!="planned")throw new InvalidOperationException("迁移状态必须为 planned；中断的复制保留现场，请查看日志后恢复");
        if(Engine.Occupants(m.Source).Count>0)throw new InvalidOperationException("源环境正在被进程使用："+Json.Of(Engine.Occupants(m.Source)));
        var resource=Store.Get<Resource>("resource",m.ResourceId)!;
        CheckApplication(m.Source);
        if(Directory.Exists(m.Target)&&Directory.EnumerateFileSystemEntries(m.Target).Any())throw new IOException("目标目录非空，保留两侧数据，不自动覆盖："+m.Target);
        if(Directory.Exists(m.Backup)||Files.IsLink(m.Source))throw new IOException("源路径或备份状态已变化，停止迁移");
        var available=engine.AvailableSpace(m.Target);
        if(available<m.Bytes+2L*1024*1024*1024)throw new IOException("目标盘空间不足，需保留至少 2 GiB 操作余量");
        Save(m with{State="copying"});
        try
        {
            if(resource.Kind=="venv")await RecreatePython(m,resource,ct,offline);else await Task.Run(()=>CopyTree(m.Source,m.Target,ct,engine.Runner.Report),ct);
            Save(m with{State="checking"});
            if(resource.Kind!="venv")await Task.Run(()=>CheckCopy(m.Source,m.Target,ct,engine.Runner.Report),ct);
            if(Engine.Occupants(m.Source).Count>0)throw new IOException("复制期间源环境被启动，尚未切换");
            CheckApplication(m.Source);
            Save(m with{State="staged"});
            Directory.Move(m.Source,m.Backup);
            try{await Junction(m.Source,m.Target,ct);}catch{Directory.Move(m.Backup,m.Source);throw;}
            var exe=resource.Executable.Length>0&&Files.Within(resource.Executable,m.Source)?Path.Combine(m.Target,Path.GetRelativePath(m.Source,resource.Executable)):resource.Executable;
            Store.Put("resource",resource.Id,resource with{Path=m.Target,Executable=exe,Managed=resource.Kind=="venv",Provider=resource.Kind=="venv"?"uv":resource.Provider});
            foreach(var related in Store.All<Resource>("resource").Where(r=>r.Id!=resource.Id&&(r.Path.Equals(m.Source,StringComparison.OrdinalIgnoreCase)||Files.Within(r.Path,m.Source))))
            {
                var movedPath=Path.GetFullPath(Path.Combine(m.Target,Path.GetRelativePath(m.Source,related.Path)));
                var movedExe=related.Executable.Length>0&&Files.Within(related.Executable,m.Source)?Path.Combine(m.Target,Path.GetRelativePath(m.Source,related.Executable)):related.Executable;
                Store.Put("resource",related.Id,related with{Path=movedPath,Executable=movedExe});
            }
            m=m with{State="switched",Validation="复制内容已核验；等待项目或工具验证"};Save(m);
            foreach(var binding in Store.All<Binding>("binding").Where(b=>b.Resources.Values.Contains(resource.Id)))engine.Projects.WriteBinding(binding);
            return m;
        }
        catch(Exception ex){var actual=Store.Get<Migration>("migration",m.Id)!;Save(actual with{State=actual.State=="switched"?"switched":"failed",Validation=ex.Message});throw;}
    }
    private async Task RecreatePython(Migration m,Resource resource,CancellationToken ct,bool offline)
    {
        var standard=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"Scripts","Lib","Include","include","share","pyvenv.cfg","CACHEDIR.TAG",".gitignore",".lock",".strata-pip.json"};
        var extra=Directory.EnumerateFileSystemEntries(m.Source).Where(p=>!standard.Contains(Path.GetFileName(p))).ToList();
        if(extra.Count>0)throw new IOException("环境根目录包含额外文件，需要保留并单独检查："+string.Join(", ",extra));
        var recipe=Path.Combine(Store.Paths.Registry,"migration-"+m.Id+"-requirements.txt");
        var freeze=await engine.Runner.Run(new(engine.Tool("uv"),["pip","freeze","--python",resource.Executable]),ct,redactResult:false);if(freeze.ExitCode!=0)throw new IOException(freeze.Error);
        Files.AtomicWrite(recipe,freeze.Output);
        var cfg=File.ReadAllLines(Path.Combine(m.Source,"pyvenv.cfg"));var home=cfg.First(l=>l.StartsWith("home ="))[6..].Trim();
        var create=await engine.Runner.Run(new(engine.Tool("uv"),["venv","--seed","--python",Path.Combine(home,"python.exe"),m.Target]),ct);if(create.ExitCode!=0)throw new IOException(create.Error);
        var exe=Path.Combine(m.Target,"Scripts","python.exe");
        var args=new[]{"pip","install","--python",exe,"-r",recipe};var install=await engine.Runner.Run(new(engine.Tool("uv"),args.Prepend("--offline").ToArray()),ct);
        if(install.ExitCode!=0&&!offline)install=await engine.Runner.Run(new(engine.Tool("uv"),args),ct);
        if(install.ExitCode!=0)throw new IOException("重建依赖失败，源环境保留："+install.Error);
        var check=await engine.Runner.Run(new(engine.Tool("uv"),["pip","check","--python",exe]),ct);if(check.ExitCode!=0)throw new IOException(check.Error);
        var packages=Scanner.Packages(m.Target);foreach(var pair in resource.Packages)if(!packages.TryGetValue(pair.Key,out var v)||v!=pair.Value)throw new IOException("迁移包版本不一致："+pair.Key);
        var metadata=Path.Combine(m.Source,".strata-pip.json");if(File.Exists(metadata))File.Copy(metadata,Path.Combine(m.Target,".strata-pip.json"));
    }
    private static void CheckApplication(string source)
    {
        var owner=source.Contains(@"\.workbuddy\binaries",StringComparison.OrdinalIgnoreCase)?"WorkBuddy":source.Contains(@"\.cache\codex-runtimes",StringComparison.OrdinalIgnoreCase)?"Codex":null;
        if(owner==null)return;
        foreach(var p in System.Diagnostics.Process.GetProcesses())try{if(p.ProcessName.Contains(owner,StringComparison.OrdinalIgnoreCase))throw new IOException(owner+" 仍在运行；退出所属应用后执行此已保存计划");}finally{p.Dispose();}
    }
    private async Task Junction(string source,string target,CancellationToken ct)
    {
        var r=await engine.Runner.Run(new("powershell.exe",["-NoProfile","-Command","$ErrorActionPreference='Stop'; New-Item -ItemType Junction -Path "+Files.Ps(source)+" -Target "+Files.Ps(target)+" | Out-Null"]),ct,30);if(r.ExitCode!=0)throw new IOException(r.Error);
    }
    public static void CopyTree(string source,string target,CancellationToken ct,Action<string>? progress=null)
    {
        Directory.CreateDirectory(target);var queue=new Queue<(string,string)>();queue.Enqueue((source,target));long count=0;var files=new List<(string Source,string Target)>();
        while(queue.TryDequeue(out var pair))foreach(var entry in Directory.EnumerateFileSystemEntries(pair.Item1))
        {
            ct.ThrowIfCancellationRequested();var dest=Path.Combine(pair.Item2,Path.GetFileName(entry));var attr=File.GetAttributes(entry);var directory=(attr&FileAttributes.Directory)!=0;
            if((attr&FileAttributes.ReparsePoint)!=0)
            {
                FileSystemInfo info=directory?new DirectoryInfo(entry):new FileInfo(entry);var link=info.LinkTarget??throw new IOException("不支持的重解析点："+entry);
                var full=Path.GetFullPath(link,Path.GetDirectoryName(entry)!);if(Files.Within(full,source))full=Path.Combine(target,Path.GetRelativePath(source,full));
                if(directory)Directory.CreateSymbolicLink(dest,full);else File.CreateSymbolicLink(dest,full);
            }
            else if(directory){Directory.CreateDirectory(dest);queue.Enqueue((entry,dest));}
            else files.Add((entry,dest));
        }
        try
        {
            Parallel.ForEach(files,new ParallelOptions{MaxDegreeOfParallelism=8,CancellationToken=ct},file=>
            {
                File.Copy(file.Source,file.Target,false);
                var done=Interlocked.Increment(ref count);if(done%1000==0)progress?.Invoke($"已复制 {done:N0} / {files.Count:N0} 个文件");
            });
        }
        catch(AggregateException ex){throw new IOException("复制未完成："+ex.InnerException?.Message,ex);}
    }
    public static void CheckCopy(string source,string target,CancellationToken ct,Action<string>? progress=null)
    {
        long count=0;
        try
        {
            Parallel.ForEach(Files.WalkFiles(source),new ParallelOptions{MaxDegreeOfParallelism=8,CancellationToken=ct},file=>
            {
                var dest=Path.Combine(target,Path.GetRelativePath(source,file));
                if(!File.Exists(dest)||new FileInfo(file).Length!=new FileInfo(dest).Length)throw new IOException("复制文件不完整："+file);
                using var a=File.OpenRead(file);using var b=File.OpenRead(dest);
                if(!SHA256.HashData(a).SequenceEqual(SHA256.HashData(b)))throw new IOException("文件校验失败："+file);
                var done=Interlocked.Increment(ref count);if(done%1000==0)progress?.Invoke($"已校验 {done:N0} 个文件");
            });
        }
        catch(AggregateException ex){throw new IOException("校验未完成："+ex.InnerException?.Message,ex);}
        if(Files.WalkFiles(target).LongCount()!=count)throw new IOException("目标文件数量不一致");
    }
    private async Task<Migration> Verify(Migration m,Request q,CancellationToken ct)
    {
        if(m.State!="switched")throw new InvalidOperationException("先完成迁移切换");
        var resource=Store.Get<Resource>("resource",m.ResourceId)!;
        if(q.Args.Length==0)throw new ArgumentException("提供真实验证命令：migrate.verify --id 迁移ID --project 项目 --apply -- 程序 参数");
        var result=await engine.Runner.Run(new(q.Args[0],q.Args[1..],q.Project??Store.Paths.Root,q.Project==null?null:engine.Projects.EnvironmentFor(q.Project)),ct);
        var log=Path.Combine(Store.Paths.Reports,"migration-"+m.Id+"-verification.json");Json.Write(log,new{command=q.Args,result,when=DateTimeOffset.UtcNow});
        if(result.ExitCode!=0)throw new InvalidOperationException("项目验证未通过，保留旧副本，可回滚。报告："+log);
        m=m with{State="verified",Validation=log};Save(m);return m;
    }
    private Migration Commit(Migration m)
    {
        if(m.State!="verified")throw new InvalidOperationException("项目验证通过后才能清理旧副本");
        if(!Files.IsLink(m.Source)||new DirectoryInfo(m.Source).ResolveLinkTarget(true)?.FullName.TrimEnd('\\')!=m.Target.TrimEnd('\\'))throw new IOException("兼容链接已变化，拒绝删除");
        if(!m.Backup.Equals(m.Source+".envmanager-backup-"+m.Id,StringComparison.OrdinalIgnoreCase))throw new IOException("备份路径异常");
        if(Engine.Occupants(m.Backup).Count>0)throw new IOException("旧副本仍被使用");
        var disk=Path.GetPathRoot(m.Backup)!;var before=new DriveInfo(disk).AvailableFreeSpace;
        Files.DeleteTree(m.Backup,Path.GetDirectoryName(m.Backup)!);m=m with{State="committed",FreedBytes=new DriveInfo(disk).AvailableFreeSpace-before};Save(m);return m;
    }
    private Migration Rollback(Migration m)
    {
        if(m.State is not ("switched" or "verified"))throw new InvalidOperationException("仅支持旧副本尚在时回滚");
        if(Engine.Occupants(m.Target).Count>0)throw new IOException("目标环境正在运行，请先退出相关程序");
        if(!Files.IsLink(m.Source)||!Directory.Exists(m.Backup))throw new IOException("恢复路径已变化");
        Directory.Delete(m.Source);Directory.Move(m.Backup,m.Source);
        var r=Store.Get<Resource>("resource",m.ResourceId)!;var exe=r.Executable.Length>0&&Files.Within(r.Executable,m.Target)?Path.Combine(m.Source,Path.GetRelativePath(m.Target,r.Executable)):r.Executable;
        Store.Put("resource",r.Id,m.OriginalResource??r with{Path=m.Source,Executable=exe,Managed=false});
        foreach(var binding in Store.All<Binding>("binding").Where(b=>b.Resources.Values.Contains(r.Id)))engine.Projects.WriteBinding(binding);
        foreach(var related in Store.All<Resource>("resource").Where(x=>x.Id!=r.Id&&(x.Path.Equals(m.Target,StringComparison.OrdinalIgnoreCase)||Files.Within(x.Path,m.Target))))
        {
            var restoredPath=Path.GetFullPath(Path.Combine(m.Source,Path.GetRelativePath(m.Target,related.Path)));
            var restoredExe=related.Executable.Length>0&&Files.Within(related.Executable,m.Target)?Path.Combine(m.Source,Path.GetRelativePath(m.Target,related.Executable)):related.Executable;
            Store.Put("resource",related.Id,related with{Path=restoredPath,Executable=restoredExe});
        }
        if(m.AdoptedResource!=null)Store.Put("resource",m.AdoptedResource.Id,m.AdoptedResource);
        m=m with{State="rolled-back",Validation="原路径已恢复为迁移前状态；F 盘恢复候选或暂存副本保留"};Save(m);return m;
    }
    private static void RetargetLinks(string root,string oldRoot,string newRoot)
    {
        var queue=new Queue<string>();queue.Enqueue(root);
        while(queue.TryDequeue(out var dir))foreach(var entry in Directory.EnumerateFileSystemEntries(dir))
        {
            var attr=File.GetAttributes(entry);var isDir=(attr&FileAttributes.Directory)!=0;
            if((attr&FileAttributes.ReparsePoint)==0){if(isDir)queue.Enqueue(entry);continue;}
            FileSystemInfo info=isDir?new DirectoryInfo(entry):new FileInfo(entry);
            var link=info.LinkTarget;if(link==null||!Path.IsPathRooted(link))continue;
            var full=Path.GetFullPath(link);if(!Files.Within(full,oldRoot)&&!full.Equals(oldRoot,StringComparison.OrdinalIgnoreCase))continue;
            var dest=Path.GetFullPath(Path.Combine(newRoot,Path.GetRelativePath(oldRoot,full)));
            if(isDir){Directory.Delete(entry);Directory.CreateSymbolicLink(entry,dest);}else{File.Delete(entry);File.CreateSymbolicLink(entry,dest);}
        }
    }
    private void RequireAlias(Migration m)
    {
        if(!Files.Within(m.Target,Store.Paths.Root)||!Files.IsLink(m.Source)||!Files.PhysicalPath(m.Source).Equals(Files.PhysicalPath(m.Target),StringComparison.OrdinalIgnoreCase))throw new IOException("源兼容链接或目标范围已变化");
        if(Engine.Occupants(m.Source).Count>0||Engine.Occupants(m.Target).Count>0)throw new IOException("资源正在使用，先退出相关程序");
    }
    private async Task<Migration> RepairNode(Migration m,CancellationToken ct)
    {
        var r=Store.Get<Resource>("resource",m.ResourceId)!;
        if(r.Kind!="node_modules"||m.State is not ("switched" or "verified" or "committed"))throw new InvalidOperationException("仅修复已切换的 Node 依赖布局");
        if(Path.GetFileName(m.Target)=="node_modules")return m;
        RequireAlias(m);
        var staging=m.Target+".layout-"+m.Id;var nested=Path.Combine(m.Target,"node_modules");
        if(Directory.Exists(staging))throw new IOException("布局暂存目录已存在，保留现场");
        Directory.Move(m.Target,staging);Directory.CreateDirectory(m.Target);Directory.Move(staging,nested);
        RetargetLinks(nested,m.Target,nested);
        Directory.Delete(m.Source);await Junction(m.Source,nested,ct);
        Store.Put("resource",r.Id,r with{Path=nested});
        m=m with{Target=nested,Validation="已修复 Node 标准目录层级；需复验项目"};Save(m);return m;
    }
    private async Task<Migration> Restore(Migration m,CancellationToken ct)
    {
        if(m.State is "switched" or "verified")return Rollback(m);
        if(m.State!="committed")throw new InvalidOperationException("仅支持已切换资源恢复原物理目录");
        RequireAlias(m);
        var stage=m.Source+".envmanager-restore-"+m.Id;
        if(Directory.Exists(stage))throw new IOException("恢复暂存目录已经存在");
        if(engine.AvailableSpace(stage)<Files.Size(m.Target)+1073741824)throw new IOException("原盘空间不足");
        await Task.Run(()=>CopyTree(m.Target,stage,ct,engine.Runner.Report),ct);
        await Task.Run(()=>CheckCopy(m.Target,stage,ct,engine.Runner.Report),ct);
        RetargetLinks(stage,stage,m.Source);
        Directory.Delete(m.Source);Directory.Move(stage,m.Source);
        var r=Store.Get<Resource>("resource",m.ResourceId)!;
        var executable=r.Executable.Length>0&&Files.Within(r.Executable,m.Target)?Path.Combine(m.Source,Path.GetRelativePath(m.Target,r.Executable)):r.Executable;
        Store.Put("resource",r.Id,r with{Path=m.Source,Executable=executable,Protected=Scanner.Packaged(m.Source),Managed=false,Reason="已恢复原物理目录"});
        foreach(var binding in Store.All<Binding>("binding").Where(b=>b.Resources.Values.Contains(r.Id)))engine.Projects.WriteBinding(binding);
        m=m with{State="restored",Validation="原目录已恢复并完成文件 SHA256 校验；F 盘副本保留待复验"};Save(m);return m;
    }
    private Migration DiscardStage(Migration m)
    {
        if(m.State is not ("failed" or "rolled-back" or "restored"))throw new InvalidOperationException("只能清理失败或已恢复的暂存副本");
        if(!Directory.Exists(m.Source)||Files.IsLink(m.Source)||Directory.Exists(m.Backup))throw new IOException("原目录尚未完整恢复，拒绝清理暂存");
        if(!Files.Within(m.Target,Store.Paths.Root)||Store.All<Resource>("resource").Any(r=>r.Path.Equals(m.Target,StringComparison.OrdinalIgnoreCase)||Files.Within(r.Path,m.Target))||Engine.Occupants(m.Target).Count>0)throw new IOException("暂存目标仍被登记或占用");
        var r=Store.Get<Resource>("resource",m.ResourceId)!;
        if(r.Kind!="venv")CheckCopy(m.Source,m.Target,default,engine.Runner.Report);
        var before=new DriveInfo(Path.GetPathRoot(m.Target)!).AvailableFreeSpace;
        if(Directory.Exists(m.Target))Files.DeleteTree(m.Target,Store.Paths.Root);
        m=m with{State=m.State=="restored"?"restored-cleaned":"aborted",FreedBytes=new DriveInfo(Path.GetPathRoot(m.Target)!).AvailableFreeSpace-before,Validation=m.Validation+"；已清理本次暂存，原目录保留"};Save(m);return m;
    }
    private async Task<Migration> Resume(Migration m,CancellationToken ct)
    {
        var r=Store.Get<Resource>("resource",m.ResourceId)!;
        if(r.Kind is "venv" or "application"||m.State is not ("failed" or "copying" or "checking" or "staged"))throw new InvalidOperationException("仅恢复复制完整但未切换的缓存 / Node / 独立运行时；虚拟环境需重新重建");
        if(Files.IsLink(m.Source)||!Directory.Exists(m.Source)||Directory.Exists(m.Backup)||!Files.Within(m.Target,Store.Paths.Root)||!r.Path.Equals(m.Source,StringComparison.OrdinalIgnoreCase))throw new IOException("恢复路径已变化");
        if(Engine.Occupants(m.Source).Count>0)throw new IOException("源目录仍被使用");
        await Task.Run(()=>CheckCopy(m.Source,m.Target,ct,engine.Runner.Report),ct);
        Directory.Move(m.Source,m.Backup);
        try{await Junction(m.Source,m.Target,ct);}catch{Directory.Move(m.Backup,m.Source);throw;}
        var exe=r.Executable.Length>0&&Files.Within(r.Executable,m.Source)?Path.Combine(m.Target,Path.GetRelativePath(m.Source,r.Executable)):r.Executable;
        Store.Put("resource",r.Id,r with{Path=m.Target,Executable=exe,Bytes=m.Bytes});
        m=m with{State="switched",Validation="暂存副本重新校验通过并已切换，待项目验证"};Save(m);return m;
    }
}

