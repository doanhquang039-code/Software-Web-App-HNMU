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

    // --- Subjects ---
    [HttpGet("subjects")]
    public async Task<IActionResult> GetSubjects(CancellationToken ct)
        => Ok(await _db.Subjects.AsNoTracking().Select(s => new { s.Id, s.Code, s.Name }).ToListAsync(ct));

    public record SubjectRequest(string Code, string Name);

    [HttpPost("subjects")]
    public async Task<IActionResult> CreateSubject([FromBody] SubjectRequest req, CancellationToken ct)
    {
        if (await _db.Subjects.AnyAsync(s => s.Code == req.Code, ct))
            return Conflict("Mã môn học đã tồn tại.");
        var s = new Subject { Code = req.Code.ToUpper(), Name = req.Name };
        _db.Subjects.Add(s);
        await _db.SaveChangesAsync(ct);
        return Ok(new { s.Id, s.Code, s.Name });
    }

    // --- Users ---
    [HttpGet("users")]
    public async Task<IActionResult> GetUsers(CancellationToken ct)
        => Ok(await _db.Users.AsNoTracking()
            .Select(u => new { u.Id, u.Username, u.FullName, u.Email, Role = u.Role.ToString() })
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

        var user = await _db.Users.FindAsync(new object[] { id }, ct);
        if (user is null) return NotFound();
        var oldRole = user.Role;
        user.Role = role;

        var actorClaim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (int.TryParse(actorClaim, out var actorId))
        {
            _db.AuditLogs.Add(new AuditLog
            {
                ActorUserId = actorId,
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

