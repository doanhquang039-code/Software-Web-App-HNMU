using WebChamThi.API.Models;

namespace WebChamThi.API.Services.Grading;

public record TestCaseRunResult(
    int TestCaseId,
    bool Passed,
    SubmissionStatus Status,
    int ExecutionTimeMs,
    string? ErrorMessage = null);

public record CodeRunResult(
    SubmissionStatus OverallStatus,
    int PassedCount,
    int TotalCount,
    int MaxExecutionTimeMs,
    int? MemoryUsedKb,
    List<TestCaseRunResult> Details);

