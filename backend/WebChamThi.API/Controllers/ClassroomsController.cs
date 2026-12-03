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
    public ClassroomsController(AppDbContext db) => _db = db;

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

        if (role is "Teacher" or "Admin")
        {
            var teaching = await _db.Classrooms.AsNoTracking()
                .Where(c => role == "Admin" || c.TeacherId == uid)
                .Select(c => new
                {
                    c.Id, c.Code, c.Name, c.JoinCode,
                    StudentCount = c.Students.Count,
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
                cs.JoinedAt
            })
            .ToListAsync(ct);
        return Ok(enrolled);
    }

    [HttpGet("{id:int}/students")]
    [Authorize(Roles = "Teacher,Admin")]
    public async Task<IActionResult> GetStudents(int id, CancellationToken ct)
    {
        var students = await _db.ClassroomStudents.AsNoTracking()
            .Where(cs => cs.ClassroomId == id)
            .Select(cs => new
            {
                cs.Student.Id,
                cs.Student.Username,
                cs.Student.FullName,
                cs.Student.Email,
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
        var exists = await _db.ClassroomStudents.AnyAsync(cs => cs.ClassroomId == classroom.Id && cs.StudentId == uid, ct);
        if (exists) return Conflict("Bạn đã ở trong lớp này.");

        _db.ClassroomStudents.Add(new ClassroomStudent { ClassroomId = classroom.Id, StudentId = uid });
        await _db.SaveChangesAsync(ct);

        return Ok(new { classroom.Id, classroom.Code, classroom.Name });
    }
}

