using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services;

namespace WebChamThi.API.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class SubmissionsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly SubmissionQueue _queue;

    public SubmissionsController(AppDbContext db, SubmissionQueue queue)
    {
        _db = db;
        _queue = queue;
    }

    public record CreateSubmissionRequest(
        int QuestionId,
        int StudentId,
        string? Language,
        string? SourceCode,
        string? EssayAnswer);

    [HttpPost]
    [EnableRateLimiting("SubmitPolicy")]
    public async Task<IActionResult> Submit([FromBody] CreateSubmissionRequest req, CancellationToken ct)
    {
        var question = await _db.Questions.AsNoTracking()
            .Include(q => q.Exam)
            .FirstOrDefaultAsync(q => q.Id == req.QuestionId, ct);
        if (question is null) return NotFound("Không tìm thấy câu hỏi.");

        var studentIdClaim = User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = User?.FindFirstValue(ClaimTypes.Role);
        var studentId = int.TryParse(studentIdClaim, out var uid) ? uid : req.StudentId;
        var now = DateTime.UtcNow;

        // 0. Nếu câu hỏi thuộc đề thi của lớp học, sinh viên phải là thành viên đã được duyệt (Approved)
        if (role == "Student" && question.Exam?.ClassroomId is int classId)
        {
            var isMember = await _db.ClassroomStudents.AnyAsync(
                cs => cs.ClassroomId == classId && cs.StudentId == studentId && cs.Status == EnrollmentStatus.Approved, ct);
            if (!isMember) return Forbid();
        }

        // 1. Kiểm tra hạn nộp theo giờ Server
        if (question.DueAt.HasValue && now > question.DueAt.Value)
            return BadRequest("Đã quá hạn nộp bài.");

        // 2. Kiểm tra ngôn ngữ cho phép (với bài Code)
        if (question.Type == QuestionType.Code && !string.IsNullOrWhiteSpace(req.Language))
        {
            var allowed = question.AllowedLanguages.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (allowed.Length > 0 && !allowed.Contains(req.Language.Trim(), StringComparer.OrdinalIgnoreCase))
                return BadRequest($"Ngôn ngữ '{req.Language}' không được phép cho bài này.");
        }

        // 3. Kiểm tra Rate Limit (tối thiểu 5 giây giữa 2 lần nộp)
        var lastSubmitted = await _db.Submissions.AsNoTracking()
            .Where(s => s.StudentId == studentId && s.QuestionId == req.QuestionId)
            .OrderByDescending(s => s.SubmittedAt)
            .Select(s => (DateTime?)s.SubmittedAt)
            .FirstOrDefaultAsync(ct);

        if (lastSubmitted.HasValue && (now - lastSubmitted.Value).TotalSeconds < 5)
            return StatusCode(429, "Bạn nộp quá nhanh. Vui lòng đợi 5 giây trước khi nộp lại.");

        // 4. Kiểm tra số lần nộp tối đa
        if (question.MaxSubmissions.HasValue)
        {
            var count = await _db.Submissions.CountAsync(s => s.StudentId == studentId && s.QuestionId == req.QuestionId, ct);
            if (count >= question.MaxSubmissions.Value)
                return BadRequest($"Bạn đã đạt giới hạn tối đa {question.MaxSubmissions.Value} lần nộp.");
        }

        var submission = new Submission
        {
            QuestionId = req.QuestionId,
            StudentId = studentId,
            Language = req.Language,
            SourceCode = req.SourceCode,
            EssayAnswer = req.EssayAnswer,
            Status = SubmissionStatus.Pending,
            TestVersionUsed = question.TestVersion,
            SubmittedAt = now
        };

        _db.Submissions.Add(submission);
        await _db.SaveChangesAsync(ct);

        var queuePos = await _queue.EnqueueAsync(submission.Id, ct);
        submission.QueuePosition = queuePos;
        await _db.SaveChangesAsync(ct);

        return Accepted(new { submission.Id, Status = submission.Status.ToString(), QueuePosition = queuePos });
    }

    public record UploadSubmissionRequest(int QuestionId, string? Language, IFormFile File);

    [HttpPost("upload")]
    [EnableRateLimiting("SubmitPolicy")]
    [RequestSizeLimit(1L * 1024 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 1L * 1024 * 1024 * 1024)]
    public async Task<IActionResult> UploadFile([FromForm] UploadSubmissionRequest req, CancellationToken ct)
    {
        const long maxBytes = 1L * 1024 * 1024 * 1024; // 1GB
        if (req.File is null || req.File.Length == 0)
            return BadRequest("Vui lòng chọn file hợp lệ.");
        if (req.File.Length > maxBytes)
            return BadRequest("Dung lượng file vượt quá giới hạn 1GB.");

        var ext = Path.GetExtension(req.File.FileName).ToLowerInvariant();
        var inferredLang = ext switch
        {
            ".cpp" or ".cc" or ".cxx" => "cpp",
            ".py" => "python",
            ".sql" => "sql",
            ".java" => "java",
            ".js" => "javascript",
            ".txt" => req.Language,
            _ => null
        };

        var lang = !string.IsNullOrWhiteSpace(req.Language) ? req.Language : inferredLang;
        if (string.IsNullOrWhiteSpace(lang))
            return BadRequest("Định dạng file không được hỗ trợ (chấp nhận .cpp, .py, .sql, .java, .js, .txt).");

        using var reader = new StreamReader(req.File.OpenReadStream());
        var sourceCode = await reader.ReadToEndAsync(ct);

        return await Submit(
            new CreateSubmissionRequest(req.QuestionId, 0, lang, sourceCode, null),
            ct);
    }

    // Xem chi tiết từng test case (luôn ẩn Input/Output của Hidden test case với sinh viên)
    [HttpGet("{id:int}/details")]
    public async Task<IActionResult> GetDetails(int id, CancellationToken ct)
    {
        var uidStr = User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = User?.FindFirstValue(ClaimTypes.Role);
        var isTeacher = role is "Teacher" or "TeachingAssistant" or "Admin";

        var sub = await _db.Submissions.AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => new
            {
                s.Id,
                s.StudentId,
                s.QuestionId,
                Status = s.Status.ToString(),
                IsPublished = s.Question.Exam == null || s.Question.Exam.IsPractice || s.Question.Exam.IsScorePublished,
                s.Score,
                s.ExecutionTimeMs,
                s.TestVersionUsed,
                Results = s.Results.Select(r => new
                {
                    r.TestCaseId,
                    Status = r.Status.ToString(),
                    r.ExecutionTimeMs,
                    r.TestCase.IsHidden,
                    Input = (!r.TestCase.IsHidden || isTeacher) ? r.TestCase.Input : "[Hidden]",
                    ExpectedOutput = (!r.TestCase.IsHidden || isTeacher) ? r.TestCase.ExpectedOutput : "[Hidden]",
                    ErrorMessage = (!r.TestCase.IsHidden || isTeacher) ? r.ErrorMessage : null
                })
            })
            .FirstOrDefaultAsync(ct);

        if (sub is null) return NotFound();
        if (role == "Student" && int.TryParse(uidStr, out var uid) && sub.StudentId != uid)
            return Forbid();

        // Nếu chưa công bố điểm, ẩn điểm & kết quả hidden test với Sinh viên
        if (role == "Student" && !sub.IsPublished)
        {
            return Ok(new
            {
                sub.Id,
                sub.StudentId,
                sub.QuestionId,
                sub.Status,
                IsPublished = false,
                Score = (decimal?)null,
                sub.ExecutionTimeMs,
                sub.TestVersionUsed,
                Results = sub.Results.Where(r => !r.IsHidden)
            });
        }

        return Ok(sub);
    }

    [HttpGet("my")]
    public async Task<IActionResult> GetMySubmissions(CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var list = await _db.Submissions.AsNoTracking()
            .Where(s => s.StudentId == uid)
            .OrderByDescending(s => s.SubmittedAt)
            .Take(50)
            .Select(s => new
            {
                s.Id,
                s.QuestionId,
                QuestionTitle = s.Question.Title,
                s.Language,
                s.SourceCode,
                Status = s.Status.ToString(),
                s.Score,
                s.ExecutionTimeMs,
                s.SubmittedAt
            })
            .ToListAsync(ct);

        return Ok(list);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var uidStr = User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = User?.FindFirstValue(ClaimTypes.Role);

        var s = await _db.Submissions
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.QuestionId,
                x.StudentId,
                x.Language,
                Status = x.Status.ToString(),
                IsPublished = x.Question.Exam == null || x.Question.Exam.IsPractice || x.Question.Exam.IsScorePublished,
                x.Score,
                x.ExecutionTimeMs,
                x.MemoryUsedKb,
                x.AiFeedbackJson,
                x.IsApprovedByTeacher,
                x.SubmittedAt
            })
            .FirstOrDefaultAsync(ct);

        if (s is null) return NotFound();
        if (role == "Student" && int.TryParse(uidStr, out var uid) && s.StudentId != uid)
            return Forbid();

        if (role == "Student" && !s.IsPublished)
            return Ok(new { s.Id, s.QuestionId, s.StudentId, s.Language, s.Status, IsPublished = false, Score = (decimal?)null, s.SubmittedAt });

        return Ok(s);
    }
}

