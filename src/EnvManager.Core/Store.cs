using Microsoft.Data.Sqlite;

namespace EnvManager.Core;
public sealed class Store
{
    static Store() => SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
    public Paths Paths { get; }
    private string ConnectionString => new SqliteConnectionStringBuilder { DataSource=Path.Combine(Paths.Registry,"environments.db"), DefaultTimeout=30 }.ToString();
    public Store(Paths paths)
    {
        Paths=paths;
        using var c=Open(); using var cmd=c.CreateCommand();
        cmd.CommandText="PRAGMA journal_mode=WAL; CREATE TABLE IF NOT EXISTS records(kind TEXT NOT NULL,id TEXT NOT NULL,json TEXT NOT NULL,PRIMARY KEY(kind,id)); CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY,value INTEGER); INSERT OR IGNORE INTO meta VALUES('revision',0);";
        cmd.ExecuteNonQuery();
    }
    private SqliteConnection Open()
    {
        var c=new SqliteConnection(ConnectionString);
        c.Open();
        c.CreateCollation("ENVMANAGER_PATH", (a,b)=>StringComparer.OrdinalIgnoreCase.Compare(a,b));
        return c;
    }
    public List<T> All<T>(string kind)
    {
        using var c=Open();using var cmd=c.CreateCommand();cmd.CommandText="SELECT json FROM records WHERE kind=$k";cmd.Parameters.AddWithValue("$k",kind);
        using var r=cmd.ExecuteReader();var list=new List<T>();while(r.Read())list.Add(Json.Read<T>(r.GetString(0)));return list;
    }
    public T? Get<T>(string kind,string id)
    {
        if(typeof(T)!=typeof(Resource)&&typeof(T)!=typeof(Binding)&&typeof(T)!=typeof(Migration)&&typeof(T)!=typeof(Operation))return default;
        using var c=Open();using var cmd=c.CreateCommand();
        // Preserve .NET's Unicode path comparison without deserializing every binding.
        cmd.CommandText=typeof(T)==typeof(Binding)
            ? "SELECT json FROM records WHERE kind=$k AND id=$id COLLATE ENVMANAGER_PATH LIMIT 1"
            : "SELECT json FROM records WHERE kind=$k AND id=$id LIMIT 1";
        cmd.Parameters.AddWithValue("$k",kind);cmd.Parameters.AddWithValue("$id",id);
        return cmd.ExecuteScalar() is string json?Json.Read<T>(json):default;
    }
    public void Put(string kind,string id,object value)
    {
        using var c=Open();using var tx=c.BeginTransaction();using var cmd=c.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="INSERT INTO records VALUES($k,$id,$j) ON CONFLICT(kind,id) DO UPDATE SET json=excluded.json; UPDATE meta SET value=value+1 WHERE key='revision';";
        cmd.Parameters.AddWithValue("$k",kind);cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$j",Json.Of(value));cmd.ExecuteNonQuery();tx.Commit();
    }
    public void Remove(string kind,string id)
    {
        using var c=Open();using var cmd=c.CreateCommand();cmd.CommandText="DELETE FROM records WHERE kind=$k AND id=$id; UPDATE meta SET value=value+1 WHERE key='revision';";cmd.Parameters.AddWithValue("$k",kind);cmd.Parameters.AddWithValue("$id",id);cmd.ExecuteNonQuery();
    }
    public long Revision { get { using var c=Open();using var cmd=c.CreateCommand();cmd.CommandText="SELECT value FROM meta WHERE key='revision'";return (long)cmd.ExecuteScalar()!; } }
    public void Publish()
    {
        var resources=All<Resource>("resource");
        Json.Write(Path.Combine(Paths.Registry,"catalog.json"),new { revision=Revision, updated=DateTimeOffset.UtcNow,root=Paths.Root,managerHome=Paths.Home,cli=Paths.Cli,resources,projects=All<Binding>("binding") });
        Files.AtomicWrite(Path.Combine(Paths.Registry,"environment-catalog.md"),"# 本机共享开发环境\n\n生成时间："+DateTimeOffset.Now+"；修订："+Revision+"\n\n每次操作先运行 envctl list --json 刷新真实状态。\n\n|类型|名称|版本|状态|路径|\n|---|---|---|---|---|\n"+string.Join("\n",resources.Select(r=>$"|{r.Kind}|{r.Name}|{r.Version}|{r.Status}|`{r.Path.Replace("|","\\|")}`|")));
    }
    public async Task<FileStream> Lock(CancellationToken ct=default,string? scope=null)
    {
        var end=DateTime.UtcNow.AddMinutes(30);
        var scopeKey=scope==null?"":Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(scope.ToLowerInvariant())))[..16];
        var lockName=scope==null?"operation.lock":"operation-"+scopeKey+".lock";
        while(true) { ct.ThrowIfCancellationRequested();try{return new FileStream(Path.Combine(Paths.Registry,lockName),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}catch(IOException){if(DateTime.UtcNow>end)throw;await Task.Delay(300,ct);} }
    }
}
