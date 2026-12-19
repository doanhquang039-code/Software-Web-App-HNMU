using WebChamThi.API.Models;

namespace WebChamThi.API.Services.Storage;

public class TestCaseStorageService
{
    private readonly string _baseDir;

    public TestCaseStorageService(IConfiguration config)
    {
        _baseDir = config["Storage:TestCaseDir"]
            ?? Path.Combine(AppContext.BaseDirectory, "storage", "testcases");
        Directory.CreateDirectory(_baseDir);
    }

    // Nếu nội dung > 4KB thì lưu ra file, DB chỉ giữ đường dẫn
    public async Task<(string InlineValue, string? FilePath)> SaveContentAsync(
        int questionId, string prefix, string content, CancellationToken ct = default)
    {
        if (content.Length <= 4096)
            return (content, null);

        var qDir = Path.Combine(_baseDir, $"q_{questionId}");
        Directory.CreateDirectory(qDir);
        var path = Path.Combine(qDir, $"{prefix}_{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(path, content, ct);
        return (string.Empty, path);
    }

    public async Task<string> ReadInputAsync(TestCase tc, CancellationToken ct = default)
        => !string.IsNullOrEmpty(tc.InputFilePath) && File.Exists(tc.InputFilePath)
            ? await File.ReadAllTextAsync(tc.InputFilePath, ct)
            : tc.Input;

    public async Task<string> ReadExpectedOutputAsync(TestCase tc, CancellationToken ct = default)
        => !string.IsNullOrEmpty(tc.ExpectedOutputFilePath) && File.Exists(tc.ExpectedOutputFilePath)
            ? await File.ReadAllTextAsync(tc.ExpectedOutputFilePath, ct)
            : tc.ExpectedOutput;
}

