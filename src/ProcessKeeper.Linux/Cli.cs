using ProcessKeeper.Web;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using ProcessKeeper.Core;
using ProcessKeeper.Linux;

internal static class Cli
{
	public static int Print(string s)
	{
		Console.WriteLine(s);
		return 0;
	}

	public static int Fail(string s)
	{
		Console.Error.WriteLine(s);
		return 1;
	}

	private static (HttpClient http, DaemonInfo info) Connect(string dataDir)
	{
		DaemonInfo daemonInfo = DaemonInfo.Load(dataDir) ?? throw new CliException("管理器沒有在執行（資料夾：" + dataDir + "）。\n請先執行：processkeeper run\u3000或安裝成服務：processkeeper install-service");
		HttpClient httpClient = new HttpClient
		{
			BaseAddress = new Uri(daemonInfo.Url),
			Timeout = TimeSpan.FromSeconds(15.0)
		};
		httpClient.DefaultRequestHeaders.Add("X-PK", "cli");
		httpClient.DefaultRequestHeaders.Add("X-PK-Token", daemonInfo.Token);
		return (http: httpClient, info: daemonInfo);
	}

	private static async Task<JsonNode> Call(HttpClient http, HttpMethod method, string url, object? body = null)
	{
		HttpRequestMessage httpRequestMessage = new HttpRequestMessage(method, url);
		if (body != null)
		{
			httpRequestMessage.Content = JsonContent.Create(body, null, WebServer.ApiJson);
		}
		HttpResponseMessage resp;
		try
		{
			resp = await http.SendAsync(httpRequestMessage);
		}
		catch (HttpRequestException ex)
		{
			throw new CliException("無法連線到管理器：" + ex.Message);
		}
		string json = await resp.Content.ReadAsStringAsync();
		JsonNode jsonNode = null;
		try
		{
			jsonNode = JsonNode.Parse(json);
		}
		catch
		{
		}
		if (!resp.IsSuccessStatusCode)
		{
			throw new CliException(jsonNode?["error"]?.GetValue<string>() ?? $"HTTP {resp.StatusCode}");
		}
		return jsonNode ?? new JsonObject();
	}

	private static async Task<JsonArray> Apps(HttpClient http)
	{
		return (JsonArray)(await Call(http, HttpMethod.Get, "/api/apps"))["apps"];
	}

	private static List<JsonNode> Match(JsonArray apps, string target)
	{
		string target2 = target;
		List<JsonNode> source = (from a in apps
			where a != null
			select (a)).ToList();
		List<JsonNode> list = source.Where((JsonNode a) => string.Equals(a["name"].GetValue<string>(), target2, StringComparison.OrdinalIgnoreCase)).ToList();
		if (list.Count > 0)
		{
			return list;
		}
		return source.Where((JsonNode a) => a["id"].GetValue<string>().StartsWith(target2, StringComparison.OrdinalIgnoreCase) && target2.Length >= 4).ToList();
	}

	private static JsonNode One(JsonArray apps, string? target)
	{
		if (string.IsNullOrWhiteSpace(target))
		{
			throw new CliException("請指定程式名稱。用 processkeeper status 查看清單。");
		}
		List<JsonNode> list = Match(apps, target);
		if (list.Count == 0)
		{
			throw new CliException("找不到「" + target + "」。用 processkeeper status 查看清單。");
		}
		if (list.Count > 1)
		{
			throw new CliException($"有 {list.Count} 個程式都叫「{target}」，請改用 ID：" + string.Join("、", list.Select((JsonNode a) => a["id"].GetValue<string>().Substring(0, 8))));
		}
		return list[0];
	}

