namespace WebChamThi.API.Models;

public class SubmissionResult
{
    public int Id { get; set; }
    public int SubmissionId { get; set; }
    public int TestCaseId { get; set; }
    public SubmissionStatus Status { get; set; }
    public int ExecutionTimeMs { get; set; }
    public int? MemoryUsedKb { get; set; }
    public string? ErrorMessage { get; set; }

    public Submission Submission { get; set; } = null!;
    public TestCase TestCase { get; set; } = null!;
}

