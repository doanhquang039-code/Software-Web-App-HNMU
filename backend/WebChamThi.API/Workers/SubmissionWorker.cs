using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Hubs;
using WebChamThi.API.Models;
using WebChamThi.API.Services;
using WebChamThi.API.Services.Grading;

namespace WebChamThi.API.Workers;

public class SubmissionWorker : BackgroundService
{
    private readonly SubmissionQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHubContext<GradingHub> _hubContext;
    private readonly SqlGraderService _sqlGrader;
    private readonly DockerCodeRunner _dockerRunner;
    private readonly ILogger<SubmissionWorker> _logger;

    public SubmissionWorker(
        SubmissionQueue queue,
        IServiceScopeFactory scopeFactory,
        IHubContext<GradingHub> hubContext,
        SqlGraderService sqlGrader,
        DockerCodeRunner dockerRunner,
        ILogger<SubmissionWorker> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _hubContext = hubContext;
        _sqlGrader = sqlGrader;
        _dockerRunner = dockerRunner;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var submissionId in _queue.DequeueAllAsync(stoppingToken))
        {
            try
            {
                await ProcessSubmissionAsync(submissionId, stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi chấm bài nộp {SubmissionId}", submissionId);
            }
        }
    }

    private async Task ProcessSubmissionAsync(int submissionId, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var submission = await db.Submissions
            .Include(s => s.Question)
            .ThenInclude(q => q.TestCases)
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
            var source = submission.SourceCode ?? "";
            var result = lang == "sql"
                ? await _sqlGrader.GradeAsync(source, submission.Question.TestCases, ct)
                : await _dockerRunner.RunAsync(lang, source, submission.Question.TestCases, ct);

            submission.Status = result.OverallStatus;
            submission.ExecutionTimeMs = result.MaxExecutionTimeMs;
            submission.MemoryUsedKb = result.MemoryUsedKb;
            submission.Score = result.TotalCount > 0
                ? Math.Round(submission.Question.MaxScore * result.PassedCount / result.TotalCount, 2)
                : 0m;
            submission.AiFeedbackJson = JsonSerializer.Serialize(new
            {
                result.PassedCount,
                result.TotalCount,
                Details = result.Details
            });
        }
        else
        {
            // TODO: Gọi AI LLM chấm theo Question.RubricJson
            await Task.Delay(500, ct);
            submission.Status = SubmissionStatus.AiGradedPendingReview;
            submission.Score = submission.Question.MaxScore * 0.8m;
            submission.AiFeedbackJson = """{"summary":"Đáp án đúng ý chính, chờ giáo viên duyệt."}""";
        }

        await db.SaveChangesAsync(ct);
        await NotifyAsync(submission, ct);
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

