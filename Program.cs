using System.IO;
using Microsoft.EntityFrameworkCore;
using ZKFaceAPI.Data;
using ZKFaceAPI.Services;

// ---- BẮT BUỘC DÀNH CHO WINDOWS SERVICE: Ép thư mục hiện tại về nơi chứa file .exe ----
// Nếu không có dòng này, Windows Service sẽ lấy C:\Windows\System32 làm CurrentDirectory
// dẫn đến việc không đọc được appsettings.json và gây lỗi 1053!
Directory.SetCurrentDirectory(AppContext.BaseDirectory);

try { 
    // Fix encoding for Windows Console so it prints Vietnamese characters correctly
    Console.OutputEncoding = System.Text.Encoding.UTF8; 
} catch { /* Ignore if running as Windows Service without console */ }


try
{
    var builder = WebApplication.CreateBuilder(args);

    // ---- Cấu hình chạy dưới dạng Windows Service ----
    builder.Host.UseWindowsService();

    // ---- Services ----
    builder.Services.AddResponseCompression(options => { options.EnableForHttps = true; });
    builder.Services.AddMemoryCache();
    builder.Services.AddControllers();
    builder.Services.AddSingleton<ZKService>(); // Singleton vì chỉ có 1 connection tại một thời điểm
    builder.Services.AddSingleton<EmsPunchQueueService>();
    builder.Services.AddHostedService(sp => sp.GetRequiredService<EmsPunchQueueService>());
    builder.Services.AddSingleton<AttendanceNotificationService>();
    builder.Services.AddSingleton<ADMSQueueService>();
    builder.Services.AddHostedService<AttendancePollingService>();

    // Đã tắt FaceSyncBackgroundService: COM SDK cũ không đọc được khuôn mặt Visible Light (BioType 9),
    // chạy GetAllUsers/LoadAllFacesToMemory mỗi 10 phút trên 4 máy (~30.000 user) gây treo/deadlock toàn bộ API.
    // Dữ liệu mặt & user hiện đã được đồng bộ realtime qua Cloud ADMS (/iclock/cdata).
    // builder.Services.AddHostedService<FaceSyncBackgroundService>();

    // ---- MySQL Database ----
    var connStr = builder.Configuration.GetConnectionString("MySql");
    if (string.IsNullOrEmpty(connStr))
    {
        throw new InvalidOperationException("Không tìm thấy Chuỗi kết nối MySql trong appsettings.json!");
    }

    Console.WriteLine($"🔍 Đang kết nối MySQL với chuỗi: {connStr}");

    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseMySql(connStr, new MySqlServerVersion(new Version(8, 0, 36))));

    // ---- Tăng giới hạn body size để nhận ảnh Base64 (mặc định 30MB) ----
    builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o =>
    {
        o.MultipartBodyLengthLimit = 30 * 1024 * 1024;
    });
    builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 30 * 1024 * 1024);

    // ---- CORS: Cho phép web app gọi vào ----
    builder.Services.AddCors(opts =>
    {
        opts.AddPolicy("AllowAll", policy =>
        {
            policy.AllowAnyOrigin()
                  .AllowAnyMethod()
                  .AllowAnyHeader();
        });
    });

    // ---- Port mặc định: 5005 (Chạy Local hoặc qua IIS Reverse Proxy) ----
    builder.WebHost.UseUrls("http://0.0.0.0:5005");

    var app = builder.Build();

    // Lắng nghe sự kiện điểm danh realtime từ ZKTeco -> Phát Notification đẩy sang Vercel/Firebase
    var zkService = app.Services.GetRequiredService<ZKService>();
    var notiService = app.Services.GetRequiredService<AttendanceNotificationService>();
    zkService.OnRealtimeAttendance += (pin, time, verifyMode) =>
    {
        _ = notiService.ProcessAttendanceAsync(pin, time, verifyMode);
    };

    // ---- Auto migrate database khi khởi động ----
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated(); // Tạo bảng nếu chưa có
        try
        {
            db.Database.ExecuteSqlRaw("ALTER TABLE users ADD COLUMN has_face BOOLEAN NOT NULL DEFAULT 0;");
        }
        catch { /* Bỏ qua nếu cột đã tồn tại */ }
        
        try
        {
            db.Database.ExecuteSqlRaw("ALTER TABLE users ADD COLUMN device_id VARCHAR(50) NULL;");
        }
        catch { }

        try
        {
            db.Database.ExecuteSqlRaw("ALTER TABLE sync_history ADD COLUMN device_id VARCHAR(50) NULL;");
        }
        catch { }
    }

    // ---- Bắt toàn bộ Request để xem máy chấm công có gọi nhầm đường dẫn không ----
    app.Use(async (context, next) =>
    {
        var path = context.Request.Path;
        if (!path.StartsWithSegments("/api/users") && !path.StartsWithSegments("/iclock")) // Bỏ qua log của API users và ADMS polling để tránh nhiễu
        {
            try
            {
                var logPath = System.IO.Path.Combine(AppContext.BaseDirectory, "api_requests.log");
                System.IO.File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [CATCH-ALL] Dang co request toi: {context.Request.Method} {path} tu {context.Connection.RemoteIpAddress}\n");
            }
            catch { }
        }
        await next();
    });

    app.UseResponseCompression();
    app.UseCors("AllowAll");

    // ---- Serve register.html trực tiếp qua endpoint (không cần StaticFiles middleware) ----
    app.MapGet("/register.html", async (HttpContext ctx) =>
    {
        var filePath = System.IO.Path.Combine(AppContext.BaseDirectory, "register.html");
        if (!System.IO.File.Exists(filePath))
        {
            ctx.Response.StatusCode = 404;
            await ctx.Response.WriteAsync("register.html not found in app directory.");
            return;
        }
        ctx.Response.ContentType = "text/html; charset=utf-8";
        await ctx.Response.SendFileAsync(filePath);
    });

    app.MapControllers();

    Console.WriteLine("✅ ZKFace API đang chạy tại: http://localhost:5000");
    Console.WriteLine("📡 Đang chờ kết nối từ web app...");
    Console.WriteLine("🗄️  MySQL database: zkface_db");

    app.Run();
}
catch (Exception ex)
{
    string logMsg = $"[{DateTime.Now}] CRITICAL STARTUP ERROR: {ex.Message}\n{ex.StackTrace}\n\n";
    File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "startup_error.log"), logMsg);
    throw;
}

