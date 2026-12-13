namespace WebChamThi.API.Services.AI;

public record AiGradeRequest(
    string QuestionContent,
    string? RubricJson,
    string StudentAnswer,
    decimal MaxScore);

public record AiGradeResult(
    decimal SuggestedScore,
    string Summary,
    string ModelVersion,
    string PromptUsed);

public interface IAiGraderService
{
    Task<AiGradeResult> GradeEssayAsync(AiGradeRequest req, CancellationToken ct = default);
}

