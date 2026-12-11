using EnvManager.Core;
using System.Text;

Console.OutputEncoding=new UTF8Encoding(false);
if(args.Length==0||args[0] is "help" or "--help")
{
    Console.WriteLine("""
    洋创AI环境 / YueYangEnv CLI 0.1.0（兼容 envctl）
    所有修改默认预览，使用 --apply 执行。--root 覆盖共享根目录。--json 输出结构化结果。
    scan [--project 目录] [-- --sizes] | list | operations | migrations
    resolve --project 目录
    bind --project 目录 --id 资源ID[,资源ID] --apply
    unbind --project 目录 [--id 资源ID] --apply
    run --project 目录 -- 程序 参数...
    voiceover --file 配音稿.txt --target 新输出目录 [--reference 参考音频] [--language ZH/EN/JA/ES/AR] [--tone sunny/original] [--apply]
    shell --project 目录 [--id VS资源ID] --apply
    runtime.versions --name python/node/go
    runtime.install/runtime.update --name python/node/go --version 完整版本 --apply
    runtime.use --project 目录 --id 资源ID --apply
    env.create --name 名称 --id Python资源ID [--file requirements.txt] --apply
    env.create --provider micromamba --name 名称 --version 3.12 [--file environment.yml] --apply
    env.packages --id 资源ID | env.export --id 资源ID --file 文件 --apply
    env.recover --id 失效环境ID [--version 已有兼容Python补丁版本] --apply
    remove --id 资源ID [--apply]
    container.list/container.images/container.info
    container.start/container.stop/container.logs --id 容器ID [--apply]
    container.build --project 目录 --name 镜像标签 --apply
    container.image-remove --id 镜像ID --apply
    compose.up/compose.down/compose.build/compose.logs --project 目录 [--file compose.yml] [--apply]
    devcontainer.generate --project 目录 --name 固定镜像标签 --apply
    devcontainer.up/devcontainer.build --project 目录 --apply
    nix.generate --project 目录 --name python/node/go --apply
    nix.enable --apply | nix.lock/nix.allow --project 目录 --apply
    nix.run --project 目录 --apply -- 程序 参数...
    nix.shell --project 目录 --apply
    doctor [--file report.html/report.json]
    plugin.list [--provider codex/workbuddy/claude]
    software.list | software.scan
    software.register --target 软件目录 [--name 名称] [--apply]
    software.register --project 项目目录 [--apply]
    software.source --id 条目ID --file 更新来源JSON [--apply]
    software.migration --id 软件或技能ID [--apply]
    update.check [--id 条目ID[,条目ID]]
    update.plan --id 条目ID[,条目ID] [--apply]
    update.apply --id 已保存计划ID [--apply]
    update.history | runtime.retention
    plugin.snapshot [--provider codex/workbuddy/claude] [--apply]
    plugin.enable/plugin.disable --id 清单中的ID [--apply]
    plugin.install --file 源插件目录 --provider codex/workbuddy/claude [--apply]
    plugin.restore --file 配置备份文件 [--apply]
    mcp.import --file MCP配置JSON --provider codex/workbuddy/claude [--apply]
    cleanup [--name uv/pnpm/docker-dangling | --id 环境ID] [--apply]
    migrate.plan [--id 资源ID --target 目标目录 --apply]
    migrate.adopt --id 原失效环境ID --target 已登记恢复环境路径 [--apply]
    migrate.apply/migrate.commit/migrate.rollback --id 迁移ID --apply
    migrate.apply --id 迁移ID --apply -- --offline
    migrate.restore/migrate.discard-stage --id 迁移ID --apply
    migrate.resume --id 迁移ID --apply
    migrate.verify --id 迁移ID --project 项目 --apply -- 程序 参数...
    """);return 0;
}
try
{
    var opts=new Dictionary<string,string>();var rest=new List<string>();bool apply=false;
    for(int i=1;i<args.Length;i++)
    {
        if(args[i]=="--"){rest.AddRange(args[(i+1)..]);break;}
        if(args[i]=="--apply"){apply=true;continue;}if(args[i]=="--json")continue;
        if(!args[i].StartsWith("--")||i+1==args.Length)throw new ArgumentException("无法识别参数："+args[i]);opts[args[i][2..]]=args[++i];
    }
    string? Get(string key)=>opts.GetValueOrDefault(key);
    var engine=new Engine(Get("root"));engine.Runner.Output+=line=>Console.Error.WriteLine(line);
    using var cancel=new CancellationTokenSource();Console.CancelKeyPress+=(s,e)=>{e.Cancel=true;cancel.Cancel();};
    var result = await engine.Execute(new()
    {
        Action = args[0], Id = Get("id"), Project = Get("project"), Name = Get("name"),
        Version = Get("version"), Provider = Get("provider"), File = Get("file"), Target = Get("target"),
        Reference = Get("reference"), Language = Get("language"), Tone = Get("tone"),
        Args = rest.ToArray(), Apply = apply
    }, cancel.Token);
    Console.WriteLine(Json.Of(result));return result.Ok?0:1;
}
catch(Exception ex){Console.WriteLine(Json.Of(new Result(false,Files.Redact(ex.Message))));return 1;}
