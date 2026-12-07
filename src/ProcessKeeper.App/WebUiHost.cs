using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using ProcessKeeper.Core;
using ProcessKeeper.Web;

namespace ProcessKeeper.App;

/// <summary>網頁介面在 Windows 上的實作。</summary>
internal sealed class WindowsWebPlatform : IWebPlatform
{
    private static readonly HashSet<string> ExecExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".bat", ".cmd", ".ps1", ".py", ".pyw", ".js", ".jar", ".vbs", ".com",
    };

    private readonly Supervisor _sup;
    private readonly Action _quit;

    public WindowsWebPlatform(Supervisor sup, Action quit)
    {
        _sup = sup;
        _quit = quit;
    }

    public string Os => "windows";
    public string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public bool IsExecutable(string path) => ExecExt.Contains(Path.GetExtension(path));

    public IDictionary<string, object?> Info() => new Dictionary<string, object?>
    {
        ["isRoot"] = AdminHelper.IsElevated(),
        ["installed"] = ConfigStore.IsInstalled(AppContext.BaseDirectory),
    };

    public string StartupStatus()
    {
        if (StartupManager.IsTaskEnabled()) return "已開啟（工作排程，以系統管理員身分）";
        if (StartupManager.IsRegistryEnabled()) return "已開啟（登入 Windows 時自動啟動）";
        return "未開啟";
    }

    public (bool Ok, string Message) SetStartup(bool enable)
    {
        // 網頁上只做一般的開機啟動；以系統管理員身分開機啟動需要在視窗中確認權限
        var asAdmin = enable && _sup.Settings.StartupAsAdmin && AdminHelper.IsElevated();
        var err = StartupManager.Apply(enable, asAdmin);
        if (err != null) return (false, err);
        _sup.Settings.StartWithWindows = enable;
        _sup.Settings.StartupAsAdmin = asAdmin;
        _sup.Save();
        return (true, enable ? "已設定：登入 Windows 時自動啟動 ProcessKeeper。" : "已取消開機自動啟動。");
    }

    public void RequestShutdown() => _quit();
}

/// <summary>
/// 管理 Windows 版的網頁伺服器：依設定啟動 / 停止 / 重新啟動。
/// 伺服器跑在背景執行緒，不會卡住視窗。
/// </summary>
internal sealed class WebUiHost : IDisposable
{
    private readonly Supervisor _sup;
    private readonly IWebPlatform _platform;
    private readonly string _token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    private readonly SemaphoreSlim _gate = new(1, 1);
    private WebApplication? _app;

    public WebUiHost(Supervisor sup, IWebPlatform platform)
    {
        _sup = sup;
        _platform = platform;
    }

    /// <summary>目前實際監聽的網址；沒在執行時為 null。</summary>
    public string? Url { get; private set; }

    /// <summary>最近一次啟動失敗的原因。</summary>
    public string? LastError { get; private set; }

    public bool IsRunning => _app != null;

    /// <summary>依目前設定套用：開啟就（重新）啟動、關閉就停止。</summary>
    public async Task ApplyAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await StopCoreAsync();
            var s = _sup.Settings;
            if (!s.WebUiEnabled) return;

            var host = s.WebHost;
            if (!WebServer.IsLoopbackHost(host) && string.IsNullOrEmpty(s.WebPasswordHash))
            {
                _sup.AddEvent(EventLevel.Warn, "", "網頁介面尚未設定密碼，為了安全只開放本機連線。");
                host = "127.0.0.1";
            }
            WebApplication? app = null;
            try
            {
                app = WebServer.Build(_sup, _platform, host, s.WebPort, _token, _sup.Store.DataDir, consoleLog: false);
                await app.StartAsync();
                _app = app;
                Url = WebServer.LocalUrl(host, s.WebPort);
                LastError = null;
                _sup.AddEvent(EventLevel.Info, "", "網頁管理介面已啟動：" + Url +
                                                   (host is "0.0.0.0" ? "（區網其他裝置也可以連線）" : ""));
            }
            catch (Exception ex)
            {
                LastError = WebServer.IsPortInUse(ex)
                    ? $"連接埠 {s.WebPort} 被其他程式占用，請到「設定」換一個連接埠。"
                    : ex.Message;
                _sup.AddEvent(EventLevel.Warn, "", "網頁管理介面無法啟動：" + LastError);
                if (app != null) await app.DisposeAsync();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task StopCoreAsync()
    {
        var app = _app;
        _app = null;
        Url = null;
        if (app == null) return;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await app.StopAsync(cts.Token);
        }
        catch { }
        await app.DisposeAsync();
    }

    public void Dispose()
    {
        // 結束程式時呼叫；最多等 3 秒
        try { Task.Run(StopCoreAsync).Wait(TimeSpan.FromSeconds(4)); } catch { }
    }
}
