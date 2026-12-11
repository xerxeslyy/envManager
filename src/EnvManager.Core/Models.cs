using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EnvManager.Core;

public static class Json
{
    public static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters = { new JsonStringEnumConverter() } };
    public static string Of(object? value) => JsonSerializer.Serialize(value, Options);
    public static T Read<T>(string value) => JsonSerializer.Deserialize<T>(value, Options)!;
    public static void Write(string path, object value) => Files.AtomicWrite(path, Of(value));
}
public sealed record Resource
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Kind { get; init; } = "";
    public string Provider { get; init; } = "external";
    public string Version { get; init; } = "";
    public string Path { get; init; } = "";
    public string Executable { get; init; } = "";
    public string Platform { get; init; } = "windows";
    public string Status { get; init; } = "ready";
    public string Reason { get; init; } = "";
    public bool Protected { get; init; }
    public bool Managed { get; init; }
    public long Bytes { get; init; }
    public DateTimeOffset Discovered { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastUsed { get; init; } = DateTimeOffset.UtcNow;
    public Dictionary<string,string> Packages { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public string[] DependsOn {get;init;}=[];
    public string Category {get;init;}="";
    public string Website {get;init;}="";
    public string Installation {get;init;}="";
    [JsonIgnore] public string KindLabel => Kind switch {"runtime"=>"语言版本","venv"=>"Python 环境","conda"=>"Conda 环境","cache"=>"共享缓存","model-cache"=>"模型缓存","application"=>"应用运行时","system"=>"系统工具","tool"=>"开发工具","node_modules"=>"Node 依赖","project"=>"项目","migration"=>"迁移",_=>Kind};
    [JsonIgnore] public string StatusLabel => Status switch {"ready"=>"可用","broken"=>"失效","missing"=>"路径缺失","container-unverified"=>"容器内待验证","planned"=>"待迁移","copying"=>"复制中","staged"=>"待切换","switched"=>"待验证","verified"=>"已验证","committed"=>"已清理","failed"=>"未完成","rolled-back"=>"已恢复",_=>Status};
    [JsonIgnore] public string SizeLabel => Bytes>0?$"{Bytes/1073741824.0:F2} GB":"未统计";
    public static string Key(string path) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(System.IO.Path.GetFullPath(path).TrimEnd('\\').ToLowerInvariant())))[..16].ToLowerInvariant();
}
public sealed record Binding(string Project, Dictionary<string,string> Resources, DateTimeOffset Updated);
public sealed record Operation(string Id, string Action, string State, DateTimeOffset Started, DateTimeOffset? Finished, string Detail);
public sealed record Migration
{
    public string Id { get; init; } = "";
    public string ResourceId { get; init; } = "";
    public string Source { get; init; } = "";
    public string Target { get; init; } = "";
    public string Backup { get; init; } = "";
    public string State { get; init; } = "planned";
    public string Validation { get; init; } = "";
    public long Bytes { get; init; }
    public long? FreedBytes { get; init; }
    public Resource? OriginalResource { get; init; }
    public Resource? AdoptedResource { get; init; }
    public DateTimeOffset Updated { get; init; } = DateTimeOffset.UtcNow;
}
public sealed record CommandSpec(string File, string[] Args, string? WorkingDirectory = null, Dictionary<string,string>? Environment = null);
public sealed record CommandResult(int ExitCode, string Output, string Error);
public sealed record Result(bool Ok, string Message, object? Data = null);

