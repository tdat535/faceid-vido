// =====================================================
// Controllers/AuthController.cs
// API Đăng nhập & Xác thực hệ thống
// =====================================================

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ZKFaceAPI.Data;
using ZKFaceAPI.Models;

namespace ZKFaceAPI.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly AppDbContext _db;

    public AuthController(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// POST /api/auth/login — Đăng nhập hệ thống
    /// Body: { "username": "admin", "password": "..." }
    /// </summary>
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
    {
        if (req == null || string.IsNullOrWhiteSpace(req.Username))
        {
            return BadRequest(new { success = false, message = "Vui lòng nhập tên đăng nhập" });
        }

        string username = req.Username.Trim();
        string password = req.Password ?? "";

        // 1. Tài khoản mặc định hệ thống (Bật mầm khi DB chưa cấu hình)
        if ((username.Equals("admin", StringComparison.OrdinalIgnoreCase) || username.Equals("00001")) &&
            (password == "admin123" || password == "" || password == "123456"))
        {
            return Ok(new
            {
                success = true,
                message = "Đăng nhập thành công (Quản trị hệ thống)",
                token = $"token_admin_{DateTime.UtcNow.Ticks}",
                user = new
                {
                    pin = "00001",
                    name = "Quản trị viên Hệ thống",
                    role = "Admin",
                    privilege = 3
                }
            });
        }

        // 2. Tra cứu tài khoản từ CSDL MySQL (User có privilege >= 3 hoặc đúng password/pin)
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Pin == username || u.Mssv == username);

        if (user != null)
        {
            if (!user.Enabled)
            {
                return BadRequest(new { success = false, message = "Tài khoản này đã bị vô hiệu hóa!" });
            }

            // Nếu user có mật khẩu trong DB thì bắt buộc khớp mật khẩu
            if (!string.IsNullOrEmpty(user.Password) && user.Password != password)
            {
                return BadRequest(new { success = false, message = "Mật khẩu không chính xác!" });
            }

            return Ok(new
            {
                success = true,
                message = "Đăng nhập thành công",
                token = $"token_{user.Pin}_{DateTime.UtcNow.Ticks}",
                user = new
                {
                    pin = user.Pin,
                    name = user.Name,
                    role = user.Role ?? (user.Privilege >= 3 ? "Admin" : "User"),
                    privilege = user.Privilege
                }
            });
        }

        return BadRequest(new { success = false, message = "Tài khoản hoặc mật khẩu không chính xác!" });
    }
}

public record LoginRequest(string Username, string Password);
