using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebChamThi.API.Data;
using WebChamThi.API.Models;
using WebChamThi.API.Services;

namespace WebChamThi.API.Controllers;

[ApiController]
[Route("api/oauth")]
public class OAuthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly JwtTokenService _jwt;

    public OAuthController(AppDbContext db, JwtTokenService jwt)
    {
        _db = db;
        _jwt = jwt;
    }

    // Bước 1: Frontend gọi để redirect sang Google/Microsoft
    [HttpGet("login/{provider}")]
    public IActionResult Login(string provider, [FromQuery] string returnUrl = "/")
    {
        var props = new AuthenticationProperties
        {
            RedirectUri = Url.Action(nameof(Callback), new { provider, returnUrl })
        };
        return Challenge(props, provider);
    }

    // Bước 2: Google/Microsoft redirect về đây sau khi user đồng ý
    [HttpGet("callback/{provider}")]
    public async Task<IActionResult> Callback(string provider, [FromQuery] string returnUrl = "/", CancellationToken ct = default)
    {
        // Đọc từ cookie tạm (ExternalCookies) chứ không phải Bearer
        var result = await HttpContext.AuthenticateAsync("ExternalCookies");
        if (!result.Succeeded)
            return Unauthorized("Xác thực bên ngoài thất bại.");

        var email = result.Principal?.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value;
        var name  = result.Principal?.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value;
        if (string.IsNullOrEmpty(email))
            return BadRequest("Không lấy được email từ provider.");

        // Tìm hoặc tạo user nội bộ (auto-register khi đăng nhập lần đầu)
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is null)
        {
            user = new User
            {
                Username = email.Split('@')[0],
                FullName = name ?? email,
                Email    = email,
                PasswordHash = string.Empty,
                Role = UserRole.Student
            };
            _db.Users.Add(user);
            await _db.SaveChangesAsync(ct);
        }

        // Xóa cookie tạm
        await HttpContext.SignOutAsync("ExternalCookies");

        var token = _jwt.GenerateToken(user);
        return Redirect($"/auth/callback?token={token}&returnUrl={Uri.EscapeDataString(returnUrl)}");
    }
}

