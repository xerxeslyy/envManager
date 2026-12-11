// SPDX-License-Identifier: AGPL-3.0-only
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EnvManager.Core;

internal sealed class Voiceover(Store store, Runner runner)
{
    private const string Node = "IndexTTS25Local";
    private const string OutputPrefix = "audio/IndexTTS25/EnvManager";
    private const string Audio = "voiceover.wav";
    private const string Timing = "page_timing.csv";
    private static readonly Regex PageLabel = new(@"^P\d{2,4}[\s\u001f:：]*");

    private sealed record Profile(string Project, string Reference, int Port,
        double DurationFactor, int Seed, double PauseSeconds, string? DefaultTone, ToneSettings? Sunny,
        Dictionary<string, VoiceDefaults>? Voices);
    private sealed record VoiceDefaults(string Tone, double Tempo);
    private sealed record ToneSettings(double DurationFactor, double HappyWeight);

    public async Task<object> Execute(Request request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.File) || string.IsNullOrWhiteSpace(request.Target))
            throw new ArgumentException("请使用 --file 指定配音稿，使用 --target 指定新输出目录。");

        var profilePath = Path.Combine(store.Paths.Home, "data", "voiceover.json");
        var profile = Json.Read<Profile>(File.ReadAllText(profilePath));
        var project = Path.GetFullPath(profile.Project);
        var text = await File.ReadAllTextAsync(request.File, new UTF8Encoding(false, true), ct);
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("配音稿为空。");
        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.Target));
        if (Path.Exists(target)) throw new IOException($"输出路径已存在，请指定新目录：{target}");
        var language = request.Language?.ToUpperInvariant() ?? "ZH";
        if (language is not ("ZH" or "EN" or "JA" or "ES" or "AR"))
            throw new ArgumentException("--language 支持 ZH、EN、JA、ES、AR。");
        var reference = request.Reference is null ? null : Path.GetFullPath(request.Reference);
        if (reference is not null && !File.Exists(reference))
            throw new FileNotFoundException($"找不到参考音频：{reference}");
        var selectedReference = reference ?? Path.Combine(project, "input", profile.Reference);
        var voice = profile.Voices?.FirstOrDefault(entry =>
            Path.GetFullPath(entry.Key, project).Equals(selectedReference, StringComparison.OrdinalIgnoreCase)).Value;
        var tone = (request.Tone ?? voice?.Tone ?? profile.DefaultTone ?? "original").ToLowerInvariant();
        var tempo = request.Tone is null ? voice?.Tempo ?? 1 : 1;
        if (!double.IsFinite(tempo) || tempo is < 0.5 or > 2)
            throw new InvalidDataException("配音音色的速度倍率须在 0.5 到 2 之间。");
        var toneSettings = tone switch
        {
            "original" => new ToneSettings(profile.DurationFactor, 0),
            "sunny" => profile.Sunny ?? throw new InvalidDataException("本机配音配置缺少阳光微调参数。"),
            _ => throw new ArgumentException("--tone 支持 sunny、original。")
        };
        if (toneSettings.HappyWeight is < 0 or > 0.8)
            throw new InvalidDataException("配音配置中的愉悦强度须在 0 到 0.8 之间。");
        var promptText = tempo != 1 ? MarkSetting(text, "tempo", tempo)
            : toneSettings.HappyWeight > 0 ? MarkSetting(text, "happy", toneSettings.HappyWeight) : text;
        if (!request.Apply)
            return new { applied = false, backend = Node, project, language, tone, toneSettings.DurationFactor, toneSettings.HappyWeight, tempo,
                reference = selectedReference,
                audio = Path.Combine(target, Audio), pages = Path.Combine(target, "pages"), timing = Path.Combine(target, Timing) };

        using var client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{profile.Port}/"),
            Timeout = TimeSpan.FromSeconds(15)
        };
        var stats = await EnsureServer(client, project, profile.Port, ct);
        var argv = stats.GetProperty("system").GetProperty("argv").EnumerateArray().Select(arg => arg.GetString()!).ToArray();
        if (argv.Length == 0 || !Path.GetFullPath(argv[0], project).Equals(Path.Combine(project, "main.py"), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"端口 {profile.Port} 的 ComfyUI 进程与登记的项目不符：{project}");
        var nodes = await client.GetFromJsonAsync<JsonElement>($"object_info/{Node}", ct);
        if (!nodes.TryGetProperty(Node, out _)) throw new InvalidOperationException($"ComfyUI 未加载 {Node} 节点。");

        var baseDirectory = Path.GetFullPath(Argument(argv, "--base-directory") ?? project, project);
        var outputDirectory = Path.GetFullPath(Argument(argv, "--output-directory") ?? Path.Combine(baseDirectory, "output"), project);
        var inputDirectory = Path.GetFullPath(Argument(argv, "--input-directory") ?? Path.Combine(baseDirectory, "input"), project);
        var tempDirectory = Path.Combine(Path.GetFullPath(Argument(argv, "--temp-directory") ?? baseDirectory, project), "temp");
        if (reference is null && !File.Exists(Path.Combine(inputDirectory, profile.Reference)))
            throw new FileNotFoundException($"找不到默认参考音频：{Path.Combine(inputDirectory, profile.Reference)}");

        var jobId = Guid.NewGuid().ToString("D");
        var jobEndpoint = $"api/jobs/{jobId}";
        var jobRoot = Path.Combine(outputDirectory, OutputPrefix, jobId);
        var audioInput = profile.Reference;
        string? stagedReference = null;
        var finished = true;
        try
        {
            if (reference is not null)
            {
                var stagedName = $"envmanager-voiceover-{jobId}{Path.GetExtension(reference)}";
                Directory.CreateDirectory(tempDirectory);
                stagedReference = Path.Combine(tempDirectory, stagedName);
                File.Copy(reference, stagedReference);
                audioInput = stagedName + " [temp]";
            }

            // QQ 3562706425。
            var prompt = new Dictionary<string, object>
            {
                ["1"] = new { class_type = "LoadAudio", inputs = new { audio = audioInput } },
                ["2"] = new { class_type = Node, inputs = new
                {
                    reference = new object[] { "1", 0 }, text = promptText, language,
                    duration_factor = toneSettings.DurationFactor, seed = profile.Seed, pause_seconds = profile.PauseSeconds,
                    filename_prefix = $"{OutputPrefix}/{jobId}/voiceover", export_pages = true
                } }
            };
            finished = false;
            using var response = await client.PostAsJsonAsync("prompt", new { prompt_id = jobId, prompt }, ct);
            if (!response.IsSuccessStatusCode)
            {
                finished = true;
                if (response.StatusCode != HttpStatusCode.BadRequest) response.EnsureSuccessStatusCode();
                var error = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
                var reason = error.GetProperty("error").GetProperty("message").GetString();
                throw new InvalidOperationException($"ComfyUI 拒绝配音任务（{(int)response.StatusCode}）：{reason}");
            }
            runner.Report($"ComfyUI 已接收配音任务 {jobId}。");
            while (true)
            {
                var job = await client.GetFromJsonAsync<JsonElement>(jobEndpoint, ct);
                var status = job.GetProperty("status").GetString();
                if (status is "pending" or "in_progress")
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), ct);
                    continue;
                }
                finished = true;
                if (status == "completed") return Publish(jobRoot, target, jobId, tone, ct);
                var detail = job.TryGetProperty("execution_error", out var failure)
                    ? failure.GetProperty("exception_message").GetString() : status;
                throw new InvalidOperationException($"ComfyUI 配音任务 {jobId} 未完成：{detail}");
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (!finished)
            {
                using var response = await client.PostAsync($"{jobEndpoint}/cancel", null, CancellationToken.None);
                response.EnsureSuccessStatusCode();
            }
            throw new OperationCanceledException($"已停止配音任务 {jobId}。", ct);
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"配音任务 {jobId} 的 ComfyUI 请求失败：{ex.Message}", ex);
        }
        finally
        {
            if (finished && stagedReference is not null) Cleanup(() => File.Delete(stagedReference));
        }
    }

    private async Task<JsonElement> EnsureServer(HttpClient client, string project, int port, CancellationToken ct)
    {
        async Task<JsonElement?> Probe()
        {
            try { return await client.GetFromJsonAsync<JsonElement>("system_stats", ct); }
            catch (HttpRequestException ex) when (ex.HttpRequestError == HttpRequestError.ConnectionError) { return null; }
        }

        if (await Probe() is { } existing) return existing;
        using var gate = await store.Lock(ct, $"voiceover-comfyui-{port}");
        if (await Probe() is { } started) return started;

        var launcher = Path.Combine(project, "start_comfyui.ps1");
        if (!File.Exists(launcher)) throw new FileNotFoundException($"找不到 ComfyUI 启动脚本：{launcher}");
        var powerShell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
        var info = new ProcessStartInfo(powerShell)
        {
            WorkingDirectory = project,
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        foreach (var arg in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", launcher, "-NoBrowser", "--port", port.ToString() })
            info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("无法启动 ComfyUI。");
        runner.Report($"正在启动 ComfyUI，端口 {port}。");
        var wait = Stopwatch.StartNew();
        while (wait.Elapsed < TimeSpan.FromMinutes(2))
        {
            if (await Probe() is { } ready) return ready;
            if (process.HasExited) throw new InvalidOperationException($"ComfyUI 启动失败（退出码 {process.ExitCode}），请查看 {Path.Combine(project, "logs")}。");
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }
        throw new TimeoutException($"等待 ComfyUI 启动超时，请查看 {Path.Combine(project, "logs")}。");
    }

    private object Publish(string jobRoot, string target, string jobId, string tone, CancellationToken ct)
    {
        if (!Directory.Exists(jobRoot)) throw new IOException($"ComfyUI 已完成，但找不到配音目录：{jobRoot}");
        var bundle = Directory.EnumerateDirectories(jobRoot, "voiceover_*").SingleOrDefault()
            ?? throw new IOException($"找不到 ComfyUI 配音文件：{jobRoot}");
        var parent = Path.GetDirectoryName(target)!;
        var staging = Path.Combine(parent, $".envmanager-voiceover-{jobId}");
        int count;
        try
        {
            var segments = Directory.GetFiles(Path.Combine(bundle, "pages"), "*.wav");
            count = segments.Length;
            if (count == 0) throw new IOException("ComfyUI 分段音频目录为空。");
            Directory.CreateDirectory(Path.Combine(staging, "pages"));
            File.Copy(Path.Combine(bundle, Audio), Path.Combine(staging, Audio));
            File.Copy(Path.Combine(bundle, Timing), Path.Combine(staging, Timing));
            foreach (var segment in segments)
            {
                ct.ThrowIfCancellationRequested();
                File.Copy(segment, Path.Combine(staging, "pages", Path.GetFileName(segment)));
            }
            ct.ThrowIfCancellationRequested();
            Directory.Move(staging, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"无法写入 {target}。合成结果可从 {bundle} 取回。{ex.Message}", ex);
        }
        finally
        {
            if (Directory.Exists(staging)) Cleanup(() => Files.DeleteTree(staging, parent));
        }
        Cleanup(() => Files.DeleteTree(jobRoot, Path.GetDirectoryName(jobRoot)!));
        return new { applied = true, backend = Node, promptId = jobId, tone, audio = Path.Combine(target, Audio),
            pages = Path.Combine(target, "pages"), timing = Path.Combine(target, Timing), segments = count };
    }

    private void Cleanup(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            runner.Report($"配音临时文件清理失败：{ex.Message}");
        }
    }

    private static string MarkSetting(string text, string name, double value)
    {
        // ComfyUI numbers the pages before passing the first segment's settings to the worker.
        var lines = Regex.Split(text, @"\r\n|[\r\n\v\f\u001c-\u001e\u0085\u2028\u2029]");
        var marker = FormattableString.Invariant($"[[IndexTTS25:{name}={value:R}]] ");
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            var labelLength = PageLabel.Match(line).Length;
            if (string.IsNullOrWhiteSpace(line[labelLength..])) continue;
            lines[i] = line.Insert(labelLength, marker);
            return string.Join('\n', lines);
        }
        throw new ArgumentException("请填写至少一段配音稿。");
    }

    private static string? Argument(string[] args, string name)
    {
        for (var i = 1; i < args.Length; i++)
        {
            if (args[i] == name && i + 1 < args.Length) return args[i + 1];
            if (args[i].StartsWith(name + "=", StringComparison.Ordinal)) return args[i][(name.Length + 1)..];
        }
        return null;
    }
}
