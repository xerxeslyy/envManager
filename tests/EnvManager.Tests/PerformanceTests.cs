using EnvManager.Core;

internal static class PerformanceTests
{
    internal static async Task Run(string root,Action<bool,string> check)
    {
        var store=new Store(new Paths(Path.Combine(root,"lookup")));
        store.Put("resource","one",new Resource{Id="one",Name="first"});
        // An unrelated malformed record must not affect a primary-key lookup.
        store.Put("resource","other",new{packages="not-a-dictionary"});
        check(store.Get<Resource>("resource","one")?.Name=="first","按 ID 查询不读取或解析无关记录");
        check(store.Get<Resource>("resource","ONE")==null&&store.Get<Resource>("resource","missing")==null,"资源 ID 保持大小写与缺失语义");
        var project=Path.Combine(root,"Ä中文 项目");
        store.Put("binding",project,new Binding(project,[],DateTimeOffset.UtcNow));
        check(store.Get<Binding>("binding",project.ToLowerInvariant())?.Project==project,"绑定路径保留 Unicode 大小写不敏感查询");
        var versionFile=Path.Combine(root,"version-fixture");File.WriteAllText(versionFile,"one");
        var reads=0;var cache=new FileVersionCache(path=>{reads++;return File.ReadAllText(path);});
        check(cache.Read(versionFile)=="one"&&cache.Read(versionFile)=="one"&&reads==1,"重复刷新复用未变化的文件版本");
        File.WriteAllText(versionFile,"second");
        check(cache.Read(versionFile)=="second"&&reads==2,"文件替换后立即失效版本缓存");
        File.Delete(versionFile);
        check(cache.Read(versionFile)=="","文件删除后不返回旧版本");
        File.WriteAllText(versionFile,"new");
        check(cache.Read(versionFile)=="new"&&reads==3,"文件重新出现后读取新版本");
        var commands=Enumerable.Range(0,12).Select(i=>new CommandSpec(i.ToString(),[])).ToArray();
        var active=0;var peak=0;var sync=new object();
        var results=await VersionProbe.Query(commands,async(command,token)=>
        {
            lock(sync){active++;peak=Math.Max(peak,active);}
            try{await Task.Delay(30,token);return new(0,"tool 1.2."+command.File,"");}
            finally{lock(sync)active--;}
        },default);
        check(peak>1&&peak<=4&&results.Select(x=>x.Version).SequenceEqual(Enumerable.Range(0,12).Select(i=>"1.2."+i)),"版本探测最多四路并发且结果顺序稳定");
        var failures=await VersionProbe.Query(commands.Take(2).ToArray(),(command,token)=>command.File=="0"?Task.FromException<CommandResult>(new OperationCanceledException()):Task.FromResult(new CommandResult(0,"2.0.1","")),default);
        check(failures[0].Error!=null&&failures[1].Version=="2.0.1","单项探测超时不阻断其他结果");
        using var cancel=new CancellationTokenSource(50);
        var cancelled=false;
        try{await VersionProbe.Query(commands,async(command,token)=>{await Task.Delay(10000,token);return new(0,"","");},cancel.Token);}
        catch(OperationCanceledException){cancelled=true;}
        check(cancelled,"取消扫描会停止并发版本探测");
    }
}
