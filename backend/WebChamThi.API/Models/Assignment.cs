namespace WebChamThi.API.Models;

public class Assignment
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int ClassroomId { get; set; }
    public int? SubjectId { get; set; }
    public int CreatedById { get; set; }
    public DateTime OpensAt { get; set; }
    public DateTime DueAt { get; set; }
    public DateTime? LateDueAt { get; set; }
    public decimal LatePenaltyPercent { get; set; } = 0m;
    public decimal Weight { get; set; } = 1m;
    public bool IsPublished { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Classroom Classroom { get; set; } = null!;
    public Subject? Subject { get; set; }
    public User CreatedBy { get; set; } = null!;
    public ICollection<AssignmentQuestion> AssignmentQuestions { get; set; } = new List<AssignmentQuestion>();
    public ICollection<Submission> Submissions { get; set; } = new List<Submission>();
}

public class AssignmentQuestion
{
    public int AssignmentId { get; set; }
    public int QuestionId { get; set; }
    public int OrderIndex { get; set; }
    public decimal Weight { get; set; } = 1m;

    public Assignment Assignment { get; set; } = null!;
    public Question Question { get; set; } = null!;
}
