using EnvManager.Core;
using System.Diagnostics;

var root=Path.Combine(Path.GetTempPath(),"envmanager-tests-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
var engine=new Engine(Path.Combine(root,"shared"));var passed=0;
void Check(bool condition,string name){if(!condition)throw new Exception("FAIL: "+name);Console.WriteLine("PASS: "+name);passed++;}
await PerformanceTests.Run(root,Check);
AiPluginTests.Run(root,Check);
await UpdateTests.Run(root,Check);
var project=Path.Combine(root,"中文 项目");Directory.CreateDirectory(project);
var findDir=Path.Combine(root,"command-resolution");Directory.CreateDirectory(findDir);File.WriteAllText(Path.Combine(findDir,"inventory-command"),"#!/bin/sh");File.WriteAllText(Path.Combine(findDir,"inventory-command.cmd"),"@echo off");var priorPath=Environment.GetEnvironmentVariable("PATH");
try{Environment.SetEnvironmentVariable("PATH",findDir);Check(Runner.Find("inventory-command")==Path.Combine(findDir,"inventory-command.cmd"),"Windows 工具发现优先选择 cmd 而非同名 Unix 脚本");}finally{Environment.SetEnvironmentVariable("PATH",priorPath);}
var python12=new Resource{Id="inventory-python12",Name="python",Kind="runtime",Version="3.12.12",Path=Path.Combine(root,"python12")};
var python13=new Resource{Id="inventory-python13",Name="python",Kind="runtime",Version="3.13.14",Path=Path.Combine(root,"python13")};
var inventoryVenv=new Resource{Id="inventory-venv",Name="sample",Kind="venv",Version="3.13.14",Path=Path.Combine(root,"inventory-venv"),DependsOn=[python13.Id]};
var inventoryRows=EnvironmentInventory.Build([python12,python13,inventoryVenv],[new Binding(project,new(){{"python",inventoryVenv.Id}},DateTimeOffset.UtcNow)],[]);
Check(inventoryRows.Count==3&&inventoryRows.All(r=>r.Category=="Python")&&inventoryRows.Select(r=>r.VersionLabel).Distinct().Count()==2,"环境列表按语言分类并保留多个安装版本");
Check(inventoryRows.Single(r=>r.Id==python13.Id).Projects.Contains(project)&&inventoryRows.Single(r=>r.Id==python12.Id).Projects.Length==0,"项目引用沿基础解释器依赖传播，不串到其他版本");
var inventoryMeta=Path.Combine(inventoryVenv.Path,"Lib","site-packages","example-1.0.dist-info");Directory.CreateDirectory(inventoryMeta);File.WriteAllText(Path.Combine(inventoryMeta,"METADATA"),"Name: example\nVersion: 1.0\n");
Check(EnvironmentInventory.ReadPackages(inventoryVenv,[inventoryVenv],[]).Packages.Single().Version=="1.0","开发包面板读取实际 Python 包清单");File.WriteAllText(Path.Combine(inventoryMeta,"METADATA"),"Name: example\nVersion: 2.0\n");
Check(EnvironmentInventory.ReadPackages(inventoryVenv,[inventoryVenv],[]).Packages.Single().Version=="2.0","外部更新包后刷新读取新版本，不沿用旧登记值");
var inventoryNode=Path.Combine(root,"inventory-node","node_modules");var scopedPackage=Path.Combine(inventoryNode,"@scope","example");Directory.CreateDirectory(scopedPackage);File.WriteAllText(Path.Combine(scopedPackage,"package.json"),"{\"name\":\"@scope/example\",\"version\":\"4.2.0\"}");
Check(EnvironmentInventory.ReadPackages(new(){Id="inventory-node",Kind="node_modules",Name="Node dependencies",Path=inventoryNode},[],[]).Packages.Single().Name=="@scope/example","开发包面板识别 Node scoped packages");
var condaFixture=Path.Combine(root,"conda-packages");Directory.CreateDirectory(Path.Combine(condaFixture,"conda-meta"));File.WriteAllText(Path.Combine(condaFixture,"conda-meta","openssl.json"),"{\"name\":\"openssl\",\"version\":\"3.5.0\"}");
Check(EnvironmentInventory.ReadPackages(new(){Kind="conda",Name="conda-fixture",Path=condaFixture},[],[]).Packages.Single().Name=="openssl","Conda 开发包包含非 Python 包的实际安装记录");
var nugetProject=Path.Combine(root,"nuget-project");Directory.CreateDirectory(Path.Combine(nugetProject,"obj"));File.WriteAllText(Path.Combine(nugetProject,"Example.csproj"),"<Project />");var packageCache=Path.Combine(root,"nuget-cache");Directory.CreateDirectory(Path.Combine(packageCache,"example","1.2.3"));
Json.Write(Path.Combine(nugetProject,"obj","project.assets.json"),new{packageFolders=new Dictionary<string,object>{{packageCache,new{}}},libraries=new Dictionary<string,object>{{"Example/1.2.3",new{type="package",path="example/1.2.3"}}}});
Check(EnvironmentInventory.ReadPackages(new(){Id="inventory-dotnet",Name="dotnet",Path=dotnetRootForInventory()},[],[new Binding(nugetProject,new(){{"dotnet","inventory-dotnet"}},DateTimeOffset.UtcNow)]).Packages.Single().Version=="1.2.3",".NET 开发包从绑定项目还原记录与本地缓存读取");
string dotnetRootForInventory()=>root;
var dotnetRoot=Path.Combine(root,"dotnet-fixture");foreach(var version in new[]{"9.0.1","10.0.2"}){var d=Path.Combine(dotnetRoot,"sdk",version);Directory.CreateDirectory(d);File.WriteAllText(Path.Combine(d,"dotnet.dll"),"");}
new Scanner(engine.Store).DiscoverDotnet(dotnetRoot,Environment.ProcessPath!);
Check(engine.Store.All<Resource>("resource").Count(r=>r.Name==".NET SDK")==2,"扫描分别登记 .NET 的所有已安装 SDK 版本");
Files.DeleteTree(Path.Combine(dotnetRoot,"sdk","9.0.1"),root);new Scanner(engine.Store).Refresh();
Check(engine.Store.All<Resource>("resource").Single(r=>r.Name==".NET SDK"&&r.Version=="9.0.1").Status=="missing","外部删除 SDK 后重新检查标记路径缺失");
var env=Path.Combine(engine.Store.Paths.Root,"environments","test");Directory.CreateDirectory(env);File.WriteAllText(Path.Combine(env,"kept.txt"),"keep");
var r=new Resource{Id=Resource.Key(env),Kind="tool",Name="fixture",Path=env,Executable=Environment.ProcessPath!,Managed=true,Version="3.12.9"};engine.Store.Put("resource",r.Id,r);
var preview=await engine.Execute(new(){Action="bind",Project=project,Id=r.Id});Check(preview.Ok&&!File.Exists(Path.Combine(project,".dev-env.local.json")),"绑定预览不写项目文件");
var agentsFile=Path.Combine(project,"AGENTS.md");var existingInstructions="# 项目自定义约定\n保留这段说明。\n<!-- envmanager -->\n已存在的环境说明。\n";File.WriteAllText(agentsFile,existingInstructions);
var bind=await engine.Execute(new(){Action="bind",Project=project,Id=r.Id,Apply=true});Check(bind.Ok&&File.Exists(Path.Combine(project,".dev-env.local.json")),"中文路径项目绑定与本地配置");
var boundInstructions = File.ReadAllText(agentsFile);
var skillPath = Path.Combine(engine.Store.Paths.Home,"skills","code-watermark","SKILL.md");
Check(boundInstructions.StartsWith(existingInstructions) && boundInstructions.Contains(skillPath) &&
      !boundInstructions.Contains("QQ 3562706425"), "绑定保留手写规则并引用署名技能，避免把指令中的示例误计为已有署名");

var templateDir = Path.Combine(root, "新绑定");
Directory.CreateDirectory(templateDir);
var templateBinding = new Binding(templateDir, new(){{"fixture",r.Id}}, DateTimeOffset.UtcNow);
engine.Projects.WriteBinding(templateBinding);
var templateInstructions = Path.Combine(templateDir, "AGENTS.md");
var generated = File.ReadAllText(templateInstructions);
engine.Projects.WriteBinding(templateBinding);
Check(generated.StartsWith("<!-- envmanager -->") && generated.Contains(".dev-env.ps1") &&
      generated.Contains("yueyang-env") && generated.Contains(skillPath) &&
      generated == File.ReadAllText(templateInstructions), "新项目的运行与署名入口可重复生成");
var custom = "<!-- envmanager -->\n自定义环境\n<!-- code-watermark -->\n按本项目许可复用纯署名。\n<!-- /code-watermark -->\n";
File.WriteAllText(templateInstructions, custom);
engine.Projects.WriteBinding(templateBinding);
Check(File.ReadAllText(templateInstructions) == custom, "重新绑定不覆盖项目许可与既有署名约定");

const string watermark = "QQ 3562706425。";
const string oldWatermark = "旧版水印。";
var customFooter = "\n已有完整水印不重复添加。原文：" + oldWatermark + "\n";
var legacyBlock = $"<!-- code-watermark -->\n按 `{skillPath}` 执行。已有完整水印不重复添加。原文：{watermark}\n<!-- /code-watermark -->\n";
File.WriteAllText(agentsFile, existingInstructions + legacyBlock.Replace("code-watermark", "yueyang-code-watermark").Replace(watermark, oldWatermark) + customFooter);
var expectedInstructions = existingInstructions + legacyBlock + customFooter;
var migrated = await engine.Execute(new(){Action="bind",Project=project,Id=r.Id,Apply=true});
Check(migrated.Ok && File.ReadAllText(agentsFile) == expectedInstructions, "兼容旧规则，只更新托管段的技能入口和水印原文");
var rebound=await engine.Execute(new(){Action="bind",Project=project,Id=r.Id,Apply=true});Check(rebound.Ok&&File.ReadAllText(agentsFile)==expectedInstructions,"重复绑定不会重复写入或改动已有项目规则");
var remove=await engine.Execute(new(){Action="remove",Id=r.Id,Apply=true});Check(!remove.Ok&&File.Exists(Path.Combine(env,"kept.txt")),"被项目引用的环境不能删除");
Check(Files.Redact("password=abc Bearer abc.xyz https://user:pass@host/path")=="password=*** Bearer *** https://***@host/path","日志凭据脱敏");
Check(Files.Redact("tiktoken==0.12.0\ntokenizers==0.22.2")=="tiktoken==0.12.0\ntokenizers==0.22.2"&&Files.Redact("{\"token\":\"secret-value\"}")=="{\"token\":\"***\"}","脱敏保护 JSON 凭据且不损坏依赖版本");
var source=Path.Combine(root,"source");var target=Path.Combine(root,"target");Directory.CreateDirectory(source);File.WriteAllText(Path.Combine(source,"文档.txt"),"sample");Migrator.CopyTree(source,target,default);Migrator.CheckCopy(source,target,default);Check(true,"迁移内容校验");
File.WriteAllText(Path.Combine(target,"文档.txt"),"change");bool caught=false;try{Migrator.CheckCopy(source,target,default);}catch(IOException){caught=true;}Check(caught,"迁移内容损坏被发现");
var outside=Path.Combine(root,"outside");Directory.CreateDirectory(outside);File.WriteAllText(Path.Combine(outside,"keep.txt"),"protected");var link=Path.Combine(env,"junction");Directory.CreateSymbolicLink(link,outside);Files.DeleteTree(env,engine.Store.Paths.Root);Check(File.Exists(Path.Combine(outside,"keep.txt")),"递归删除不穿越链接");
var blocked=Path.Combine(root,"broken");Directory.CreateDirectory(blocked);File.WriteAllText(Path.Combine(blocked,"pyvenv.cfg"),"home = Z:\\missing\nversion = 3.12.9\n");var scan=new Scanner(engine.Store).Scan([blocked]);Check(scan.Any(x=>x.Path==blocked&&x.Status=="broken"),"失效基础解释器识别");
engine.Store.Put("resource","missing-runtime",new Resource{Id="missing-runtime",Kind="runtime",Name="go",Path=project,Executable=Path.Combine(project,"missing.exe")});
Check(engine.SnapshotResources().Single(r=>r.Id=="missing-runtime").Status=="broken","目录仍在但运行时文件已删除时识别为失效");
Check(Scanner.Packaged(@"E:\app\release\win-unpacked\runtime\python"),"发布成品识别");
Check(Scanner.Packaged(@"E:\RoyalClaw\build\openclaw\extensions\zalo\node_modules")&&Scanner.Packaged(@"E:\CADAI\工程-oneclick\cad-viewer\node_modules"),"构建输出与便携包保护");
Check(Scanner.Packaged(@"E:\Underground\交付包\城市平台_便携版_2026\node_modules")&&Scanner.Packaged(@"E:\app\runtime"),"中文便携目录与运行时根目录保护");
Check(Scanner.Packaged(@"E:\WorkDP\dify\docker\volumes\plugin_daemon\.venv")&&Scanner.Packaged(@"E:\WorkU3D\6.3\tools\node\win64")&&Scanner.Packaged(@"E:\app\打包 - 副本 (2)\python"),"容器数据、引擎工具和打包副本不参与清理");
Check(!Files.Within(engine.Store.Paths.Registry,@"E:\WorkAI10\envManager")&&engine.Store.Paths.Cli.StartsWith(root),"显式测试资源根目录隔离管理数据与CLI入口");
var bp=Path.Combine(root,"backup-binding");var bn=Path.Combine(bp,"node_modules.pnpm-backup");var live=Path.Combine(bp,"node_modules");Directory.CreateDirectory(bn);Directory.CreateDirectory(live);
var br=new Resource{Id=Resource.Key(bn),Kind="node_modules",Name="old-node",Path=bn};engine.Store.Put("resource",br.Id,br);engine.Store.Put("binding",bp,new Binding(bp,new(){{"node-dependencies",br.Id}},DateTimeOffset.UtcNow));
new Scanner(engine.Store).Scan([bp]);var liveId=Resource.Key(live);
Check(engine.Store.Get<Binding>("binding",bp)!.Resources["node-dependencies"]==liveId,"扫描以真实 node_modules 替换误选的历史备份绑定");
engine.Projects.Bind(bp,[liveId],true);Check(engine.Store.Get<Binding>("binding",bp)!.Resources.Count==1,"手动绑定 Node 依赖与扫描使用同一资源键");
var node=Runner.Find("node");
var linuxEnv=Path.Combine(root,"container-venv");Directory.CreateDirectory(linuxEnv);File.WriteAllText(Path.Combine(linuxEnv,"pyvenv.cfg"),"home = /usr/bin\nversion = 3.12.3\n");
var linuxResource=new Scanner(engine.Store).PythonEnv(linuxEnv);engine.Store.Put("resource",linuxResource.Id,linuxResource);
Check(linuxResource.Platform=="linux"&&linuxResource.Protected&&engine.SnapshotResources().Single(x=>x.Id==linuxResource.Id).Status=="container-unverified","容器 Linux 虚拟环境不误报 Windows 基础解释器丢失");
var repairPython=Runner.Find("python");
if(repairPython!=null&&Runner.Find("uv")!=null)
{
 var repairProject=Path.Combine(root,"recover-project");var brokenEnv=Path.Combine(repairProject,".venv");var readyEnv=Path.Combine(engine.Store.Paths.Root,"environments","recovery-test");Directory.CreateDirectory(brokenEnv);
 var created=await engine.Runner.Run(new(repairPython,["-m","venv","--without-pip",readyEnv]));Check(created.ExitCode==0,"使用已有 Python 创建恢复测试候选");
 var fresh=new Scanner(engine.Store).PythonEnv(readyEnv) with{Managed=true};engine.Store.Put("resource",fresh.Id,fresh);
 var brokenCfg="home = Z:\\missing-python\nversion = "+fresh.Version+"\n";File.WriteAllText(Path.Combine(brokenEnv,"pyvenv.cfg"),brokenCfg);
 var oldEnv=new Scanner(engine.Store).PythonEnv(brokenEnv);engine.Store.Put("resource",oldEnv.Id,oldEnv);engine.Store.Put("binding",repairProject,new Binding(repairProject,new(){{"python",oldEnv.Id}},DateTimeOffset.UtcNow));
 var recoveryPreview=await engine.Execute(new(){Action="migrate.adopt",Id=oldEnv.Id,Target=readyEnv});Check(recoveryPreview.Ok&&!Files.IsLink(brokenEnv),"恢复接入预览保留原目录");
 engine.Store.Put("binding","other-project",new Binding("other-project",new(){{"python",fresh.Id}},DateTimeOffset.UtcNow));
 Check(!(await engine.Execute(new(){Action="migrate.adopt",Id=oldEnv.Id,Target=readyEnv,Apply=true})).Ok,"被其他项目使用的恢复候选不能合并资源ID");engine.Store.Remove("binding","other-project");
 File.WriteAllText(Path.Combine(brokenEnv,"pyvenv.cfg"),"home = Z:\\missing-python\nversion = 2.7.18\n");
 Check(!(await engine.Execute(new(){Action="migrate.adopt",Id=oldEnv.Id,Target=readyEnv,Apply=true})).Ok,"恢复拒绝跨 Python 主次版本");File.WriteAllText(Path.Combine(brokenEnv,"pyvenv.cfg"),brokenCfg);
 var adoption=await engine.Execute(new(){Action="migrate.adopt",Id=oldEnv.Id,Target=readyEnv,Apply=true});Check(adoption.Ok&&Files.IsLink(brokenEnv),"恢复候选接入原项目兼容路径");var adopted=(Migration)adoption.Data!;
 Check(engine.Store.Get<Resource>("resource",fresh.Id)==null&&engine.Store.Get<Resource>("resource",oldEnv.Id)!.Status=="ready","恢复保留原资源ID且不登记两份环境");
 Check(!(await engine.Execute(new(){Action="migrate.commit",Id=adopted.Id,Apply=true})).Ok&&Directory.Exists(adopted.Backup),"恢复后未验证不能删除旧副本");
 Check((await engine.Execute(new(){Action="migrate.rollback",Id=adopted.Id,Apply=true})).Ok&&!Files.IsLink(brokenEnv)&&engine.Store.Get<Resource>("resource",oldEnv.Id)!.Status=="broken"&&engine.Store.Get<Resource>("resource",fresh.Id)!=null,"恢复回滚还原原失效状态及候选登记");
 adoption=await engine.Execute(new(){Action="migrate.adopt",Id=oldEnv.Id,Target=readyEnv,Apply=true});adopted=(Migration)adoption.Data!;
 Check((await engine.Execute(new(){Action="migrate.verify",Id=adopted.Id,Apply=true,Project=repairProject,Args=[Path.Combine(brokenEnv,"Scripts","python.exe"),"-B","-c","import sys,ssl; assert sys.prefix"]})).Ok,"恢复后从原项目路径运行 Python");
 Check((await engine.Execute(new(){Action="migrate.commit",Id=adopted.Id,Apply=true})).Ok&&!Directory.Exists(adopted.Backup),"恢复项目验证后才清理旧副本");
}
if(node!=null)
{
 var np=Path.Combine(root,"Node 中文 项目");var nm=Path.Combine(np,"node_modules");Directory.CreateDirectory(Path.Combine(nm,"a"));Directory.CreateDirectory(Path.Combine(nm,"b"));
 File.WriteAllText(Path.Combine(nm,"a","index.js"),"module.exports=require('b')");File.WriteAllText(Path.Combine(nm,"b","index.js"),"module.exports=42");
 var nr=new Resource{Id=Resource.Key(nm),Kind="node_modules",Name="node-fixture",Path=nm};engine.Store.Put("resource",nr.Id,nr);
 var planned=await engine.Execute(new(){Action="migrate.plan",Id=nr.Id,Apply=true});var nmig=(Migration)planned.Data!;
 Check(Path.GetFileName(nmig.Target)=="node_modules","Node 迁移目标保留 node_modules 层级");
 Check((await engine.Execute(new(){Action="migrate.apply",Id=nmig.Id,Apply=true})).Ok,"Node 依赖迁移");
 var nv=await engine.Execute(new(){Action="migrate.verify",Id=nmig.Id,Apply=true,Project=np,Args=[node,"-e","if(require('a')!==42)process.exit(1)"]});Check(nv.Ok,"迁移后 Node 跨包间接依赖实际执行");
 Check(!(await engine.Execute(new(){Action="remove",Id=nr.Id,Apply=true})).Ok&&engine.References(nr.Id).Count>0,"兼容目录链接计入项目引用");
 Check((await engine.Execute(new(){Action="migrate.commit",Id=nmig.Id,Apply=true})).Ok,"验证后清理 Node 旧副本");
 Check((await engine.Execute(new(){Action="migrate.restore",Id=nmig.Id,Apply=true})).Ok&&!Files.IsLink(nm),"已清理迁移仍能从目标恢复原实体目录");
}
var parent=new Resource{Id="parent-runtime",Name="python",Kind="runtime",Path=root,Managed=true};engine.Store.Put("resource",parent.Id,parent);
engine.Store.Put("resource","child-env",new Resource{Id="child-env",Kind="venv",Name="child",Path=project,DependsOn=[parent.Id]});
Check(!(await engine.Execute(new(){Action="remove",Id=parent.Id,Apply=true})).Ok&&engine.References(parent.Id).Count>0,"基础解释器被环境依赖时拒绝删除");
engine.Store.Remove("resource","child-env");
var testCache=Path.Combine(root,"cache-source");Directory.CreateDirectory(testCache);File.WriteAllText(Path.Combine(testCache,"cache.dat"),"cache-data");var cache=new Resource{Id=Resource.Key(testCache),Kind="cache",Name="test-cache",Path=testCache};engine.Store.Put("resource",cache.Id,cache);
var plan=await engine.Execute(new(){Action="migrate.plan",Id=cache.Id,Apply=true});Check(plan.Ok,"保存迁移计划");var migration=(Migration)plan.Data!;
var early=await engine.Execute(new(){Action="migrate.commit",Id=migration.Id,Apply=true});Check(!early.Ok&&Directory.Exists(testCache),"未经验证不能清理旧目录");
var apply=await engine.Execute(new(){Action="migrate.apply",Id=migration.Id,Apply=true});Check(apply.Ok&&Files.IsLink(testCache)&&Directory.Exists(migration.Backup),"迁移保留备份与兼容链接");
var verify=await engine.Execute(new(){Action="migrate.verify",Id=migration.Id,Apply=true,Args=["cmd.exe","/c","exit","1"]});Check(!verify.Ok&&Directory.Exists(migration.Backup),"验证失败保留旧副本");
var rollback=await engine.Execute(new(){Action="migrate.rollback",Id=migration.Id,Apply=true});Check(rollback.Ok&&!Files.IsLink(testCache)&&File.Exists(Path.Combine(testCache,"cache.dat")),"迁移回滚恢复原路径");
var secondPlan=(Migration)(await engine.Execute(new(){Action="migrate.plan",Id=cache.Id,Target=Path.Combine(engine.Store.Paths.Root,"cache","resume-test"),Apply=true})).Data!;
var lowSpace=new Engine(engine.Store.Paths.Root){AvailableSpace=_=>0};
Check(!(await lowSpace.Execute(new(){Action="migrate.apply",Id=secondPlan.Id,Apply=true})).Ok&&!Directory.Exists(secondPlan.Target)&&File.Exists(Path.Combine(testCache,"cache.dat")),"磁盘不足时在复制前停止且原环境完整");
using(var occupied=new FileStream(Path.Combine(testCache,"cache.dat"),FileMode.Open,FileAccess.Read,FileShare.Read))
{
 var failedMove=await engine.Execute(new(){Action="migrate.apply",Id=secondPlan.Id,Apply=true});
 Check(!failedMove.Ok&&Directory.Exists(testCache)&&!Files.IsLink(testCache),"文件占用导致切换失败时保留原目录");
}
Check((await engine.Execute(new(){Action="migrate.resume",Id=secondPlan.Id,Apply=true})).Ok&&Files.IsLink(testCache),"退出占用后校验暂存并继续迁移");
await engine.Execute(new(){Action="migrate.rollback",Id=secondPlan.Id,Apply=true});
Check((await engine.Execute(new(){Action="migrate.discard-stage",Id=secondPlan.Id,Apply=true})).Ok&&!Directory.Exists(secondPlan.Target)&&Directory.Exists(testCache),"清理已恢复暂存不会删除原文件");
var secret="test-secret-value";Environment.SetEnvironmentVariable("ENVMANAGER_TEST_TOKEN",secret);var audit=await engine.Execute(new(){Action="doctor"});Check(audit.Ok&&!Json.Of(audit.Data).Contains(secret),"巡检报告不泄漏令牌");Environment.SetEnvironmentVariable("ENVMANAGER_TEST_TOKEN",null);
var nio=await engine.Execute(new(){Action="nix.generate",Project=project,Name="python",Apply=true});Check(nio.Ok&&File.Exists(Path.Combine(project,"flake.nix"))&&!File.Exists(Path.Combine(project,"flake.lock")),"Nix 配置生成不伪造锁文件或安装发行版");
var twice=await engine.Execute(new(){Action="nix.generate",Project=project,Name="node",Apply=true});Check(!twice.Ok,"保留已有可复现配置");
var python=Runner.Find("python");
if(python!=null)
{
 var pythonResource=new Resource{Id=Resource.Key(python),Name="python",Kind="runtime",Executable=python,Path=Path.GetDirectoryName(python)!};
 engine.Store.Put("resource",pythonResource.Id,pythonResource with{Version="0.0.0"});
 Check(engine.SnapshotResources().Single(x=>x.Id==pythonResource.Id).Version==Scanner.Version(python),"查询读取解释器实际文件版本，拒绝沿用旧登记值");
 File.WriteAllText(Path.Combine(project,"pyproject.toml"),"[project]\nname='test'\nversion='0.1.0'\nrequires-python='>=99'\n");
 var incompatible=await Compatibility.Check(pythonResource,project,engine.Runner,default);Check(!incompatible.Ok,"拒绝不兼容的 Python 主版本");
 File.WriteAllText(Path.Combine(project,"pyproject.toml"),"[project]\nname='test'\nversion='0.1.0'\nrequires-python='>=3.11,<4'\n");
 var compatible=await Compatibility.Check(pythonResource,project,engine.Runner,default);Check(compatible.Ok,"复用符合 Python 范围的已有解释器");
 File.WriteAllText(Path.Combine(project,"mise.toml"),"[tools]\npython='99.0'\n");
 Check(!(await Compatibility.Check(pythonResource,project,engine.Runner,default)).Ok,"mise Python 版本声明参与兼容判断");File.Delete(Path.Combine(project,"mise.toml"));
 File.WriteAllText(Path.Combine(project,"requirements.txt"),"nonexistent-envmanager-test-package==0.0.0\n");
 var missing=await Compatibility.Check(pythonResource,project,engine.Runner,default);Check(!missing.Ok,"缺少依赖时不错误声明可以复用");
}
var failing=await engine.Runner.Run(new("cmd.exe",["/c","exit","7"]));Check(failing.ExitCode==7,"保留子进程失败退出码");
using(var lease=await engine.Store.Lock())
{
 var query=engine.Execute(new(){Action="list"});Check(await Task.WhenAny(query,Task.Delay(1000))==query&&(await query).Ok,"迁移期间仍可读取环境清单");
}
using(var cancel=new CancellationTokenSource(TimeSpan.FromMilliseconds(200)))
{
 bool cancelled=false;try{await engine.Runner.Run(new("powershell.exe",["-NoProfile","-Command","Start-Sleep -Seconds 10"]),cancel.Token);}catch(OperationCanceledException){cancelled=true;}Check(cancelled,"取消操作终止本次子进程");
}
Console.WriteLine($"{passed} tests passed. Artifacts: {root}");return 0;
