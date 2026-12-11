using System.Net;
using System.Text;
using EnvManager.Core;

internal static class UpdateTests
{
    private sealed class Replies:HttpMessageHandler
    {
        public string Version="2.0.0";
        public bool Offline;
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;ct.ThrowIfCancellationRequested();if(Offline)throw new HttpRequestException("offline fixture");
            var json=request.RequestUri!.Host=="pypi.org"?"{\"info\":{\"version\":\""+Version+"\"}}":request.RequestUri.Host=="api.github.com"?"{\"tag_name\":\"v"+Version+"\"}":"{\"dist-tags\":{\"latest\":\""+Version+"\"}}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json,Encoding.UTF8,"application/json")});
        }
    }
    public static async Task Run(string root,Action<bool,string> check)
    {
        var engine=new Engine(Path.Combine(root,"updates"));var replies=new Replies();using var http=new HttpClient(replies);var manager=new UpdateManager(engine,http);
        var previousDirectory=Environment.CurrentDirectory;
        using(var lease=await engine.Store.Lock(scope:"same-resource"))
        {
            try{Environment.CurrentDirectory=root;using var cancelLock=new CancellationTokenSource(100);bool blocked=false;try{using var duplicate=await engine.Store.Lock(cancelLock.Token,"same-resource");}catch(OperationCanceledException){blocked=true;}check(blocked,"不同工作目录的进程使用同一资源锁");}finally{Environment.CurrentDirectory=previousDirectory;}
        }
        check(UpdateManager.Series("python","3.12.9")=="3.12"&&UpdateManager.Series("python","3.13.1")!="3.12","Python 按主次版本系列保留");
        check(UpdateManager.Series("node","22.14.0")=="22"&&UpdateManager.Series("node","24.0.0")!="22","Node 按主版本系列保留");
        check(UpdateManager.Compare("3.12.12","3.12.9")>0&&!UpdateManager.Stable("3.13.0-rc.1"),"版本数字比较与稳定版本过滤");
        var javaA=Path.Combine(root,"java-a");var javaB=Path.Combine(root,"java-b");Directory.CreateDirectory(javaA);Directory.CreateDirectory(javaB);File.WriteAllText(Path.Combine(javaA,"release"),"IMPLEMENTOR=\"Vendor A\"\nOS_ARCH=\"amd64\"\n");File.WriteAllText(Path.Combine(javaB,"release"),"IMPLEMENTOR=\"Vendor B\"\nOS_ARCH=\"amd64\"\n");
        check(UpdateManager.Family(new(){Name="java",Version="17.0.1",Path=javaA})!=UpdateManager.Family(new(){Name="java",Version="17.0.2",Path=javaB}),"JDK 版本保留按发行商与架构区分");
        var fixture=Path.Combine(root,"update-fixture");Directory.CreateDirectory(fixture);File.WriteAllText(Path.Combine(fixture,"package.json"),"{\"name\":\"fixture\",\"version\":\"1.0.0\"}");
        var item=new SoftwareItem{Id="npm-fixture",Name="fixture",Version="1.0.0",Path=fixture,Source=new("npm","https://www.npmjs.com/package/fixture","fixture",fixture)};
        var before=Directory.GetFiles(fixture).Select(File.ReadAllText).ToArray();var available=await manager.Check(item);
        check(available.State=="available"&&available.Latest=="2.0.0"&&Directory.GetFiles(fixture).Select(File.ReadAllText).SequenceEqual(before),"检查新版只查询，不修改本地安装或项目文件");
        replies.Version="1.0.0";check((await manager.Check(item)).State=="current","相同版本显示已最新");
        replies.Version="2.0.0-rc.1";check((await manager.Check(item)).State=="unknown","预发布版不会成为默认升级目标");
        check((await manager.Check(item with{Version=""})).State=="unknown","未知当前版本不直接执行更新");
        replies.Offline=true;check((await manager.Check(item)).State=="error","断网返回条目级错误，可重试");replies.Offline=false;replies.Version="2.0.0";
        var fp=UpdateManager.Fingerprint(item);File.AppendAllText(Path.Combine(fixture,"package.json"),"\n");check(fp!=UpdateManager.Fingerprint(item),"预览指纹发现项目文件变化");
        var project=Path.Combine(root,"plugin-project");Directory.CreateDirectory(Path.Combine(project,"Packages"));Directory.CreateDirectory(Path.Combine(project,"Plugins","Example"));
        File.WriteAllText(Path.Combine(project,"package.json"),"{\"dependencies\":{\"three\":\"^0.170.0\",\"ordinary\":\"1.0.0\"}}");File.WriteAllText(Path.Combine(project,"package-lock.json"),"{\"packages\":{\"node_modules/three\":{\"version\":\"0.170.0\"}}}");
        File.WriteAllText(Path.Combine(project,"Packages","manifest.json"),"{\"dependencies\":{\"com.unity.ai\":\"1.0.0\"}}");File.WriteAllText(Path.Combine(project,"Plugins","Example","Example.uplugin"),"{\"FriendlyName\":\"Example AI\",\"VersionName\":\"1.2\",\"EngineVersion\":\"5.5\"}");
        var discovered=new SoftwareCatalog(engine).ProjectItems(project).ToList();check(discovered.Count==3&&discovered.Single(x=>x.Name=="three").Version=="0.170.0","项目发现识别 three.js 实际锁定版本、Unity 包和 UE 插件");
        var r=new Resource{Id="native-fixture",Name="fixture-native",Version="1.0.0",Path=fixture,Kind="software"};engine.Store.Put("resource",r.Id,r);engine.Store.Put("update-source",r.Id,new SourceOverride(r.Id,new("native","https://github.com/example/fixture")));
        SoftwareItem Find()=>new SoftwareCatalog(engine).List().Single(x=>x.Id==r.Id);
        var local=Find();var cached=await manager.Check(local);engine.Store.Put("update-check",r.Id,cached);
        var plan=(UpdatePlan)await manager.Execute(new(){Action="update.plan",Id=r.Id},default);
        check(engine.Store.All<UpdatePlan>("update-plan").Count==0&&plan.Items.Single().Check.Latest=="2.0.0","预览绑定确切目标版本，未 apply 不保存执行计划");
        plan=(UpdatePlan)await manager.Execute(new(){Action="update.plan",Id=r.Id,Apply=true},default);
        File.AppendAllText(Path.Combine(fixture,"package.json"),"\n");bool stale=false;try{await manager.Execute(new(){Action="update.apply",Id=plan.Id,Apply=true},default);}catch(IOException){stale=true;}
        check(stale&&engine.Store.All<UpdateRun>("update-run").Count==0,"确认后本地变化会在安装前阻止整批执行");
        cached=await manager.Check(Find());engine.Store.Put("update-check",r.Id,cached);plan=(UpdatePlan)await manager.Execute(new(){Action="update.plan",Id=r.Id,Apply=true},default);
        replies.Version="3.0.0";bool changed=false;try{await manager.Execute(new(){Action="update.apply",Id=plan.Id,Apply=true},default);}catch(IOException){changed=true;}
        check(changed&&engine.Store.All<UpdateRun>("update-run").Count==0,"远端目标改变时不静默升级到其他版本");replies.Version="2.0.0";
        var second=r with{Id="native-shared",Name="shared-native"};engine.Store.Put("resource",second.Id,second);engine.Store.Put("update-source",second.Id,new SourceOverride(second.Id,new("native","https://github.com/example/fixture")));
        foreach(var x in new SoftwareCatalog(engine).List().Where(x=>x.Id==r.Id||x.Id==second.Id))engine.Store.Put("update-check",x.Id,await manager.Check(x));
        plan=(UpdatePlan)await manager.Execute(new(){Action="update.plan",Id=r.Id+","+second.Id,Apply=true},default);
        var run=(UpdateRun)await manager.Execute(new(){Action="update.apply",Id=plan.Id,Apply=true},default);
        check(run.Items.Count(x=>x.State=="native")==1&&run.Items.Count(x=>x.State=="shared")==1,"同一共享实体批量只处理一次，原生操作不伪报已安装");
        check(engine.Store.All<UpdateCheck>("update-check").Single(x=>x.Id==r.Id).Current=="1.0.0","原生入口尚未安装时保留实际当前版本");
        check(engine.Store.All<UpdateRun>("update-run").Single().PlanId==plan.Id,"逐项更新历史绑定确认计划");
        var portable=Path.Combine(root,"portable-app");Directory.CreateDirectory(portable);File.WriteAllText(Path.Combine(portable,"portable.txt"),"");
        var registration=(Resource)new SoftwareCatalog(engine).Execute(new(){Action="software.register",Target=portable,Name="Portable fixture"});
        check(registration.Installation=="portable"&&!registration.Protected&&engine.Store.Get<Resource>("resource",registration.Id)==null,"便携登记预览不写入登记库");
        var unknown=Path.Combine(root,"unknown-app");Directory.CreateDirectory(unknown);var unknownR=(Resource)new SoftwareCatalog(engine).Execute(new(){Action="software.register",Target=unknown});check(unknownR.Protected&&unknownR.Installation=="unknown","没有安装登记也不直接判定为便携软件");
        using(var cancelled=new CancellationTokenSource())
        {
            cancelled.Cancel();bool stopped=false;try{await manager.Check(item,cancelled.Token);}catch(OperationCanceledException){stopped=true;}
            check(stopped,"取消版本检查立即停止，不误报网络失败");
        }
        var git=Runner.Find("git");
        if(git!=null)
        {
            var remote=Path.Combine(root,"git-origin");var clone=Path.Combine(root,"git-installed");Directory.CreateDirectory(remote);
            async Task<string> Git(params string[] args){var response=await engine.Runner.Run(new(git,args));if(response.ExitCode!=0)throw new IOException(response.Error+response.Output);return response.Output.Trim();}
            await Git("init",remote);await Git("-C",remote,"config","user.email","fixture@example.invalid");await Git("-C",remote,"config","user.name","Fixture");
            File.WriteAllText(Path.Combine(remote,"SKILL.md"),"---\nname: git-fixture\nversion: 1.0.0\n---\nFixture content\n");await Git("-C",remote,"add","SKILL.md");await Git("-C",remote,"commit","-m","v1");await Git("-C",remote,"tag","v1.0.0");
            File.WriteAllText(Path.Combine(remote,"SKILL.md"),"---\nname: git-fixture\nversion: 2.0.0\n---\nUpdated fixture content\n");await Git("-C",remote,"commit","-am","v2");await Git("-C",remote,"tag","-a","v2.0.0","-m","release");var target=await Git("-C",remote,"rev-parse","HEAD");
            await Git("clone",remote,clone);await Git("-C",clone,"checkout","--detach","v1.0.0");
            var gitResource=new Resource{Id="git-fixture",Kind="software",Name="git-fixture",Version="1.0.0",Path=clone};engine.Store.Put("resource",gitResource.Id,gitResource);engine.Store.Put("update-source",gitResource.Id,new SourceOverride(gitResource.Id,new("git",remote,"",clone)));
            var gitItem=new SoftwareCatalog(engine).List().Single(x=>x.Id==gitResource.Id);var gitCheck=await manager.Check(gitItem);
            check(gitCheck.State=="available"&&gitCheck.TargetRef==target,"Git 注释标签解析为确切发布提交");
            File.AppendAllText(Path.Combine(clone,"SKILL.md"),"local change");check((await manager.Check(gitItem)).State=="conflict","Git 本地修改阻止更新，不覆盖用户内容");await Git("-C",clone,"checkout","--","SKILL.md");
            engine.Store.Put("update-check",gitItem.Id,await manager.Check(gitItem));var gitPlan=(UpdatePlan)await manager.Execute(new(){Action="update.plan",Id=gitItem.Id,Apply=true},default);
            var gitRun=(UpdateRun)await manager.Execute(new(){Action="update.apply",Id=gitPlan.Id,Apply=true},default);
            check(gitRun.Items.Single().State=="restart"&&await Git("-C",clone,"rev-parse","HEAD")==target,"确认计划实际更新 Git 内容并核验目标提交");
            check(File.Exists(Path.Combine(gitRun.Items.Single().Backup,"repository.bundle"))&&File.ReadAllText(Path.Combine(clone,"SKILL.md")).Contains("2.0.0"),"Git 更新保留旧提交备份且显示待宿主重载");
            await Git("-C",clone,"config","user.email","fixture@example.invalid");await Git("-C",clone,"config","user.name","Fixture");File.AppendAllText(Path.Combine(clone,"SKILL.md"),"Local committed improvement\n");await Git("-C",clone,"commit","-am","local improvement");
            check((await manager.Check(gitItem with{Version="commit-local"})).State=="current","本地提交已包含发布版本时不回退到较旧标签");
        }
    }
}
