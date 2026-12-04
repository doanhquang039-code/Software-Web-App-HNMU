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
                e.StartTime,
                e.EndTime,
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
        var exam = new Exam
        {
            Title = req.Title,
            Description = req.Description,
            SubjectId = req.SubjectId,
            ClassroomId = req.ClassroomId,
            IsPractice = req.IsPractice,
            StartTime = req.StartTime,
            EndTime = req.EndTime,
            DurationMinutes = req.DurationMinutes,
            CreatedById = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value)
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
                        Type = vq.Question.Type.ToString(),
                        vq.Question.MaxScore,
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
            var studentIdStr = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            var studentId = int.TryParse(studentIdStr, out var sid) ? sid : 0;
            var assigned = exam.Variants[studentId % exam.Variants.Count];
            return Ok(new
            {
                exam.Id,
                exam.Title,
                exam.DurationMinutes,
                exam.IsPractice,
                assigned.VariantCode,
                assigned.Questions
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
                s.SubmittedAt
            })
            .ToListAsync(ct);
        return Ok(results);
    }
}

public record CreateExamRequest(string Title, string? Description, int? SubjectId, DateTime StartTime, DateTime EndTime, int DurationMinutes, int? ClassroomId = null, bool IsPractice = false);
public record CreateQuestionRequest(string Title, string Content, string Type, decimal MaxScore, string? OptionsJson, string? CorrectOption, string? RubricJson);
public record GenerateVariantsRequest(int VariantCount = 2, int EasyCount = 1, int MediumCount = 1, int HardCount = 0, int? SubjectId = null);


