namespace WebChamThi.API.Models;

public enum QuestionType
{
    Code = 0,
    Essay = 1,
    MultipleChoice = 2
}

public enum QuestionDifficulty
{
    Easy = 0,
    Medium = 1,
    Hard = 2
}

public enum OutputCompareMode
{
    IgnoreTrailingWhitespace = 0,
    FloatTolerance = 1,
    CustomChecker = 2
}
// check no number because very no manager and update 
public class Question
{
    public int Id { get; set; }
    public int? ExamId { get; set; }
    public int? SubjectId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public QuestionType Type { get; set; }
    public QuestionDifficulty Difficulty { get; set; } = QuestionDifficulty.Easy;
    public string? Tags { get; set; }
    public bool IsInBank { get; set; } = true;
    public decimal MaxScore { get; set; } = 10m;

    // Cấu hình chấm & giới hạn nộp bài
    public string AllowedLanguages { get; set; } = "cpp,python,sql";
    public DateTime? DueAt { get; set; }
    public int? MaxSubmissions { get; set; }
    public OutputCompareMode CompareMode { get; set; } = OutputCompareMode.IgnoreTrailingWhitespace;
    public double FloatEpsilon { get; set; } = 1e-6;
    public string? CheckerScript { get; set; }
    public int TestVersion { get; set; } = 1;

    // Lưu Rubric chấm tự luận dạng JSON (tiêu chí + thang điểm)
    public string? RubricJson { get; set; }

    // Dành cho câu hỏi Trắc nghiệm (MultipleChoice)
    public string? OptionsJson { get; set; }
    public string? CorrectOption { get; set; }

    public Exam? Exam { get; set; }
    public Subject? Subject { get; set; }
    public ICollection<TestCase> TestCases { get; set; } = new List<TestCase>();
    public ICollection<Submission> Submissions { get; set; } = new List<Submission>();
    public ICollection<ExamVariantQuestion> VariantQuestions { get; set; } = new List<ExamVariantQuestion>();
}

