// ProcessKeeper 自我測試：dotnet run --project tests/ProcessKeeper.SelfTest
// 不依賴測試框架，每個測試失敗就丟例外。Windows / Linux 都能執行（部分測試只在 Linux 跑）。
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using ProcessKeeper.Core;
using ProcessKeeper.Web;

var tests = new List<(string Name, Func<Task> Run)>();
void T(string name, Func<Task> run) => tests.Add((name, run));
void TS(string name, Action run) => tests.Add((name, () => { run(); return Task.CompletedTask; }));
static void Check(bool cond, string msg) { if (!cond) throw new Exception(msg); }
static string TempDir() { var d = Path.Combine(Path.GetTempPath(), "pk_test_" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(d); return d; }
static async Task<bool> WaitFor(Func<bool> cond, int ms = 8000)
{
    var end = DateTime.UtcNow.AddMilliseconds(ms);
    while (DateTime.UtcNow < end) { if (cond()) return true; await Task.Delay(50); }
    return cond();
}
static int FreePort() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); var p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }
bool linux = OperatingSystem.IsLinux();

// ───── 設定 ─────
TS("預設網頁連接埠是 5763，且預設開啟", () =>
{
    var s = new ManagerSettings();
    Check(s.WebPort == 5763, "WebPort=" + s.WebPort);
    Check(s.WebUiEnabled, "WebUiEnabled 應為 true");
    Check(s.WebHost == "127.0.0.1", "WebHost=" + s.WebHost);
    Check(WebServer.DefaultPort == 5763, "WebServer.DefaultPort");
});
TS("舊設定升級：8765 → 5763、開啟網頁", () =>
{
    var dir = TempDir();
    File.WriteAllText(Path.Combine(dir, "config.json"), """{"Version":1,"WebPort":8765,"WebUiEnabled":false,"Apps":[]}""");
    var s = new ConfigStore(dir).Load();
    Check(s.WebPort == 5763 && s.WebUiEnabled && s.Version == 2, $"{s.WebPort} {s.WebUiEnabled} {s.Version}");
});
TS("舊設定升級：自訂連接埠保留", () =>
{
    var s = new ManagerSettings { Version = 1, WebPort = 9000 };
    ConfigStore.Migrate(s);
    Check(s.WebPort == 9000, "自訂連接埠被改掉了");
});
TS("新版設定不會再被升級邏輯改動", () =>
{
    var s = new ManagerSettings { WebUiEnabled = false, WebPort = 8765 };
    ConfigStore.Migrate(s);
    Check(!s.WebUiEnabled && s.WebPort == 8765, "v2 設定被改動");
});
TS("設定存檔後可讀回", () =>
{
    var dir = TempDir();
    var store = new ConfigStore(dir);
    var s = new ManagerSettings();
    s.Apps.Add(new AppConfig { Name = "測試", Path = "/bin/true", Group = "組" });
    store.Save(s);
    var back = store.Load();
    Check(back.Apps.Count == 1 && back.Apps[0].Name == "測試" && back.Apps[0].Group == "組", "讀回內容不符");
});
TS("壞掉的設定檔會被備份並改用預設值", () =>
{
    var dir = TempDir();
    File.WriteAllText(Path.Combine(dir, "config.json"), "{ 這不是 JSON");
    var store = new ConfigStore(dir);
    var s = store.Load();
    Check(s.Apps.Count == 0 && store.LastLoadError != null, "沒有回報錯誤");
    Check(Directory.GetFiles(dir, "config.json.broken_*").Length == 1, "沒有備份壞檔");
});
TS("AppConfig.Clone(newId) 產生新 ID 並深拷貝環境變數", () =>
{
    var a = new AppConfig { Name = "a", EnvironmentVariables = { ["X"] = "1" } };
    var b = a.Clone(newId: true);
    b.EnvironmentVariables["X"] = "2";
    Check(a.Id != b.Id && a.EnvironmentVariables["X"] == "1", "Clone 不正確");
});

