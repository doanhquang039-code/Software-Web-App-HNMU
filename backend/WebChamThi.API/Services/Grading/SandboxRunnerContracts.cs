using WebChamThi.API.Models;

namespace WebChamThi.API.Services.Grading;

public record SandboxTestCaseRequest(
    int Id,
    string Input,
    string ExpectedOutput,
    int TimeLimitMs,
    int MemoryLimitMb);

public record SandboxRunRequest(
    string Language,
    string SourceCode,
    List<SandboxTestCaseRequest> TestCases,
    OutputCompareMode CompareMode,
    double FloatEpsilon,
    string? CheckerScript);

public record SandboxRunCustomRequest(
    string Language,
    string SourceCode,
    string CustomInput);

public record SandboxRunCustomResponse(
    string Status,
    string Output,
    string? Error,
    int ElapsedMs);
