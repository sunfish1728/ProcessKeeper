using System.Security.Cryptography;
using ProcessKeeper.Core;
using ProcessKeeper.Linux;
using ProcessKeeper.Web;

/// <summary>背景管理器（processkeeper run）：守護程式 + 提供 API / 網頁介面。</summary>
internal static class Daemon
{
    public static async Task<int> Run(string dataDir, Args opts)
    {
        if (!SslCheck.Ok()) return 1;
        Directory.CreateDirectory(dataDir);

        // 同一個資料夾只允許一個管理器
        FileStream lockFile;
        try
        {
            lockFile = new FileStream(Path.Combine(dataDir, "daemon.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            var info = DaemonInfo.Load(dataDir);
            Console.Error.WriteLine("已經有一個 ProcessKeeper 在執行" +
                                    (info != null ? $"（PID {info.Pid}），管理頁面：{info.Url}" : "") + "\n資料夾：" + dataDir);
            return 1;
        }

        using (lockFile)
        {
            LaunchResolver.ManagerIsElevated = UnixNative.IsRoot();
            var sup = new Supervisor(new ConfigStore(dataDir));
            var settings = sup.Settings;
            var host = opts.Get("host") ?? settings.WebHost;
            var port = opts.GetInt("port", settings.WebPort);
            if (!Paths.IsLoopbackHost(host) && string.IsNullOrEmpty(settings.WebPasswordHash))
            {
                Console.Error.WriteLine(Term.Yellow("警告：尚未設定密碼，為了安全只開放本機連線（127.0.0.1）。請先執行 processkeeper passwd 設定密碼。"));
                host = "127.0.0.1";
            }

            // 桌面視窗與指令列用這個 token 連線（存在權限 600 的 daemon.json）
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            var platform = new LinuxWebPlatform(dataDir, () => sup.Settings.StopAllOnExit);
            var app = WebServer.Build(sup, platform, host, port, token, dataDir, consoleLog: true);
            platform.Shutdown = () => app.Lifetime.StopApplication();
            var url = WebServer.LocalUrl(host, port);

            app.Lifetime.ApplicationStarted.Register(() =>
            {
                new DaemonInfo { Pid = Environment.ProcessId, Url = url, Token = token, StartedAt = DateTime.Now }.Save(dataDir);
                sup.Begin();
                sup.RunAutoStart();
                Console.WriteLine($"ProcessKeeper {WebServer.Version} 已啟動");
                Console.WriteLine("  管理頁面：" + url + (sup.Settings.WebUiEnabled ? "" : "（網頁介面已關閉，可在設定中開啟）"));
                if (host is "0.0.0.0" or "*")
                    Console.WriteLine($"  區網連線：http://{Environment.MachineName}:{port}（或本機 IP）");
                Console.WriteLine("  資料夾　：" + dataDir);
                Console.WriteLine("  按 Ctrl+C 結束");
            });
            app.Lifetime.ApplicationStopping.Register(() =>
            {
                Console.WriteLine("正在關閉管理器…");
                sup.Shutdown(sup.Settings.StopAllOnExit);
            });

            // 把事件印到終端機 / journalctl
            using var cts = new CancellationTokenSource();
            _ = Task.Run(async () =>
            {
                long seq = 0;
                while (!cts.IsCancellationRequested)
                {
                    foreach (var e in sup.GetEventsSince(seq))
                    {
                        seq = e.Seq;
                        var level = e.Level switch
                        {
                            EventLevel.Error => Term.Red("錯誤"),
                            EventLevel.Warn => Term.Yellow("警告"),
                            _ => "資訊",
                        };
                        Console.WriteLine($"{e.Time:HH:mm:ss} [{level}] {(e.AppName.Length > 0 ? "[" + e.AppName + "] " : "")}{e.Message}");
                    }
                    try { await Task.Delay(500, cts.Token); } catch { }
                }
            });

            try
            {
                await app.RunAsync();
            }
            catch (Exception ex) when (WebServer.IsPortInUse(ex))
            {
                Console.Error.WriteLine($"無法使用連接埠 {port}（可能被其他程式占用）。可用 --port {port + 1} 換一個，或在設定中修改。");
                return 1;
            }
            finally
            {
                cts.Cancel();
                try { File.Delete(DaemonInfo.PathFor(dataDir)); } catch { }
                sup.Dispose();
            }
            return 0;
        }
    }
}