// ───── 記錄 / 輸出 ─────
TS("LogBuffer 依序號取得新行", () =>
{
    var b = new LogBuffer(100);
    for (int i = 0; i < 10; i++) b.Add("line" + i);
    var since = b.GetSince(5);
    Check(since.Count == 5 && since[0].Text == "line5", "GetSince 結果不正確");
});
TS("LogBuffer 超過容量會丟掉最舊的", () =>
{
    var b = new LogBuffer(10);
    for (int i = 0; i < 25; i++) b.Add("x" + i);
    var all = b.GetSince(0);
    Check(all.Count == 10 && all[^1].Text == "x24", "容量處理不正確");
});
TS("輸出解碼：UTF-8 中文", () =>
{
    var s = OutputReader.Decode(Encoding.UTF8.GetBytes("你好 world"), Encoding.Latin1, autoDetect: true);
    Check(s == "你好 world", s);
});
TS("輸出解碼：非 UTF-8 時改用備用編碼", () =>
{
    var bytes = new byte[] { 0xE9, 0x41 }; // 不是合法 UTF-8
    var s = OutputReader.Decode(bytes, Encoding.Latin1, autoDetect: true);
    Check(s == "éA", s);
});
T("輸出逐行讀取（含最後沒有換行的一行）", async () =>
{
    var lines = new List<string>();
    var ms = new MemoryStream(Encoding.UTF8.GetBytes("a\nb\r\nc"));
    await OutputReader.PumpAsync(ms, Encoding.UTF8, true, l => { lock (lines) lines.Add(l); });
    Check(string.Join("|", lines) == "a|b|c", string.Join("|", lines));
});

// ───── 健康檢查 ─────
TS("健康檢查目標解析", () =>
{
    var (h1, p1) = HealthChecker.ParseHostPort("3306");
    var (h2, p2) = HealthChecker.ParseHostPort("example.com:8080");
    Check(h1 == "127.0.0.1" && p1 == 3306, $"{h1}:{p1}");
    Check(h2 == "example.com" && p2 == 8080, $"{h2}:{p2}");
});
T("TCP 健康檢查：有監聽 = 正常、沒監聽 = 失敗", async () =>
{
    var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
    var port = ((IPEndPoint)l.LocalEndpoint).Port;
    var (ok, _) = await HealthChecker.CheckAsync(HealthCheckType.Tcp, port.ToString());
    l.Stop();
    var (bad, _) = await HealthChecker.CheckAsync(HealthCheckType.Tcp, FreePort().ToString());
    Check(ok && !bad, $"ok={ok} bad={bad}");
});

// ───── 啟動方式判斷（Linux） ─────
if (linux)
{
    TS("Linux：.sh 用 bash、.py 用 python3", () =>
    {
        var dir = TempDir();
        var sh = Path.Combine(dir, "a.sh"); File.WriteAllText(sh, "echo hi");
        var py = Path.Combine(dir, "b.py"); File.WriteAllText(py, "print(1)");
        var p1 = LaunchResolver.Build(new AppConfig { Path = sh });
        var p2 = LaunchResolver.Build(new AppConfig { Path = py });
        Check(p1.StartInfo.FileName.EndsWith("bash"), p1.StartInfo.FileName);
        Check(p2.StartInfo.FileName.Contains("python"), p2.StartInfo.FileName);
        Check(p1.StartInfo.WorkingDirectory == dir, "工作目錄應為腳本所在資料夾");
    });
    TS("Linux：指令名稱（sleep）會從 PATH 找到", () =>
    {
        var p = LaunchResolver.Build(new AppConfig { Path = "sleep", Arguments = "1" });
        Check(p.Display.Contains("sleep"), p.Display);
    });
    T("找不到的程式：啟動時回報錯誤，不會卡在運行中", async () =>
    {
        using var sup = new Supervisor(new ConfigStore(TempDir()));
        sup.Begin(200);
        var r = sup.AddApp(new AppConfig { Name = "m", Path = "/沒有/這個/檔案", AutoRestart = false });
        r.Start();
        Check(await WaitFor(() => r.State is RunState.Failed or RunState.Exited or RunState.Stopped && r.LastMessage.Length > 0), $"{r.State} {r.LastMessage}");
        Check(r.State != RunState.Running, "不應該是運行中");
        sup.Shutdown(true);
    });
}

