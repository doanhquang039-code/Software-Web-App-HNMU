using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;

namespace WebChamThi.API.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class ClassroomsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly Services.DataScopeService _scope;

    public ClassroomsController(AppDbContext db, Services.DataScopeService? scope = null)
    {
        _db = db;
        _scope = scope ?? new Services.DataScopeService(db);
    }

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public record CreateClassroomRequest(string Code, string Name);
    public record JoinClassroomRequest(string JoinCode);

    [HttpPost]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> Create([FromBody] CreateClassroomRequest req, CancellationToken ct)
    {
        if (await _db.Classrooms.AnyAsync(c => c.Code == req.Code, ct))
            return Conflict("Mã lớp đã tồn tại.");

        var joinCode = Guid.NewGuid().ToString("N")[..6].ToUpper();
        var classroom = new Classroom
        {
            Code = req.Code.Trim().ToUpper(),
            Name = req.Name.Trim(),
            JoinCode = joinCode,
            TeacherId = CurrentUserId
        };

        _db.Classrooms.Add(classroom);
        await _db.SaveChangesAsync(ct);

        return Ok(new { classroom.Id, classroom.Code, classroom.Name, classroom.JoinCode });
    }

    [HttpGet("my")]
    public async Task<IActionResult> GetMyClassrooms(CancellationToken ct)
    {
        var uid = CurrentUserId;
        var role = User.FindFirstValue(ClaimTypes.Role);

        if (role is "Teacher" or "TeachingAssistant" or "Admin")
        {
            var teaching = await _db.Classrooms.AsNoTracking()
                .Where(c => role == "Admin"
                    || (role == "Teacher" && c.TeacherId == uid)
                    || (role == "TeachingAssistant" && c.Assistants.Any(a => a.UserId == uid)))
                .Select(c => new
                {
                    c.Id, c.Code, c.Name, c.JoinCode,
                    StudentCount = c.Students.Count(s => s.Status == EnrollmentStatus.Approved),
                    PendingCount = c.Students.Count(s => s.Status == EnrollmentStatus.Pending),
                    ExamCount = c.Exams.Count
                })
                .ToListAsync(ct);
            return Ok(teaching);
        }

        var enrolled = await _db.ClassroomStudents.AsNoTracking()
            .Where(cs => cs.StudentId == uid)
            .Select(cs => new
            {
                cs.Classroom.Id,
                cs.Classroom.Code,
                cs.Classroom.Name,
                TeacherName = cs.Classroom.Teacher.FullName,
                Status = cs.Status.ToString(),
                cs.JoinedAt
            })
            .ToListAsync(ct);
        return Ok(enrolled);
    }

    [HttpGet("{id:int}/students")]
    [Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
    public async Task<IActionResult> GetStudents(int id, CancellationToken ct)
    {
        if (!await _scope.CanManageClassroomAsync(CurrentUserId, User.FindFirstValue(ClaimTypes.Role), id, ct))
            return Forbid();

        var students = await _db.ClassroomStudents.AsNoTracking()
            .Where(cs => cs.ClassroomId == id)
            .OrderBy(cs => cs.Status)
            .Select(cs => new
            {
                cs.Student.Id,
                cs.Student.Username,
                cs.Student.FullName,
                cs.Student.Email,
                Status = cs.Status.ToString(),
                cs.JoinedAt
            })
            .ToListAsync(ct);
        return Ok(students);
    }

    [HttpPost("join")]
    public async Task<IActionResult> Join([FromBody] JoinClassroomRequest req, CancellationToken ct)
    {
        var code = req.JoinCode.Trim().ToUpper();
        var classroom = await _db.Classrooms.FirstOrDefaultAsync(c => c.JoinCode == code, ct);
        if (classroom is null) return NotFound("Mã tham gia lớp không hợp lệ.");

        var uid = CurrentUserId;
        var existing = await _db.ClassroomStudents
            .FirstOrDefaultAsync(cs => cs.ClassroomId == classroom.Id && cs.StudentId == uid, ct);

        if (existing is not null)
        {
            var msg = existing.Status switch
            {
                EnrollmentStatus.Pending => "Bạn đã gửi yêu cầu, đang chờ giảng viên duyệt.",
                EnrollmentStatus.Rejected => "Yêu cầu tham gia lớp trước đó đã bị từ chối. Vui lòng liên hệ giảng viên.",
                _ => "Bạn đã ở trong lớp này."
            };
            return Conflict(msg);
        }

        _db.ClassroomStudents.Add(new ClassroomStudent
        {
            ClassroomId = classroom.Id,
            StudentId = uid,
            Status = EnrollmentStatus.Pending
        });
        await _db.SaveChangesAsync(ct);

        return Ok(new { classroom.Id, classroom.Code, classroom.Name, Status = "Pending" });
    }

    [HttpPost("{id:int}/students/{studentId:int}/approve")]
    [Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
    public async Task<IActionResult> ApproveStudent(int id, int studentId, CancellationToken ct)
    {
        if (!await _scope.CanManageClassroomAsync(CurrentUserId, User.FindFirstValue(ClaimTypes.Role), id, ct))
            return Forbid();

        var enrollment = await _db.ClassroomStudents
            .FirstOrDefaultAsync(cs => cs.ClassroomId == id && cs.StudentId == studentId, ct);
        if (enrollment is null) return NotFound();

        enrollment.Status = EnrollmentStatus.Approved;
        await _db.SaveChangesAsync(ct);
        return Ok(new { Status = "Approved" });
    }

    [HttpPost("{id:int}/students/{studentId:int}/reject")]
    [Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
    public async Task<IActionResult> RejectStudent(int id, int studentId, CancellationToken ct)
    {
        if (!await _scope.CanManageClassroomAsync(CurrentUserId, User.FindFirstValue(ClaimTypes.Role), id, ct))
            return Forbid();

        var enrollment = await _db.ClassroomStudents
            .FirstOrDefaultAsync(cs => cs.ClassroomId == id && cs.StudentId == studentId, ct);
        if (enrollment is null) return NotFound();

        enrollment.Status = EnrollmentStatus.Rejected;
        await _db.SaveChangesAsync(ct);
        return Ok(new { Status = "Rejected" });
    }

    public record InviteAssistantRequest(string Identifier);

    // Giảng viên chủ nhiệm hoặc Admin mời Trợ giảng vào lớp
    [HttpPost("{id:int}/invite-assistant")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> InviteAssistant(int id, [FromBody] InviteAssistantRequest req, CancellationToken ct)
    {
        if (!await _scope.CanManageClassroomAsync(CurrentUserId, User.FindFirstValue(ClaimTypes.Role), id, ct))
            return Forbid();

        var ident = req.Identifier.Trim().ToLower();
        var user = await _db.Users.FirstOrDefaultAsync(
            u => u.Username.ToLower() == ident || u.Email.ToLower() == ident, ct);
        if (user is null) return NotFound("Không tìm thấy người dùng.");

        if (user.Role == UserRole.Student) user.Role = UserRole.TeachingAssistant;

        if (!await _db.ClassroomAssistants.AnyAsync(ca => ca.ClassroomId == id && ca.UserId == user.Id, ct))
        {
            _db.ClassroomAssistants.Add(new ClassroomAssistant { ClassroomId = id, UserId = user.Id });
        }
        _db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = CurrentUserId,
            Action = "InviteAssistant",
            TargetEntity = "Classroom",
            TargetId = id,
            Details = $"Invited {user.Username} as TA"
        });
        await _db.SaveChangesAsync(ct);
        return Ok(new { Message = $"Đã mời {user.Username} làm trợ giảng lớp #{id}." });
    }

    [HttpGet("{id:int}/assistants")]
    [Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
    public async Task<IActionResult> GetAssistants(int id, CancellationToken ct)
    {
        if (!await _scope.CanManageClassroomAsync(CurrentUserId, User.FindFirstValue(ClaimTypes.Role), id, ct))
            return Forbid();

        var list = await _db.ClassroomAssistants.AsNoTracking()
            .Where(ca => ca.ClassroomId == id)
            .Select(ca => new
            {
                ca.User.Id,
                ca.User.Username,
                ca.User.FullName,
                ca.User.Email,
                ca.InvitedAt
            })
            .ToListAsync(ct);
        return Ok(list);
    }

    [HttpDelete("{id:int}/assistants/{userId:int}")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> RemoveAssistant(int id, int userId, CancellationToken ct)
    {
        if (!await _scope.CanManageClassroomAsync(CurrentUserId, User.FindFirstValue(ClaimTypes.Role), id, ct))
            return Forbid();

        var link = await _db.ClassroomAssistants
            .FirstOrDefaultAsync(ca => ca.ClassroomId == id && ca.UserId == userId, ct);
        if (link is null) return NotFound();

        _db.ClassroomAssistants.Remove(link);
        _db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = CurrentUserId,
            Action = "RemoveAssistant",
            TargetEntity = "Classroom",
            TargetId = id,
            Details = $"Removed TA userId={userId}"
        });
        await _db.SaveChangesAsync(ct);
        return Ok(new { RemovedUserId = userId });
    }

    public record ImportStudentsRequest(List<string> Identifiers); // Danh sách username hoặc email

    [HttpPost("{id:int}/import-students")]
    [Authorize(Roles = "Teacher,TeachingAssistant,Admin")]
    public async Task<IActionResult> ImportStudents(int id, [FromBody] ImportStudentsRequest req, CancellationToken ct)
    {
        if (!await _scope.CanManageClassroomAsync(CurrentUserId, User.FindFirstValue(ClaimTypes.Role), id, ct))
            return Forbid();

        if (!await _db.Classrooms.AnyAsync(c => c.Id == id, ct))
            return NotFound("Lớp học không tồn tại.");

        var normalized = req.Identifiers
            .Select(x => x.Trim().ToLower())
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct()
            .ToList();

        var users = await _db.Users
            .Where(u => normalized.Contains(u.Username.ToLower()) || normalized.Contains(u.Email.ToLower()))
            .ToListAsync(ct);

        var existing = await _db.ClassroomStudents
            .Where(cs => cs.ClassroomId == id)
            .ToDictionaryAsync(cs => cs.StudentId, ct);

        var added = 0;
        var approvedPending = 0;
        foreach (var u in users)
        {
            if (existing.TryGetValue(u.Id, out var row))
            {
                if (row.Status == EnrollmentStatus.Pending)
                {
                    row.Status = EnrollmentStatus.Approved;
                    approvedPending++;
                }
                continue;
            }
            _db.ClassroomStudents.Add(new ClassroomStudent
            {
                ClassroomId = id,
                StudentId = u.Id,
                Status = EnrollmentStatus.Approved
            });
            added++;
        }

        _db.AuditLogs.Add(new AuditLog
        {
            ActorUserId = CurrentUserId,
            Action = "ImportStudents",
            TargetEntity = "Classroom",
            TargetId = id,
            Details = $"Imported {added} new, approved {approvedPending} pending"
        });

        await _db.SaveChangesAsync(ct);
        return Ok(new { AddedCount = added, ApprovedPendingCount = approvedPending, MatchedUsers = users.Count });
    }
}

