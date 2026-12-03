namespace WebChamThi.API.Models;

public class TestCase
{
    public int Id { get; set; }
    public int QuestionId { get; set; }
    public string Input { get; set; } = string.Empty;
    public string ExpectedOutput { get; set; } = string.Empty;

    // Lưu đường dẫn file nếu Input/Output quá lớn (Object Storage / Local Storage)
    public string? InputFilePath { get; set; }
    public string? ExpectedOutputFilePath { get; set; }

    public decimal Weight { get; set; } = 1m;
    public bool IsHidden { get; set; } = true;
    public int TimeLimitMs { get; set; } = 2000;
    public int MemoryLimitMb { get; set; } = 256;

    public Question Question { get; set; } = null!;
}