// ───── 守護（Linux 實際啟動程式） ─────
if (linux)
{
    T("啟動 / 停止", async () =>
    {
        using var sup = new Supervisor(new ConfigStore(TempDir()));
        sup.Begin(200);
        var r = sup.AddApp(new AppConfig { Name = "s", Path = "sleep", Arguments = "30", AutoRestart = false });
        r.Start();
        Check(await WaitFor(() => r.State == RunState.Running), "沒有進入運行中：" + r.State);
        Check(r.Pid > 0, "沒有 PID");
        r.Stop();
        Check(await WaitFor(() => r.State == RunState.Stopped), "沒有停止：" + r.State);
        sup.Shutdown(true);
    });
    T("擷取輸出", async () =>
    {
        using var sup = new Supervisor(new ConfigStore(TempDir()));
        sup.Begin(200);
        var dir = TempDir();
        var sh = Path.Combine(dir, "out.sh");
        File.WriteAllText(sh, "echo 中文輸出\necho err 1>&2\nsleep 30\n");
        var r = sup.AddApp(new AppConfig { Name = "o", Path = sh });
        r.Start();
        Check(await WaitFor(() => r.Output.GetSince(0).Any(l => l.Text.Contains("中文輸出"))), "沒有擷取到輸出");
        Check(await WaitFor(() => r.Output.GetSince(0).Any(l => l.IsError && l.Text.Contains("err"))), "沒有擷取到錯誤輸出");
        sup.Shutdown(true);
    });
    T("異常結束會自動重啟", async () =>
    {
        using var sup = new Supervisor(new ConfigStore(TempDir()));
        sup.Begin(200);
        var dir = TempDir();
        var sh = Path.Combine(dir, "crash.sh");
        File.WriteAllText(sh, "sleep 0.3\nexit 3\n");
        var r = sup.AddApp(new AppConfig { Name = "c", Path = sh, AutoRestart = true, RestartDelaySeconds = 0, MaxRestarts = 0 });
        r.Start();
        Check(await WaitFor(() => r.RestartCount >= 1, 10000), "沒有自動重啟");
        Check(r.LastExitCode == 3, "結束代碼=" + r.LastExitCode);
        sup.Shutdown(true);
    });
    T("超過重啟次數上限會標示失敗", async () =>
    {
        using var sup = new Supervisor(new ConfigStore(TempDir()));
        sup.Begin(200);
        var r = sup.AddApp(new AppConfig { Name = "f", Path = "false", AutoRestart = true, RestartDelaySeconds = 0, MaxRestarts = 2, RestartWindowMinutes = 10 });
        r.Start();
        Check(await WaitFor(() => r.State == RunState.Failed, 15000), "沒有變成失敗：" + r.State);
        sup.Shutdown(true);
    });
    T("停止時會一併結束子程式", async () =>
    {
        using var sup = new Supervisor(new ConfigStore(TempDir()));
        sup.Begin(200);
        var dir = TempDir();
        var marker = "pk_child_" + Guid.NewGuid().ToString("N")[..6];
        var sh = Path.Combine(dir, "tree.sh");
        File.WriteAllText(sh, $"bash -c 'exec -a {marker} sleep 300' &\nsleep 300\n");
        var r = sup.AddApp(new AppConfig { Name = "t", Path = sh, AutoRestart = false });
        r.Start();
        Check(await WaitFor(() => ChildAlive(marker)), "子程式沒有啟動");
        r.Stop();
        Check(await WaitFor(() => r.State == RunState.Stopped), "沒有停止");
        Check(await WaitFor(() => !ChildAlive(marker)), "子程式還活著");
        sup.Shutdown(true);
    });
    T("全部啟動只啟動「包含在全部啟動」的程式，可依分組", async () =>
    {
        using var sup = new Supervisor(new ConfigStore(TempDir()));
        sup.Begin(200);
        var a = sup.AddApp(new AppConfig { Name = "a", Path = "sleep", Arguments = "30", Group = "甲" });
        var b = sup.AddApp(new AppConfig { Name = "b", Path = "sleep", Arguments = "30", Group = "乙" });
        var c = sup.AddApp(new AppConfig { Name = "c", Path = "sleep", Arguments = "30", Group = "甲", Enabled = false });
        sup.StartAll("甲");
        Check(await WaitFor(() => a.State == RunState.Running), "a 沒有啟動");
        await Task.Delay(500);
        Check(b.State == RunState.Stopped && c.State == RunState.Stopped, $"b={b.State} c={c.State}");
        sup.Shutdown(true);
    });
    T("事件記錄", async () =>
    {
        using var sup = new Supervisor(new ConfigStore(TempDir()));
        sup.AddEvent(EventLevel.Warn, "x", "測試事件");
        var ev = sup.GetEventsSince(0);
        Check(ev.Any(e => e.Message == "測試事件" && e.Level == EventLevel.Warn), "找不到事件");
        await Task.CompletedTask;
    });
}

