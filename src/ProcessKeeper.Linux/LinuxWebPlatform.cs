using ProcessKeeper.Core;
using ProcessKeeper.Web;

namespace ProcessKeeper.Linux;

/// <summary>網頁介面在 Linux 上的實作：systemd 開機啟動、檔案權限判斷等。</summary>
internal sealed class LinuxWebPlatform : IWebPlatform
{
    private readonly string _dataDir;
    private readonly Func<bool> _stopAllOnExit;

    public LinuxWebPlatform(string dataDir, Func<bool> stopAllOnExit)
    {
        _dataDir = dataDir;
        _stopAllOnExit = stopAllOnExit;
    }

    /// <summary>建立網頁伺服器後再設定（需要伺服器本身才能關閉）。</summary>
    public Action? Shutdown { get; set; }

    public string Os => "linux";
    public string Home => Paths.Home;
    public bool IsExecutable(string path) => UnixNative.IsExecutable(path);

    public IDictionary<string, object?> Info() => new Dictionary<string, object?>
    {
        ["isRoot"] = UnixNative.IsRoot(),
        ["underSystemd"] = Systemd.RunningUnderSystemd,
        ["selfCommand"] = Paths.SelfCommand(),
    };

    public string StartupStatus() => Systemd.Status();

    public (bool Ok, string Message) SetStartup(bool enable)
    {
        var r = enable
            ? Systemd.Install(system: false, _dataDir, _stopAllOnExit(), null, startNow: false)
            : Systemd.Uninstall(system: false);
        if (r.Ok && enable && !Systemd.RunningUnderSystemd)
            r.Lines.Add("目前這個管理器不是由服務啟動的；關閉它之後，執行 systemctl --user start processkeeper 或重新開機即可改由服務執行。");
        return (r.Ok, string.Join("\n", r.Lines));
    }

    public void RequestShutdown() => Shutdown?.Invoke();
}
