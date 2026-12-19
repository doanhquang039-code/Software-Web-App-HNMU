using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Hubs;
using WebChamThi.API.Models;
using WebChamThi.API.Services;
using WebChamThi.API.Services.AI;
using WebChamThi.API.Services.Grading;

namespace WebChamThi.API.Workers;

public class SubmissionWorker : BackgroundService
{
    private readonly SubmissionQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHubContext<GradingHub> _hubContext;
    private readonly SqlGraderService _sqlGrader;
    private readonly DockerCodeRunner _dockerRunner;
    private readonly IAiGraderService _aiGrader;
    private readonly ILogger<SubmissionWorker> _logger;
    // Chấm song song tối đa 4 bài cùng lúc để chịu tải cuối giờ thi
    private readonly SemaphoreSlim _concurrency = new(4, 4);

    public SubmissionWorker(
        SubmissionQueue queue,
        IServiceScopeFactory scopeFactory,
        IHubContext<GradingHub> hubContext,
        SqlGraderService sqlGrader,
        DockerCodeRunner dockerRunner,
        IAiGraderService aiGrader,
        ILogger<SubmissionWorker> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _hubContext = hubContext;
        _sqlGrader = sqlGrader;
        _dockerRunner = dockerRunner;
        _aiGrader = aiGrader;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var runningTasks = new List<Task>();

        await foreach (var submissionId in _queue.DequeueAllAsync(stoppingToken))
        {
            await _concurrency.WaitAsync(stoppingToken);
            var task = Task.Run(async () =>
            {
                try
                {
                    await ProcessSubmissionAsync(submissionId, stoppingToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Lỗi khi chấm bài nộp {SubmissionId}", submissionId);
                }
                finally
                {
                    _concurrency.Release();
                }
            }, stoppingToken);

            runningTasks.RemoveAll(t => t.IsCompleted);
            runningTasks.Add(task);
        }

        await Task.WhenAll(runningTasks);
    }

    private async Task ProcessSubmissionAsync(int submissionId, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var submission = await db.Submissions
            .Include(s => s.Question)
            .ThenInclude(q => q.TestCases)
            .Include(s => s.Assignment)
            .FirstOrDefaultAsync(s => s.Id == submissionId, ct);

        if (submission is null) return;

        // 1. Cập nhật trạng thái đang chấm & báo realtime về Frontend
        submission.Status = SubmissionStatus.Grading;
        await db.SaveChangesAsync(ct);
        await NotifyAsync(submission, ct);

        // 2. Phân luồng chấm: Trắc nghiệm / Code (Docker Sandbox) / Tự luận (AI Rubric)
        if (submission.Question.Type == QuestionType.MultipleChoice)
        {
            var isCorrect = string.Equals(
                submission.EssayAnswer?.Trim(),
                submission.Question.CorrectOption?.Trim(),
                StringComparison.OrdinalIgnoreCase);

            submission.Status = isCorrect ? SubmissionStatus.Accepted : SubmissionStatus.WrongAnswer;
            submission.Score = isCorrect ? submission.Question.MaxScore : 0m;
        }
        else if (submission.Question.Type == QuestionType.Code)
        {
            var lang = submission.Language?.Trim().ToLowerInvariant() ?? "";
            var source = !string.IsNullOrEmpty(submission.SourceFilePath) && File.Exists(submission.SourceFilePath)
                ? await File.ReadAllTextAsync(submission.SourceFilePath, ct)
                : (submission.SourceCode ?? "");
            var result = lang == "sql"
                ? await _sqlGrader.GradeAsync(source, submission.Question.TestCases, ct)
                : await _dockerRunner.RunAsync(
                    lang, source, submission.Question.TestCases,
                    submission.Question.CompareMode, submission.Question.FloatEpsilon,
                    submission.Question.CheckerScript, ct);

            submission.Status = result.OverallStatus;
            submission.ExecutionTimeMs = result.MaxExecutionTimeMs;
            submission.MemoryUsedKb = result.MemoryUsedKb;
            submission.TestVersionUsed = submission.Question.TestVersion;

            // Tính điểm theo trọng số TestCase.Weight
            var totalWeight = submission.Question.TestCases.Sum(t => t.Weight);
            var passedIds = result.Details.Where(d => d.Passed).Select(d => d.TestCaseId).ToHashSet();
            var earnedWeight = submission.Question.TestCases
                .Where(t => passedIds.Contains(t.Id))
                .Sum(t => t.Weight);

            submission.Score = totalWeight > 0
                ? Math.Round(submission.Question.MaxScore * earnedWeight / totalWeight, 2)
                : 0m;
            submission.OriginalScore = submission.Score;

            submission.AiFeedbackJson = JsonSerializer.Serialize(new
            {
                result.PassedCount,
                result.TotalCount,
                Details = result.Details
            });

            // Lưu kết quả từng test case (xóa kết quả cũ nếu là Rejudge)
            var oldResults = await db.SubmissionResults
                .Where(r => r.SubmissionId == submission.Id)
                .ToListAsync(ct);
            if (oldResults.Count > 0) db.SubmissionResults.RemoveRange(oldResults);

            foreach (var d in result.Details.Where(x => x.TestCaseId > 0))
            {
                db.SubmissionResults.Add(new SubmissionResult
                {
                    SubmissionId = submission.Id,
                    TestCaseId = d.TestCaseId,
                    Status = d.Status,
                    ExecutionTimeMs = d.ExecutionTimeMs,
                    ErrorMessage = d.ErrorMessage
                });
            }
        }
        else
        {
            var ai = await _aiGrader.GradeEssayAsync(new AiGradeRequest(
                submission.Question.Content,
                submission.Question.RubricJson,
                submission.EssayAnswer ?? "",
                submission.Question.MaxScore), ct);

            submission.Status = SubmissionStatus.AiGradedPendingReview;
            submission.OriginalScore = ai.SuggestedScore;
            submission.Score = ai.SuggestedScore;
            submission.AiFeedbackJson = JsonSerializer.Serialize(new
            {
                summary = ai.Summary,
                modelVersion = ai.ModelVersion,
                promptUsed = ai.PromptUsed,
                rubric = submission.Question.RubricJson,
                suggestedScore = ai.SuggestedScore
            });
        }

        ApplyLatePenalty(submission);
        await db.SaveChangesAsync(ct);
        await NotifyAsync(submission, ct);
    }

    private static void ApplyLatePenalty(Submission submission)
    {
        if (!submission.IsLate || submission.LatePenaltyPercent <= 0 || submission.Score is not decimal score)
            return;

        submission.OriginalScore ??= score;
        submission.Score = Math.Round(
            score * (1m - submission.LatePenaltyPercent / 100m),
            2);
    }

    private Task NotifyAsync(Submission s, CancellationToken ct)
        => _hubContext.Clients
            .Group($"submission-{s.Id}")
            .SendAsync("SubmissionUpdated", new
            {
                s.Id,
                Status = s.Status.ToString(),
                s.Score,
                s.ExecutionTimeMs,
                s.MemoryUsedKb,
                s.AiFeedbackJson
            }, ct);
}