// ───── 網頁介面 ─────
TS("密碼雜湊與驗證", () =>
{
    var h = PasswordHash.Create("secret123");
    Check(h.StartsWith("pbkdf2$"), h);
    Check(PasswordHash.Verify("secret123", h) && !PasswordHash.Verify("wrong", h), "驗證結果不正確");
    Check(!PasswordHash.Verify("x", "壞掉的字串"), "壞掉的雜湊應該驗證失敗");
});
TS("IsLoopbackHost", () =>
{
    Check(WebServer.IsLoopbackHost("127.0.0.1") && WebServer.IsLoopbackHost("localhost") && WebServer.IsLoopbackHost("[::1]"), "本機判斷錯誤");
    Check(!WebServer.IsLoopbackHost("0.0.0.0") && !WebServer.IsLoopbackHost("192.168.1.2"), "非本機判斷錯誤");
    Check(WebServer.LocalUrl("0.0.0.0", 5763) == "http://127.0.0.1:5763", WebServer.LocalUrl("0.0.0.0", 5763));
});
T("網頁伺服器：首頁、安全標頭、API", async () =>
{
    await using var w = await TestWeb.Start();
    var home = await w.Http.GetStringAsync("/");
    Check(home.Contains("ProcessKeeper") && home.Contains("<script"), "首頁內容不對");
    // 沒有 X-PK 標頭 → 403
    var noHeader = await w.Http.GetAsync("/api/apps");
    Check(noHeader.StatusCode == HttpStatusCode.Forbidden, "沒帶 X-PK 應該被拒絕：" + noHeader.StatusCode);
    // 本機、沒密碼 → 可以用
    var st = await w.Api.GetFromJsonAsync<JsonElement>("/api/auth-state");
    Check(st.GetProperty("authorized").GetBoolean() && st.GetProperty("os").GetString() == "test", st.ToString());
    var s = await w.Api.GetFromJsonAsync<JsonElement>("/api/settings");
    Check(s.GetProperty("webPort").GetInt32() == 5763, s.ToString());
});
T("網頁伺服器：Host 不是 localhost 且沒密碼 → 拒絕（防 DNS rebinding）", async () =>
{
    await using var w = await TestWeb.Start();
    var req = new HttpRequestMessage(HttpMethod.Get, "/api/apps");
    req.Headers.Host = "evil.example.com";
    var r = await w.Api.SendAsync(req);
    Check(r.StatusCode == HttpStatusCode.Forbidden, r.StatusCode.ToString());
});
T("網頁伺服器：新增 / 修改 / 刪除程式", async () =>
{
    await using var w = await TestWeb.Start();
    var add = await w.Api.PostAsJsonAsync("/api/apps", new { name = "網頁新增", path = "/bin/true" });
    Check(add.IsSuccessStatusCode, await add.Content.ReadAsStringAsync());
    var id = (await add.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString();
    var cfg = await w.Api.GetFromJsonAsync<JsonElement>($"/api/apps/{id}");
    var dict = JsonSerializer.Deserialize<Dictionary<string, object>>(cfg.GetRawText())!;
    dict["name"] = "改名後";
    dict["windowMode"] = "Visible";
    var put = await w.Api.PutAsJsonAsync($"/api/apps/{id}", dict);
    Check(put.IsSuccessStatusCode, await put.Content.ReadAsStringAsync());
    var r = w.Sup.Find(Guid.Parse(id!))!;
    Check(r.Config.Name == "改名後" && r.Config.WindowMode == WindowMode.Visible, "修改沒有生效");
    var del = await w.Api.DeleteAsync($"/api/apps/{id}");
    Check(del.IsSuccessStatusCode && w.Sup.Find(Guid.Parse(id!)) == null, "刪除失敗");
});
T("網頁伺服器：沒填程式路徑 → 400", async () =>
{
    await using var w = await TestWeb.Start();
    var r = await w.Api.PostAsJsonAsync("/api/apps", new { name = "x", path = "" });
    Check(r.StatusCode == HttpStatusCode.BadRequest, r.StatusCode.ToString());
});
T("網頁伺服器：設定密碼後需要登入", async () =>
{
    await using var w = await TestWeb.Start();
    var pw = await w.Api.PostAsJsonAsync("/api/password", new { password = "abc123" });
    Check(pw.IsSuccessStatusCode, await pw.Content.ReadAsStringAsync());
    using var fresh = w.NewClient();
    var r = await fresh.GetAsync("/api/apps");
    Check(r.StatusCode == HttpStatusCode.Unauthorized, "應該要求登入：" + r.StatusCode);
    var bad = await fresh.PostAsJsonAsync("/api/login", new { password = "nope" });
    Check(bad.StatusCode == HttpStatusCode.Unauthorized, "錯的密碼應該失敗");
    var ok = await fresh.PostAsJsonAsync("/api/login", new { password = "abc123" });
    Check(ok.IsSuccessStatusCode, "登入失敗");
    var after = await fresh.GetAsync("/api/apps");
    Check(after.IsSuccessStatusCode, "登入後仍無法使用：" + after.StatusCode);
    // token 也可以用
    using var tok = w.NewClient();
    tok.DefaultRequestHeaders.Add("X-PK-Token", TestWeb.Token);
    Check((await tok.GetAsync("/api/apps")).IsSuccessStatusCode, "token 無法使用");
});
T("網頁伺服器：沒有密碼不能開放區網", async () =>
{
    await using var w = await TestWeb.Start();
    var r = await w.Api.PutAsJsonAsync("/api/settings", new { webHost = "0.0.0.0" });
    Check(r.StatusCode == HttpStatusCode.BadRequest, r.StatusCode.ToString());
    var r2 = await w.Api.PutAsJsonAsync("/api/settings", new { webPort = 6000 });
    var j = await r2.Content.ReadFromJsonAsync<JsonElement>();
    Check(j.GetProperty("restartNeeded").GetBoolean() && w.Sup.Settings.WebPort == 6000, j.ToString());
});
T("網頁伺服器：開機啟動 / 關閉要求交給平台處理", async () =>
{
    await using var w = await TestWeb.Start();
    var r = await w.Api.PostAsync("/api/service/install", null);
    var j = await r.Content.ReadFromJsonAsync<JsonElement>();
    Check(j.GetProperty("ok").GetBoolean() && w.Platform.Startup, j.ToString());
    await w.Api.PostAsync("/api/shutdown", null);
    Check(await WaitFor(() => w.Platform.ShutdownRequested, 3000), "沒有收到關閉要求");
});
T("網頁伺服器：網頁介面關閉時首頁顯示提示", async () =>
{
    await using var w = await TestWeb.Start();
    w.Sup.Settings.WebUiEnabled = false;
    var home = await w.Http.GetStringAsync("/");
    Check(home.Contains("網頁管理介面目前是關閉的"), "沒有顯示關閉提示");
});
T("網頁伺服器：匯出 / 匯入", async () =>
{
    await using var w = await TestWeb.Start();
    w.Sup.AddApp(new AppConfig { Name = "匯出用", Path = "/bin/true" });
    var json = await w.Api.GetStringAsync("/api/export");
    Check(json.Contains("匯出用"), "匯出內容不對");
    var r = await w.Api.PostAsync("/api/import", new StringContent(json, Encoding.UTF8, "application/json"));
    var j = await r.Content.ReadFromJsonAsync<JsonElement>();
    Check(j.GetProperty("count").GetInt32() == 1 && w.Sup.Runners.Count == 2, j.ToString());
});
T("連接埠被占用時可以辨識", async () =>
{
    var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
    var port = ((IPEndPoint)l.LocalEndpoint).Port;
    using var sup = new Supervisor(new ConfigStore(TempDir()));
    var app = WebServer.Build(sup, new FakePlatform(), "127.0.0.1", port, "t", TempDir(), consoleLog: false);
    try { await app.StartAsync(); throw new Exception("應該啟動失敗"); }
    catch (Exception ex) when (WebServer.IsPortInUse(ex)) { }
    finally { await app.DisposeAsync(); l.Stop(); }
});

// ───── 執行 ─────
int pass = 0, fail = 0;
foreach (var (name, run) in tests)
{
    try
    {
        var task = run();
        if (await Task.WhenAny(task, Task.Delay(30000)) != task) throw new TimeoutException("逾時");
        await task;
        pass++;
        Console.WriteLine($"  ✓ {name}");
    }
    catch (Exception ex)
    {
        fail++;
        Console.WriteLine($"  ✗ {name}：{ex.Message}");
    }
}
Console.WriteLine($"\n{pass} 通過，{fail} 失敗（共 {tests.Count} 項）");
return fail == 0 ? 0 : 1;

static bool ChildAlive(string marker)
{
    foreach (var d in Directory.GetDirectories("/proc"))
    {
        try
        {
            if (File.ReadAllText(Path.Combine(d, "cmdline")).Contains(marker)) return true;
        }
        catch { }
    }
    return false;
}

sealed class FakePlatform : IWebPlatform
{
    public bool Startup;
    public bool ShutdownRequested;
    public string Os => "test";
    public string Home => Path.GetTempPath();
    public bool IsExecutable(string path) => false;
    public IDictionary<string, object?> Info() => new Dictionary<string, object?> { ["isRoot"] = false };
    public string StartupStatus() => Startup ? "已開啟" : "未開啟";
    public (bool Ok, string Message) SetStartup(bool enable) { Startup = enable; return (true, "ok"); }
    public void RequestShutdown() => ShutdownRequested = true;
}

sealed class TestWeb : IAsyncDisposable
{
    public const string Token = "TESTTOKEN";
    public required Supervisor Sup { get; init; }
    public required FakePlatform Platform { get; init; }
    public required WebApplication App { get; init; }
    public required string BaseUrl { get; init; }
    public required HttpClient Http { get; init; }
    public required HttpClient Api { get; init; }

    public static async Task<TestWeb> Start()
    {
        var dir = Path.Combine(Path.GetTempPath(), "pk_web_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        var sup = new Supervisor(new ConfigStore(dir));
        var platform = new FakePlatform();
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop();
        var app = WebServer.Build(sup, platform, "127.0.0.1", port, Token, dir, consoleLog: false);
        await app.StartAsync();
        var url = $"http://127.0.0.1:{port}";
        var http = new HttpClient { BaseAddress = new Uri(url) };
        var api = new HttpClient(new HttpClientHandler { UseCookies = true }) { BaseAddress = new Uri(url) };
        api.DefaultRequestHeaders.Add("X-PK", "1");
        return new TestWeb { Sup = sup, Platform = platform, App = app, BaseUrl = url, Http = http, Api = api };
    }

    public HttpClient NewClient()
    {
        var c = new HttpClient(new HttpClientHandler { UseCookies = true }) { BaseAddress = new Uri(BaseUrl) };
        c.DefaultRequestHeaders.Add("X-PK", "1");
        return c;
    }

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();
        Api.Dispose();
        await App.StopAsync();
        await App.DisposeAsync();
        Sup.Dispose();
    }
}