	public static async Task<int> Status(string dataDir)
	{
		(HttpClient, DaemonInfo) tuple = Connect(dataDir);
		HttpClient item = tuple.Item1;
		DaemonInfo info = tuple.Item2;
		JsonArray jsonArray = await Apps(item);
		if (jsonArray.Count == 0)
		{
			Console.WriteLine("還沒有任何程式。新增：processkeeper add /路徑/程式 --name 名稱 --autostart");
			Console.WriteLine("或開啟管理頁面：" + info.Url);
			return 0;
		}
		string[] source = new string[8] { "名稱", "狀態", "PID", "CPU", "記憶體", "運行時間", "重啟", "訊息" };
		int[] w = new int[8] { 18, 16, 8, 7, 10, 10, 5, 0 };
		Console.WriteLine(Term.Bold(string.Join(" ", source.Select((string h, int i) => (w[i] <= 0) ? h : Term.Pad(h, w[i], i >= 2 && i <= 6)))));
		foreach (JsonNode item2 in jsonArray)
		{
			string value = item2["state"].GetValue<string>();
			string text = Term.StateText(value, item2["adopted"].GetValue<bool>());
			JsonNode jsonNode = item2["nextStartIn"];
			if (jsonNode != null)
			{
				text += $" {jsonNode.GetValue<double>()}s";
			}
			bool flag = value == "Running";
			string[] obj = new string[8]
			{
				Term.Pad(item2["name"].GetValue<string>(), w[0]),
				Term.Colorize(value, Term.Pad(text, w[1])),
				Term.Pad(item2["pid"]?.ToString() ?? "", w[2], right: true),
				Term.Pad(flag ? $"{item2["cpu"]}%" : "", w[3], right: true),
				Term.Pad(flag ? Term.Bytes(item2["memory"].GetValue<long>()) : "", w[4], right: true),
				Term.Pad(Term.Uptime(item2["uptime"]?.GetValue<double>()), w[5], right: true),
				null,
				null
			};
			int value2 = item2["restarts"].GetValue<int>();
			obj[6] = Term.Pad((value2 > 0) ? value2.ToString() : "", w[6], right: true);
			obj[7] = Term.Gray(item2["message"].GetValue<string>());
			string[] value3 = obj;
			Console.WriteLine(string.Join(" ", value3));
		}
		Console.WriteLine(Term.Gray("管理頁面：" + info.Url));
		return 0;
	}

	public static async Task<int> Control(string dataDir, Args opts)
	{
		HttpClient http = Connect(dataDir).http;
		string action = opts.Command;
		string target = opts.Positional.FirstOrDefault();
		string text = action;
		string text2 = ((text == "start") ? "啟動" : ((!(text == "stop")) ? "重啟" : "停止"));
		string verb = text2;
		text2 = target;
		bool flag = ((text2 == "all" || text2 == "全部") ? true : false);
		if (flag || (target == null && opts.Has("group")))
		{
			string g = opts.Get("group");
			await Call(http, HttpMethod.Post, "/api/all/" + action + ((g != null) ? ("?group=" + Uri.EscapeDataString(g)) : ""));
			Console.WriteLine("已送出：" + verb + ((g != null) ? ("「" + g + "」分組的") : "") + "全部程式");
			return 0;
		}
		JsonNode app = One(await Apps(http), target);
		JsonNode jsonNode = await Call(http, HttpMethod.Post, $"/api/apps/{app["id"]}/{action}");
		Console.WriteLine($"{verb}「{app["name"]}」：{Term.StateText(jsonNode["state"].GetValue<string>(), adopted: false)} {jsonNode["message"]}");
		return 0;
	}

	public static async Task<int> Logs(string dataDir, Args opts)
	{
		HttpClient http = Connect(dataDir).http;
		JsonNode app = One(await Apps(http), opts.Positional.FirstOrDefault());
		int i = opts.GetInt("n", 100);
		bool follow = opts.Has("f") || opts.Has("follow");
		long after = 0L;
		bool first = true;
		CancellationTokenSource cts = new CancellationTokenSource();
		try
		{
			Console.CancelKeyPress += delegate(object? _, ConsoleCancelEventArgs e)
			{
				e.Cancel = true;
				cts.Cancel();
			};
			do
			{
				JsonNode jsonNode = await Call(http, HttpMethod.Get, $"/api/apps/{app["id"]}/output?after={after}&max={(first ? i : 5000)}");
				foreach (JsonNode item in (JsonArray)jsonNode["lines"])
				{
					string value = $"{Term.Gray(item["t"].GetValue<string>())} {item["text"]}";
					if (item["err"].GetValue<bool>())
					{
						Console.Error.WriteLine(value);
					}
					else
					{
						Console.WriteLine(value);
					}
				}
				after = jsonNode["last"].GetValue<long>();
				first = false;
				if (follow)
				{
					try
					{
						await Task.Delay(500, cts.Token);
					}
					catch
					{
						break;
					}
				}
			}
			while (follow && !cts.IsCancellationRequested);
			return 0;
		}
		finally
		{
			if (cts != null)
			{
				((IDisposable)cts).Dispose();
			}
		}
	}

