namespace ProcessKeeper.Web;

/// <summary>網頁介面中與作業系統有關的部分（Windows / Linux 各自實作）。</summary>
public interface IWebPlatform
{
    /// <summary>"windows" 或 "linux"，網頁依此切換說明文字。</summary>
    string Os { get; }

    /// <summary>檔案瀏覽的起始資料夾。</summary>
    string Home { get; }

    /// <summary>檔案瀏覽中，哪些檔案要標示為「可執行」。</summary>
    bool IsExecutable(string path);

    /// <summary>設定頁「資訊」區要顯示的額外資料（使用者、主機名稱…）。</summary>
    IDictionary<string, object?> Info();

    /// <summary>開機自動啟動目前的狀態文字。</summary>
    string StartupStatus();

    /// <summary>開啟 / 取消開機自動啟動。</summary>
    (bool Ok, string Message) SetStartup(bool enable);

    /// <summary>關閉整個管理器。</summary>
    void RequestShutdown();
}
