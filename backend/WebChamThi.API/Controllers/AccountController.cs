using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;

namespace WebChamThi.API.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class AccountController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly PasswordHasher<User> _hasher = new();

    public AccountController(AppDbContext db) => _db = db;

    // Luôn lấy ID từ JWT Token — chỉ tác động đúng tài khoản đang đăng nhập
    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet("me")]
    public async Task<IActionResult> GetMe(CancellationToken ct)
    {
        var uid = CurrentUserId;
        var user = await _db.Users.AsNoTracking()
            .Where(u => u.Id == uid)
            .Select(u => new
            {
                u.Id,
                u.Username,
                u.FullName,
                u.Email,
                Role = u.Role.ToString(),
                u.PreferredLanguage,
                u.PreferredEditorTheme,
                HasPassword = u.PasswordHash != ""
            })
            .FirstOrDefaultAsync(ct);

        return user is null ? NotFound() : Ok(user);
    }

    public record UpdateProfileRequest(string FullName, string PreferredLanguage, string PreferredEditorTheme);

    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileRequest req, CancellationToken ct)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == CurrentUserId, ct);
        if (user is null) return NotFound();

        if (!string.IsNullOrWhiteSpace(req.FullName))
            user.FullName = req.FullName.Trim();

        user.PreferredLanguage = req.PreferredLanguage == "en" ? "en" : "vi";
        user.PreferredEditorTheme = req.PreferredEditorTheme == "light" ? "light" : "vs-dark";

        await _db.SaveChangesAsync(ct);
        return Ok(new
        {
            user.FullName,
            user.PreferredLanguage,
            user.PreferredEditorTheme
        });
    }

    public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.NewPassword) || req.NewPassword.Length < 6)
            return BadRequest("Mật khẩu mới phải có ít nhất 6 ký tự.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == CurrentUserId, ct);
        if (user is null) return NotFound();

        if (!string.IsNullOrEmpty(user.PasswordHash))
        {
            var verify = _hasher.VerifyHashedPassword(user, user.PasswordHash, req.CurrentPassword);
            if (verify == PasswordVerificationResult.Failed)
                return BadRequest("Mật khẩu hiện tại không đúng.");
        }

        user.PasswordHash = _hasher.HashPassword(user, req.NewPassword);
        await _db.SaveChangesAsync(ct);
        return Ok(new { Message = "Đổi mật khẩu thành công." });
    }
}

