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
    // Chấm song song cấu hình qua Grading:MaxConcurrency (mặc định 4)
    private readonly SemaphoreSlim _concurrency;

    public SubmissionWorker(
        SubmissionQueue queue,
        IServiceScopeFactory scopeFactory,
        IHubContext<GradingHub> hubContext,
        SqlGraderService sqlGrader,
        DockerCodeRunner dockerRunner,
        IAiGraderService aiGrader,
        ILogger<SubmissionWorker> logger,
        IConfiguration? config = null)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _hubContext = hubContext;
        _sqlGrader = sqlGrader;
        _dockerRunner = dockerRunner;
        _aiGrader = aiGrader;
        _logger = logger;
        var maxWorkers = Math.Clamp(config?.GetValue("Grading:MaxConcurrency", 4) ?? 4, 1, 16);
        _concurrency = new SemaphoreSlim(maxWorkers, maxWorkers);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Khôi phục bài Pending/Grading bị bỏ sót sau khi restart API
        await RecoverStaleSubmissionsAsync(TimeSpan.Zero, stoppingToken);

        // Quét bù định kỳ mỗi 60s cho các bài kẹt quá 3 phút
        var recoveryLoop = RunRecoveryLoopAsync(stoppingToken);
        var runningTasks = new List<Task>();

        try
        {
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
                        await MarkSubmissionFailedAsync(submissionId, ex.Message);
                    }
                    finally
                    {
                        _concurrency.Release();
                    }
                }, stoppingToken);

                runningTasks.RemoveAll(t => t.IsCompleted);
                runningTasks.Add(task);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Graceful shutdown
        }
        finally
        {
            await Task.WhenAll(runningTasks);
            try { await recoveryLoop; } catch (OperationCanceledException) { }
        }
    }

    private async Task RunRecoveryLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(60));
        while (await timer.WaitForNextTickAsync(ct))
        {
            await RecoverStaleSubmissionsAsync(TimeSpan.FromMinutes(3), ct);
        }
    }

    public async Task<int> RecoverStaleSubmissionsAsync(TimeSpan staleThreshold, CancellationToken ct)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var cutoff = DateTime.UtcNow - staleThreshold;

            var stuckIds = await db.Submissions.AsNoTracking()
                .Where(s => s.Status == SubmissionStatus.Pending
                    || (s.Status == SubmissionStatus.Grading && s.SubmittedAt <= cutoff))
                .OrderBy(s => s.SubmittedAt)
                .Take(200)
                .Select(s => s.Id)
                .ToListAsync(ct);

            var requeued = 0;
            foreach (var id in stuckIds)
            {
                if (_queue.TryEnqueue(id))
                    requeued++;
            }

            if (requeued > 0)
                _logger.LogWarning("Đã khôi phục {Count} bài nộp bị kẹt vào hàng đợi chấm.", requeued);
            return requeued;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Không thể khôi phục bài nộp Pending/Grading từ DB.");
            return 0;
        }
    }

    private async Task MarkSubmissionFailedAsync(int submissionId, string errorMessage)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var sub = await db.Submissions.FindAsync(submissionId);
            if (sub is null) return;

            sub.Status = SubmissionStatus.RuntimeError;
            sub.Score = 0m;
            sub.AiFeedbackJson = JsonSerializer.Serialize(new
            {
                error = "Hệ thống gặp lỗi khi chấm bài. Vui lòng báo giảng viên chạy Rejudge hoặc thử nộp lại.",
                details = errorMessage
            });
            await db.SaveChangesAsync();
            await NotifyAsync(sub, CancellationToken.None);
        }
        catch (Exception innerEx)
        {
            _logger.LogError(innerEx, "Không thể cập nhật trạng thái lỗi cho bài nộp {SubmissionId}", submissionId);
        }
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
