using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services;

namespace WebChamThi.API.Controllers;

[ApiController]
[Authorize]
[Route("api/assignments")]
public class AssignmentsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly DataScopeService _scope;

    public AssignmentsController(AppDbContext db, DataScopeService? scope = null)
    {
        _db = db;
        _scope = scope ?? new DataScopeService(db);
    }

    private int ActorId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string? ActorRole => User.FindFirstValue(ClaimTypes.Role);

    public record CreateAssignmentRequest(
        string Title,
        string? Description,
        int ClassroomId,
        int? SubjectId,
        DateTime OpensAt,
        DateTime DueAt,
        DateTime? LateDueAt,
        decimal LatePenaltyPercent,
        decimal Weight,
        bool IsPublished);

    [HttpPost]
    [Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
    public async Task<IActionResult> Create(
        [FromBody] CreateAssignmentRequest req,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Title))
            return BadRequest("Tên assignment không được để trống.");
        if (!await _scope.CanManageClassroomAsync(ActorId, ActorRole, req.ClassroomId, ct))
            return Forbid();

        var validation = ValidateDatesAndLimits(req.OpensAt, req.DueAt, req.LateDueAt,
            req.LatePenaltyPercent, req.Weight);
        if (validation is not null) return BadValidation(validation);
        if (req.SubjectId.HasValue
            && !await _db.Subjects.AnyAsync(s => s.Id == req.SubjectId.Value, ct))
            return BadRequest("Môn học không tồn tại.");

        var assignment = new Assignment
        {
            Title = req.Title.Trim(),
            Description = req.Description?.Trim(),
            ClassroomId = req.ClassroomId,
            SubjectId = req.SubjectId,
            CreatedById = ActorId,
            OpensAt = req.OpensAt.ToUniversalTime(),
            DueAt = req.DueAt.ToUniversalTime(),
            LateDueAt = req.LateDueAt?.ToUniversalTime(),
            LatePenaltyPercent = req.LatePenaltyPercent,
            Weight = req.Weight,
            IsPublished = req.IsPublished
        };

        _db.Assignments.Add(assignment);
        await _db.SaveChangesAsync(ct);
        return Ok(new { assignment.Id, assignment.Title });
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] int? classroomId, CancellationToken ct)
    {
        var query = _db.Assignments.AsNoTracking();

        if (ActorRole == "Student")
        {
            var approvedClassIds = _db.ClassroomStudents
                .Where(cs => cs.StudentId == ActorId && cs.Status == EnrollmentStatus.Approved)
                .Select(cs => cs.ClassroomId);
            query = query.Where(a => a.IsPublished && approvedClassIds.Contains(a.ClassroomId));
        }
        else
        {
            query = query.Where(a =>
                ActorRole == "Admin"
                || (ActorRole == "Teacher" && (a.CreatedById == ActorId || a.Classroom.TeacherId == ActorId))
                || (ActorRole == "TeachingAssistant" && a.Classroom.Assistants.Any(x => x.UserId == ActorId)));
        }

        if (classroomId.HasValue)
            query = query.Where(a => a.ClassroomId == classroomId.Value);

        var assignments = await query
            .OrderByDescending(a => a.DueAt)
            .Select(a => new
            {
                a.Id,
                a.Title,
                a.Description,
                a.ClassroomId,
                ClassroomName = a.Classroom.Name,
                a.SubjectId,
                SubjectName = a.Subject != null ? a.Subject.Name : null,
                OpensAt = DateTime.SpecifyKind(a.OpensAt, DateTimeKind.Utc),
                DueAt = DateTime.SpecifyKind(a.DueAt, DateTimeKind.Utc),
                LateDueAt = a.LateDueAt.HasValue
                    ? DateTime.SpecifyKind(a.LateDueAt.Value, DateTimeKind.Utc)
                    : (DateTime?)null,
                a.LatePenaltyPercent,
                a.Weight,
                a.IsPublished,
                QuestionCount = a.AssignmentQuestions.Count
            })
            .ToListAsync(ct);
        return Ok(assignments);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var assignment = await _db.Assignments.AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new
            {
                a.Id,
                a.Title,
                a.Description,
                a.ClassroomId,
                a.SubjectId,
                OpensAt = DateTime.SpecifyKind(a.OpensAt, DateTimeKind.Utc),
                DueAt = DateTime.SpecifyKind(a.DueAt, DateTimeKind.Utc),
                LateDueAt = a.LateDueAt.HasValue
                    ? DateTime.SpecifyKind(a.LateDueAt.Value, DateTimeKind.Utc)
                    : (DateTime?)null,
                a.LatePenaltyPercent,
                a.Weight,
                a.IsPublished,
                Questions = a.AssignmentQuestions
                    .OrderBy(aq => aq.OrderIndex)
                    .Select(aq => new
                    {
                        aq.QuestionId,
                        aq.Question.Title,
                        aq.Question.Content,
                        aq.Question.Type,
                        aq.Question.AllowedLanguages,
                        aq.Question.MaxScore,
                        aq.Weight,
                        aq.OrderIndex
                    })
            })
            .FirstOrDefaultAsync(ct);
        if (assignment is null) return NotFound();

        if (ActorRole == "Student")
        {
            if (!assignment.IsPublished) return NotFound();
            var approved = await _db.ClassroomStudents.AnyAsync(
                cs => cs.ClassroomId == assignment.ClassroomId
                    && cs.StudentId == ActorId
                    && cs.Status == EnrollmentStatus.Approved,
                ct);
            if (!approved) return Forbid();
        }
        else if (!await _scope.CanManageAssignmentAsync(ActorId, ActorRole, id, ct))
        {
            return Forbid();
        }

        return Ok(assignment);
    }

    public record AssignmentQuestionRequest(int QuestionId, decimal Weight = 1m);
    public record SetQuestionsRequest(List<AssignmentQuestionRequest> Questions);

    [HttpPut("{id:int}/questions")]
    [Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
    public async Task<IActionResult> SetQuestions(
        int id,
        [FromBody] SetQuestionsRequest req,
        CancellationToken ct)
    {
        if (!await _scope.CanManageAssignmentAsync(ActorId, ActorRole, id, ct))
            return Forbid();
        if (req.Questions.Count == 0) return BadRequest("Assignment phải có ít nhất một câu hỏi.");

        var questionIds = req.Questions.Select(q => q.QuestionId).Distinct().ToList();
        if (questionIds.Count != req.Questions.Count)
            return BadRequest("Không được thêm trùng câu hỏi.");
        if (req.Questions.Any(q => q.Weight <= 0))
            return BadRequest("Trọng số câu hỏi phải lớn hơn 0.");

        var validIds = await _db.Questions
            .Where(q => questionIds.Contains(q.Id) && q.IsInBank)
            .Select(q => q.Id)
            .ToListAsync(ct);
        if (validIds.Count != questionIds.Count)
            return BadRequest("Một hoặc nhiều câu hỏi không tồn tại trong ngân hàng.");

        var old = await _db.AssignmentQuestions
            .Where(aq => aq.AssignmentId == id)
            .ToListAsync(ct);
        _db.AssignmentQuestions.RemoveRange(old);

        for (var i = 0; i < req.Questions.Count; i++)
        {
            var q = req.Questions[i];
            _db.AssignmentQuestions.Add(new AssignmentQuestion
            {
                AssignmentId = id,
                QuestionId = q.QuestionId,
                OrderIndex = i + 1,
                Weight = q.Weight
            });
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new { AssignmentId = id, QuestionCount = req.Questions.Count });
    }

    [HttpPut("{id:int}/publish")]
    [Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
    public async Task<IActionResult> SetPublished(int id, [FromQuery] bool publish = true, CancellationToken ct = default)
    {
        if (!await _scope.CanManageAssignmentAsync(ActorId, ActorRole, id, ct))
            return Forbid();

        var assignment = await _db.Assignments.FindAsync(new object[] { id }, ct);
        if (assignment is null) return NotFound();

        assignment.IsPublished = publish;
        _db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = ActorId,
            Action = publish ? "PublishAssignment" : "UnpublishAssignment",
            TargetEntity = "Assignment",
            TargetId = id,
            Details = $"IsPublished = {publish}"
        });
        await _db.SaveChangesAsync(ct);
        return Ok(new { assignment.Id, assignment.IsPublished });
    }

    [HttpGet("{id:int}/gradebook")]
    [Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
    public async Task<IActionResult> GetGradebook(int id, CancellationToken ct)
    {
        if (!await _scope.CanManageAssignmentAsync(ActorId, ActorRole, id, ct))
            return Forbid();

        var result = await BuildGradebookAsync(id, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("{id:int}/gradebook/export")]
    [Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
    public async Task<IActionResult> ExportGradebook(int id, CancellationToken ct)
    {
        if (!await _scope.CanManageAssignmentAsync(ActorId, ActorRole, id, ct))
            return Forbid();

        var gradebook = await BuildGradebookAsync(id, ct);
        if (gradebook is null) return NotFound();

        var sb = new StringBuilder();
        sb.Append('\uFEFF');
        sb.Append("StudentId,Username,FullName");
        foreach (var q in gradebook.Questions)
            sb.Append($",{EscapeCsv(q.Title)}");
        sb.AppendLine(",TotalScore,MaxScore");

        foreach (var student in gradebook.Students)
        {
            sb.Append($"{student.StudentId},{EscapeCsv(student.Username)},{EscapeCsv(student.FullName)}");
            foreach (var q in gradebook.Questions)
            {
                var cell = student.Cells.First(c => c.QuestionId == q.QuestionId);
                sb.Append($",{cell.BestScore?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? ""}");
            }
            sb.AppendLine($",{student.TotalScore.ToString(System.Globalization.CultureInfo.InvariantCulture)},{student.MaxScore.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }

        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv",
            $"assignment-{id}-gradebook.csv");
    }

    private async Task<GradebookResult?> BuildGradebookAsync(int assignmentId, CancellationToken ct)
    {
        var assignment = await _db.Assignments.AsNoTracking()
            .Where(a => a.Id == assignmentId)
            .Select(a => new
            {
                a.Id,
                a.Title,
                a.DueAt,
                a.LatePenaltyPercent,
                a.ClassroomId
            })
            .FirstOrDefaultAsync(ct);
        if (assignment is null) return null;

        var questions = await _db.AssignmentQuestions.AsNoTracking()
            .Where(aq => aq.AssignmentId == assignmentId)
            .OrderBy(aq => aq.OrderIndex)
            .Select(aq => new GradebookQuestion(
                aq.QuestionId,
                aq.Question.Title,
                aq.Question.MaxScore,
                aq.Weight,
                aq.OrderIndex))
            .ToListAsync(ct);

        var students = await _db.ClassroomStudents.AsNoTracking()
            .Where(cs => cs.ClassroomId == assignment.ClassroomId
                && cs.Status == EnrollmentStatus.Approved)
            .OrderBy(cs => cs.Student.Username)
            .Select(cs => new
            {
                cs.StudentId,
                cs.Student.Username,
                cs.Student.FullName
            })
            .ToListAsync(ct);

        var submissions = await _db.Submissions.AsNoTracking()
            .Where(s => s.AssignmentId == assignmentId)
            .OrderByDescending(s => s.SubmittedAt)
            .Select(s => new
            {
                s.StudentId,
                s.QuestionId,
                s.Status,
                s.Score,
                s.SubmittedAt,
                s.IsLate,
                s.LatePenaltyPercent
            })
            .ToListAsync(ct);

        var studentRows = new List<GradebookStudent>();
        foreach (var student in students)
        {
            var cells = new List<GradebookCell>();
            decimal total = 0m;
            decimal max = 0m;

            foreach (var q in questions)
            {
                var attempts = submissions
                    .Where(s => s.StudentId == student.StudentId && s.QuestionId == q.QuestionId)
                    .ToList();
                var best = attempts.Where(a => a.Score.HasValue)
                    .OrderByDescending(a => a.Score)
                    .FirstOrDefault();
                var latest = attempts.FirstOrDefault();
                var score = best?.Score;
                total += (score ?? 0m) * q.Weight;
                max += q.MaxScore * q.Weight;
                cells.Add(new GradebookCell(
                    q.QuestionId,
                    attempts.Count,
                    score,
                    latest?.Score,
                    latest?.Status.ToString(),
                    latest?.SubmittedAt,
                    latest?.IsLate ?? false,
                    latest?.LatePenaltyPercent ?? 0m));
            }

            studentRows.Add(new GradebookStudent(
                student.StudentId,
                student.Username,
                student.FullName,
                total,
                max,
                cells));
        }

        return new GradebookResult(
            assignment.Id,
            assignment.Title,
            assignment.DueAt,
            assignment.LatePenaltyPercent,
            questions,
            studentRows);
    }

    private static string EscapeCsv(string value)
    {
        if (string.IsNullOrEmpty(value)) return "\"\"";
        var safe = value[0] is '=' or '+' or '-' or '@' or '\t' or '\r'
            ? "'" + value
            : value;
        return "\"" + safe.Replace("\"", "\"\"") + "\"";
    }

    private static BadRequestObjectResult BadValidation(string message)
        => new(message);

    private static string? ValidateDatesAndLimits(
        DateTime opensAt,
        DateTime dueAt,
        DateTime? lateDueAt,
        decimal latePenaltyPercent,
        decimal weight)
    {
        if (dueAt <= opensAt) return "Deadline phải sau thời điểm mở bài.";
        if (lateDueAt.HasValue && lateDueAt.Value <= dueAt)
            return "Hạn nộp muộn phải sau deadline.";
        if (latePenaltyPercent < 0 || latePenaltyPercent > 100)
            return "Late penalty phải từ 0 đến 100%.";
        if (weight <= 0) return "Trọng số assignment phải lớn hơn 0.";
        return null;
    }

    public record GradebookQuestion(
        int QuestionId,
        string Title,
        decimal MaxScore,
        decimal Weight,
        int OrderIndex);

    public record GradebookCell(
        int QuestionId,
        int Attempts,
        decimal? BestScore,
        decimal? LatestScore,
        string? LatestStatus,
        DateTime? SubmittedAt,
        bool IsLate,
        decimal LatePenaltyPercent);

    public record GradebookStudent(
        int StudentId,
        string Username,
        string FullName,
        decimal TotalScore,
        decimal MaxScore,
        List<GradebookCell> Cells);

    public record GradebookResult(
        int AssignmentId,
        string Title,
        DateTime DueAt,
        decimal LatePenaltyPercent,
        List<GradebookQuestion> Questions,
        List<GradebookStudent> Students);
}
