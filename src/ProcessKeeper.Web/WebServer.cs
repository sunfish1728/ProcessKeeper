using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ProcessKeeper.Core;

namespace ProcessKeeper.Web;

/// <summary>
/// 網頁管理介面 + API。Windows 版與 Linux 版共用。
/// 安全機制：
///  - 所有 /api 要求都必須帶 X-PK 標頭（防止其他網站偷偷送出要求）
///  - 沒設密碼時只接受 localhost 開啟（防止 DNS rebinding）
///  - 有密碼時需登入（cookie），指令列 / 桌面視窗則用 X-PK-Token
/// </summary>
public sealed class WebServer
{
    public const int DefaultPort = ManagerSettings.DefaultWebPort;
    public const string Version = "1.1.2";

    public sealed record LoginBody(string? Password);
    public sealed record PasswordBody(string? Password);
    public sealed record HealthTestBody(HealthCheckType Type, string? Target);
    public sealed record SettingsBody(string? WebHost, int? WebPort, bool? StopAllOnExit, int? LogRetentionDays, bool? WebUiEnabled = null);

    private readonly Supervisor _sup;
    private readonly IWebPlatform _platform;
    private readonly string _cliToken;
    private readonly ConcurrentDictionary<string, DateTime> _sessions = new();
    private const string Cookie = "pk_session";