	public static async Task<int> Events(string dataDir, Args opts)
	{
		HttpClient item = Connect(dataDir).http;
		JsonArray source = (JsonArray)(await Call(item, HttpMethod.Get, "/api/events"));
		foreach (JsonNode item2 in source.TakeLast(opts.GetInt("n", 50)))
		{
			string value = item2["level"].GetValue<string>();
			string text = ((value == "Error") ? Term.Red("錯誤") : ((!(value == "Warn")) ? Term.Gray("資訊") : Term.Yellow("警告")));
			string value2 = text;
			string value3 = item2["app"].GetValue<string>();
			Console.WriteLine($"{item2["time"]} {value2} {((value3.Length > 0) ? ("[" + value3 + "] ") : "")}{item2["message"]}");
		}
		return 0;
	}

	public static async Task<int> Add(string dataDir, Args opts)
	{
		string text = opts.Positional.FirstOrDefault() ?? throw new CliException("用法：processkeeper add <程式或腳本路徑> [--name 名稱] [--args \"參數\"] [--group 分組] [--cwd 目錄] [--autostart] [--no-restart] [--start]");
		if (File.Exists(text))
		{
			text = Path.GetFullPath(text);
		}
		else if (UnixNative.Which(text) == null)
		{
			Console.Error.WriteLine(Term.Yellow("注意：找不到檔案或指令「" + text + "」，仍會加入清單。"));
		}
		AppConfig obj = new AppConfig
		{
			Path = text,
			Name = (opts.Get("name") ?? Path.GetFileNameWithoutExtension(text)),
			Arguments = (opts.Get("args") ?? string.Join(' ', opts.Positional.Skip(1))),
			Group = (opts.Get("group") ?? "")
		};
		string text2 = opts.Get("cwd");
		obj.WorkingDirectory = ((text2 != null) ? Path.GetFullPath(text2) : "");
		obj.AutoStart = opts.Has("autostart");
		obj.AutoRestart = !opts.Has("no-restart");
		obj.StartDelaySeconds = opts.GetInt("delay", 0);
		AppConfig appConfig = obj;
		string text3 = opts.Get("health");
		if (text3 != null)
		{
			appConfig.HealthCheck = (text3.Contains("://") ? HealthCheckType.Http : HealthCheckType.Tcp);
			appConfig.HealthTarget = text3;
		}
		int @int = opts.GetInt("memory-limit", 0);
		if (@int > 0)
		{
			appConfig.MemoryLimitMB = @int;
		}
		(HttpClient, DaemonInfo) tuple = Connect(dataDir);
		HttpClient item = tuple.Item1;
		DaemonInfo info = tuple.Item2;
		JsonNode jsonNode = await Call(item, HttpMethod.Post, "/api/apps" + (opts.Has("start") ? "?start=true" : ""), appConfig);
		Console.WriteLine($"已新增「{jsonNode["name"]}」（ID {jsonNode["id"].GetValue<string>().Substring(0, 8)}）" + (opts.Has("start") ? "，並已啟動" : $"。啟動：processkeeper start \"{jsonNode["name"]}\""));
		Console.WriteLine(Term.Gray("更多設定（健康檢查、定時重啟…）請到管理頁面：" + info.Url));
		return 0;
	}

