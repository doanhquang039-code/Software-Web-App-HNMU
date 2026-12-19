using System.Text.RegularExpressions;

namespace WebChamThi.API.Services;

public record EditorTelemetry(
    int TotalKeystrokes = 0,
    int BackspaceCount = 0,
    int BurstInserts = 0,
    int ElapsedSeconds = 0);

public record AiSuspicionResult(
    int Score,
    string Level,
    List<string> Reasons);

public partial class AiCodeDetectorService
{
    [GeneratedRegex(@"(//|#)\s*(Initialize|Check\s+if|Edge\s+case|Time\s+complexity|Space\s+complexity|Base\s+case|Helper\s+function|Step\s+\d+|Return\s+the\s+result|Create\s+a|Iterate\s+through|Loop\s+through|Define\s+the)", RegexOptions.IgnoreCase)]
    private static partial Regex AiCommentPattern();

    [GeneratedRegex(@"(//.*?$|#.*?$|/\*[\s\S]*?\*/|""""""[\s\S]*?"""""")", RegexOptions.Multiline)]
    private static partial Regex AnyCommentRegex();

    public AiSuspicionResult Analyze(string? sourceCode, string? language, EditorTelemetry? telemetry)
    {
        if (string.IsNullOrWhiteSpace(sourceCode))
            return new AiSuspicionResult(0, "None", new());

        var score = 0;
        var reasons = new List<string>();
        var lines = sourceCode.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var lineCount = lines.Length;
        var charCount = sourceCode.Trim().Length;

        // 1. Phân tích hành vi gõ từ Monaco Editor (chỉ áp dụng khi có telemetry)
        if (telemetry is not null && charCount >= 80)
        {
            if (telemetry.BurstInserts > 0)
            {
                var pts = Math.Min(45, telemetry.BurstInserts * 25);
                score += pts;
                reasons.Add($"Chèn code hàng loạt (>35 ký tự/lần): {telemetry.BurstInserts} lần (+{pts}%)");
            }

            // Gõ dài nhưng hầu như không dùng Backspace/Delete
            if (telemetry.TotalKeystrokes >= 60 && telemetry.BackspaceCount <= 2)
            {
                score += 25;
                reasons.Add($"Gõ liên tục {telemetry.TotalKeystrokes} phím nhưng chỉ xóa/sửa {telemetry.BackspaceCount} lần (+25%)");
            }

            // Hoàn thành bài code dài quá nhanh (< 20 giây cho > 250 ký tự)
            if (telemetry.ElapsedSeconds > 0 && telemetry.ElapsedSeconds < 20 && charCount > 250)
            {
                score += 20;
                reasons.Add($"Hoàn thành {charCount} ký tự chỉ trong {telemetry.ElapsedSeconds}s (+20%)");
            }
        }

        // 2. Phân tích đặc trưng văn phong code AI
        var aiMatches = AiCommentPattern().Matches(sourceCode).Count;
        if (aiMatches >= 2)
        {
            var pts = Math.Min(30, aiMatches * 12);
            score += pts;
            reasons.Add($"Phát hiện {aiMatches} comment văn phong chuẩn mẫu AI (+{pts}%)");
        }

        var commentMatches = AnyCommentRegex().Matches(sourceCode).Count;
        if (lineCount >= 12 && commentMatches >= Math.Max(4, lineCount / 3))
        {
            score += 15;
            reasons.Add($"Mật độ chú thích giải thích từng bước cao ({commentMatches} comment / {lineCount} dòng) (+15%)");
        }

        score = Math.Clamp(score, 0, 100);
        var level = score >= 70 ? "High" : score >= 40 ? "Medium" : "None";

        return new AiSuspicionResult(score, level, reasons);
    }
}

