using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services;

namespace WebChamThi.API.Controllers;

[ApiController]
[Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
[Route("api/teacher/grading")]
public class TeacherGradingController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly SubmissionQueue _queue;
    private readonly PlagiarismService _plagiarism;
    private readonly DataScopeService _scope;

    public TeacherGradingController(AppDbContext db, SubmissionQueue queue, PlagiarismService plagiarism, DataScopeService? scope = null)
    {
        _db = db;
        _queue = queue;
        _plagiarism = plagiarism;
        _scope = scope ?? new DataScopeService(db);
    }

    private int ActorId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string? ActorRole => User.FindFirstValue(ClaimTypes.Role);

    public record RejudgeRequest(string? Reason);

    // Chấm lại (Rejudge) toàn bộ bài nộp của 1 câu hỏi khi giảng viên/trợ giảng sửa test case
    [HttpPost("rejudge/{questionId:int}")]
    public async Task<IActionResult> RejudgeQuestion(int questionId, [FromBody] RejudgeRequest? req = null, CancellationToken ct = default)
    {
        var question = await _db.Questions.FirstOrDefaultAsync(q => q.Id == questionId, ct);
        if (question is null) return NotFound("Không tìm thấy câu hỏi.");
        if (question.ExamId.HasValue && !await _scope.CanManageExamAsync(ActorId, ActorRole, question.ExamId.Value, ct))
            return Forbid();

        question.TestVersion++;
        var submissions = await _db.Submissions
            .Where(s => s.QuestionId == questionId)
            .ToListAsync(ct);

        foreach (var s in submissions)
        {
            s.Status = SubmissionStatus.Pending;
            s.TestVersionUsed = question.TestVersion;
        }

        _db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = ActorId,
            Action = "RejudgeQuestion",
            TargetEntity = "Question",
            TargetId = questionId,
            Details = $"Rejudged {submissions.Count} submissions (v{question.TestVersion}). Reason: {req?.Reason ?? "N/A"}"
        });

        await _db.SaveChangesAsync(ct);

        foreach (var s in submissions)
            await _queue.EnqueueAsync(s.Id, ct);

        return Ok(new { QuestionId = questionId, TestVersion = question.TestVersion, RequeuedCount = submissions.Count });
    }

    public record OverrideScoreRequest(decimal Score, string? Reason);

    // Chỉnh điểm thủ công: CHỈ Giảng viên & Admin (lưu điểm gốc OriginalScore, không ghi đè mất dấu)
    [HttpPost("submissions/{submissionId:int}/override-score")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> OverrideScore(int submissionId, [FromBody] OverrideScoreRequest req, CancellationToken ct)
    {
        var sub = await _db.Submissions.Include(s => s.Question).FirstOrDefaultAsync(s => s.Id == submissionId, ct);
        if (sub is null) return NotFound();
        if (sub.Question.ExamId.HasValue && !await _scope.CanManageExamAsync(ActorId, ActorRole, sub.Question.ExamId.Value, ct))
            return Forbid();
        if (req.Score < 0 || req.Score > sub.Question.MaxScore)
            return BadRequest($"Điểm phải từ 0 đến {sub.Question.MaxScore}.");

        sub.OriginalScore ??= sub.Score;
        var prevScore = sub.Score;
        sub.Score = req.Score;
        sub.IsApprovedByTeacher = true;

        _db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = ActorId,
            Action = "OverrideScore",
            TargetEntity = "Submission",
            TargetId = submissionId,
            Details = $"Original: {sub.OriginalScore}, {prevScore} -> {req.Score}. Reason: {req.Reason ?? "N/A"}"
        });

        await _db.SaveChangesAsync(ct);
        return Ok(new { sub.Id, sub.OriginalScore, sub.Score, sub.IsApprovedByTeacher });
    }

    // Kiểm tra đạo văn giữa các bài nộp của cùng 1 câu hỏi
    [HttpGet("plagiarism/{questionId:int}")]
    public async Task<IActionResult> CheckPlagiarism(int questionId, [FromQuery] double threshold = 75.0, CancellationToken ct = default)
    {
        var subs = await _db.Submissions.AsNoTracking()
            .Where(s => s.QuestionId == questionId && s.SourceCode != null)
            .Select(s => new { s.Id, s.StudentId, s.SourceCode })
            .ToListAsync(ct);

        var pairs = _plagiarism.DetectSimilarities(
            subs.Select(s => (s.Id, s.StudentId, s.SourceCode)),
            threshold);

        return Ok(pairs);
    }

    [HttpGet("audit-logs")]
    public async Task<IActionResult> GetAuditLogs(CancellationToken ct)
    {
        var logs = await _db.AuditLogs.AsNoTracking()
            .OrderByDescending(a => a.CreatedAt)
            .Take(100)
            .Select(a => new
            {
                a.Id,
                Actor = a.ActorUser.Username,
                a.Action,
                a.TargetEntity,
                a.TargetId,
                a.Details,
                a.CreatedAt
            })
            .ToListAsync(ct);
        return Ok(logs);
    }
}

