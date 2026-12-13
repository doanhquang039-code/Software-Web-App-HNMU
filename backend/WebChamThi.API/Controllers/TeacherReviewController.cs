using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;

namespace WebChamThi.API.Controllers;

[ApiController]
[Authorize(Roles = "Teacher,Admin")]
[Route("api/teacher/reviews")]
public class TeacherReviewController : ControllerBase
{
    private readonly AppDbContext _db;

    public TeacherReviewController(AppDbContext db) => _db = db;

    [HttpGet("pending")]
    public async Task<IActionResult> GetPendingReviews(CancellationToken ct)
    {
        var list = await _db.Submissions
            .AsNoTracking()
            .Where(s => s.Status == SubmissionStatus.AiGradedPendingReview && !s.IsApprovedByTeacher)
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
        var list = await _db.Submissions
            .AsNoTracking()
            .Where(s => s.IsApprovedByTeacher && s.Question.Type == QuestionType.Essay)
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
        if (req.FinalScore < 0 || req.FinalScore > submission.Question.MaxScore)
            return BadRequest($"Điểm phải nằm trong khoảng 0 đến {submission.Question.MaxScore}.");

        submission.OriginalScore ??= submission.Score;
        submission.Score = req.FinalScore;
        submission.IsApprovedByTeacher = true;
        submission.Status = SubmissionStatus.Completed;

        await _db.SaveChangesAsync(ct);
        return Ok(new { submission.Id, submission.OriginalScore, submission.Score, Status = submission.Status.ToString(), submission.IsApprovedByTeacher });
    }
}

