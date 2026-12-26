using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using WebChamThi.API.Models;
using WebChamThi.API.Services.Storage;

namespace WebChamThi.API.Services.Grading;

public record SandboxLanguageSpec(
    string CanonicalLanguage,
    string FileName,
    string Image,
    string? CompileCommand,
    int CompileMemoryMb,
    int CompileTimeoutMs,
    Func<int, string> BuildRunCommand);

public class DockerCodeRunner
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    private readonly TestCaseStorageService _storage;
    private readonly IHttpClientFactory? _httpFactory;
    private readonly string? _remoteBaseUrl;
    private readonly string _remoteApiKey;
    private readonly SemaphoreSlim _dockerSlots;
    private readonly int _slotWaitMs;

    public DockerCodeRunner(TestCaseStorageService storage)
    {
        _storage = storage;
        _remoteApiKey = "";
        _dockerSlots = new SemaphoreSlim(4, 4);
        _slotWaitMs = 30_000;
    }

    public DockerCodeRunner(
        TestCaseStorageService storage,
        IConfiguration config,
        IHttpClientFactory httpFactory)
    {
        _storage = storage;
        _httpFactory = httpFactory;
        var isRunnerNode = config.GetValue<bool>("SandboxRunner:Enabled");
        _remoteBaseUrl = isRunnerNode ? null : config["SandboxRunner:BaseUrl"]?.TrimEnd('/');
        _remoteApiKey = config["SandboxRunner:ApiKey"] ?? "";
        var maxConcurrency = Math.Clamp(config.GetValue("SandboxRunner:MaxConcurrency", 4), 1, 16);
        _dockerSlots = new SemaphoreSlim(maxConcurrency, maxConcurrency);
        _slotWaitMs = Math.Clamp(config.GetValue("SandboxRunner:QueueWaitMs", 30_000), 1000, 120_000);
    }

    private bool UseRemoteRunner => !string.IsNullOrWhiteSpace(_remoteBaseUrl) && _httpFactory is not null;

    public static SandboxLanguageSpec ResolveLanguage(string language)
    {
        var lang = language.Trim().ToLowerInvariant();
        return lang switch
        {
            "cpp" or "c++" => new SandboxLanguageSpec(
                "cpp", "main.cpp", "sandbox-cpp",
                "g++ -O2 -std=c++17 /sandbox/main.cpp -o /sandbox/main", 256, 15000,
                _ => "/sandbox/main"),
            "python" or "py" => new SandboxLanguageSpec(
                "python", "main.py", "sandbox-python",
                null, 0, 0,
                _ => "python3 /sandbox/main.py"),
            "java" => new SandboxLanguageSpec(
                "java", "Main.java", "sandbox-java",
                "javac -J-XX:ActiveProcessorCount=2 -d /sandbox /sandbox/Main.java", 512, 20000,
                memMb => $"java -XX:ActiveProcessorCount=2 -Xmx{Math.Max(64, memMb - 64)}m -cp /sandbox Main"),
            "javascript" or "js" or "node" => new SandboxLanguageSpec(
                "javascript", "main.js", "sandbox-node",
                null, 0, 0,
                memMb => $"node --max-old-space-size={Math.Max(64, memMb - 32)} /sandbox/main.js"),
            _ => throw new NotSupportedException($"Ngôn ngữ '{language}' chưa được hỗ trợ.")
        };
    }

    public async Task<CodeRunResult> RunAsync(
        string language,
        string sourceCode,
        IEnumerable<TestCase> testCases,
        OutputCompareMode compareMode = OutputCompareMode.IgnoreTrailingWhitespace,
        double floatEpsilon = 1e-6,
        string? checkerScript = null,
        CancellationToken ct = default)
    {
        var cases = testCases.ToList();
        if (cases.Count == 0)
            return new CodeRunResult(SubmissionStatus.Accepted, 0, 0, 0, null, new());

        if (UseRemoteRunner)
            return await RunRemoteAsync(language, sourceCode, cases, compareMode, floatEpsilon, checkerScript, ct);

        var tempDir = Path.Combine(Path.GetTempPath(), "webchamthi", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var spec = ResolveLanguage(language);
            var details = new List<TestCaseRunResult>();
            var maxTime = 0;
            var passed = 0;
            var overallStatus = SubmissionStatus.Accepted;

            await File.WriteAllTextAsync(Path.Combine(tempDir, spec.FileName), sourceCode, ct);

            var acquired = await _dockerSlots.WaitAsync(_slotWaitMs, ct);
            if (!acquired)
            {
                return new CodeRunResult(
                    SubmissionStatus.RuntimeError, 0, cases.Count, 0, null,
                    new List<TestCaseRunResult> { new(0, false, SubmissionStatus.RuntimeError, 0, "Hệ thống chấm đang bận, vui lòng thử lại sau ít giây.") });
            }

            try
            {
                var compileErr = await CompileIfNeededAsync(tempDir, spec, ct);
                if (compileErr is not null)
                {
                    return new CodeRunResult(
                        compileErr.Value.Status, 0, cases.Count, 0, null,
                        new List<TestCaseRunResult> { new(0, false, compileErr.Value.Status, 0, compileErr.Value.Message) });
                }

                foreach (var tc in cases)
                {
                    var input = await _storage.ReadInputAsync(tc, ct);
                    var expected = await _storage.ReadExpectedOutputAsync(tc, ct);

                    var res = await ExecDockerAsync(
                        tempDir, tc.MemoryLimitMb, tc.TimeLimitMs, spec.Image, spec.BuildRunCommand(tc.MemoryLimitMb), input, ct);
                    maxTime = Math.Max(maxTime, res.ElapsedMs);

                    if (res.TimedOut)
                    {
                        if (overallStatus == SubmissionStatus.Accepted) overallStatus = SubmissionStatus.TimeLimitExceeded;
                        details.Add(new TestCaseRunResult(tc.Id, false, SubmissionStatus.TimeLimitExceeded, res.ElapsedMs, "Vượt quá thời gian cho phép"));
                    }
                    else if (res.ExitCode == 137)
                    {
                        // Docker OOM Killer gửi SIGKILL (exit code 137)
                        if (overallStatus == SubmissionStatus.Accepted) overallStatus = SubmissionStatus.MemoryLimitExceeded;
                        details.Add(new TestCaseRunResult(tc.Id, false, SubmissionStatus.MemoryLimitExceeded, res.ElapsedMs, "Vượt quá bộ nhớ cho phép"));
                    }
                    else if (res.ExitCode != 0)
                    {
                        if (overallStatus == SubmissionStatus.Accepted) overallStatus = SubmissionStatus.RuntimeError;
                        details.Add(new TestCaseRunResult(tc.Id, false, SubmissionStatus.RuntimeError, res.ElapsedMs, res.Stderr));
                    }
                    else
                    {
                        bool isAc;
                        string? checkerMsg = null;

                        if (compareMode == OutputCompareMode.CustomChecker && !string.IsNullOrWhiteSpace(checkerScript))
                        {
                            await File.WriteAllTextAsync(Path.Combine(tempDir, "checker.py"), checkerScript, ct);
                            await File.WriteAllTextAsync(Path.Combine(tempDir, "input.txt"), input, ct);
                            await File.WriteAllTextAsync(Path.Combine(tempDir, "expected.txt"), expected, ct);
                            await File.WriteAllTextAsync(Path.Combine(tempDir, "actual.txt"), res.Stdout, ct);

                            var chk = await ExecDockerAsync(
                                tempDir, 128, 3000, "sandbox-python",
                                "python3 /sandbox/checker.py /sandbox/input.txt /sandbox/expected.txt /sandbox/actual.txt",
                                stdin: null, ct);
                            isAc = chk.ExitCode == 0;
                            checkerMsg = string.IsNullOrWhiteSpace(chk.Stdout) ? chk.Stderr : chk.Stdout;
                        }
                        else
                        {
                            isAc = OutputComparer.AreEqual(res.Stdout, expected, compareMode, floatEpsilon);
                        }

                        if (isAc)
                        {
                            passed++;
                            details.Add(new TestCaseRunResult(tc.Id, true, SubmissionStatus.Accepted, res.ElapsedMs));
                        }
                        else
                        {
                            if (overallStatus == SubmissionStatus.Accepted) overallStatus = SubmissionStatus.WrongAnswer;
                            details.Add(new TestCaseRunResult(tc.Id, false, SubmissionStatus.WrongAnswer, res.ElapsedMs, checkerMsg));
                        }
                    }
                }

                return new CodeRunResult(overallStatus, passed, cases.Count, maxTime, null, details);
            }
            finally
            {
                _dockerSlots.Release();
            }
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    // Chạy thử với Custom Input (không lưu DB, không tốn lượt nộp)
    public async Task<(string Status, string Output, string? Error, int ElapsedMs)> RunCustomAsync(
        string language, string sourceCode, string customInput, CancellationToken ct = default)
    {
        if (UseRemoteRunner)
            return await RunCustomRemoteAsync(language, sourceCode, customInput, ct);

        var tempDir = Path.Combine(Path.GetTempPath(), "webchamthi", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var spec = ResolveLanguage(language);
            await File.WriteAllTextAsync(Path.Combine(tempDir, spec.FileName), sourceCode, ct);

            var acquired = await _dockerSlots.WaitAsync(Math.Min(_slotWaitMs, 15_000), ct);
            if (!acquired)
                return ("RuntimeError", "", "Hệ thống chấm đang bận, vui lòng thử lại sau ít giây.", 0);

            try
            {
                var compileErr = await CompileIfNeededAsync(tempDir, spec, ct);
                if (compileErr is not null)
                    return (compileErr.Value.Status.ToString(), "", compileErr.Value.Message, 0);

                var res = await ExecDockerAsync(tempDir, 256, 2000, spec.Image, spec.BuildRunCommand(256), customInput, ct);

                if (res.TimedOut) return ("TimeLimitExceeded", "", "Vượt quá 2000ms", res.ElapsedMs);
                if (res.ExitCode == 137) return ("MemoryLimitExceeded", "", "Vượt quá 256MB", res.ElapsedMs);
                if (res.ExitCode != 0) return ("RuntimeError", res.Stdout, res.Stderr, res.ElapsedMs);
                return ("Success", res.Stdout, null, res.ElapsedMs);
            }
            finally
            {
                _dockerSlots.Release();
            }
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    // Chạy 1 lời giải mẫu qua nhiều Input (chỉ biên dịch 1 lần khi chạy local) để tự sinh ExpectedOutput / kiểm tra bộ test
    public async Task<List<(string Status, string Output, string? Error, int ElapsedMs)>> RunBatchInputsAsync(
        string language,
        string sourceCode,
        IReadOnlyList<(string Input, int TimeLimitMs, int MemoryLimitMb)> inputs,
        CancellationToken ct = default)
    {
        if (inputs.Count == 0) return new();

        if (UseRemoteRunner)
        {
            var remoteResults = new List<(string, string, string?, int)>(inputs.Count);
            foreach (var item in inputs)
                remoteResults.Add(await RunCustomRemoteAsync(language, sourceCode, item.Input, ct));
            return remoteResults;
        }

        var tempDir = Path.Combine(Path.GetTempPath(), "webchamthi", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var spec = ResolveLanguage(language);
            await File.WriteAllTextAsync(Path.Combine(tempDir, spec.FileName), sourceCode, ct);

            var acquired = await _dockerSlots.WaitAsync(_slotWaitMs, ct);
            if (!acquired)
                return inputs.Select(_ => ("RuntimeError", "", (string?)"Hệ thống chấm đang bận, vui lòng thử lại sau ít giây.", 0)).ToList();

            try
            {
                var compileErr = await CompileIfNeededAsync(tempDir, spec, ct);
                if (compileErr is not null)
                {
                    return inputs
                        .Select(_ => (compileErr.Value.Status.ToString(), "", (string?)compileErr.Value.Message, 0))
                        .ToList();
                }

                var results = new List<(string, string, string?, int)>(inputs.Count);
                foreach (var item in inputs)
                {
                    var mem = Math.Clamp(item.MemoryLimitMb > 0 ? item.MemoryLimitMb : 256, 64, 512);
                    var tl = Math.Clamp(item.TimeLimitMs > 0 ? item.TimeLimitMs : 2000, 200, 10000);
                    var res = await ExecDockerAsync(tempDir, mem, tl, spec.Image, spec.BuildRunCommand(mem), item.Input, ct);

                    if (res.TimedOut) results.Add(("TimeLimitExceeded", "", $"Vượt quá {tl}ms", res.ElapsedMs));
                    else if (res.ExitCode == 137) results.Add(("MemoryLimitExceeded", "", $"Vượt quá {mem}MB", res.ElapsedMs));
                    else if (res.ExitCode != 0) results.Add(("RuntimeError", res.Stdout, res.Stderr, res.ElapsedMs));
                    else results.Add(("Success", res.Stdout, null, res.ElapsedMs));
                }
                return results;
            }
            finally
            {
                _dockerSlots.Release();
            }
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    private static async Task<(SubmissionStatus Status, string Message)?> CompileIfNeededAsync(
        string tempDir, SandboxLanguageSpec spec, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(spec.CompileCommand)) return null;

        var compile = await ExecDockerAsync(
            tempDir, spec.CompileMemoryMb, spec.CompileTimeoutMs, spec.Image,
            spec.CompileCommand, stdin: null, ct);

        if (compile.ExitCode == 0) return null;

        var isDockerDown = compile.Stderr.Contains("dockerDesktopLinuxEngine", StringComparison.OrdinalIgnoreCase)
                        || compile.Stderr.Contains("Cannot connect to the Docker daemon", StringComparison.OrdinalIgnoreCase);
        var status = isDockerDown ? SubmissionStatus.RuntimeError : SubmissionStatus.CompileError;
        var msg = isDockerDown
            ? "Docker Desktop chưa chạy. Vui lòng mở Docker Desktop để chấm code."
            : compile.Stderr;
        return (status, msg);
    }

    private static async Task<(int ExitCode, string Stdout, string Stderr, int ElapsedMs, bool TimedOut)> ExecDockerAsync(
        string hostDir, int memoryMb, int timeoutMs, string image, string cmd, string? stdin, CancellationToken ct)
    {
        var containerName = $"wct-{Guid.NewGuid():N}";
        var args = $"run --rm --name {containerName} -i --network none --cap-drop=ALL --security-opt=no-new-privileges --pids-limit 64 --memory={memoryMb}m --memory-swap={memoryMb}m --cpus=0.5 -v \"{hostDir}:/sandbox\" {image} sh -c \"{cmd}\"";
        var psi = new ProcessStartInfo("docker", args)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Process.Start(psi)!;
        var sw = Stopwatch.StartNew();

        if (stdin is not null)
            await process.StandardInput.WriteAsync(stdin);
        process.StandardInput.Close();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);

        try
        {
            const int maxOutputBytes = 1024 * 1024; // Giới hạn 1MB stdout/stderr tránh tràn RAM
            var stdoutTask = ReadLimitedAsync(process.StandardOutput, maxOutputBytes, cts.Token);
            var stderrTask = ReadLimitedAsync(process.StandardError, 64 * 1024, cts.Token);
            await process.WaitForExitAsync(cts.Token);
            sw.Stop();
            return (process.ExitCode, await stdoutTask, await stderrTask, (int)sw.ElapsedMilliseconds, false);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            await ForceRemoveContainerAsync(containerName);
            sw.Stop();
            return (-1, "", "Time Limit Exceeded", (int)sw.ElapsedMilliseconds, true);
        }
    }

    // Dọn triệt để container bên trong Docker daemon khi TLE/hủy để tránh zombie ăn CPU/RAM
    private static async Task ForceRemoveContainerAsync(string containerName)
    {
        try
        {
            var psi = new ProcessStartInfo("docker", $"rm -f {containerName}")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var rm = Process.Start(psi);
            if (rm is null) return;
            using var rmCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await rm.WaitForExitAsync(rmCts.Token);
        }
        catch { /* ignore cleanup failure */ }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch { /* ignore temp cleanup failure so grading verdict is never lost */ }
    }

    private static async Task<string> ReadLimitedAsync(StreamReader reader, int maxChars, CancellationToken ct)
    {
        var buffer = new char[4096];
        var sb = new System.Text.StringBuilder();
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
        {
            var remaining = maxChars - sb.Length;
            if (remaining <= 0) break;
            sb.Append(buffer, 0, Math.Min(read, remaining));
            if (sb.Length >= maxChars)
            {
                sb.Append("\n...[Output truncated: exceeded limit]");
                break;
            }
        }
        return sb.ToString();
    }

    private async Task<CodeRunResult> RunRemoteAsync(
        string language,
        string sourceCode,
        List<TestCase> cases,
        OutputCompareMode compareMode,
        double floatEpsilon,
        string? checkerScript,
        CancellationToken ct)
    {
        var payloadCases = new List<SandboxTestCaseRequest>(cases.Count);
        foreach (var tc in cases)
        {
            payloadCases.Add(new SandboxTestCaseRequest(
                tc.Id,
                await _storage.ReadInputAsync(tc, ct),
                await _storage.ReadExpectedOutputAsync(tc, ct),
                tc.TimeLimitMs,
                tc.MemoryLimitMb));
        }

        var client = _httpFactory!.CreateClient("SandboxRunner");
        client.Timeout = TimeSpan.FromSeconds(60);
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{_remoteBaseUrl}/api/sandbox-runner/run")
        {
            Content = JsonContent.Create(new SandboxRunRequest(
                language, sourceCode, payloadCases, compareMode, floatEpsilon, checkerScript))
        };
        if (!string.IsNullOrEmpty(_remoteApiKey))
            req.Headers.Add("X-Sandbox-Key", _remoteApiKey);

        try
        {
            using var resp = await client.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
            {
                var err = await resp.Content.ReadAsStringAsync(ct);
                return new CodeRunResult(
                    SubmissionStatus.RuntimeError, 0, cases.Count, 0, null,
                    new List<TestCaseRunResult> { new(0, false, SubmissionStatus.RuntimeError, 0, $"Sandbox runner lỗi ({(int)resp.StatusCode}): {err}") });
            }

            var result = await resp.Content.ReadFromJsonAsync<CodeRunResult>(JsonOpts, ct);
            return result ?? new CodeRunResult(
                SubmissionStatus.RuntimeError, 0, cases.Count, 0, null,
                new List<TestCaseRunResult> { new(0, false, SubmissionStatus.RuntimeError, 0, "Sandbox runner trả về rỗng.") });
        }
        catch (Exception ex)
        {
            return new CodeRunResult(
                SubmissionStatus.RuntimeError, 0, cases.Count, 0, null,
                new List<TestCaseRunResult> { new(0, false, SubmissionStatus.RuntimeError, 0, $"Không kết nối được sandbox runner: {ex.Message}") });
        }
    }

    private async Task<(string Status, string Output, string? Error, int ElapsedMs)> RunCustomRemoteAsync(
        string language, string sourceCode, string customInput, CancellationToken ct)
    {
        var client = _httpFactory!.CreateClient("SandboxRunner");
        client.Timeout = TimeSpan.FromSeconds(60);
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{_remoteBaseUrl}/api/sandbox-runner/run-custom")
        {
            Content = JsonContent.Create(new SandboxRunCustomRequest(language, sourceCode, customInput))
        };
        if (!string.IsNullOrEmpty(_remoteApiKey))
            req.Headers.Add("X-Sandbox-Key", _remoteApiKey);

        try
        {
            using var resp = await client.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
                return ("RuntimeError", "", $"Sandbox runner lỗi ({(int)resp.StatusCode}).", 0);

            var data = await resp.Content.ReadFromJsonAsync<SandboxRunCustomResponse>(JsonOpts, ct);
            return data is null
                ? ("RuntimeError", "", "Sandbox runner trả về rỗng.", 0)
                : (data.Status, data.Output, data.Error, data.ElapsedMs);
        }
        catch (Exception ex)
        {
            return ("RuntimeError", "", $"Không kết nối được sandbox runner: {ex.Message}", 0);
        }
    }
}
