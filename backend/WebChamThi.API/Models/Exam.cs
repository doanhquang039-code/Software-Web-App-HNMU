namespace WebChamThi.API.Models;

public class Exam
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    public int DurationMinutes { get; set; }
    public bool IsPractice { get; set; } = false;
    public bool IsScorePublished { get; set; } = false;
    public int? SubjectId { get; set; }
    public int? ClassroomId { get; set; }
    public int CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Subject? Subject { get; set; }
    public Classroom? Classroom { get; set; }
    public User CreatedBy { get; set; } = null!;
    public ICollection<Question> Questions { get; set; } = new List<Question>();
    public ICollection<ExamVariant> Variants { get; set; } = new List<ExamVariant>();
}

