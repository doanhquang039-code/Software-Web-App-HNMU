namespace WebChamThi.API.Models;

public class ExamVariant
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public string VariantCode { get; set; } = string.Empty; // VD: "101", "102", "103"
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Exam Exam { get; set; } = null!;
    public ICollection<ExamVariantQuestion> VariantQuestions { get; set; } = new List<ExamVariantQuestion>();
}

public class ExamVariantQuestion
{
    public int ExamVariantId { get; set; }
    public int QuestionId { get; set; }
    public int OrderIndex { get; set; }

    public ExamVariant ExamVariant { get; set; } = null!;
    public Question Question { get; set; } = null!;
}

