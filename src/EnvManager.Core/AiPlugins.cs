using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace EnvManager.Core;

public sealed record AiPlugin(string Id,string Client,string Name,string Version,string Path,string Kind,bool Enabled,string Compatibility,string ConfigPath);

// Client configuration is merged, never replaced. Backups are separate from plugin snapshots.
public sealed class AiPlugins
{
    private readonly Paths paths;
    private readonly string user;
    public string Library => System.IO.Path.Combine(paths.Home,"data","ai-plugins");
    public AiPlugins(Paths paths,string? userProfile=null){this.paths=paths;user=userProfile??Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);}
    private string ClientHome(string client)=>System.IO.Path.Combine(user,client switch{"codex"=>".codex","workbuddy"=>".workbuddy","claude"=>".claude",_=>throw new ArgumentException("客户端填写 codex、workbuddy 或 claude")});
    private string Settings(string client)=>System.IO.Path.Combine(ClientHome(client),client=="codex"?"config.toml":"settings.json");
    private static JsonObject Read(string file)=>System.IO.File.Exists(file)?JsonNode.Parse(System.IO.File.ReadAllText(file).TrimStart('\uFEFF'))?.AsObject()??throw new IOException("JSON 配置为空："+file):new();
    private static string Text(JsonNode? node)=>node is JsonValue?node.ToString():"";
    private static string[] Directories(string dir)=>Directory.Exists(dir)?Directory.GetDirectories(dir).Where(p=>!System.IO.Path.GetFileName(p).Contains(".envmanager-",StringComparison.OrdinalIgnoreCase)).ToArray():[];
    private static string? Manifest(string dir)=>new[]{".codex-plugin",".codebuddy-plugin",".workbuddy-plugin",".claude-plugin"}.Select(p=>System.IO.Path.Combine(dir,p,"plugin.json")).Append(System.IO.Path.Combine(dir,"plugin.json")).FirstOrDefault(System.IO.File.Exists);
    private static string SkillName(string dir)
    {
        var match=Regex.Match(System.IO.File.ReadAllText(System.IO.Path.Combine(dir,"SKILL.md")),"(?m)^name:\\s*[\"']?([^\r\n\"']+)");return match.Success?match.Groups[1].Value.Trim():System.IO.Path.GetFileName(dir);
    }
    private static readonly Regex Tables=new(@"(?m)^\s*\[(?<name>[^\r\n]+)\]\s*(?:#.*)?$",RegexOptions.Compiled);
    private static string TableKey(string category,string id)=>category+"."+System.Text.Json.JsonSerializer.Serialize(id);
    private static bool MatchesTable(string table,string category,string id)=>table==TableKey(category,id)||table==category+".'"+id+"'"||table==category+"."+id;
    private static string? TableBody(string content,string category,string id)
    {
        var tables=Tables.Matches(content);for(var i=0;i<tables.Count;i++)if(MatchesTable(tables[i].Groups["name"].Value,category,id))return content[(tables[i].Index+tables[i].Length)..(i+1<tables.Count?tables[i+1].Index:content.Length)];return null;
    }
    private static bool TomlEnabled(string file,string category,string id)
    {
        var body=TableBody(System.IO.File.Exists(file)?System.IO.File.ReadAllText(file):"",category,id);return body==null||!Regex.IsMatch(body,@"(?m)^\s*enabled\s*=\s*false\s*(?:#.*)?$");
    }
    private static string UpdateTable(string content,string category,string id,string? body,bool? enabled=null)
    {
        var tables=Tables.Matches(content);
        for(var i=0;i<tables.Count;i++)if(MatchesTable(tables[i].Groups["name"].Value,category,id))
        {
            var start=tables[i].Index;var end=i+1<tables.Count?tables[i+1].Index:content.Length;
            if(body==null){var old=content[(start+tables[i].Length)..end];body=Regex.IsMatch(old,@"(?m)^\s*enabled\s*=")?Regex.Replace(old,@"(?m)^(\s*enabled\s*=\s*)(true|false)([^\r\n]*)$","${1}"+(enabled==true?"true":"false")+"${3}"):"\n enabled = "+(enabled==true?"true":"false")+"\n"+old;}
            return content[..start]+"["+TableKey(category,id)+"]\n"+body.Trim()+"\n\n"+content[end..];
        }
        return content.TrimEnd()+"\n\n["+TableKey(category,id)+"]\n"+(body??"enabled = "+(enabled==true?"true":"false"))+"\n";
    }
    private string Compatibility(string dir,JsonObject manifest)
    {
        if(manifest["apps"]!=null||System.IO.File.Exists(System.IO.Path.Combine(dir,".app.json")))return "依赖宿主连接器；可备份，跨客户端需适配";
        if(manifest["hooks"]!=null||Directory.Exists(System.IO.Path.Combine(dir,"hooks")))return "含 Hooks；跨客户端需审查";
        foreach(var skill in Directory.Exists(System.IO.Path.Combine(dir,"skills"))?Directory.EnumerateFiles(System.IO.Path.Combine(dir,"skills"),"SKILL.md",SearchOption.AllDirectories):[])
            if(Regex.IsMatch(System.IO.File.ReadAllText(skill),@"load_workspace_dependencies|container_tools/|mcp__codex|codex_apps|node_repl|skills\.read|/mnt/data|@oai/|artifact-template\{"))return "依赖宿主工具或运行时；可备份，跨客户端需适配";
        return "可同步本地插件；运行依赖需目标客户端具备";
    }
    public List<AiPlugin> List(string? client=null)
    {
        var rows=new List<AiPlugin>();
        foreach(var c in client==null?new[]{"codex","workbuddy","claude"}:new[]{client})
        {
            var home=ClientHome(c);var config=Settings(c);var states=c=="codex"?new JsonObject():Read(config)["enabledPlugins"] as JsonObject??new();
            var installed=Read(System.IO.Path.Combine(home,"plugins","installed_plugins.json"))["plugins"] as JsonObject;
            if(c=="codex")
            {
                foreach(var market in Directories(System.IO.Path.Combine(home,"plugins","cache")))foreach(var plug in Directories(market))foreach(var version in Directories(plug))
                {
                    var mf=Manifest(version);if(mf==null)continue;var m=Read(mf);var name=Text(m["name"]);var key=name+"@"+System.IO.Path.GetFileName(market);
                    rows.Add(new(c+":"+key+":"+System.IO.Path.GetFileName(version),c,name,Text(m["version"]),version,"插件",TomlEnabled(config,"plugins",key),Compatibility(version,m),config));
                }
            }
            else if(installed!=null)foreach(var pair in installed)
            {
                if(pair.Value is not JsonArray entries)continue;foreach(var entry in entries.OfType<JsonObject>().Where(e=>Text(e["scope"])=="user"))
                {
                    var dir=Text(entry["installPath"]);var mf=Manifest(dir);var m=mf==null?new JsonObject():Read(mf);
                    rows.Add(new(c+":"+pair.Key+":"+Text(entry["version"]),c,pair.Key.Split('@')[0],Text(entry["version"]),dir,"插件",states[pair.Key]?.GetValue<bool>()??true,Directory.Exists(dir)?Compatibility(dir,m):"安装路径缺失",config));
                }
            }
            foreach(var dir in Directories(System.IO.Path.Combine(home,"skills")).Concat(Directories(System.IO.Path.Combine(home,"skills",".system"))))
            {
                if(!System.IO.File.Exists(System.IO.Path.Combine(dir,"SKILL.md")))continue;
                rows.Add(new(c+":skill:"+System.IO.Path.GetFileName(dir),c,SkillName(dir),"",dir,"技能",true,"独立技能；通过技能目录加载",config));
            }
            rows.AddRange(McpRows(c));
        }
        var renamed=Read(System.IO.Path.Combine(Library,"renamed-plugins.json"));
        return rows.Where(r=>r.Kind!="插件"||renamed[r.Id[..r.Id.LastIndexOf(':')]]==null)
            .GroupBy(r=>r.Kind=="技能"?r.Client+":skill:"+SoftwareCatalog.Physical(r.Path):r.Id,StringComparer.OrdinalIgnoreCase)
            .Select(g=>g.OrderByDescending(r=>System.IO.Path.GetFileName(r.Path)==r.Name).First())
            .OrderBy(r=>r.Client).ThenBy(r=>r.Kind).ThenBy(r=>r.Name).ToList();
    }
    private string McpFile(string client)=>client=="codex"?Settings(client):client=="claude"?System.IO.Path.Combine(user,".claude.json"):System.IO.Path.Combine(ClientHome(client),"mcp.json");
    private string DisabledClaudeMcp=>System.IO.Path.Combine(Library,"disabled-mcp-claude.json");
    private IEnumerable<AiPlugin> McpRows(string client)
    {
        var file=McpFile(client);
        if(client=="codex")
        {
            var content=System.IO.File.Exists(file)?System.IO.File.ReadAllText(file):"";
            foreach(Match table in Tables.Matches(content))
            {
                var key=table.Groups["name"].Value;if(!key.StartsWith("mcp_servers."))continue;var name=key[12..].Trim('"','\'');if(name.Contains('.'))continue;
                var body=TableBody(content,"mcp_servers",name)??"";var command=Regex.Match(body,"(?m)^\\s*(?:command|url)\\s*=\\s*(.+)$").Groups[1].Value;
                yield return new(client+":mcp:"+name,client,name,"",Files.Redact(command),"MCP",TomlEnabled(file,"mcp_servers",name),"运行时连接状态需启动宿主验证",file);
            }
        }
        else
        {
            var servers=Read(file)["mcpServers"] as JsonObject??new();foreach(var pair in servers)
                yield return new(client+":mcp:"+pair.Key,client,pair.Key,"",Files.Redact(Text(pair.Value?["command"]??pair.Value?["url"])),"MCP",pair.Value?["disabled"]?.GetValue<bool>()!=true,"运行时连接状态需启动宿主验证",file);
            if(client=="claude")foreach(var pair in Read(DisabledClaudeMcp).Where(p=>servers[p.Key]==null))
                yield return new(client+":mcp:"+pair.Key,client,pair.Key,"",Files.Redact(Text(pair.Value?["command"]??pair.Value?["url"])),"MCP",false,"已由洋创AI环境停用；完整定义保存在备份库，可恢复启用",file);
        }
    }
    private string Save(string file,string content)
    {
        string? backup=null;if(System.IO.File.Exists(file)){backup=System.IO.Path.Combine(Library,"backups",DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff")+"-"+Guid.NewGuid().ToString("N")[..8],System.IO.Path.GetFileName(file));Directory.CreateDirectory(System.IO.Path.GetDirectoryName(backup)!);System.IO.File.Copy(file,backup);Json.Write(backup+".metadata.json",new{target=file});}
        Files.AtomicWrite(file,content);return backup??"首次创建，无旧配置";
    }
    public object Toggle(string id,bool enabled,bool apply)
    {
        var row=List().SingleOrDefault(r=>r.Id==id)??throw new ArgumentException("插件或 MCP 不存在，请刷新");
        if(row.Kind=="技能")throw new ArgumentException("独立技能通过目录加载，请在客户端中管理；不移动原技能目录");
        var key=id[(row.Client.Length+1)..];key=row.Kind=="MCP"?row.Name:key[..key.LastIndexOf(':')];var file=row.ConfigPath;string content;
        if(row.Client=="codex")content=UpdateTable(System.IO.File.Exists(file)?System.IO.File.ReadAllText(file):"",row.Kind=="MCP"?"mcp_servers":"plugins",key,null,enabled);
        else if(row.Kind=="MCP"&&row.Client=="claude")
        {
            // Claude Code has no global disabled flag for user MCPs. Preserve the complete
            // definition in this library while removing it from the active user registry.
            var root=Read(file);root["mcpServers"]??=new JsonObject();var active=root["mcpServers"]!.AsObject();var disabled=Read(DisabledClaudeMcp);var backups=new List<string>();
            if(enabled&&active[key]==null)
            {
                active[key]=disabled[key]?.DeepClone()??throw new IOException("未找到保存的 MCP 定义");disabled.Remove(key);
                if(apply){backups.Add(Save(file,root.ToJsonString(Json.Options)));backups.Add(Save(DisabledClaudeMcp,disabled.ToJsonString(Json.Options)));}
            }
            else if(!enabled&&active[key]!=null)
            {
                disabled[key]=active[key]!.DeepClone();active.Remove(key);
                if(apply){backups.Add(Save(DisabledClaudeMcp,disabled.ToJsonString(Json.Options)));backups.Add(Save(file,root.ToJsonString(Json.Options)));}
            }
            return new{id,enabled,file,applied=apply,backups,note="Claude 用户级 MCP 停用时保存完整定义，启用时恢复原定义"};
        }
        else
        {
            var root=Read(file);if(row.Kind=="MCP")root["mcpServers"]![key]!["disabled"]=!enabled;
            else{root["enabledPlugins"]??=new JsonObject();root["enabledPlugins"]![key]=enabled;}content=root.ToJsonString(Json.Options);
        }
        return new{id,enabled,file,applied=apply,backup=apply?Save(file,content):null};
    }
    public object Snapshot(string? client,bool apply)
    {
        var rows=List(client).Where(r=>r.Kind!="MCP"&&Directory.Exists(r.Path)).ToList();var target=System.IO.Path.Combine(Library,"snapshots",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..6]);
        if(!apply)return new{target,count=rows.Count,items=rows};
        var entries=new List<object>();foreach(var row in rows)
        {
            var dest=System.IO.Path.Combine(target,row.Client,row.Kind=="技能"?"skills":"plugins",Resource.Key(row.Path));Copy(row.Path,dest);entries.Add(new{row,destination=dest});
        }
        Json.Write(System.IO.Path.Combine(target,"index.json"),entries);return new{target,count=rows.Count,index=System.IO.Path.Combine(target,"index.json")};
    }
    private static void Copy(string source,string target)
    {
        Directory.CreateDirectory(target);foreach(var file in Directory.GetFiles(source))if(!Files.IsLink(file))System.IO.File.Copy(file,System.IO.Path.Combine(target,System.IO.Path.GetFileName(file)),false);
        foreach(var dir in Directory.GetDirectories(source))if(!Files.IsLink(dir)&&System.IO.Path.GetFileName(dir) is not (".git" or "node_modules" or ".venv" or "__pycache__"))Copy(dir,System.IO.Path.Combine(target,System.IO.Path.GetFileName(dir)));
    }
    public object Install(string source,string client,bool apply)
    {
        var home=ClientHome(client);source=System.IO.Path.GetFullPath(source);var mf=Manifest(source)??throw new ArgumentException("源目录没有插件清单");var m=Read(mf);var name=Text(m["name"]);var version=Text(m["version"]);if(string.IsNullOrWhiteSpace(version))version="0.0.0";
        if(!Regex.IsMatch(name,@"^[a-zA-Z0-9_-]+$")||!Regex.IsMatch(version,@"^[a-zA-Z0-9_.+-]+$"))throw new ArgumentException("插件名称或版本无法用作目录名称");
        var compatibility=Compatibility(source,m);if(client!="codex"&&!compatibility.StartsWith("可同步"))throw new InvalidOperationException(compatibility+"。完整原件可用 plugin.snapshot 保存，不能把复制当作连接成功。");
        var target=System.IO.Path.Combine(home,"plugins","cache","envmanager-local",name,version);var key=name+"@envmanager-local";
        if(!apply)return new{source,target,client,key,compatibility};
        if(Directory.Exists(target))
        {
            var existing=Manifest(target);if(existing==null||Text(Read(existing)["name"])!=name)throw new IOException("目标目录已有其他内容，保留："+target);
            // Versioned caches are immutable: don't silently overwrite an existing package.
            if(!TreeEqual(source,target))throw new IOException("同版本内容已变化；请提升源插件 version 后同步："+target);
        }
        else Copy(source,target);
        var portable=new JsonObject();foreach(var field in new[]{"name","displayName","interface","version","description","author","homepage","repository","license","keywords","skills","commands","agents","mcpServers"})if(m[field]!=null)portable[field]=m[field]!.DeepClone();
        var descriptor=client switch{"codex"=>".codex-plugin","workbuddy"=>".codebuddy-plugin",_=>".claude-plugin"};Json.Write(System.IO.Path.Combine(target,descriptor,"plugin.json"),portable);
        var settings=Settings(client);var backups=new List<string>();
        var market=System.IO.Path.Combine(paths.Root,"plugins","marketplaces","envmanager-local");
        var legacyMarket=System.IO.Path.Combine(Library,"marketplaces","envmanager-local");
        if(!Directory.Exists(market)&&Directory.Exists(legacyMarket))Copy(legacyMarket,market);
        var marketFile=System.IO.Path.Combine(market,".claude-plugin","marketplace.json");var catalog=Read(marketFile);catalog["name"]="envmanager-local";catalog["owner"]??=new JsonObject{["name"]=Product.EnglishName};if(Text(catalog["owner"]?["name"])=="EnvManager")catalog["owner"]!["name"]=Product.EnglishName;
        var listings=catalog["plugins"] as JsonArray??new();var nextListings=listings.Where(n=>Text(n?["name"])!=name).Select(n=>n?.DeepClone()).ToList();
        // A local source must remain inside its marketplace. It is an immutable copy of the original package.
        var marketSource=System.IO.Path.Combine(market,"plugins",name,version);if(!Directory.Exists(marketSource))Copy(source,marketSource);
        foreach(var folder in new[]{".codex-plugin",".codebuddy-plugin",".claude-plugin"})if(!System.IO.File.Exists(System.IO.Path.Combine(marketSource,folder,"plugin.json")))Json.Write(System.IO.Path.Combine(marketSource,folder,"plugin.json"),portable);
        nextListings.Add(new JsonObject{["name"]=name,["source"]="./plugins/"+name+"/"+version,["version"]=version,["description"]=Text(m["description"])});catalog["plugins"]=new JsonArray(nextListings.ToArray());Json.Write(marketFile,catalog);Json.Write(System.IO.Path.Combine(market,".codebuddy-plugin","marketplace.json"),catalog);Json.Write(System.IO.Path.Combine(market,".codex-plugin","marketplace.json"),catalog);
        if(client=="codex")
        {
            var content=System.IO.File.Exists(settings)?System.IO.File.ReadAllText(settings):"";content=UpdateTable(content,"marketplaces","envmanager-local","source_type = \"local\"\nsource = "+System.Text.Json.JsonSerializer.Serialize(market));backups.Add(Save(settings,UpdateTable(content,"plugins",key,null,true)));
        }
        else
        {
            var registryFile=System.IO.Path.Combine(home,"plugins","installed_plugins.json");var registry=Read(registryFile);registry["version"]??=2;registry["plugins"]??=new JsonObject();var plugins=registry["plugins"]!.AsObject();var entries=plugins[key] as JsonArray??new();var keep=entries.Where(e=>Text(e?["scope"])!="user").Select(e=>e?.DeepClone()).ToList();keep.Add(new JsonObject{["scope"]="user",["installPath"]=target,["version"]=version,["installedAt"]=DateTimeOffset.UtcNow,["lastUpdated"]=DateTimeOffset.UtcNow});plugins[key]=new JsonArray(keep.ToArray());backups.Add(Save(registryFile,registry.ToJsonString(Json.Options)));
            var root=Read(settings);root["enabledPlugins"]??=new JsonObject();root["enabledPlugins"]![key]=true;root["extraKnownMarketplaces"]??=new JsonObject();root["extraKnownMarketplaces"]!["envmanager-local"]=new JsonObject{["source"]=new JsonObject{["source"]="directory",["path"]=market}};backups.Add(Save(settings,root.ToJsonString(Json.Options)));
            var knownFile=System.IO.Path.Combine(home,"plugins","known_marketplaces.json");var known=Read(knownFile);known["envmanager-local"]=new JsonObject{["source"]=new JsonObject{["source"]="directory",["path"]=market},["installLocation"]=market,["lastUpdated"]=DateTimeOffset.UtcNow,["autoUpdate"]=false};backups.Add(Save(knownFile,known.ToJsonString(Json.Options)));
        }
        return new{target,key,client,backups,note="已登记本地插件；客户端刷新或重启后加载，外部服务连接另行验证"};
    }
    private static bool TreeEqual(string source,string target)
    {
        foreach(var file in Files.WalkFiles(source))
        {
            var rel=System.IO.Path.GetRelativePath(source,file);var other=System.IO.Path.Combine(target,rel);if(!System.IO.File.Exists(other))return false;
            if(System.IO.Path.GetFileName(file)=="plugin.json"&&new[]{".codex-plugin",".codebuddy-plugin",".claude-plugin"}.Contains(System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(file))))
            {
                var left=Read(file);var right=Read(other);foreach(var field in new[]{"name","version","description","skills","commands","agents","mcpServers"})if(!JsonNode.DeepEquals(left[field],right[field]))return false;continue;
            }
            if(!System.IO.File.ReadAllBytes(file).SequenceEqual(System.IO.File.ReadAllBytes(other)))return false;
        }
        return true;
    }
    public object Rename(string id,string source,bool apply)
    {
        var row=List().SingleOrDefault(x=>x.Id==id&&x.Kind=="插件")??throw new ArgumentException("请选择需要改名的已安装插件");
        var manifest=Manifest(source)??throw new ArgumentException("新插件目录缺少清单");var name=Text(Read(manifest)["name"]);
        var oldKey=id[(row.Client.Length+1)..id.LastIndexOf(':')];var newKey=name+"@envmanager-local";
        if(oldKey==newKey)throw new ArgumentException("插件名称未改变");
        if(!apply)return new{oldKey,newKey,install=Install(source,row.Client,false),enabled=row.Enabled};
        var result=Install(source,row.Client,true);var settings=Settings(row.Client);
        if(row.Client=="codex")
        {
            var content=System.IO.File.ReadAllText(settings);var tables=Tables.Matches(content);
            for(var i=0;i<tables.Count;i++)if(MatchesTable(tables[i].Groups["name"].Value,"plugins",oldKey)){var end=i+1<tables.Count?tables[i+1].Index:content.Length;content=content[..tables[i].Index]+content[end..];break;}
            Save(settings,UpdateTable(content,"plugins",newKey,null,row.Enabled));
        }
        else
        {
            var file=System.IO.Path.Combine(ClientHome(row.Client),"plugins","installed_plugins.json");var registry=Read(file);var plugins=registry["plugins"]!.AsObject();
            var retained=(plugins[oldKey] as JsonArray??new()).Where(e=>Text(e?["scope"])!="user").Select(e=>e?.DeepClone()).ToArray();if(retained.Length==0)plugins.Remove(oldKey);else plugins[oldKey]=new JsonArray(retained);
            Save(file,registry.ToJsonString(Json.Options));var config=Read(settings);config["enabledPlugins"]??=new JsonObject();config["enabledPlugins"]!.AsObject().Remove(oldKey);config["enabledPlugins"]![newKey]=row.Enabled;Save(settings,config.ToJsonString(Json.Options));
        }
        foreach(var market in new[]{System.IO.Path.Combine(paths.Root,"plugins","marketplaces","envmanager-local"),System.IO.Path.Combine(Library,"marketplaces","envmanager-local")})
        foreach(var descriptor in new[]{".codex-plugin",".codebuddy-plugin",".claude-plugin"})
        {
            var file=System.IO.Path.Combine(market,descriptor,"marketplace.json");if(!System.IO.File.Exists(file))continue;var catalog=Read(file);if(catalog["plugins"] is not JsonArray listings)continue;
            catalog["plugins"]=new JsonArray(listings.Where(x=>Text(x?["name"])!=row.Name).Select(x=>x?.DeepClone()).ToArray());Save(file,catalog.ToJsonString(Json.Options));
        }
        var aliasFile=System.IO.Path.Combine(Library,"renamed-plugins.json");var aliases=Read(aliasFile);aliases[row.Client+":"+oldKey]=newKey;Json.Write(aliasFile,aliases);
        return new{oldKey,newKey,enabled=row.Enabled,installed=result,note="新名称已登记；旧包保留为备份，不再作为活动插件展示。刷新或重启宿主后生效。"};
    }
    public object ImportMcp(string file,string client,bool apply)
    {
        ClientHome(client);var incoming=Read(file)["mcpServers"] as JsonObject??throw new ArgumentException("文件必须包含 mcpServers 对象");var dest=McpFile(client);var content=System.IO.File.Exists(dest)?System.IO.File.ReadAllText(dest):"";
        foreach(var pair in incoming)
        {
            if(pair.Value is not JsonObject server)throw new ArgumentException("MCP 条目必须是对象");
            var command=Text(server["command"]);var url=Text(server["url"]);if(command.Length==0&&url.Length==0)throw new ArgumentException("MCP 缺少 command 或 url："+pair.Key);
            if(command.Length>0&&System.IO.Path.IsPathRooted(command)&&!System.IO.File.Exists(command))throw new IOException("MCP 可执行文件不存在："+command);
            if(client=="claude"&&server["disabled"]?.GetValue<bool>()==true)throw new ArgumentException("Claude 用户级 MCP 不支持 disabled 字段；请先导入后通过停用功能保存定义");
            if(client=="codex")
            {
                var existing=TableBody(content,"mcp_servers",pair.Key);if(existing!=null)throw new IOException("MCP 已存在，保留配置；先在客户端编辑或改用新名称："+pair.Key);
                var lines=new List<string>();foreach(var field in new[]{"command","args","url","env","headers","bearer_token_env_var","startup_timeout_sec","tool_timeout_sec"})if(server[field]!=null){var targetField=field=="headers"?"http_headers":field;lines.Add(targetField+" = "+TomlValue(server[field]!));}
                lines.Add("enabled = "+(server["disabled"]?.GetValue<bool>()==true?"false":"true"));content=UpdateTable(content,"mcp_servers",pair.Key,string.Join("\n",lines));
            }
        }
        if(client!="codex")
        {
            var root=Read(dest);root["mcpServers"]??=new JsonObject();var servers=root["mcpServers"]!.AsObject();foreach(var pair in incoming){if(servers[pair.Key]!=null&&!JsonNode.DeepEquals(servers[pair.Key],pair.Value))throw new IOException("同名 MCP 配置不同，保留已有配置："+pair.Key);servers[pair.Key]=pair.Value!.DeepClone();}content=root.ToJsonString(Json.Options);
        }
        return new{client,file=dest,servers=incoming.Select(p=>p.Key).ToArray(),applied=apply,backup=apply?Save(dest,content):null};
    }
    private static string TomlValue(JsonNode value)=>value is JsonObject obj?"{ "+string.Join(", ",obj.Select(p=>System.Text.Json.JsonSerializer.Serialize(p.Key)+" = "+TomlValue(p.Value!)))+" }":value is JsonArray arr?"["+string.Join(", ",arr.Select(v=>TomlValue(v!)))+"]":value.ToJsonString();
    public object Restore(string file,bool apply)
    {
        file=System.IO.Path.GetFullPath(file);if(!Files.Within(file,System.IO.Path.Combine(Library,"backups")))throw new ArgumentException("请选择本管理器 backups 目录中的备份文件");
        var target=Text(Read(file+".metadata.json")["target"]);var allowed=new[]{"codex","workbuddy","claude"}.SelectMany(c=>new[]{Settings(c),McpFile(c),System.IO.Path.Combine(ClientHome(c),"plugins","installed_plugins.json"),System.IO.Path.Combine(ClientHome(c),"plugins","known_marketplaces.json")}).Append(DisabledClaudeMcp);if(!allowed.Contains(target,StringComparer.OrdinalIgnoreCase))throw new IOException("备份目标不是受管理的客户端配置");
        return new{target,applied=apply,backup=apply?Save(target,System.IO.File.ReadAllText(file)):null};
    }
    public object Execute(Request q)=>q.Action switch
    {
        "plugin.list"=>List(q.Provider),"plugin.snapshot"=>Snapshot(q.Provider,q.Apply),
        "plugin.rename"=>Rename(q.Id??throw new ArgumentException("需要 --id"),q.File??throw new ArgumentException("需要 --file 新插件目录"),q.Apply),
        "plugin.enable"=>Toggle(q.Id??throw new ArgumentException("需要 --id"),true,q.Apply),"plugin.disable"=>Toggle(q.Id??throw new ArgumentException("需要 --id"),false,q.Apply),
        "plugin.install"=>Install(q.File??throw new ArgumentException("需要 --file 源插件目录"),q.Provider??throw new ArgumentException("需要 --provider 客户端"),q.Apply),
        "plugin.restore"=>Restore(q.File??throw new ArgumentException("需要 --file 备份文件"),q.Apply),
        "mcp.import"=>ImportMcp(q.File??throw new ArgumentException("需要 --file MCP JSON"),q.Provider??throw new ArgumentException("需要 --provider 客户端"),q.Apply),
        _=>throw new ArgumentException("未知插件操作")
    };
}

