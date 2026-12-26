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
    private readonly string _submissionDir;

    public SubmissionsController(AppDbContext db, SubmissionQueue queue, IConfiguration? config = null)
    {
        _db = db;
        _queue = queue;
        _submissionDir = config?["Storage:SubmissionDir"]
            ?? Path.Combine(AppContext.BaseDirectory, "storage", "submissions");
    }

    public record CreateSubmissionRequest(
        int QuestionId,
        int StudentId,
        string? Language,
        string? SourceCode,
        string? EssayAnswer,
        int? AssignmentId = null,
        EditorTelemetry? Telemetry = null);

    [HttpPost]
    [EnableRateLimiting("SubmitPolicy")]
    public Task<IActionResult> Submit([FromBody] CreateSubmissionRequest req, CancellationToken ct)
        => SubmitCoreAsync(req, sourceFilePath: null, ct);

    private async Task<IActionResult> SubmitCoreAsync(
        CreateSubmissionRequest req, string? sourceFilePath, CancellationToken ct)
    {
        var question = await _db.Questions.AsNoTracking()
            .Include(q => q.Exam)
            .FirstOrDefaultAsync(q => q.Id == req.QuestionId, ct);
        if (question is null) return NotFound("Không tìm thấy câu hỏi.");

        var studentIdClaim = User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = User?.FindFirstValue(ClaimTypes.Role);
        var studentId = int.TryParse(studentIdClaim, out var uid) ? uid : req.StudentId;
        var now = DateTime.UtcNow;
        var isLate = false;
        var latePenaltyPercent = 0m;

        if (req.AssignmentId.HasValue)
        {
            var assignment = await _db.Assignments.AsNoTracking()
                .Where(a => a.Id == req.AssignmentId.Value)
                .Select(a => new
                {
                    a.Id,
                    a.ClassroomId,
                    a.OpensAt,
                    a.DueAt,
                    a.LateDueAt,
                    a.LatePenaltyPercent,
                    a.IsPublished,
                    HasQuestion = a.AssignmentQuestions.Any(aq => aq.QuestionId == req.QuestionId)
                })
                .FirstOrDefaultAsync(ct);
            if (assignment is null) return NotFound("Không tìm thấy assignment.");
            if (!assignment.HasQuestion)
                return BadRequest("Câu hỏi không thuộc assignment này.");
            if (!assignment.IsPublished)
                return BadRequest("Assignment chưa được công bố.");
            if (now < assignment.OpensAt)
                return BadRequest("Assignment chưa mở.");
            if (assignment.LateDueAt.HasValue && now > assignment.LateDueAt.Value)
                return BadRequest("Đã quá hạn nộp assignment.");
            if (!assignment.LateDueAt.HasValue && now > assignment.DueAt)
                return BadRequest("Đã quá hạn nộp assignment.");

            if (role == "Student")
            {
                var approved = await _db.ClassroomStudents.AnyAsync(
                    cs => cs.ClassroomId == assignment.ClassroomId
                        && cs.StudentId == studentId
                        && cs.Status == EnrollmentStatus.Approved,
                    ct);
                if (!approved) return Forbid();
            }

            isLate = now > assignment.DueAt;
            latePenaltyPercent = isLate ? assignment.LatePenaltyPercent : 0m;
        }

        // 0. Nếu câu hỏi thuộc đề thi của lớp học, sinh viên phải là thành viên đã được duyệt (Approved)
        if (role == "Student" && question.Exam?.ClassroomId is int classId)
        {
            var isMember = await _db.ClassroomStudents.AnyAsync(
                cs => cs.ClassroomId == classId && cs.StudentId == studentId && cs.Status == EnrollmentStatus.Approved, ct);
            if (!isMember) return Forbid();
        }

        // 0b. Khóa nộp bài nếu sinh viên vi phạm chống gian lận >= 5 lần trong kỳ thi chính thức
        if (role == "Student" && question.Exam is { IsPractice: false } exam)
        {
            var violations = await _db.ProctorLogs.CountAsync(
                p => p.ExamId == exam.Id && p.StudentId == studentId && p.EventType != "AiCodeSuspicion", ct);
            if (violations >= 5)
                return BadRequest("Bài thi đã bị khóa do vượt quá số lần vi phạm quy chế (>= 5 lần).");
        }

        // 1. Kiểm tra khung giờ kỳ thi & hạn nộp theo giờ Server
        if (role == "Student" && question.Exam is { EndTime: var endTime, StartTime: var startTime }
            && endTime > DateTime.MinValue
            && (now < startTime || now > endTime))
            return BadRequest("Kỳ thi chưa mở hoặc đã kết thúc.");

        if (question.DueAt.HasValue && now > question.DueAt.Value)
            return BadRequest("Đã quá hạn nộp bài.");

        // 2. Kiểm tra ngôn ngữ cho phép (với bài Code)
        if (question.Type == QuestionType.Code)
        {
            if (string.IsNullOrWhiteSpace(req.Language))
                return BadRequest("Vui lòng chọn ngôn ngữ lập trình.");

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
            SourceFilePath = sourceFilePath,
            EssayAnswer = req.EssayAnswer,
            Status = SubmissionStatus.Pending,
            TestVersionUsed = question.TestVersion,
            AssignmentId = req.AssignmentId,
            IsLate = isLate,
            LatePenaltyPercent = latePenaltyPercent,
            SubmittedAt = now
        };

        _db.Submissions.Add(submission);

        // Phân tích nghi vấn code AI khi làm bài thi chính thức (không áp dụng lúc ôn tập)
        if (question.Exam is { IsPractice: false } officialExam && question.Type == QuestionType.Code)
        {
            var detector = HttpContext?.RequestServices?.GetService<AiCodeDetectorService>() ?? new AiCodeDetectorService();
            var suspicion = detector.Analyze(req.SourceCode, req.Language, req.Telemetry);
            if (suspicion.Level != "None")
            {
                _db.ProctorLogs.Add(new ProctorLog
                {
                    ExamId = officialExam.Id,
                    StudentId = studentId,
                    EventType = "AiCodeSuspicion",
                    Details = $"[{suspicion.Score}% - {suspicion.Level}] Câu #{question.Id}: {string.Join("; ", suspicion.Reasons)}",
                    IpAddress = HttpContext?.Connection.RemoteIpAddress?.ToString(),
                    CreatedAt = now
                });
            }
        }

        await _db.SaveChangesAsync(ct);

        var queuePos = await _queue.EnqueueAsync(submission.Id, ct);
        submission.QueuePosition = queuePos;
        await _db.SaveChangesAsync(ct);

        return Accepted(new { submission.Id, Status = submission.Status.ToString(), QueuePosition = queuePos });
    }

    public record RunCustomRequest(string Language, string SourceCode, string? CustomInput, int? QuestionId = null);

    // Chạy thử với Custom Input: không lưu DB, không tốn lượt nộp
    [HttpPost("run-custom")]
    [EnableRateLimiting("SubmitPolicy")]
    public async Task<IActionResult> RunCustom(
        [FromBody] RunCustomRequest req,
        [FromServices] Services.Grading.DockerCodeRunner dockerRunner,
        [FromServices] Services.Grading.SqlGraderService sqlGrader,
        CancellationToken ct)
    {
        var lang = req.Language.Trim().ToLowerInvariant();
        if (lang == "sql")
        {
            string? initSql = req.CustomInput;
            if (string.IsNullOrWhiteSpace(initSql) && req.QuestionId.HasValue)
            {
                initSql = await _db.TestCases.AsNoTracking()
                    .Where(t => t.QuestionId == req.QuestionId.Value && !t.IsHidden)
                    .Select(t => t.Input)
                    .FirstOrDefaultAsync(ct);
            }
            var sqlRes = await sqlGrader.RunSingleAsync(req.SourceCode, initSql, ct);
            return Ok(new { Status = sqlRes.Success ? "Success" : "RuntimeError", sqlRes.Output, sqlRes.Error, sqlRes.ElapsedMs });
        }

        var res = await dockerRunner.RunCustomAsync(lang, req.SourceCode, req.CustomInput ?? "", ct);
        return Ok(new { res.Status, res.Output, res.Error, res.ElapsedMs });
    }

    public record UploadSubmissionRequest(
        int QuestionId,
        string? Language,
        IFormFile File,
        int? AssignmentId = null);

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

        // File <= 512KB đọc vào DB; file lớn (> 512KB, tối đa 1GB) stream thẳng ra đĩa tránh tràn RAM
        const int inlineLimit = 512 * 1024;
        if (req.File.Length <= inlineLimit)
        {
            using var reader = new StreamReader(req.File.OpenReadStream());
            var sourceCode = await reader.ReadToEndAsync(ct);
            return await Submit(
                new CreateSubmissionRequest(req.QuestionId, 0, lang, sourceCode, null, req.AssignmentId),
                ct);
        }

        Directory.CreateDirectory(_submissionDir);
        var savedPath = Path.Combine(_submissionDir, $"{Guid.NewGuid():N}{ext}");
        try
        {
            await using (var fs = new FileStream(savedPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await req.File.CopyToAsync(fs, ct);
            }

            // Truyền trực tiếp savedPath trước khi enqueue tránh race condition với SubmissionWorker
            var res = await SubmitCoreAsync(
                new CreateSubmissionRequest(req.QuestionId, 0, lang, $"[File stored on disk: {req.File.FileName}]", null, req.AssignmentId),
                savedPath,
                ct);

            if (res is not AcceptedResult)
                TryDeleteFile(savedPath);
            return res;
        }
        catch
        {
            TryDeleteFile(savedPath);
            throw;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
        catch { /* ignore cleanup failure */ }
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
        if (role is "Teacher" or "TeachingAssistant" && int.TryParse(uidStr, out var staffId))
        {
            var canManage = await CanStaffViewSubmissionAsync(id, staffId, role, ct);
            if (!canManage) return Forbid();
        }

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
        var role = User.FindFirstValue(ClaimTypes.Role);
        var raw = await _db.Submissions.AsNoTracking()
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
                IsPublished = s.Question.Exam == null || s.Question.Exam.IsPractice || s.Question.Exam.IsScorePublished,
                s.Score,
                s.ExecutionTimeMs,
                s.SubmittedAt
            })
            .ToListAsync(ct);

        var list = raw.Select(s => new
        {
            s.Id,
            s.QuestionId,
            s.QuestionTitle,
            s.Language,
            s.SourceCode,
            Status = (role == "Student" && !s.IsPublished) ? "Submitted" : s.Status,
            s.IsPublished,
            Score = (role == "Student" && !s.IsPublished) ? (decimal?)null : s.Score,
            s.ExecutionTimeMs,
            s.SubmittedAt
        });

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
        if (role is "Teacher" or "TeachingAssistant" && int.TryParse(uidStr, out var staffId))
        {
            var canManage = await CanStaffViewSubmissionAsync(id, staffId, role, ct);
            if (!canManage) return Forbid();
        }

        if (role == "Student" && !s.IsPublished)
            return Ok(new { s.Id, s.QuestionId, s.StudentId, s.Language, s.Status, IsPublished = false, Score = (decimal?)null, s.SubmittedAt });

        return Ok(s);
    }

    private async Task<bool> CanStaffViewSubmissionAsync(int submissionId, int staffId, string role, CancellationToken ct)
    {
        var meta = await _db.Submissions.AsNoTracking()
            .Where(s => s.Id == submissionId)
            .Select(s => new { s.Question.ExamId, s.AssignmentId })
            .FirstOrDefaultAsync(ct);
        if (meta is null) return false;

        var scope = new DataScopeService(_db);
        if (meta.ExamId.HasValue)
            return await scope.CanManageExamAsync(staffId, role, meta.ExamId.Value, ct);
        if (meta.AssignmentId.HasValue)
            return await scope.CanManageAssignmentAsync(staffId, role, meta.AssignmentId.Value, ct);
        return true;
    }
}

