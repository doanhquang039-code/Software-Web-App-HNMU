using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services;

namespace WebChamThi.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly JwtTokenService _jwt;
    private readonly PasswordHasher<User> _hasher = new();

    public AuthController(AppDbContext db, JwtTokenService jwt)
    {
        _db = db;
        _jwt = jwt;
    }

    public record RegisterRequest(string Username, string FullName, string Email, string Password);
    public record LoginRequest(string Username, string Password);

    // Tự đăng ký luôn mặc định là Student; nâng lên Teacher/Admin phải do Admin duyệt
    [HttpPost("register")]
    [EnableRateLimiting("AuthPolicy")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Username) || req.Username.Trim().Length < 3)
            return BadRequest("Tên đăng nhập phải có ít nhất 3 ký tự.");
        if (string.IsNullOrWhiteSpace(req.Email) || !req.Email.Contains('@'))
            return BadRequest("Email không hợp lệ.");
        if (string.IsNullOrWhiteSpace(req.Password) || req.Password.Length < 6)
            return BadRequest("Mật khẩu phải có ít nhất 6 ký tự.");

        var username = req.Username.Trim();
        var email = req.Email.Trim();
        if (await _db.Users.AnyAsync(u => u.Username == username || u.Email == email, ct))
            return Conflict("Username hoặc Email đã tồn tại.");

        var user = new User
        {
            Username = username,
            FullName = string.IsNullOrWhiteSpace(req.FullName) ? username : req.FullName.Trim(),
            Email = email,
            Role = UserRole.Student
        };
        user.PasswordHash = _hasher.HashPassword(user, req.Password);

        _db.Users.Add(user);
        await _db.SaveChangesAsync(ct);

        return Ok(new { user.Id, user.Username, Role = user.Role.ToString() });
    }

    [HttpPost("login")]
    [EnableRateLimiting("AuthPolicy")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req, CancellationToken ct)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == req.Username, ct);
        if (user is null) return Unauthorized("Sai tài khoản hoặc mật khẩu.");

        var verify = _hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password);
        if (verify == PasswordVerificationResult.Failed)
            return Unauthorized("Sai tài khoản hoặc mật khẩu.");

        var token = _jwt.GenerateToken(user);
        return Ok(new { Token = token, user.Id, user.Username, user.FullName, Role = user.Role.ToString() });
    }
}

