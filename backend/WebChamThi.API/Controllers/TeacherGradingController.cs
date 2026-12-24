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

    private async Task<bool> CanManageSubmissionAsync(Submission sub, CancellationToken ct)
    {
        if (sub.Question.ExamId.HasValue)
            return await _scope.CanManageExamAsync(ActorId, ActorRole, sub.Question.ExamId.Value, ct);
        if (sub.AssignmentId.HasValue)
            return await _scope.CanManageAssignmentAsync(ActorId, ActorRole, sub.AssignmentId.Value, ct);
        return ActorRole is "Teacher" or "TeachingAssistant" or "Admin";
    }

    private static async Task<string> ReadSubmissionContentAsync(Submission sub, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(sub.SourceFilePath) && System.IO.File.Exists(sub.SourceFilePath))
        {
            const int maxPreviewChars = 200_000;
            using var reader = new StreamReader(sub.SourceFilePath);
            var buffer = new char[maxPreviewChars];
            var read = await reader.ReadBlockAsync(buffer, 0, maxPreviewChars);
            var text = new string(buffer, 0, read);
            if (!reader.EndOfStream)
                text += "\n... [File quá lớn, chỉ hiển thị 200.000 ký tự đầu]";
            return text;
        }
        return sub.SourceCode ?? sub.EssayAnswer ?? "";
    }

    // Xem chi tiết bài làm của sinh viên (Source Code / Tự luận / Cảnh báo AI)
    [HttpGet("submissions/{submissionId:int}")]
    public async Task<IActionResult> GetSubmissionDetail(int submissionId, CancellationToken ct)
    {
        var sub = await _db.Submissions.AsNoTracking()
            .Include(s => s.Question)
            .Include(s => s.Student)
            .FirstOrDefaultAsync(s => s.Id == submissionId, ct);

        if (sub is null) return NotFound("Không tìm thấy bài nộp.");
        if (!await CanManageSubmissionAsync(sub, ct)) return Forbid();

        var sourceContent = await ReadSubmissionContentAsync(sub, ct);
        var aiWarnings = new List<object>();
        var proctorCount = 0;

        if (sub.Question.ExamId is int examId)
        {
            var logs = await _db.ProctorLogs.AsNoTracking()
                .Where(p => p.ExamId == examId && p.StudentId == sub.StudentId)
                .OrderByDescending(p => p.CreatedAt)
                .Select(p => new { p.EventType, p.Details, p.CreatedAt })
                .ToListAsync(ct);

            proctorCount = logs.Count(l => l.EventType != "AiCodeSuspicion");
            aiWarnings = logs
                .Where(l => l.EventType == "AiCodeSuspicion" &&
                    (l.Details == null || l.Details.Contains($"Câu #{sub.QuestionId}:") || !l.Details.Contains("Câu #")))
                .Select(l => (object)new { l.Details, l.CreatedAt })
                .ToList();
        }

        return Ok(new
        {
            sub.Id,
            sub.QuestionId,
            QuestionTitle = sub.Question.Title,
            QuestionType = sub.Question.Type.ToString(),
            MaxScore = sub.Question.MaxScore,
            sub.StudentId,
            StudentName = sub.Student.FullName,
            StudentUsername = sub.Student.Username,
            sub.Language,
            SourceCode = sourceContent,
            sub.EssayAnswer,
            Status = sub.Status.ToString(),
            sub.OriginalScore,
            sub.Score,
            sub.ExecutionTimeMs,
            sub.MemoryUsedKb,
            sub.TestVersionUsed,
            sub.AiFeedbackJson,
            sub.IsApprovedByTeacher,
            sub.SubmittedAt,
            ProctorViolationCount = proctorCount,
            AiWarnings = aiWarnings
        });
    }

    // So sánh song song 2 bài nộp nghi đạo văn
    [HttpGet("plagiarism/compare")]
    public async Task<IActionResult> ComparePlagiarismPair(
        [FromQuery] int submissionA,
        [FromQuery] int submissionB,
        CancellationToken ct)
    {
        var subA = await _db.Submissions.AsNoTracking()
            .Include(s => s.Question)
            .Include(s => s.Student)
            .FirstOrDefaultAsync(s => s.Id == submissionA, ct);
        var subB = await _db.Submissions.AsNoTracking()
            .Include(s => s.Question)
            .Include(s => s.Student)
            .FirstOrDefaultAsync(s => s.Id == submissionB, ct);

        if (subA is null || subB is null) return NotFound("Không tìm thấy bài nộp để so sánh.");
        if (!await CanManageSubmissionAsync(subA, ct) || !await CanManageSubmissionAsync(subB, ct))
            return Forbid();

        var codeA = await ReadSubmissionContentAsync(subA, ct);
        var codeB = await ReadSubmissionContentAsync(subB, ct);
        var sim = _plagiarism.DetectSimilarities(
            new[] { (subA.Id, subA.StudentId, (string?)codeA), (subB.Id, subB.StudentId, (string?)codeB) },
            thresholdPercent: 0);
        var similarityPercent = sim.FirstOrDefault()?.SimilarityPercent ?? 0;

        return Ok(new
        {
            SimilarityPercent = similarityPercent,
            QuestionTitle = subA.Question.Title,
            SubmissionA = new
            {
                subA.Id,
                subA.StudentId,
                StudentName = subA.Student.FullName,
                StudentUsername = subA.Student.Username,
                subA.Language,
                Status = subA.Status.ToString(),
                subA.Score,
                subA.SubmittedAt,
                SourceCode = codeA
            },
            SubmissionB = new
            {
                subB.Id,
                subB.StudentId,
                StudentName = subB.Student.FullName,
                StudentUsername = subB.Student.Username,
                subB.Language,
                Status = subB.Status.ToString(),
                subB.Score,
                subB.SubmittedAt,
                SourceCode = codeB
            }
        });
    }

    public record RejudgeRequest(string? Reason);

    // Chấm lại (Rejudge) toàn bộ bài nộp của 1 câu hỏi khi giảng viên/trợ giảng sửa test case
    [HttpPost("rejudge/{questionId:int}")]
    public async Task<IActionResult> RejudgeQuestion(int questionId, [FromBody] RejudgeRequest? req = null, CancellationToken ct = default)
    {
        var question = await _db.Questions.FirstOrDefaultAsync(q => q.Id == questionId, ct);
        if (question is null) return NotFound("Không tìm thấy câu hỏi.");
        if (question.ExamId.HasValue)
        {
            if (!await _scope.CanManageExamAsync(ActorId, ActorRole, question.ExamId.Value, ct))
                return Forbid();
        }
        else if (ActorRole != "Admin")
        {
            var assignmentIds = await _db.AssignmentQuestions.AsNoTracking()
                .Where(aq => aq.QuestionId == questionId)
                .Select(aq => aq.AssignmentId)
                .ToListAsync(ct);
            if (assignmentIds.Count > 0)
            {
                var managesAny = false;
                foreach (var aid in assignmentIds)
                {
                    if (await _scope.CanManageAssignmentAsync(ActorId, ActorRole, aid, ct))
                    {
                        managesAny = true;
                        break;
                    }
                }
                if (!managesAny) return Forbid();
            }
        }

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
        if (!await CanManageSubmissionAsync(sub, ct))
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
        var question = await _db.Questions.AsNoTracking()
            .FirstOrDefaultAsync(q => q.Id == questionId, ct);
        if (question is null) return NotFound("Không tìm thấy câu hỏi.");
        if (question.ExamId.HasValue && !await _scope.CanManageExamAsync(ActorId, ActorRole, question.ExamId.Value, ct))
            return Forbid();

        var subs = await _db.Submissions.AsNoTracking()
            .Where(s => s.QuestionId == questionId && (s.SourceCode != null || s.SourceFilePath != null))
            .ToListAsync(ct);

        var loaded = new List<(int Id, int StudentId, string? Code)>(subs.Count);
        foreach (var s in subs)
        {
            if (ActorRole != "Admin" && s.AssignmentId.HasValue &&
                !await _scope.CanManageAssignmentAsync(ActorId, ActorRole, s.AssignmentId.Value, ct))
                continue;

            var code = await ReadSubmissionContentAsync(s, ct);
            if (!string.IsNullOrWhiteSpace(code) && !code.StartsWith("[File stored on disk:", StringComparison.Ordinal))
                loaded.Add((s.Id, s.StudentId, code));
        }

        var pairs = _plagiarism.DetectSimilarities(loaded, threshold);
        return Ok(pairs);
    }

    [HttpGet("audit-logs")]
    public async Task<IActionResult> GetAuditLogs(
        [FromQuery] string? action = null,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        var query = _db.AuditLogs.AsNoTracking();
        if (ActorRole != "Admin")
            query = query.Where(a => a.ActorUserId == ActorId);
        if (!string.IsNullOrWhiteSpace(action))
            query = query.Where(a => a.Action == action.Trim());
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(a =>
                a.ActorUser.Username.ToLower().Contains(term)
                || a.Action.ToLower().Contains(term)
                || a.TargetEntity.ToLower().Contains(term)
                || (a.Details != null && a.Details.ToLower().Contains(term)));
        }

        var logs = await query
            .OrderByDescending(a => a.CreatedAt)
            .Take(200)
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
