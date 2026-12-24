using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;

namespace WebChamThi.API.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Roles = "Admin")]
public class AdminController : ControllerBase
{
    private readonly AppDbContext _db;
    public AdminController(AppDbContext db) => _db = db;

    // --- System Overview ---
    [HttpGet("overview")]
    public async Task<IActionResult> GetOverview(CancellationToken ct)
    {
        var roleCounts = await _db.Users.AsNoTracking()
            .GroupBy(u => u.Role)
            .Select(g => new { Role = g.Key.ToString(), Count = g.Count() })
            .ToListAsync(ct);

        return Ok(new
        {
            TotalUsers = await _db.Users.CountAsync(ct),
            Students = roleCounts.FirstOrDefault(r => r.Role == "Student")?.Count ?? 0,
            TeachingAssistants = roleCounts.FirstOrDefault(r => r.Role == "TeachingAssistant")?.Count ?? 0,
            Teachers = roleCounts.FirstOrDefault(r => r.Role == "Teacher")?.Count ?? 0,
            Admins = roleCounts.FirstOrDefault(r => r.Role == "Admin")?.Count ?? 0,
            Subjects = await _db.Subjects.CountAsync(ct),
            Classrooms = await _db.Classrooms.CountAsync(ct),
            Exams = await _db.Exams.CountAsync(e => !e.IsPractice, ct),
            BankQuestions = await _db.Questions.CountAsync(q => q.IsInBank, ct),
            Assignments = await _db.Assignments.CountAsync(ct),
            Submissions = await _db.Submissions.CountAsync(ct),
            PendingAiReviews = await _db.Submissions.CountAsync(
                s => s.Status == SubmissionStatus.AiGradedPendingReview && !s.IsApprovedByTeacher, ct),
            AuditLogs = await _db.AuditLogs.CountAsync(ct)
        });
    }

    // --- Subjects ---
    [HttpGet("subjects")]
    public async Task<IActionResult> GetSubjects(CancellationToken ct)
        => Ok(await _db.Subjects.AsNoTracking()
            .OrderBy(s => s.Code)
            .Select(s => new { s.Id, s.Code, s.Name })
            .ToListAsync(ct));

    public record SubjectRequest(string Code, string Name);

    [HttpPost("subjects")]
    public async Task<IActionResult> CreateSubject([FromBody] SubjectRequest req, CancellationToken ct)
    {
        var code = req.Code.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(req.Name))
            return BadRequest("Mã và tên môn học không được để trống.");
        if (await _db.Subjects.AnyAsync(s => s.Code == code, ct))
            return Conflict("Mã môn học đã tồn tại.");
        var s = new Subject { Code = code, Name = req.Name.Trim() };
        _db.Subjects.Add(s);
        await _db.SaveChangesAsync(ct);
        return Ok(new { s.Id, s.Code, s.Name });
    }

    [HttpPut("subjects/{id:int}")]
    public async Task<IActionResult> UpdateSubject(int id, [FromBody] SubjectRequest req, CancellationToken ct)
    {
        var subject = await _db.Subjects.FindAsync(new object[] { id }, ct);
        if (subject is null) return NotFound();

        var code = req.Code.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(req.Name))
            return BadRequest("Mã và tên môn học không được để trống.");
        if (await _db.Subjects.AnyAsync(s => s.Code == code && s.Id != id, ct))
            return Conflict("Mã môn học đã tồn tại.");

        subject.Code = code;
        subject.Name = req.Name.Trim();
        await _db.SaveChangesAsync(ct);
        return Ok(new { subject.Id, subject.Code, subject.Name });
    }

    [HttpDelete("subjects/{id:int}")]
    public async Task<IActionResult> DeleteSubject(int id, CancellationToken ct)
    {
        var subject = await _db.Subjects.FindAsync(new object[] { id }, ct);
        if (subject is null) return NotFound();

        var used = await _db.Questions.AnyAsync(q => q.SubjectId == id, ct)
            || await _db.Exams.AnyAsync(e => e.SubjectId == id, ct)
            || await _db.Assignments.AnyAsync(a => a.SubjectId == id, ct);
        if (used)
            return Conflict("Không thể xóa môn học đã có câu hỏi, đề thi hoặc assignment.");

        _db.Subjects.Remove(subject);
        await _db.SaveChangesAsync(ct);
        return Ok(new { DeletedId = id });
    }

    // --- Users ---
    [HttpGet("users")]
    public async Task<IActionResult> GetUsers(CancellationToken ct)
        => Ok(await _db.Users.AsNoTracking()
            .OrderBy(u => u.Id)
            .Select(u => new { u.Id, u.Username, u.FullName, u.Email, Role = u.Role.ToString(), u.CreatedAt })
            .ToListAsync(ct));

    public record ChangeRoleRequest(string Role);

    [HttpPut("users/{id:int}/role")]
    public async Task<IActionResult> ChangeRole(int id, [FromBody] ChangeRoleRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Role)
            || int.TryParse(req.Role.Trim(), out _)
            || !Enum.TryParse<UserRole>(req.Role.Trim(), true, out var role)
            || !Enum.IsDefined(role))
            return BadRequest("Role không hợp lệ.");

        var actorClaim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (int.TryParse(actorClaim, out var actorId) && actorId == id && role != UserRole.Admin)
            return BadRequest("Không thể tự hạ quyền Admin của chính mình.");

        var user = await _db.Users.FindAsync(new object[] { id }, ct);
        if (user is null) return NotFound();
        var oldRole = user.Role;
        user.Role = role;

        if (int.TryParse(actorClaim, out var logActorId))
        {
            _db.AuditLogs.Add(new AuditLog
            {
                ActorUserId = logActorId,
                Action = "ChangeUserRole",
                TargetEntity = "User",
                TargetId = user.Id,
                Details = $"{oldRole} -> {role}"
            });
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new { user.Id, Role = user.Role.ToString() });
    }
}