public sealed class Paths
{
    public static string DefaultHome
    {
        get
        {
            if(Environment.GetEnvironmentVariable("ENVMANAGER_HOME") is {Length:>0} configured)return System.IO.Path.GetFullPath(configured);
            var directory=new DirectoryInfo(AppContext.BaseDirectory);
            for(var current=directory;current!=null;current=current.Parent)
                if(File.Exists(System.IO.Path.Combine(current.FullName,"EnvManager.slnx"))||
                    (Directory.Exists(System.IO.Path.Combine(current.FullName,"app","cli"))&&Directory.Exists(System.IO.Path.Combine(current.FullName,"app","desktop"))))return current.FullName;
            return directory.FullName;
        }
    }
    public string Root { get; }
    public string Home { get; }
    public string Registry => System.IO.Path.Combine(Home, "data", "registry");
    public string Bin => System.IO.Path.Combine(Root, "bin");
    public string Reports => System.IO.Path.Combine(Home, "reports");
    public string Cli => System.IO.Path.Combine(Home, "app", "cli", "envctl.exe");
    public Paths(string? root = null)
    {
        var configuredRoot=Environment.GetEnvironmentVariable("ENVMANAGER_ROOT") ??
            (DefaultHome.Equals(@"E:\WorkAI10\envManager",StringComparison.OrdinalIgnoreCase)?@"F:\admin\env":System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"YueYangEnv","shared"));
        Root = System.IO.Path.GetFullPath(root ?? configuredRoot);
        // An explicit alternative resource root is an isolated instance (including tests).
        Home = root!=null&&!Root.TrimEnd('\\').Equals(System.IO.Path.GetFullPath(configuredRoot).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase)
            ? System.IO.Path.Combine(Root,"manager")
            : DefaultHome;
        foreach(var d in new[]{"bin","tools","runtimes","environments","cache","models","app-runtimes"}) Directory.CreateDirectory(System.IO.Path.Combine(Root,d));
        Directory.CreateDirectory(Registry);Directory.CreateDirectory(Reports);
    }
    public Dictionary<string,string> EnvironmentVariables()
    {
        var variables=new Dictionary<string,string>
        {
        ["ENVMANAGER_ROOT"] = Root,
        ["ENVMANAGER_HOME"] = Home,
        ["MISE_DATA_DIR"] = System.IO.Path.Combine(Root,"mise"),
        ["MISE_CACHE_DIR"] = System.IO.Path.Combine(Root,"cache","mise"),
        ["MISE_AUTO_INSTALL"] = "false",
        ["UV_CACHE_DIR"] = System.IO.Path.Combine(Root,"cache","uv"),
        ["UV_PYTHON_INSTALL_DIR"] = System.IO.Path.Combine(Root,"runtimes","uv-python"),
        ["UV_PYTHON_DOWNLOADS"] = "never",
        ["UV_TOOL_DIR"] = System.IO.Path.Combine(Root,"tools","uv"),
        ["PIP_CACHE_DIR"] = System.IO.Path.Combine(Root,"cache","pip"),
        ["NPM_CONFIG_CACHE"] = System.IO.Path.Combine(Root,"cache","npm"),
        ["PNPM_HOME"] = System.IO.Path.Combine(Root,"tools","pnpm"),
        ["MAMBA_ROOT_PREFIX"] = System.IO.Path.Combine(Root,"environments","conda"),
        ["NUGET_PACKAGES"] = System.IO.Path.Combine(Root,"cache","nuget"),
        ["CARGO_HOME"] = System.IO.Path.Combine(Root,"cache","cargo"),
        ["RUSTUP_HOME"] = System.IO.Path.Combine(Root,"runtimes","rustup"),
        ["GOPATH"] = System.IO.Path.Combine(Root,"cache","go"),
        ["GOTOOLCHAIN"] = "local",
        ["GOCACHE"] = System.IO.Path.Combine(Root,"cache","go-build"),
        ["GRADLE_USER_HOME"] = System.IO.Path.Combine(Root,"cache","gradle"),
        ["HF_HOME"] = System.IO.Path.Combine(Root,"models","huggingface"),
        ["TORCH_HOME"] = System.IO.Path.Combine(Root,"models","torch"),
        ["MODELSCOPE_CACHE"] = System.IO.Path.Combine(Root,"models","modelscope"),
        ["PLAYWRIGHT_BROWSERS_PATH"] = System.IO.Path.Combine(Root,"cache","playwright")
        };
        // A failed/staged move must not redirect tools to an unverified cache copy.
        var catalog=System.IO.Path.Combine(Registry,"catalog.json");
        if(File.Exists(catalog))try
        {
            using var document=JsonDocument.Parse(File.ReadAllText(catalog));
            var keys=new Dictionary<string,string>{{"uv","UV_CACHE_DIR"},{"pip","PIP_CACHE_DIR"},{"npm","NPM_CONFIG_CACHE"},{"nuget","NUGET_PACKAGES"},{"cargo","CARGO_HOME"},{"rustup","RUSTUP_HOME"},{"gradle","GRADLE_USER_HOME"},{"huggingface","HF_HOME"},{"torch","TORCH_HOME"},{"modelscope","MODELSCOPE_CACHE"},{"playwright","PLAYWRIGHT_BROWSERS_PATH"}};
            foreach(var item in document.RootElement.GetProperty("resources").EnumerateArray())
                if(item.GetProperty("kind").GetString() is "cache" or "model-cache"&&keys.TryGetValue(item.GetProperty("name").GetString()??"",out var key))
                {
                    var path=item.GetProperty("path").GetString();if(path!=null&&Directory.Exists(path))variables[key]=Files.PhysicalPath(path);
                }
        }
        catch(Exception ex) when(ex is IOException or JsonException) { }
        return variables;
    }
}
