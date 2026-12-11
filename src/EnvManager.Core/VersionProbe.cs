using System.Diagnostics;

namespace EnvManager.Core;

internal sealed class FileVersionCache(Func<string,string> readVersion)
{
    private readonly object gate=new();
    private readonly Dictionary<string,Entry> entries=new(StringComparer.OrdinalIgnoreCase);
    private sealed record Entry(long Length,DateTime Modified,DateTime Created,long Checked,string Version);

    public string Read(string path)
    {
        try
        {
            path=Path.GetFullPath(path);
            var file=new FileInfo(path);
            lock(gate)
            {
                if(!file.Exists){entries.Remove(path);return "";}
                if(entries.TryGetValue(path,out var entry)&&entry.Length==file.Length&&entry.Modified==file.LastWriteTimeUtc&&entry.Created==file.CreationTimeUtc&&Environment.TickCount64-entry.Checked<30000)
                    return entry.Version;
                var version=readVersion(path);
                if(entries.Count>=1024)entries.Clear();
                entries[path]=new(file.Length,file.LastWriteTimeUtc,file.CreationTimeUtc,Environment.TickCount64,version);
                return version;
            }
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception){return "";}
    }
}

internal static class VersionProbe
{
    internal sealed record Result(string Version,string? Error=null);

    internal static async Task<Result[]> Query(IReadOnlyList<CommandSpec> commands,
        Func<CommandSpec,CancellationToken,Task<CommandResult>> run,CancellationToken ct)
    {
        var results=new Result[commands.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0,commands.Count),new ParallelOptions{MaxDegreeOfParallelism=4,CancellationToken=ct},async(index,token)=>
        {
            var command=commands[index];
            try
            {
                var result=await run(command,token);
                var version=result.ExitCode==0?System.Text.RegularExpressions.Regex.Match(result.Output+" "+result.Error,@"\d+\.\d+(?:\.\d+)?(?:[.\-][A-Za-z0-9]+)*").Value:"";
                results[index]=new(version.Length>0?version:Scanner.Version(command.File),result.ExitCode!=0?"无法读取工具版本："+command.File:null);
            }
            catch(Exception ex) when(ex is IOException or System.ComponentModel.Win32Exception or OperationCanceledException)
            {
                token.ThrowIfCancellationRequested();
                results[index]=new(Scanner.Version(command.File),"无法读取工具版本："+command.File);
            }
        });
        return results;
    }
}
