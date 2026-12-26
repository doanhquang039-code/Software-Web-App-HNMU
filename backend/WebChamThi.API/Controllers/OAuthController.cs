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
        var canonical = provider.ToLowerInvariant() switch
        {
            "google" => "Google",
            "microsoft" => "Microsoft",
            _ => null
        };
        if (canonical is null) return BadRequest("Provider OAuth không hợp lệ.");

        var safeReturn = SanitizeReturnUrl(returnUrl);
        var props = new AuthenticationProperties
        {
            RedirectUri = Url.Action(nameof(Callback), new { provider = canonical, returnUrl = safeReturn })
        };
        return Challenge(props, canonical);
    }

    // Bước 2: Google/Microsoft redirect về đây sau khi user đồng ý
    [HttpGet("callback/{provider}")]
    public async Task<IActionResult> Callback(string provider, [FromQuery] string returnUrl = "/", CancellationToken ct = default)
    {
        // Đọc từ cookie tạm (ExternalCookies) chứ không phải Bearer
        var result = await HttpContext.AuthenticateAsync("ExternalCookies");
        if (!result.Succeeded)
            return Unauthorized("Xác thực bên ngoài thất bại.");

        var email = result.Principal?.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value?.Trim();
        var name  = result.Principal?.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value?.Trim();
        if (string.IsNullOrEmpty(email))
            return BadRequest("Không lấy được email từ provider.");

        // Tìm hoặc tạo user nội bộ (tránh trùng Username giữa các domain email khác nhau)
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email.ToLower(), ct);
        if (user is null)
        {
            var baseUsername = email.Split('@')[0].Trim();
            if (baseUsername.Length > 40) baseUsername = baseUsername[..40];
            var candidate = baseUsername;
            var suffix = 1;
            while (await _db.Users.AnyAsync(u => u.Username == candidate, ct))
            {
                candidate = $"{baseUsername}_{suffix++}";
            }

            user = new User
            {
                Username = candidate,
                FullName = string.IsNullOrWhiteSpace(name) ? candidate : name,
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
        return Redirect($"/auth/callback?token={token}&returnUrl={Uri.EscapeDataString(SanitizeReturnUrl(returnUrl))}");
    }

    private static string SanitizeReturnUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "/";
        return url.StartsWith('/') && !url.StartsWith("//") && !url.StartsWith("/\\") ? url : "/";
    }
}

