using System.Diagnostics;
using WebChamThi.API.Models;
using WebChamThi.API.Services.Storage;

namespace WebChamThi.API.Services.Grading;

public class DockerCodeRunner
{
    private readonly TestCaseStorageService _storage;

    public DockerCodeRunner(TestCaseStorageService storage) => _storage = storage;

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

        var tempDir = Path.Combine(Path.GetTempPath(), "webchamthi", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var lang = language.Trim().ToLowerInvariant();
            var details = new List<TestCaseRunResult>();
            var maxTime = 0;
            var passed = 0;
            var overallStatus = SubmissionStatus.Accepted;

            var fileName = lang switch
            {
                "cpp" or "c++" => "main.cpp",
                "python" or "py" => "main.py",
                _ => throw new NotSupportedException($"Ngôn ngữ '{language}' chưa được hỗ trợ.")
            };
            await File.WriteAllTextAsync(Path.Combine(tempDir, fileName), sourceCode, ct);

            if (lang is "cpp" or "c++")
            {
                var compile = await ExecDockerAsync(
                    tempDir, 256, 15000, "sandbox-cpp",
                    "g++ -O2 -std=c++17 /sandbox/main.cpp -o /sandbox/main",
                    stdin: null, ct);

                if (compile.ExitCode != 0)
                {
                    var isDockerDown = compile.Stderr.Contains("dockerDesktopLinuxEngine", StringComparison.OrdinalIgnoreCase)
                                    || compile.Stderr.Contains("Cannot connect to the Docker daemon", StringComparison.OrdinalIgnoreCase);
                    var status = isDockerDown ? SubmissionStatus.RuntimeError : SubmissionStatus.CompileError;
                    var msg = isDockerDown
                        ? "Docker Desktop chưa chạy. Vui lòng mở Docker Desktop để chấm code."
                        : compile.Stderr;

                    return new CodeRunResult(
                        status, 0, cases.Count, 0, null,
                        new List<TestCaseRunResult> { new(0, false, status, 0, msg) });
                }
            }

            var image = lang is "cpp" or "c++" ? "sandbox-cpp" : "sandbox-python";
            var runCmd = lang is "cpp" or "c++" ? "/sandbox/main" : "python3 /sandbox/main.py";

            foreach (var tc in cases)
            {
                var input = await _storage.ReadInputAsync(tc, ct);
                var expected = await _storage.ReadExpectedOutputAsync(tc, ct);

                var res = await ExecDockerAsync(tempDir, tc.MemoryLimitMb, tc.TimeLimitMs, image, runCmd, input, ct);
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
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    // Chạy thử với Custom Input (không lưu DB, không tốn lượt nộp)
    public async Task<(string Status, string Output, string? Error, int ElapsedMs)> RunCustomAsync(
        string language, string sourceCode, string customInput, CancellationToken ct = default)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "webchamthi", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var lang = language.Trim().ToLowerInvariant();
            var fileName = lang switch
            {
                "cpp" or "c++" => "main.cpp",
                "python" or "py" => "main.py",
                _ => throw new NotSupportedException($"Ngôn ngữ '{language}' chưa được hỗ trợ chạy thử.")
            };
            await File.WriteAllTextAsync(Path.Combine(tempDir, fileName), sourceCode, ct);

            if (lang is "cpp" or "c++")
            {
                var compile = await ExecDockerAsync(
                    tempDir, 256, 15000, "sandbox-cpp",
                    "g++ -O2 -std=c++17 /sandbox/main.cpp -o /sandbox/main", null, ct);
                if (compile.ExitCode != 0)
                {
                    var isDown = compile.Stderr.Contains("dockerDesktopLinuxEngine", StringComparison.OrdinalIgnoreCase);
                    return ("CompileError", "", isDown ? "Docker Desktop chưa chạy." : compile.Stderr, 0);
                }
            }

            var image = lang is "cpp" or "c++" ? "sandbox-cpp" : "sandbox-python";
            var runCmd = lang is "cpp" or "c++" ? "/sandbox/main" : "python3 /sandbox/main.py";
            var res = await ExecDockerAsync(tempDir, 256, 2000, image, runCmd, customInput, ct);

            if (res.TimedOut) return ("TimeLimitExceeded", "", "Vượt quá 2000ms", res.ElapsedMs);
            if (res.ExitCode == 137) return ("MemoryLimitExceeded", "", "Vượt quá 256MB", res.ElapsedMs);
            if (res.ExitCode != 0) return ("RuntimeError", res.Stdout, res.Stderr, res.ElapsedMs);
            return ("Success", res.Stdout, null, res.ElapsedMs);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    private static async Task<(int ExitCode, string Stdout, string Stderr, int ElapsedMs, bool TimedOut)> ExecDockerAsync(
        string hostDir, int memoryMb, int timeoutMs, string image, string cmd, string? stdin, CancellationToken ct)
    {
        var args = $"run --rm -i --network none --cap-drop=ALL --security-opt=no-new-privileges --pids-limit 64 --memory={memoryMb}m --memory-swap={memoryMb}m --cpus=0.5 -v \"{hostDir}:/sandbox\" {image} sh -c \"{cmd}\"";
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
            sw.Stop();
            return (-1, "", "Time Limit Exceeded", (int)sw.ElapsedMilliseconds, true);
        }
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
}
