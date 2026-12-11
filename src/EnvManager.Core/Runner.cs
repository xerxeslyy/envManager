using System.Diagnostics;
using System.Text;

namespace EnvManager.Core;
public sealed class Runner(Paths paths)
{
    public event Action<string>? Output;
    public void Report(string message)=>Output?.Invoke(Files.Redact(message));
    public async Task<CommandResult> Run(CommandSpec command, CancellationToken ct=default, int timeoutSeconds=1800,bool redactResult=true,bool reportOutput=true)
    {
        var spec=command;
        if(command.File.EndsWith(".cmd",StringComparison.OrdinalIgnoreCase)||command.File.EndsWith(".ps1",StringComparison.OrdinalIgnoreCase))
            spec=new CommandSpec("powershell.exe",["-NoProfile","-ExecutionPolicy","Bypass","-Command","[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); $ErrorActionPreference='Stop'; & "+Files.Ps(command.File)+" "+string.Join(" ",command.Args.Select(Files.Ps))+"; exit $LASTEXITCODE"],command.WorkingDirectory,command.Environment);
        var si=new ProcessStartInfo(spec.File){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,WorkingDirectory=spec.WorkingDirectory??paths.Root};
        foreach(var arg in spec.Args)si.ArgumentList.Add(arg);
        foreach(var pair in paths.EnvironmentVariables()) si.Environment[pair.Key]=pair.Value;
        if(spec.Environment!=null)foreach(var pair in spec.Environment)si.Environment[pair.Key]=pair.Value;
        using var p=new Process {StartInfo=si};
        p.Start();
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        var stdout=new StringBuilder();var stderr=new StringBuilder();
        async Task Read(StreamReader reader,StringBuilder buffer){while(await reader.ReadLineAsync() is {} line){buffer.AppendLine(line);if(reportOutput)Output?.Invoke(Files.Redact(line));}}
        var a=Read(p.StandardOutput,stdout);var b=Read(p.StandardError,stderr);
        try{await p.WaitForExitAsync(timeout.Token);await Task.WhenAll(a,b);}
        catch(OperationCanceledException){try{p.Kill(true);}catch{}await Task.WhenAll(a,b);throw new OperationCanceledException("操作已取消或超时；子进程已结束，请刷新检查实际状态。",timeout.Token);}
        return new(p.ExitCode,redactResult?Files.Redact(stdout.ToString()):stdout.ToString(),Files.Redact(stderr.ToString()));
    }
    public static string? Find(string name)
    {
        foreach(var dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(';'))
            foreach(var ext in new[]{".exe", ".cmd", ""}) {var p=Path.Combine(dir.Trim('"'),name+ext);if(File.Exists(p))return p;}
        return null;
    }
}