    public static readonly JsonSerializerOptions ApiJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly Lazy<string> IndexHtml = new(() =>
    {
        using var stream = typeof(WebServer).Assembly.GetManifestResourceStream("index.html")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    private const string Favicon = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 32 32'><rect x='1' y='1' width='30' height='30' rx='7' fill='#16805c'/><polyline points='5,17.6 11.5,17.6 14.4,10.2 18.2,24 21.1,16 27,16' fill='none' stroke='#fff' stroke-width='3' stroke-linecap='round' stroke-linejoin='round'/></svg>";

    private bool HasPassword => !string.IsNullOrEmpty(_sup.Settings.WebPasswordHash);

    public WebServer(Supervisor sup, IWebPlatform platform, string cliToken)
    {
        _sup = sup;
        _platform = platform;
        _cliToken = cliToken;
    }

    public static bool IsLoopbackHost(string host) =>
        host is "127.0.0.1" or "localhost" or "::1" or "[::1]";

    /// <summary>網頁要給人看的網址（0.0.0.0 時改用 127.0.0.1）。</summary>
    public static string LocalUrl(string host, int port)
    {
        var h = host is "0.0.0.0" or "*" ? "127.0.0.1" : host;
        if (h.Contains(':') && !h.StartsWith('[')) h = "[" + h + "]";
        return $"http://{h}:{port}";
    }

    /// <summary>建立網頁伺服器（還沒啟動）。</summary>
    public static WebApplication Build(Supervisor sup, IWebPlatform platform, string host, int port, string cliToken,
        string contentRoot, bool consoleLog)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            Args = Array.Empty<string>(),
            ContentRootPath = contentRoot,
        });
        builder.Logging.ClearProviders();
        if (consoleLog)
            builder.Logging.AddSimpleConsole(o => o.SingleLine = true).SetMinimumLevel(LogLevel.Warning);
        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
            o.SerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
        });
        builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(30));
        builder.WebHost.ConfigureKestrel(k =>
        {
            if (host == "localhost") k.ListenLocalhost(port);
            else if (host is "0.0.0.0" or "*") k.ListenAnyIP(port);
            else k.Listen(IPAddress.Parse(host.Trim('[', ']')), port);
        });
        var app = builder.Build();
        new WebServer(sup, platform, cliToken).Map(app);
        return app;
    }

    /// <summary>判斷例外是不是「連接埠被占用」。</summary>
    public static bool IsPortInUse(Exception ex) =>
        ex is IOException io && (io.InnerException is System.Net.Sockets.SocketException ||
                                 io.Message.Contains("address already in use", StringComparison.OrdinalIgnoreCase))
        || ex.InnerException is System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.AddressAlreadyInUse }
        || ex is System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.AddressAlreadyInUse };

    private string DisabledPage() =>
        "<!doctype html><meta charset=utf-8><title>ProcessKeeper</title><body style=\"font-family:sans-serif;padding:40px\">" +
        "<h2>網頁管理介面目前是關閉的</h2>" +
        (_platform.Os == "windows"
            ? "<p>請在 ProcessKeeper 視窗的「設定」中開啟網頁管理介面。</p>"
            : "<p>請使用桌面程式：<code>processkeeper gui</code>（或應用程式選單中的 ProcessKeeper）。</p>" +
              "<p>若要用手機 / 其他電腦管理，請在桌面程式的「設定」中開啟網頁管理介面。</p>") +
        "</body>";

    public void Map(WebApplication app)
    {
        app.Use(async (ctx, next) =>
        {
            ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
            ctx.Response.Headers["X-Frame-Options"] = "DENY";
            ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
            if (!ctx.Request.Path.StartsWithSegments("/api"))
            {
                await next();
                return;
            }
            if (!ctx.Request.Headers.ContainsKey("X-PK"))
            {
                ctx.Response.StatusCode = 403;
                await ctx.Response.WriteAsJsonAsync(new { error = "缺少 X-PK 標頭" });
                return;
            }
            if (!HasPassword && !IsLoopbackHost(ctx.Request.Host.Host))
            {
                ctx.Response.StatusCode = 403;
                await ctx.Response.WriteAsJsonAsync(new { error = "尚未設定密碼，只允許以 localhost / 127.0.0.1 開啟" });
                return;
            }
            var path = ctx.Request.Path.Value ?? "";
            if (path is "/api/login" or "/api/auth-state" || IsAuthorized(ctx))
            {
                await next();
                return;
            }
            ctx.Response.StatusCode = 401;
            await ctx.Response.WriteAsJsonAsync(new { error = "請先登入", needLogin = true });
        });

        app.MapGet("/", () => _sup.Settings.WebUiEnabled
            ? Results.Content(IndexHtml.Value, "text/html; charset=utf-8")
            : Results.Content(DisabledPage(), "text/html; charset=utf-8"));
        app.MapGet("/favicon.svg", () => Results.Content(Favicon, "image/svg+xml"));

        // ---- 登入 ----
        app.MapGet("/api/auth-state", (HttpContext ctx) => new
        {
            hasPassword = HasPassword,
            authorized = IsAuthorized(ctx),
            os = _platform.Os,
        });
        app.MapPost("/api/login", async (HttpContext ctx, LoginBody body) =>
        {
            if (!HasPassword) return Results.Ok(new { ok = true });
            if (!PasswordHash.Verify(body.Password ?? "", _sup.Settings.WebPasswordHash))
            {
                await Task.Delay(1000);
                _sup.AddEvent(EventLevel.Warn, "", $"網頁登入失敗（來自 {ctx.Connection.RemoteIpAddress}）");
                return Results.Json(new { error = "密碼錯誤" }, statusCode: 401);
            }
            IssueSession(ctx);
            return Results.Ok(new { ok = true });
        });
        app.MapPost("/api/logout", (HttpContext ctx) =>
        {
            if (ctx.Request.Cookies.TryGetValue(Cookie, out var sid)) _sessions.TryRemove(sid, out _);
            ctx.Response.Cookies.Delete(Cookie);
            return Results.Ok(new { ok = true });
        });

        // ---- 程式 ----
        app.MapGet("/api/apps", () => new { apps = _sup.Runners.Select(Dto), groups = _sup.Groups });
        app.MapGet("/api/apps/{id:guid}", (Guid id) =>
        {
            var r = _sup.Find(id);
            return r == null ? NotFound() : Results.Json(r.Config, ApiJson);
        });
        app.MapPost("/api/apps", (AppConfig cfg, bool? start) =>
        {
            var err = Validate(cfg);
            if (err != null) return Results.BadRequest(new { error = err });
            cfg.Id = Guid.NewGuid();
            var r = _sup.AddApp(cfg);
            if (start == true) r.Start();
            return Results.Json(Dto(r), ApiJson);
        });
        app.MapPut("/api/apps/{id:guid}", (Guid id, AppConfig cfg) =>
        {
            var r = _sup.Find(id);
            if (r == null) return NotFound();
            var err = Validate(cfg);
            if (err != null) return Results.BadRequest(new { error = err });
            cfg.Id = id;
            _sup.UpdateApp(cfg);
            return Results.Json(Dto(r), ApiJson);
        });
        app.MapDelete("/api/apps/{id:guid}", (Guid id) =>
        {
            if (_sup.Find(id) == null) return NotFound();
            _sup.RemoveApp(id);
            return Results.Ok(new { ok = true });
        });
        app.MapPost("/api/apps/{id:guid}/{action}", (Guid id, string action, int? delta) =>
        {
            var r = _sup.Find(id);
            if (r == null) return NotFound();
            switch (action)
            {
                case "start": r.Start(); break;
                case "stop": r.Stop(); break;
                case "restart": r.Restart(); break;
                case "move": _sup.Move(id, delta ?? 0); break;
                case "duplicate":
                    var copy = r.Config.Clone(newId: true);
                    copy.Name += "（複製）";
                    return Results.Json(Dto(_sup.AddApp(copy)), ApiJson);
                case "clear-output": r.Output.Clear(); break;
                default: return Results.BadRequest(new { error = "未知的動作：" + action });
            }
            return Results.Json(Dto(r), ApiJson);
        });
        app.MapPost("/api/all/{action}", (string action, string? group) =>
        {
            var g = string.IsNullOrEmpty(group) ? null : group;
            switch (action)
            {
                case "start": _sup.StartAll(g); break;
                case "stop": _sup.StopAll(g); break;
                case "restart": _sup.RestartAll(g); break;
                default: return Results.BadRequest(new { error = "未知的動作" });
            }
            return Results.Ok(new { ok = true });
        });
        app.MapGet("/api/apps/{id:guid}/output", (Guid id, long? after, int? max) =>
        {
            var r = _sup.Find(id);
            if (r == null) return NotFound();
            var lines = r.Output.GetSince(after ?? 0, Math.Clamp(max ?? 2000, 1, 5000));
            return Results.Json(new
            {
                last = lines.Count > 0 ? lines[^1].Seq : after ?? 0,
                lines = lines.Select(l => new { seq = l.Seq, t = l.Time.ToString("HH:mm:ss"), text = l.Text, err = l.IsError }),
            }, ApiJson);
        });
        app.MapGet("/api/apps/{id:guid}/logfile", (Guid id) =>
        {
            var r = _sup.Find(id);
            if (r == null || !File.Exists(r.LogFilePath)) return Results.NotFound(new { error = "今天還沒有記錄檔" });
            var fs = new FileStream(r.LogFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Results.Stream(fs, "text/plain; charset=utf-8", Path.GetFileName(r.LogFilePath));
        });
        app.MapGet("/api/events", (long? after) => _sup.GetEventsSince(after ?? 0).Select(e => new
        {
            seq = e.Seq,
            time = e.Time.ToString("MM-dd HH:mm:ss"),
            level = e.Level.ToString(),
            app = e.AppName,
            message = e.Message,
            notify = e.Notify,
        }));
        app.MapPost("/api/preview", (AppConfig cfg) =>
        {
            try
            {
                var plan = LaunchResolver.Build(cfg);
                return Results.Ok(new { command = plan.Display, workDir = plan.StartInfo.WorkingDirectory });
            }
            catch (Exception ex) { return Results.Ok(new { error = ex.Message }); }
        });
        app.MapPost("/api/health-test", async (HealthTestBody b) =>
        {
            var (ok, detail) = await HealthChecker.CheckAsync(b.Type, b.Target ?? "");
            return new { ok, detail };
        });
        app.MapGet("/api/fs", (string? path) => BrowseFs(path));

        // ---- 設定 ----
        app.MapGet("/api/settings", () => SettingsDto());
        app.MapPut("/api/settings", (SettingsBody b) =>
        {
            var s = _sup.Settings;
            var host = (b.WebHost ?? s.WebHost).Trim();
            if (!IsLoopbackHost(host) && !HasPassword)
                return Results.BadRequest(new { error = "要讓其他裝置連線，請先設定密碼。" });
            if (host != "0.0.0.0" && host != "localhost" && !IPAddress.TryParse(host, out _))
                return Results.BadRequest(new { error = "監聽位址格式不正確" });
            var port = Math.Clamp(b.WebPort ?? s.WebPort, 1, 65535);
            var restartNeeded = host != s.WebHost || port != s.WebPort;
            s.WebHost = host;
            s.WebPort = port;
            if (b.StopAllOnExit is bool stop) s.StopAllOnExit = stop;
            if (b.WebUiEnabled is bool web) s.WebUiEnabled = web;
            if (b.LogRetentionDays is int keep) s.LogRetentionDays = Math.Clamp(keep, 1, 3650);
            _sup.Save();
            return Results.Ok(new { ok = true, restartNeeded });
        });
        app.MapPost("/api/shutdown", () =>
        {
            _sup.AddEvent(EventLevel.Info, "", "收到關閉要求");
            Task.Run(async () =>
            {
                await Task.Delay(300);
                _platform.RequestShutdown();
            });
            return Results.Ok(new { ok = true });
        });
        app.MapPost("/api/password", (HttpContext ctx, PasswordBody b) =>
        {
            var pw = b.Password ?? "";
            if (pw.Length == 0)
            {
                if (!IsLoopbackHost(_sup.Settings.WebHost))
                    return Results.BadRequest(new { error = "目前開放其他裝置連線，不能移除密碼。請先改回「只有本機」。" });
                _sup.Settings.WebPasswordHash = "";
                _sessions.Clear();
            }
            else
            {
                if (pw.Length < 6) return Results.BadRequest(new { error = "密碼至少需要 6 個字元" });
                _sup.Settings.WebPasswordHash = PasswordHash.Create(pw);
                _sessions.Clear();
                IssueSession(ctx);
            }
            _sup.Save();
            _sup.AddEvent(EventLevel.Info, "", pw.Length == 0 ? "已移除網頁密碼" : "已設定網頁密碼");
            return Results.Ok(new { ok = true });
        });
        app.MapPost("/api/service/{action}", (string action) =>
        {
            if (action is not ("install" or "uninstall"))
                return Results.Ok(new { ok = false, message = "未知的動作", status = _platform.StartupStatus() });
            var (ok, message) = _platform.SetStartup(action == "install");
            return Results.Ok(new { ok, message, status = _platform.StartupStatus() });
        });
        app.MapGet("/api/export", () =>
        {
            var json = JsonSerializer.Serialize(_sup.Runners.Select(r => r.Config).ToList(), Json.Options);
            return Results.File(Encoding.UTF8.GetBytes(json), "application/json", $"ProcessKeeper_程式清單_{DateTime.Now:yyyyMMdd}.json");
        });
        app.MapPost("/api/import", async (HttpRequest req) =>
        {
            using var reader = new StreamReader(req.Body);
            var text = await reader.ReadToEndAsync();
            try
            {
                var list = text.TrimStart().StartsWith('[')
                    ? JsonSerializer.Deserialize<List<AppConfig>>(text, Json.Options)
                    : JsonSerializer.Deserialize<ManagerSettings>(text, Json.Options)?.Apps;
                if (list == null || list.Count == 0) return Results.BadRequest(new { error = "檔案中沒有程式資料" });
                return Results.Ok(new { count = _sup.ImportApps(list) });
            }
            catch (Exception ex) { return Results.BadRequest(new { error = "格式錯誤：" + ex.Message }); }
        });
    }

    private static IResult NotFound() => Results.NotFound(new { error = "找不到這個程式" });

    private static string? Validate(AppConfig c)
    {
        if (string.IsNullOrWhiteSpace(c.Path)) return "請填寫要執行的程式或腳本";
        if (string.IsNullOrWhiteSpace(c.Name)) c.Name = Path.GetFileNameWithoutExtension(c.Path.Trim());
        if (c.HealthCheck != HealthCheckType.None && string.IsNullOrWhiteSpace(c.HealthTarget)) return "已啟用健康檢查，請填寫檢查目標";
        c.EnvironmentVariables ??= new Dictionary<string, string>();
        return null;
    }

    public static object Dto(AppRunner r)
    {
        var c = r.Config;
        var now = DateTime.Now;
        return new
        {
            id = c.Id,
            name = c.Name,
            group = c.Group,
            path = c.Path,
            arguments = c.Arguments,
            enabled = c.Enabled,
            autoStart = c.AutoStart,
            autoRestart = c.AutoRestart,
            healthEnabled = c.HealthCheck != HealthCheckType.None,
            state = r.State.ToString(),
            adopted = r.IsAdopted,
            capturing = r.IsCapturing,
            pid = r.Pid,
            cpu = Math.Round(r.CpuPercent, 1),
            memory = r.MemoryBytes,
            processCount = r.ProcessCount,
            uptime = r.State == RunState.Running && r.StartedAt is DateTime st ? (now - st).TotalSeconds : (double?)null,
            restarts = r.RestartCount,
            lastExitCode = r.LastExitCode,
            message = r.LastMessage,
            health = r.HealthStatus,
            logFile = r.LogFilePath,
            nextStartIn = r.NextStartAt is DateTime ns ? Math.Max(0, Math.Ceiling((ns - now).TotalSeconds)) : (double?)null,
        };
    }

    private object SettingsDto()
    {
        var s = _sup.Settings;
        var d = new Dictionary<string, object?>
        {
            ["os"] = _platform.Os,
            ["stopAllOnExit"] = s.StopAllOnExit,
            ["logRetentionDays"] = s.LogRetentionDays,
            ["webUiEnabled"] = s.WebUiEnabled,
            ["webHost"] = s.WebHost,
            ["webPort"] = s.WebPort,
            ["hasPassword"] = HasPassword,
            ["dataDir"] = _sup.Store.DataDir,
            ["version"] = Version,
            ["user"] = Environment.UserName,
            ["hostname"] = Environment.MachineName,
            ["service"] = _platform.StartupStatus(),
        };
        foreach (var kv in _platform.Info()) d[kv.Key] = kv.Value;
        return d;
    }

    private bool IsAuthorized(HttpContext ctx)
    {
        if (ctx.Request.Headers.TryGetValue("X-PK-Token", out var tok) &&
            CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(tok.ToString()), Encoding.UTF8.GetBytes(_cliToken)))
            return true;
        if (ctx.Request.Cookies.TryGetValue(Cookie, out var sid) && _sessions.TryGetValue(sid, out var exp) && exp > DateTime.UtcNow)
            return true;
        // 沒設密碼：只允許本機連線（中介層已經擋掉非 localhost 的 Host）
        return !HasPassword && ctx.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip);
    }

    private void IssueSession(HttpContext ctx)
    {
        var sid = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _sessions[sid] = DateTime.UtcNow.AddDays(30);
        ctx.Response.Cookies.Append(Cookie, sid, new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Strict,
            Secure = ctx.Request.IsHttps,
            Expires = DateTimeOffset.UtcNow.AddDays(30),
        });
    }

    /// <summary>網頁上的「瀏覽…」對話框。Windows 在最上層列出磁碟機。</summary>
    private object BrowseFs(string? path)
    {
        try
        {
            var isWin = _platform.Os == "windows";
            if (isWin && path == "::drives")
            {
                var drives = DriveInfo.GetDrives().Where(d => d.IsReady)
                    .Select(d => (object)new { name = d.Name, dir = true, exec = false }).ToList();
                return new { path = "", parent = (string?)null, entries = drives };
            }
            var full = string.IsNullOrWhiteSpace(path) ? _platform.Home : Path.GetFullPath(path);
            if (File.Exists(full)) full = Path.GetDirectoryName(full)!;
            if (!Directory.Exists(full)) full = _platform.Home;
            var dir = new DirectoryInfo(full);
            var entries = new List<object>();
            foreach (var d in dir.EnumerateDirectories().OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).Take(1000))
                entries.Add(new { name = d.Name, dir = true, exec = false });
            foreach (var f in dir.EnumerateFiles().OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).Take(2000))
                entries.Add(new { name = f.Name, dir = false, exec = _platform.IsExecutable(f.FullName) });
            var parent = dir.Parent?.FullName ?? (isWin ? "::drives" : null);
            return new { path = dir.FullName, parent, entries };
        }
        catch (Exception ex)
        {
            return new { path = path ?? "", parent = (string?)null, entries = Array.Empty<object>(), error = ex.Message };
        }
    }
}
