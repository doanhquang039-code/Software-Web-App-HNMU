using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;

namespace WebChamThi.API.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class ExamsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly Services.DataScopeService _scope;

    public ExamsController(AppDbContext db, Services.DataScopeService? scope = null)
    {
        _db = db;
        _scope = scope ?? new Services.DataScopeService(db);
    }

    [HttpGet("subjects")]
    public async Task<IActionResult> GetSubjects(CancellationToken ct)
        => Ok(await _db.Subjects.AsNoTracking().Select(s => new { s.Id, s.Code, s.Name }).ToListAsync(ct));

    // Sinh viên tự tạo Đề thi thử (Mock Exam) từ Ngân hàng câu hỏi theo Môn học
    [HttpPost("mock")]
    public async Task<IActionResult> CreateMockExam([FromBody] CreateMockExamRequest req, CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var query = _db.Questions.AsNoTracking().Where(q => q.IsInBank && q.Type == QuestionType.Code);
        if (req.SubjectId.HasValue)
            query = query.Where(q => q.SubjectId == req.SubjectId.Value);

        var pool = await query.Select(q => q.Id).ToListAsync(ct);
        if (pool.Count == 0) return BadRequest("Môn học này chưa có bài tập nào trong Ngân hàng.");

        var count = Math.Clamp(req.QuestionCount, 1, Math.Min(5, pool.Count));
        var picked = pool.OrderBy(_ => Random.Shared.Next()).Take(count).ToList();

        var now = DateTime.UtcNow;
        var exam = new Exam
        {
            Title = $"Thi thử Ôn tập ({DateTime.Now:dd/MM HH:mm})",
            Description = "Đề thi thử sinh tự động giúp ôn tập trước kỳ thi.",
            SubjectId = req.SubjectId,
            IsPractice = true,
            IsScorePublished = true,
            StartTime = now.AddMinutes(-1),
            EndTime = now.AddMinutes(req.DurationMinutes + 10),
            DurationMinutes = req.DurationMinutes,
            CreatedById = uid
        };

        var variant = new ExamVariant { VariantCode = "MOCK" };
        for (var i = 0; i < picked.Count; i++)
            variant.VariantQuestions.Add(new ExamVariantQuestion { QuestionId = picked[i], OrderIndex = i + 1 });

        exam.Variants.Add(variant);
        _db.Exams.Add(exam);
        await _db.SaveChangesAsync(ct);

        return Ok(new { exam.Id, exam.Title, QuestionCount = picked.Count });
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] int? subjectId, [FromQuery] int? classroomId, CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;

        var query = _db.Exams.AsNoTracking();
        if (subjectId.HasValue)
            query = query.Where(e => e.SubjectId == subjectId.Value);
        if (classroomId.HasValue)
            query = query.Where(e => e.ClassroomId == classroomId.Value);

        // Sinh viên chỉ thấy đề chung hoặc đề của lớp mình đã được giảng viên duyệt (Approved)
        if (role == "Student")
        {
            var approvedClassIds = _db.ClassroomStudents
                .Where(cs => cs.StudentId == uid && cs.Status == EnrollmentStatus.Approved)
                .Select(cs => cs.ClassroomId);

            query = query.Where(e => e.ClassroomId == null || approvedClassIds.Contains(e.ClassroomId.Value));
        }

        var exams = await query
            .Select(e => new
            {
                e.Id,
                e.Title,
                e.Description,
                StartTime = DateTime.SpecifyKind(e.StartTime, DateTimeKind.Utc),
                EndTime = DateTime.SpecifyKind(e.EndTime, DateTimeKind.Utc),
                e.DurationMinutes,
                e.SubjectId,
                SubjectName = e.Subject != null ? e.Subject.Name : null,
                e.ClassroomId,
                ClassroomName = e.Classroom != null ? $"{e.Classroom.Code} - {e.Classroom.Name}" : null
            })
            .ToListAsync(ct);

        return Ok(exams);
    }

    // Teacher/Admin tạo đề thi
    [HttpPost]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> Create([FromBody] CreateExamRequest req, CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (req.EndTime <= req.StartTime)
            return BadRequest("Thời gian kết thúc phải sau thời gian bắt đầu.");
        if (req.ClassroomId.HasValue && !await _scope.CanManageClassroomAsync(uid, role, req.ClassroomId.Value, ct))
            return Forbid();

        var exam = new Exam
        {
            Title = req.Title,
            Description = req.Description,
            SubjectId = req.SubjectId,
            ClassroomId = req.ClassroomId,
            IsPractice = req.IsPractice,
            StartTime = req.StartTime.ToUniversalTime(),
            EndTime = req.EndTime.ToUniversalTime(),
            DurationMinutes = req.DurationMinutes,
            CreatedById = uid
        };
        _db.Exams.Add(exam);
        await _db.SaveChangesAsync(ct);
        return Ok(new { exam.Id, exam.Title });
    }

    // Sinh nhiều Mã đề (101, 102, ...) từ Ngân hàng câu hỏi theo ma trận độ khó
    [HttpPost("{id:int}/generate-variants")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> GenerateVariants(int id, [FromBody] GenerateVariantsRequest req, CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (!await _scope.CanManageExamAsync(uid, role, id, ct))
            return Forbid();

        var exam = await _db.Exams.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (exam is null) return NotFound("Đề thi không tồn tại.");

        var bankQuery = _db.Questions.AsNoTracking().Where(q => q.IsInBank);
        if (req.SubjectId.HasValue) bankQuery = bankQuery.Where(q => q.SubjectId == req.SubjectId);

        var easyPool = await bankQuery.Where(q => q.Difficulty == QuestionDifficulty.Easy).Select(q => q.Id).ToListAsync(ct);
        var medPool = await bankQuery.Where(q => q.Difficulty == QuestionDifficulty.Medium).Select(q => q.Id).ToListAsync(ct);
        var hardPool = await bankQuery.Where(q => q.Difficulty == QuestionDifficulty.Hard).Select(q => q.Id).ToListAsync(ct);

        if (easyPool.Count < req.EasyCount || medPool.Count < req.MediumCount || hardPool.Count < req.HardCount)
            return BadRequest("Ngân hàng câu hỏi không đủ số lượng câu theo ma trận yêu cầu.");

        var createdVariants = new List<object>();
        for (var i = 0; i < req.VariantCount; i++)
        {
            var variant = new ExamVariant
            {
                ExamId = id,
                VariantCode = (101 + i).ToString()
            };

            var picked = easyPool.OrderBy(_ => Random.Shared.Next()).Take(req.EasyCount)
                .Concat(medPool.OrderBy(_ => Random.Shared.Next()).Take(req.MediumCount))
                .Concat(hardPool.OrderBy(_ => Random.Shared.Next()).Take(req.HardCount))
                .ToList();

            for (var idx = 0; idx < picked.Count; idx++)
            {
                variant.VariantQuestions.Add(new ExamVariantQuestion
                {
                    QuestionId = picked[idx],
                    OrderIndex = idx + 1
                });
            }

            _db.ExamVariants.Add(variant);
            createdVariants.Add(new { variant.VariantCode, QuestionIds = picked });
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new { ExamId = id, Variants = createdVariants });
    }

    // Teacher/Admin thêm câu hỏi vào đề
    [HttpPost("{id:int}/questions")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> AddQuestion(int id, [FromBody] CreateQuestionRequest req, CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (!await _scope.CanManageExamAsync(uid, role, id, ct))
            return Forbid();

        if (!await _db.Exams.AnyAsync(e => e.Id == id, ct)) return NotFound("Đề thi không tồn tại.");
        var q = new Question
        {
            ExamId = id,
            Title = req.Title,
            Content = req.Content,
            Type = Enum.Parse<QuestionType>(req.Type),
            MaxScore = req.MaxScore,
            OptionsJson = req.OptionsJson,
            CorrectOption = req.CorrectOption,
            RubricJson = req.RubricJson,
        };
        _db.Questions.Add(q);
        await _db.SaveChangesAsync(ct);
        return Ok(new { q.Id, q.Title });
    }

    // Trả đề thi cho thí sinh: kiểm tra đề đang mở + sinh viên đã được duyệt vào lớp, ẩn TestCase ẩn
    [HttpGet("{id:int}/take")]
    public async Task<IActionResult> GetExamForStudent(int id, CancellationToken ct)
    {
        var uidStr = User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var role = User?.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        var now = DateTime.UtcNow;

        var exam = await _db.Exams
            .AsNoTracking()
            .Where(e => e.Id == id)
            .Select(e => new
            {
                e.Id,
                e.Title,
                e.DurationMinutes,
                e.IsPractice,
                e.StartTime,
                e.EndTime,
                e.ClassroomId,
                Variants = e.Variants.OrderBy(v => v.Id).Select(v => new
                {
                    v.VariantCode,
                    Questions = v.VariantQuestions.OrderBy(vq => vq.OrderIndex).Select(vq => new
                    {
                        vq.Question.Id,
                        vq.Question.Title,
                        vq.Question.Content,
                        vq.Question.Type,
                        TypeStr = vq.Question.Type.ToString(),
                        vq.Question.MaxScore,
                        vq.Question.AllowedLanguages,
                        vq.Question.OptionsJson,
                        SampleTestCases = vq.Question.TestCases
                            .Where(t => !t.IsHidden)
                            .Select(t => new { t.Id, t.Input, t.ExpectedOutput })
                    })
                }).ToList(),
                Questions = e.Questions.Select(q => new
                {
                    q.Id,
                    q.Title,
                    q.Content,
                    Type = q.Type.ToString(),
                    q.MaxScore,
                    q.AllowedLanguages,
                    q.OptionsJson,
                    SampleTestCases = q.TestCases
                        .Where(t => !t.IsHidden)
                        .Select(t => new { t.Id, t.Input, t.ExpectedOutput })
                }).ToList()
            })
            .FirstOrDefaultAsync(ct);

        if (exam is null) return NotFound();

        if (role == "Student")
        {
            if (now < exam.StartTime || now > exam.EndTime)
                return Forbid();

            if (exam.ClassroomId.HasValue && int.TryParse(uidStr, out var sid))
            {
                var approved = await _db.ClassroomStudents.AnyAsync(
                    cs => cs.ClassroomId == exam.ClassroomId.Value && cs.StudentId == sid && cs.Status == EnrollmentStatus.Approved, ct);
                if (!approved) return Forbid();
            }
        }

        if (exam.Variants.Count > 0)
        {
            var studentId = int.TryParse(uidStr, out var sid) ? sid : 0;
            var assigned = exam.Variants[studentId % exam.Variants.Count];
            return Ok(new
            {
                exam.Id,
                exam.Title,
                exam.DurationMinutes,
                exam.IsPractice,
                assigned.VariantCode,
                Questions = assigned.Questions.Select(q => new
                {
                    q.Id,
                    q.Title,
                    q.Content,
                    Type = q.TypeStr,
                    q.MaxScore,
                    q.AllowedLanguages,
                    q.OptionsJson,
                    q.SampleTestCases
                })
            });
        }

        return Ok(new
        {
            exam.Id,
            exam.Title,
            exam.DurationMinutes,
            exam.IsPractice,
            VariantCode = (string?)null,
            exam.Questions
        });
    }

    // Công bố điểm kỳ thi (chỉ Teacher/Admin)
    [HttpPost("{id:int}/publish-scores")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> PublishScores(int id, [FromQuery] bool publish = true, CancellationToken ct = default)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (!await _scope.CanManageExamAsync(uid, role, id, ct))
            return Forbid();

        var exam = await _db.Exams.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (exam is null) return NotFound();

        exam.IsScorePublished = publish;
        _db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = uid,
            Action = publish ? "PublishScores" : "UnpublishScores",
            TargetEntity = "Exam",
            TargetId = id,
            Details = $"IsScorePublished = {publish}"
        });
        await _db.SaveChangesAsync(ct);
        return Ok(new { exam.Id, exam.IsScorePublished });
    }

    // Bảng điểm (Admin toàn hệ thống | Teacher lớp mình | TA lớp được mời)
    [HttpGet("{id:int}/results")]
    [Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
    public async Task<IActionResult> GetResults(int id, CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (!await _scope.CanManageExamAsync(uid, role, id, ct))
            return Forbid();

        var results = await _db.Submissions
            .AsNoTracking()
            .Where(s => s.Question.ExamId == id)
            .Select(s => new
            {
                s.Id,
                s.QuestionId,
                s.StudentId,
                StudentName = s.Student.FullName,
                QuestionTitle = s.Question.Title,
                Status = s.Status.ToString(),
                s.Score,
                s.ExecutionTimeMs,
                s.SubmittedAt,
                AiWarning = _db.ProctorLogs
                    .Where(p => p.ExamId == id
                        && p.StudentId == s.StudentId
                        && p.EventType == "AiCodeSuspicion"
                        && p.Details != null
                        && (p.Details.Contains("Câu #" + s.QuestionId + ":") || !p.Details.Contains("Câu #")))
                    .OrderByDescending(p => p.CreatedAt)
                    .Select(p => p.Details)
                    .FirstOrDefault()
            })
            .ToListAsync(ct);
        return Ok(results);
    }

    // Bảng xếp hạng ICPC: tính số bài AC + Penalty (20 phút mỗi lần nộp sai trước khi AC)
    [HttpGet("{id:int}/scoreboard")]
    public async Task<IActionResult> GetScoreboard(int id, CancellationToken ct)
    {
        var exam = await _db.Exams.AsNoTracking()
            .Where(e => e.Id == id)
            .Select(e => new
            {
                e.Id,
                e.Title,
                e.StartTime,
                e.ClassroomId,
                Questions = e.Questions.Select(q => new { q.Id, q.Title }).ToList(),
                VariantQuestions = e.Variants.SelectMany(v => v.VariantQuestions.Select(vq => new { vq.Question.Id, vq.Question.Title })).ToList()
            })
            .FirstOrDefaultAsync(ct);

        if (exam is null) return NotFound();

        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        var uidStr = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (role == "Student" && exam.ClassroomId.HasValue && int.TryParse(uidStr, out var studentId))
        {
            var approved = await _db.ClassroomStudents.AnyAsync(
                cs => cs.ClassroomId == exam.ClassroomId.Value && cs.StudentId == studentId && cs.Status == EnrollmentStatus.Approved, ct);
            if (!approved) return Forbid();
        }

        var questions = exam.Questions.Concat(exam.VariantQuestions)
            .GroupBy(q => q.Id)
            .Select(g => (g.First().Id, g.First().Title))
            .ToList();

        var qIds = questions.Select(q => q.Id).ToHashSet();

        var subs = await _db.Submissions.AsNoTracking()
            .Where(s => qIds.Contains(s.QuestionId) && s.SubmittedAt >= exam.StartTime)
            .Select(s => new { s.StudentId, StudentName = s.Student.FullName, s.QuestionId, s.Status, s.SubmittedAt })
            .ToListAsync(ct);

        var rows = Services.IcpcScoreboardService.Compute(
            exam.StartTime,
            questions,
            subs.Select(s => (s.StudentId, s.StudentName, s.QuestionId, s.Status, s.SubmittedAt)));

        return Ok(new { exam.Id, exam.Title, Questions = questions.Select(q => new { q.Id, q.Title }), Rows = rows });
    }

    public record ProctorEventRequest(string EventType, string? Details = null);

    // Ghi nhận vi phạm chống gian lận từ trình duyệt thí sinh (lưu giờ Server + IP)
    [HttpPost("{id:int}/proctor-event")]
    public async Task<IActionResult> LogProctorEvent(int id, [FromBody] ProctorEventRequest req, CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        _db.ProctorLogs.Add(new ProctorLog
        {
            ExamId = id,
            StudentId = uid,
            EventType = req.EventType,
            Details = req.Details,
            IpAddress = ip,
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);

        var total = await _db.ProctorLogs.CountAsync(
            p => p.ExamId == id && p.StudentId == uid && p.EventType != "AiCodeSuspicion", ct);
        return Ok(new { TotalViolations = total, IsLocked = total >= 5 });
    }

    // Giảng viên/Trợ giảng/Admin xem nhật ký vi phạm của kỳ thi
    [HttpGet("{id:int}/proctor-logs")]
    [Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
    public async Task<IActionResult> GetProctorLogs(int id, CancellationToken ct)
    {
        var uid = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var role = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (!await _scope.CanManageExamAsync(uid, role, id, ct))
            return Forbid();

        var logs = await _db.ProctorLogs.AsNoTracking()
            .Where(p => p.ExamId == id)
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => new
            {
                p.Id,
                p.StudentId,
                StudentName = p.Student.FullName,
                p.EventType,
                p.Details,
                p.IpAddress,
                p.CreatedAt
            })
            .ToListAsync(ct);

        return Ok(logs);
    }
}

public record CreateExamRequest(string Title, string? Description, int? SubjectId, DateTime StartTime, DateTime EndTime, int DurationMinutes, int? ClassroomId = null, bool IsPractice = false);
public record CreateMockExamRequest(int? SubjectId, int QuestionCount = 3, int DurationMinutes = 45);
public record CreateQuestionRequest(string Title, string Content, string Type, decimal MaxScore, string? OptionsJson, string? CorrectOption, string? RubricJson);
public record GenerateVariantsRequest(int VariantCount = 2, int EasyCount = 1, int MediumCount = 1, int HardCount = 0, int? SubjectId = null);


