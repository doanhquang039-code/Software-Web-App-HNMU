namespace WebChamThi.API.Models;

public class AuditLog
{
    public int Id { get; set; }
    public int ActorUserId { get; set; }
    public string Action { get; set; } = string.Empty;       // VD: OverrideScore, RejudgeQuestion, ImportStudents
    public string TargetEntity { get; set; } = string.Empty; // VD: Submission, Question, Classroom
    public int TargetId { get; set; }
    public string? Details { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public User ActorUser { get; set; } = null!;
}

