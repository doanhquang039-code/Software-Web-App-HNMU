using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services;

namespace WebChamThi.API.Controllers;

[ApiController]
[Authorize(Roles = "Teacher,Admin")]
[Route("api/teacher/reviews")]
public class TeacherReviewController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly DataScopeService _scope;

    public TeacherReviewController(AppDbContext db, DataScopeService? scope = null)
    {
        _db = db;
        _scope = scope ?? new DataScopeService(db);
    }

    private int? TryGetActorId() =>
        int.TryParse(User?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    private string? ActorRole => User?.FindFirstValue(ClaimTypes.Role);

    [HttpGet("pending")]
    public async Task<IActionResult> GetPendingReviews(CancellationToken ct)
    {
        var actorId = TryGetActorId();
        var role = ActorRole;

        var query = _db.Submissions
            .AsNoTracking()
            .Where(s => s.Status == SubmissionStatus.AiGradedPendingReview && !s.IsApprovedByTeacher);

        if (role != "Admin" && actorId.HasValue)
        {
            query = query.Where(s =>
                (s.Question.Exam != null && (s.Question.Exam.CreatedById == actorId.Value || (s.Question.Exam.Classroom != null && s.Question.Exam.Classroom.TeacherId == actorId.Value))) ||
                (s.Assignment != null && (s.Assignment.CreatedById == actorId.Value || s.Assignment.Classroom.TeacherId == actorId.Value)));
        }

        var list = await query
            .Select(s => new
            {
                s.Id,
                s.QuestionId,
                QuestionTitle = s.Question.Title,
                MaxScore = s.Question.MaxScore,
                s.StudentId,
                s.EssayAnswer,
                OriginalAiScore = s.OriginalScore ?? s.Score,
                SuggestedScore = s.Score,
                s.AiFeedbackJson,
                s.SubmittedAt
            })
            .ToListAsync(ct);

        return Ok(list);
    }

    // So sánh điểm AI gợi ý vs Điểm giáo viên đã duyệt
    [HttpGet("comparison")]
    public async Task<IActionResult> GetAiVsTeacherComparison(CancellationToken ct)
    {
        var actorId = TryGetActorId();
        var role = ActorRole;

        var query = _db.Submissions
            .AsNoTracking()
            .Where(s => s.IsApprovedByTeacher && s.Question.Type == QuestionType.Essay);

        if (role != "Admin" && actorId.HasValue)
        {
            query = query.Where(s =>
                (s.Question.Exam != null && (s.Question.Exam.CreatedById == actorId.Value || (s.Question.Exam.Classroom != null && s.Question.Exam.Classroom.TeacherId == actorId.Value))) ||
                (s.Assignment != null && (s.Assignment.CreatedById == actorId.Value || s.Assignment.Classroom.TeacherId == actorId.Value)));
        }

        var list = await query
            .OrderByDescending(s => s.SubmittedAt)
            .Take(50)
            .Select(s => new
            {
                s.Id,
                QuestionTitle = s.Question.Title,
                s.StudentId,
                AiScore = s.OriginalScore,
                TeacherScore = s.Score,
                Diff = (s.Score ?? 0m) - (s.OriginalScore ?? 0m),
                s.SubmittedAt
            })
            .ToListAsync(ct);

        return Ok(list);
    }

    public record ApproveScoreRequest(decimal FinalScore);

    [HttpPost("{submissionId:int}/approve")]
    public async Task<IActionResult> ApproveScore(int submissionId, [FromBody] ApproveScoreRequest req, CancellationToken ct)
    {
        var submission = await _db.Submissions
            .Include(s => s.Question)
            .FirstOrDefaultAsync(s => s.Id == submissionId, ct);

        if (submission is null) return NotFound();
        if (submission.Question.Type != QuestionType.Essay)
            return BadRequest("Chỉ bài tự luận (Essay) mới duyệt qua luồng AI Rubric.");

        var actorId = TryGetActorId();
        var role = ActorRole;
        if (role != "Admin" && actorId.HasValue)
        {
            if (submission.Question.ExamId.HasValue && !await _scope.CanManageExamAsync(actorId.Value, role, submission.Question.ExamId.Value, ct))
                return Forbid();
            if (submission.AssignmentId.HasValue && !await _scope.CanManageAssignmentAsync(actorId.Value, role, submission.AssignmentId.Value, ct))
                return Forbid();
        }

        if (req.FinalScore < 0 || req.FinalScore > submission.Question.MaxScore)
            return BadRequest($"Điểm phải nằm trong khoảng 0 đến {submission.Question.MaxScore}.");

        var prevScore = submission.Score;
        submission.OriginalScore ??= submission.Score;
        submission.Score = req.FinalScore;
        submission.IsApprovedByTeacher = true;
        submission.Status = SubmissionStatus.Completed;

        if (actorId.HasValue)
        {
            _db.AuditLogs.Add(new AuditLog
            {
                ActorUserId = actorId.Value,
                Action = "ApproveAiEssayScore",
                TargetEntity = "Submission",
                TargetId = submissionId,
                Details = $"AI: {submission.OriginalScore}, {prevScore} -> {req.FinalScore}"
            });
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new { submission.Id, submission.OriginalScore, submission.Score, Status = submission.Status.ToString(), submission.IsApprovedByTeacher });
    }
}

