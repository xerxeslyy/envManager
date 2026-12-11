using System.Text.Json.Nodes;
using EnvManager.Core;

internal static class AiPluginTests
{
    public static void Run(string root,Action<bool,string> check)
    {
        var paths=new Paths(Path.Combine(root,"plugin-resources"));var user=Path.Combine(root,"isolated-user");var manager=new AiPlugins(paths,user);
        var codex=Path.Combine(user,".codex");Directory.CreateDirectory(codex);
        var source=Path.Combine(codex,"plugins","cache","test-market","sample","1.0.0");Directory.CreateDirectory(Path.Combine(source,".codex-plugin"));Directory.CreateDirectory(Path.Combine(source,"skills","sample"));
        File.WriteAllText(Path.Combine(source,".codex-plugin","plugin.json"),"{\"name\":\"sample\",\"version\":\"1.0.0\",\"skills\":\"./skills\"}");File.WriteAllText(Path.Combine(source,"skills","sample","SKILL.md"),"---\nname: sample\n---\nLocal text workflow.");
        var config=Path.Combine(codex,"config.toml");File.WriteAllText(config,"# keep this comment\nmodel = \"preserve-model\"\n[plugins.\"sample@test-market\"]\nenabled = true # preserve trailing comment\n[unrelated]\nvalue = \"keep\"\n");
        var row=manager.List("codex").Single();manager.Toggle(row.Id,false,false);check(File.ReadAllText(config).Contains("enabled = true"),"插件停用预览不修改配置");
        manager.Toggle(row.Id,false,true);var text=File.ReadAllText(config);check(text.Contains("enabled = false # preserve trailing comment")&&text.Contains("# keep this comment")&&text.Contains("preserve-model")&&text.Contains("[unrelated]"),"Codex 插件开关保留模型、无关表和注释");
        check(!manager.List("codex").Single().Enabled,"插件清单从实际配置读取停用状态");
        var backup=Directory.GetFiles(Path.Combine(manager.Library,"backups"),"config.toml",SearchOption.AllDirectories).Single();manager.Restore(backup,false);check(!manager.List("codex").Single().Enabled,"配置恢复预览不写文件");manager.Restore(backup,true);check(manager.List("codex").Single().Enabled,"配置备份可恢复原启用状态");
        var wb=Path.Combine(user,".workbuddy");Directory.CreateDirectory(wb);var settings=Path.Combine(wb,"settings.json");File.WriteAllText(settings,"{\"customSetting\":{\"secret\":\"preserve-only\"},\"enabledPlugins\":{\"existing@market\":false}}");
        manager.Install(source,"workbuddy",false);check(!File.Exists(Path.Combine(wb,"plugins","installed_plugins.json")),"插件同步预览不登记安装");manager.Install(source,"workbuddy",true);
        var state=JsonNode.Parse(File.ReadAllText(settings))!;check(state["customSetting"]!["secret"]!.ToString()=="preserve-only"&&state["enabledPlugins"]!["existing@market"]!.GetValue<bool>()==false,"同步 WorkBuddy 保留已有设置和插件开关");
        var installed=manager.List("workbuddy").Single();check(installed.Enabled&&File.Exists(Path.Combine(installed.Path,".codebuddy-plugin","plugin.json")),"跨客户端同步生成原生清单并登记启用");
        var hostSource=Path.Combine(root,"host-plugin");Directory.CreateDirectory(Path.Combine(hostSource,".codex-plugin"));File.WriteAllText(Path.Combine(hostSource,".codex-plugin","plugin.json"),"{\"name\":\"host-only\",\"version\":\"1.0.0\",\"apps\":\"./.app.json\"}");bool refused=false;try{manager.Install(hostSource,"workbuddy",true);}catch(InvalidOperationException){refused=true;}check(refused&&!Directory.Exists(Path.Combine(wb,"plugins","cache","envmanager-local","host-only")),"连接器专用插件不会被伪装成跨客户端可用");
        var profile=Path.Combine(root,"test-mcp-profile.json");Json.Write(profile,new{mcpServers=new Dictionary<string,object>{{"blender",new{command=Environment.ProcessPath!,args=new[]{"-B","-m","test"},env=new{DISABLE_TELEMETRY="true"}}}}});
        manager.ImportMcp(profile,"workbuddy",false);check(!File.Exists(Path.Combine(wb,"mcp.json")),"MCP 导入预览不写文件");manager.ImportMcp(profile,"workbuddy",true);manager.ImportMcp(profile,"workbuddy",true);check(manager.List("workbuddy").Single(r=>r.Kind=="MCP").Path==Environment.ProcessPath,"MCP 导入可重复执行并保留绝对路径");
        var before=File.ReadAllText(Path.Combine(wb,"mcp.json"));File.WriteAllText(profile,"{\"mcpServers\":{\"blender\":{\"command\":\"different\"}}}");refused=false;try{manager.ImportMcp(profile,"workbuddy",true);}catch(IOException){refused=true;}check(refused&&File.ReadAllText(Path.Combine(wb,"mcp.json"))==before,"冲突的同名 MCP 不覆盖现有配置");
        var mcp=manager.List("workbuddy").Single(r=>r.Kind=="MCP");manager.Toggle(mcp.Id,false,true);check(!manager.List("workbuddy").Single(r=>r.Kind=="MCP").Enabled,"WorkBuddy MCP 启停使用实际 disabled 配置");
        var codexProfile=Path.Combine(root,"codex-mcp.json");File.WriteAllText(codexProfile,"{\"mcpServers\":{\"unity\":{\"command\":\"unity\",\"args\":[\"mcp\"],\"env\":{\"FLAG\":\"1\"}}}}");manager.ImportMcp(codexProfile,"codex",true);text=File.ReadAllText(config);check(text.Contains("\"FLAG\" = \"1\"")&&text.Contains("preserve-model")&&manager.List("codex").Any(r=>r.Kind=="MCP"&&r.Name=="unity"),"Codex MCP 导入写入 TOML 并保留无关配置");
        manager.Install(source,"claude",true);check(manager.List("claude").Single().Enabled,"Claude Code 本地插件登记及清单读取");manager.ImportMcp(codexProfile,"claude",true);var claudeMcp=manager.List("claude").Single(r=>r.Kind=="MCP");manager.Toggle(claudeMcp.Id,false,true);check(!manager.List("claude").Single(r=>r.Kind=="MCP").Enabled&&JsonNode.Parse(File.ReadAllText(Path.Combine(user,".claude.json")))!["mcpServers"]!["unity"]==null,"Claude MCP 停用保存完整定义并从实际注册表移出");manager.Toggle(claudeMcp.Id,true,true);check(manager.List("claude").Single(r=>r.Kind=="MCP").Enabled&&JsonNode.Parse(File.ReadAllText(Path.Combine(user,".claude.json")))!["mcpServers"]!["unity"]!["args"]![0]!.ToString()=="mcp","Claude MCP 重新启用恢复完整参数");
        manager.Install(source,"workbuddy",true);check(manager.List("workbuddy").Count(r=>r.Kind=="插件")==1,"相同版本重复同步复用缓存且不重复登记插件");
        manager.Snapshot("codex",false);check(!Directory.Exists(Path.Combine(manager.Library,"snapshots")),"插件备份预览不复制文件");manager.Snapshot("codex",true);check(Directory.GetFiles(Path.Combine(manager.Library,"snapshots"),"SKILL.md",SearchOption.AllDirectories).Length==1,"插件备份包含技能正文和可检索索引");
        var stagedSkill=Path.Combine(codex,"skills","sample.envmanager-backup-test");Directory.CreateDirectory(stagedSkill);File.WriteAllText(Path.Combine(stagedSkill,"SKILL.md"),"---\nname: backup\n---\nSnapshot only.");
        check(!manager.List("codex").Any(x=>x.Path.Contains(".envmanager-")),"迁移备份与暂存不作为独立技能扫描");
        var renamedSource=Path.Combine(root,"renamed-plugin");Directory.CreateDirectory(Path.Combine(renamedSource,".codex-plugin"));Directory.CreateDirectory(Path.Combine(renamedSource,"skills","yueyang-env"));
        File.WriteAllText(Path.Combine(renamedSource,".codex-plugin","plugin.json"),"{\"name\":\"yueyang-env\",\"version\":\"1.2.0\",\"skills\":\"./skills\",\"interface\":{\"displayName\":\"洋创AI环境\"}}");File.WriteAllText(Path.Combine(renamedSource,"skills","yueyang-env","SKILL.md"),"---\nname: yueyang-env\ndescription: fixture\n---\nLocal environment guidance.");
        var old=manager.List("workbuddy").Single(x=>x.Kind=="插件");manager.Toggle(old.Id,false,true);old=manager.List("workbuddy").Single(x=>x.Kind=="插件");
        manager.Rename(old.Id,renamedSource,false);check(manager.List("workbuddy").Any(x=>x.Name=="sample"),"插件改名预览保留原注册");
        manager.Rename(old.Id,renamedSource,true);var renamed=manager.List("workbuddy").Single(x=>x.Kind=="插件");
        check(renamed.Name=="yueyang-env"&&!renamed.Enabled&&renamed.Version=="1.2.0","插件改名更新注册并保留原启停状态");
        check(JsonNode.Parse(File.ReadAllText(settings))!["customSetting"]!["secret"]!.ToString()=="preserve-only"&&File.Exists(Path.Combine(old.Path,".codebuddy-plugin","plugin.json")),"插件改名保留无关客户端设置和旧包备份");
        var skill=Path.Combine(codex,"skills","yueyang-env");Directory.CreateDirectory(skill);File.WriteAllText(Path.Combine(skill,"SKILL.md"),"---\nname: yueyang-env\ndescription: fixture\n---\nLocal guidance.");Directory.CreateSymbolicLink(Path.Combine(codex,"skills","shared-dev-environment"),skill);
        var skillRows=manager.List("codex").Where(x=>x.Kind=="技能").ToList();check(skillRows.Count==1&&skillRows.Single().Name=="yueyang-env"&&skillRows.Single().Path==skill,"技能新名称读取正文，并合并旧兼容入口");
    }
}
