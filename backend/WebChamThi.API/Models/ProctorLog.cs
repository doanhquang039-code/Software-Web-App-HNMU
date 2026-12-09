namespace WebChamThi.API.Models;

public class ProctorLog
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public int StudentId { get; set; }
    public string EventType { get; set; } = string.Empty; // TabSwitch, WindowBlur, ExitFullscreen, PasteAttempt
    public string? Details { get; set; }
    public string? IpAddress { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Exam Exam { get; set; } = null!;
    public User Student { get; set; } = null!;
}