	public static async Task<int> Remove(string dataDir, Args opts)
	{
		HttpClient http = Connect(dataDir).http;
		JsonNode app = One(await Apps(http), opts.Positional.FirstOrDefault());
		if (!opts.Has("y") && !opts.Has("yes"))
		{
			Console.Write($"確定要刪除「{app["name"]}」嗎？（運行中會先停止）[y/N] ");
			string text = (Console.ReadLine() ?? "").Trim().ToLowerInvariant();
			if ((!(text == "y") && !(text == "yes")) || 1 == 0)
			{
				Console.WriteLine("已取消。");
				return 0;
			}
		}
		await Call(http, HttpMethod.Delete, $"/api/apps/{app["id"]}");
		Console.WriteLine($"已刪除「{app["name"]}」");
		return 0;
	}

	public static int Open(string dataDir, bool startIfNeeded)
	{
		DaemonInfo daemonInfo = DaemonInfo.Load(dataDir);
		if (daemonInfo == null && startIfNeeded)
		{
			daemonInfo = StartInBackground(dataDir);
		}
		if (daemonInfo == null)
		{
			throw new CliException("管理器沒有在執行。請先執行：processkeeper run（或 processkeeper open --start 自動在背景啟動）");
		}
		Console.WriteLine("管理頁面：" + daemonInfo.Url);
		string text = UnixNative.Which("xdg-open") ?? UnixNative.Which("open");
		if (text != null && (Environment.GetEnvironmentVariable("DISPLAY") != null || Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") != null || OperatingSystem.IsMacOS()))
		{
			try
			{
				Process.Start(text, daemonInfo.Url);
			}
			catch
			{
			}
		}
		return 0;
	}

	internal static DaemonInfo? StartInBackground(string dataDir)
	{
		if (!File.Exists(Systemd.UserUnitPath) || !Process.Start(new ProcessStartInfo("systemctl", "--user start processkeeper")
		{
			UseShellExecute = false
		}).WaitForExit(15000) || DaemonInfoAfterWait(dataDir, 3) == null)
		{
			Directory.CreateDirectory(dataDir);
			string value = Paths.SelfCommand();
			string value2 = Path.Combine(dataDir, "daemon.out");
			string value3 = ((UnixNative.Which("setsid") != null) ? "setsid " : "nohup ");
			string text = $"{value3}{value} run --data \"{dataDir}\" >> \"{value2}\" 2>&1 < /dev/null &";
			Process.Start(new ProcessStartInfo("/bin/sh", new string[2] { "-c", text })
			{
				UseShellExecute = false
			}).WaitForExit(5000);
		}
		Console.WriteLine("正在背景啟動管理器…");
		return DaemonInfoAfterWait(dataDir, 15);
	}

	private static DaemonInfo? DaemonInfoAfterWait(string dataDir, int seconds)
	{
		for (int i = 0; i < seconds * 5; i++)
		{
			DaemonInfo daemonInfo = DaemonInfo.Load(dataDir);
			if (daemonInfo != null)
			{
				return daemonInfo;
			}
			Thread.Sleep(200);
		}
		return null;
	}

	public static async Task<int> Passwd(string dataDir)
	{
		Console.WriteLine("設定網頁管理介面的密碼（至少 6 個字元；直接按 Enter = 移除密碼）");
		string p1 = Term.ReadSecret("新密碼：");
		if (p1.Length > 0)
		{
			if (p1.Length < 6)
			{
				throw new CliException("密碼至少需要 6 個字元");
			}
			if (Term.ReadSecret("再輸入一次：") != p1)
			{
				throw new CliException("兩次輸入的密碼不一樣");
			}
		}
		if (DaemonInfo.Load(dataDir) != null)
		{
			HttpClient item = Connect(dataDir).http;
			await Call(item, HttpMethod.Post, "/api/password", new
			{
				password = p1
			});
		}
		else
		{
			ConfigStore configStore = new ConfigStore(dataDir);
			ManagerSettings managerSettings = configStore.Load();
			if (p1.Length == 0 && !Paths.IsLoopbackHost(managerSettings.WebHost))
			{
				throw new CliException("目前設定開放其他裝置連線，不能移除密碼。");
			}
			managerSettings.WebPasswordHash = ((p1.Length == 0) ? "" : PasswordHash.Create(p1));
			configStore.Save(managerSettings);
			Paths.Private(configStore.ConfigPath);
		}
		Console.WriteLine((p1.Length == 0) ? "已移除密碼。" : "密碼已設定。");
		return 0;
	}

	public static int InstallService(string dataDir, Args opts)
	{
		bool flag = opts.Has("system");
		DaemonInfo daemonInfo = DaemonInfo.Load(dataDir);
		ManagerSettings managerSettings = new ConfigStore(dataDir).Load();
		bool flag2 = daemonInfo == null;
		Systemd.Result result = Systemd.Install(flag, dataDir, managerSettings.StopAllOnExit, opts.Get("user"), flag2);
		foreach (string line in result.Lines)
		{
			Console.WriteLine(line);
		}
		if (result.Ok)
		{
			if (!flag2)
			{
				Console.WriteLine(Term.Yellow($"目前已有管理器在執行（PID {daemonInfo.Pid}），請先關閉它，再執行：{(flag ? "sudo systemctl" : "systemctl --user")} start processkeeper"));
			}
			Console.WriteLine("查看服務記錄：" + (flag ? "sudo journalctl -u" : "journalctl --user -u") + " processkeeper -f");
		}
		return (!result.Ok) ? 1 : 0;
	}

	public static int UninstallService(Args opts)
	{
		Systemd.Result result = Systemd.Uninstall(opts.Has("system"));
		foreach (string line in result.Lines)
		{
			Console.WriteLine(line);
		}
		return (!result.Ok) ? 1 : 0;
	}

	public static int Help()
	{
		Console.WriteLine("ProcessKeeper " + Paths.Version + " — Linux 程式 / 腳本守護管家\n\n基本：\n  processkeeper gui                 開啟桌面視窗（原生介面；背景管理器沒在執行會自動啟動）\n  processkeeper run                 啟動管理器（含網頁管理介面，預設 http://127.0.0.1:5763）\n  processkeeper open [--start]      顯示 / 開啟管理頁面（--start：沒在執行就先在背景啟動）\n  processkeeper install-service     設定開機自動啟動（systemd 使用者服務）\n      --system [--user 帳號]         改裝成系統服務（需 sudo）\n  processkeeper uninstall-service   取消開機自動啟動\n  processkeeper print-service       只顯示服務設定內容（不安裝），方便檢查\n\n管理程式（管理器需在執行中）：\n  processkeeper status              查看所有程式狀態\n  processkeeper start <名稱|all>    啟動（all = 全部；可加 --group 分組）\n  processkeeper stop  <名稱|all>    停止\n  processkeeper restart <名稱|all>  重啟\n  processkeeper logs <名稱> [-n 100] [-f]   查看輸出（-f 持續追蹤）\n  processkeeper events [-n 50]      查看事件記錄（啟動 / 崩潰 / 重啟）\n  processkeeper add <路徑> [--name 名稱] [--args \"參數\"] [--group 分組] [--cwd 目錄]\n                    [--autostart] [--no-restart] [--start] [--delay 秒]\n                    [--health http://127.0.0.1:8080/ 或 3306] [--memory-limit MB]\n  processkeeper remove <名稱> [-y]  刪除\n\n其他：\n  processkeeper passwd              設定網頁密碼（要讓手機 / 其他電腦連線時必須）\n  --data <資料夾>                   指定資料夾（預設 ~/.config/processkeeper）\n  --host 0.0.0.0 --port 5763        run 時暫時指定監聽位址 / 連接埠\n\n例子：\n  processkeeper add ~/bot/main.py --name 機器人 --autostart --start\n  processkeeper add node --args \"server.js\" --cwd ~/web --name 網站 --health http://127.0.0.1:3000/\n  processkeeper logs 機器人 -f");
		return 0;
	}
}
