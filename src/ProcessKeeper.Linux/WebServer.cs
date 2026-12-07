using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Net.Http.Headers;
using ProcessKeeper.Core;

namespace ProcessKeeper.Linux;

internal sealed class WebServer
{
	public sealed record LoginBody(string? Password);

	public sealed record PasswordBody(string? Password);

	public sealed record HealthTestBody(HealthCheckType Type, string? Target);

	public sealed record SettingsBody(string? WebHost, int? WebPort, bool? StopAllOnExit, int? LogRetentionDays, bool? WebUiEnabled = null);

	private readonly Supervisor _sup;

	private readonly string _cliToken;

	private readonly ConcurrentDictionary<string, DateTime> _sessions = new ConcurrentDictionary<string, DateTime>();

	private const string Cookie = "pk_session";

	internal static readonly JsonSerializerOptions ApiJson = new JsonSerializerOptions(JsonSerializerDefaults.Web)
	{
		Converters = { (JsonConverter)new JsonStringEnumConverter() },
		Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
	};

	private static readonly Lazy<string> IndexHtml = new Lazy<string>(delegate
	{
		using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("index.html");
		using StreamReader streamReader = new StreamReader(stream);
		return streamReader.ReadToEnd();
	});

	private const string Favicon = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 32 32'><rect x='1' y='1' width='30' height='30' rx='7' fill='#16805c'/><polyline points='5,17.6 11.5,17.6 14.4,10.2 18.2,24 21.1,16 27,16' fill='none' stroke='#fff' stroke-width='3' stroke-linecap='round' stroke-linejoin='round'/></svg>";

	private bool HasPassword => !string.IsNullOrEmpty(_sup.Settings.WebPasswordHash);

	public WebServer(Supervisor sup, string cliToken)
	{
		_sup = sup;
		_cliToken = cliToken;
	}

	public void Map(WebApplication app)
	{
		app.Use(async delegate(HttpContext ctx, Func<Task> next)
		{
			ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
			ctx.Response.Headers["X-Frame-Options"] = "DENY";
			ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
			if (!ctx.Request.Path.StartsWithSegments("/api"))
			{
				await next();
			}
			else if (!ctx.Request.Headers.ContainsKey("X-PK"))
			{
				ctx.Response.StatusCode = 403;
				await ctx.Response.WriteAsJsonAsync(new
				{
					error = "缺少 X-PK 標頭"
				});
			}
			else if (!HasPassword && !Paths.IsLoopbackHost(ctx.Request.Host.Host))
			{
				ctx.Response.StatusCode = 403;
				await ctx.Response.WriteAsJsonAsync(new
				{
					error = "尚未設定密碼，只允許以 localhost / 127.0.0.1 開啟"
				});
			}
			else
			{
				string text6 = ctx.Request.Path.Value ?? "";
				bool flag = ((text6 == "/api/login" || text6 == "/api/auth-state") ? true : false);
				if (flag || IsAuthorized(ctx))
				{
					await next();
				}
				else
				{
					ctx.Response.StatusCode = 401;
					await ctx.Response.WriteAsJsonAsync(new
					{
						error = "請先登入",
						needLogin = true
					});
				}
			}
		});
		app.MapGet("/", (Func<IResult>)(() => (!_sup.Settings.WebUiEnabled) ? Results.Content("<!doctype html><meta charset=utf-8><title>ProcessKeeper</title><body style=\"font-family:sans-serif;padding:40px\"><h2>網頁管理介面目前是關閉的</h2><p>請使用桌面程式：<code>processkeeper gui</code>（或應用程式選單中的 ProcessKeeper）。</p><p>若要用手機 / 其他電腦管理，請在桌面程式的「設定」中開啟網頁管理介面。</p></body>", "text/html; charset=utf-8") : Results.Content(IndexHtml.Value, "text/html; charset=utf-8")));
		app.MapGet("/favicon.svg", (Func<IResult>)(() => Results.Content("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 32 32'><rect x='1' y='1' width='30' height='30' rx='7' fill='#16805c'/><polyline points='5,17.6 11.5,17.6 14.4,10.2 18.2,24 21.1,16 27,16' fill='none' stroke='#fff' stroke-width='3' stroke-linecap='round' stroke-linejoin='round'/></svg>", "image/svg+xml")));
		app.MapGet("/api/auth-state", ((HttpContext ctx) => new
		{
			hasPassword = HasPassword,
			authorized = IsAuthorized(ctx)
		}));
		app.MapPost("/api/login", (Func<HttpContext, LoginBody, Task<IResult>>)async delegate(HttpContext ctx, LoginBody body)
		{
			if (!HasPassword)
			{
				return Results.Ok(new
				{
					ok = true
				});
			}
			if (!PasswordHash.Verify(body.Password ?? "", _sup.Settings.WebPasswordHash))
			{
				await Task.Delay(1000);
				_sup.AddEvent(EventLevel.Warn, "", $"網頁登入失敗（來自 {ctx.Connection.RemoteIpAddress}）");
				return Results.Json(new
				{
					error = "密碼錯誤"
				}, (JsonSerializerOptions?)null, (string?)null, (int?)401);
			}
			IssueSession(ctx);
			return Results.Ok(new
			{
				ok = true
			});
		});
		app.MapPost("/api/logout", (Func<HttpContext, IResult>)delegate(HttpContext ctx)
		{
			if (ctx.Request.Cookies.TryGetValue("pk_session", out string value))
			{
				_sessions.TryRemove(value, out var _);
			}
			ctx.Response.Cookies.Delete("pk_session");
			return Results.Ok(new
			{
				ok = true
			});
		});
		app.MapGet("/api/apps", (() => new
		{
			apps = _sup.Runners.Select(Dto),
			groups = _sup.Groups
		}));
		app.MapGet("/api/apps/{id:guid}", (Func<Guid, IResult>)delegate(Guid id)
		{
			AppRunner appRunner6 = _sup.Find(id);
			return (appRunner6 == null) ? NotFound() : Results.Json(appRunner6.Config, ApiJson);
		});
		app.MapPost("/api/apps", (Func<AppConfig, bool?, IResult>)delegate(AppConfig cfg, bool? start)
		{
			string text5 = Validate(cfg);
			if (text5 != null)
			{
				return Results.BadRequest(new
				{
					error = text5
				});
			}
			cfg.Id = Guid.NewGuid();
			AppRunner appRunner5 = _sup.AddApp(cfg);
			if (start.GetValueOrDefault())
			{
				appRunner5.Start();
			}
			return Results.Json(Dto(appRunner5), ApiJson);
		});
		app.MapPut("/api/apps/{id:guid}", (Func<Guid, AppConfig, IResult>)delegate(Guid id, AppConfig cfg)
		{
			AppRunner appRunner4 = _sup.Find(id);
			if (appRunner4 == null)
			{
				return NotFound();
			}
			string text4 = Validate(cfg);
			if (text4 != null)
			{
				return Results.BadRequest(new
				{
					error = text4
				});
			}
			cfg.Id = id;
			_sup.UpdateApp(cfg);
			return Results.Json(Dto(appRunner4), ApiJson);
		});
		app.MapDelete("/api/apps/{id:guid}", (Func<Guid, IResult>)delegate(Guid id)
		{
			if (_sup.Find(id) == null)
			{
				return NotFound();
			}
			_sup.RemoveApp(id);
			return Results.Ok(new
			{
				ok = true
			});
		});
		app.MapPost("/api/apps/{id:guid}/{action}", (Func<Guid, string, int?, IResult>)delegate(Guid id, string action, int? delta)
		{
			AppRunner appRunner3 = _sup.Find(id);
			if (appRunner3 == null)
			{
				return NotFound();
			}
			switch (action)
			{
			case "start":
				appRunner3.Start();
				break;
			case "stop":
				appRunner3.Stop();
				break;
			case "restart":
				appRunner3.Restart();
				break;
			case "move":
				_sup.Move(id, delta.GetValueOrDefault());
				break;
			case "duplicate":
			{
				AppConfig appConfig = appRunner3.Config.Clone(newId: true);
				appConfig.Name += "（複製）";
				return Results.Json(Dto(_sup.AddApp(appConfig)), ApiJson);
			}
			case "clear-output":
				appRunner3.Output.Clear();
				break;
			default:
				return Results.BadRequest(new
				{
					error = "未知的動作：" + action
				});
			}
			return Results.Json(Dto(appRunner3), ApiJson);
		});
		app.MapPost("/api/all/{action}", (Func<string, string, IResult>)delegate(string action, string? group)
		{
			string group2 = (string.IsNullOrEmpty(group) ? null : group);
			switch (action)
			{
			case "start":
				_sup.StartAll(group2);
				break;
			case "stop":
				_sup.StopAll(group2);
				break;
			case "restart":
				_sup.RestartAll(group2);
				break;
			default:
				return Results.BadRequest(new
				{
					error = "未知的動作"
				});
			}
			return Results.Ok(new
			{
				ok = true
			});
		});
		app.MapGet("/api/apps/{id:guid}/output", (Func<Guid, long?, int?, IResult>)delegate(Guid id, long? after, int? max)
		{
			AppRunner appRunner2 = _sup.Find(id);
			if (appRunner2 == null)
			{
				return NotFound();
			}
			List<LogLine> since = appRunner2.Output.GetSince(after.GetValueOrDefault(), Math.Clamp(max.GetValueOrDefault(2000), 1, 5000));
			long last;
			if (since.Count <= 0)
			{
				last = after.GetValueOrDefault();
			}
			else
			{
				last = since[since.Count - 1].Seq;
			}
			return Results.Json(new
			{
				last = last,
				lines = since.Select((LogLine l) => new
				{
					seq = l.Seq,
					t = l.Time.ToString("HH:mm:ss"),
					text = l.Text,
					err = l.IsError
				})
			}, ApiJson);
		});
		app.MapGet("/api/apps/{id:guid}/logfile", (Func<Guid, IResult>)delegate(Guid id)
		{
			AppRunner appRunner = _sup.Find(id);
			if (appRunner == null || !File.Exists(appRunner.LogFilePath))
			{
				return Results.NotFound(new
				{
					error = "今天還沒有記錄檔"
				});
			}
			FileStream stream = new FileStream(appRunner.LogFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			return Results.Stream((Stream)stream, "text/plain; charset=utf-8", Path.GetFileName(appRunner.LogFilePath), (DateTimeOffset?)null, (EntityTagHeaderValue?)null, enableRangeProcessing: false);
		});
		app.MapGet("/api/events", ((long? after) => from e in _sup.GetEventsSince(after.GetValueOrDefault())
			select new
			{
				seq = e.Seq,
				time = e.Time.ToString("MM-dd HH:mm:ss"),
				level = e.Level.ToString(),
				app = e.AppName,
				message = e.Message,
				notify = e.Notify
			}));
		app.MapPost("/api/preview", (Func<AppConfig, IResult>)delegate(AppConfig cfg)
		{
			try
			{
				LaunchPlan launchPlan = LaunchResolver.Build(cfg);
				return Results.Ok(new
				{
					command = launchPlan.Display,
					workDir = launchPlan.StartInfo.WorkingDirectory
				});
			}
			catch (Exception ex2)
			{
				return Results.Ok(new
				{
					error = ex2.Message
				});
			}
		});
		app.MapPost("/api/health-test", async (HealthTestBody b) =>
		{
			var (ok, detail) = await HealthChecker.CheckAsync(b.Type, b.Target ?? "");
			return new { ok, detail };
		});
		app.MapGet("/api/fs", (Func<string, object>)((string? path) => BrowseFs(path)));
		app.MapGet("/api/settings", (Func<object>)(() => SettingsDto()));
		app.MapPut("/api/settings", (Func<SettingsBody, IResult>)delegate(SettingsBody b)
		{
			ManagerSettings settings2 = _sup.Settings;
			string text3 = (b.WebHost ?? settings2.WebHost).Trim();
			if (!Paths.IsLoopbackHost(text3) && !HasPassword)
			{
				return Results.BadRequest(new
				{
					error = "要讓其他裝置連線，請先設定密碼。"
				});
			}
			if (text3 != "127.0.0.1" && text3 != "0.0.0.0" && !IPAddress.TryParse(text3, out IPAddress _) && text3 != "localhost")
			{
				return Results.BadRequest(new
				{
					error = "監聽位址格式不正確"
				});
			}
			bool restartNeeded = text3 != settings2.WebHost || (b.WebPort ?? settings2.WebPort) != settings2.WebPort;
			settings2.WebHost = text3;
			settings2.WebPort = Math.Clamp(b.WebPort ?? settings2.WebPort, 1, 65535);
			bool? stopAllOnExit = b.StopAllOnExit;
			if (stopAllOnExit.HasValue)
			{
				bool valueOrDefault = stopAllOnExit.GetValueOrDefault();
				settings2.StopAllOnExit = valueOrDefault;
			}
			stopAllOnExit = b.WebUiEnabled;
			if (stopAllOnExit.HasValue)
			{
				bool valueOrDefault2 = stopAllOnExit.GetValueOrDefault();
				settings2.WebUiEnabled = valueOrDefault2;
			}
			int? logRetentionDays = b.LogRetentionDays;
			if (logRetentionDays.HasValue)
			{
				int valueOrDefault3 = logRetentionDays.GetValueOrDefault();
				settings2.LogRetentionDays = Math.Clamp(valueOrDefault3, 1, 3650);
			}
			_sup.Save();
			return Results.Ok(new
			{
				ok = true,
				restartNeeded = restartNeeded
			});
		});
		app.MapPost("/api/shutdown", (Func<IHostApplicationLifetime, IResult>)delegate(IHostApplicationLifetime life)
		{
			IHostApplicationLifetime life2 = life;
			_sup.AddEvent(EventLevel.Info, "", "收到關閉要求");
			Task.Run(async delegate
			{
				await Task.Delay(300);
				life2.StopApplication();
			});
			return Results.Ok(new
			{
				ok = true
			});
		});
		app.MapPost("/api/password", (Func<HttpContext, PasswordBody, IResult>)delegate(HttpContext ctx, PasswordBody b)
		{
			string text2 = b.Password ?? "";
			if (text2.Length == 0)
			{
				if (!Paths.IsLoopbackHost(_sup.Settings.WebHost))
				{
					return Results.BadRequest(new
					{
						error = "目前開放其他裝置連線，不能移除密碼。請先改回「只有本機」。"
					});
				}
				_sup.Settings.WebPasswordHash = "";
				_sessions.Clear();
			}
			else
			{
				if (text2.Length < 6)
				{
					return Results.BadRequest(new
					{
						error = "密碼至少需要 6 個字元"
					});
				}
				_sup.Settings.WebPasswordHash = PasswordHash.Create(text2);
				_sessions.Clear();
				IssueSession(ctx);
			}
			_sup.Save();
			_sup.AddEvent(EventLevel.Info, "", (text2.Length == 0) ? "已移除網頁密碼" : "已設定網頁密碼");
			return Results.Ok(new
			{
				ok = true
			});
		});
		app.MapPost("/api/service/{action}", (Func<string, IResult>)delegate(string action)
		{
			ManagerSettings settings = _sup.Settings;
			Systemd.Result result = ((action == "install") ? Systemd.Install(system: false, _sup.Store.DataDir, settings.StopAllOnExit, null, startNow: false) : ((!(action == "uninstall")) ? new Systemd.Result(Ok: false, new List<string> { "未知的動作" }) : Systemd.Uninstall(system: false)));
			Systemd.Result result2 = result;
			if (result2.Ok && action == "install" && !Systemd.RunningUnderSystemd)
			{
				result2.Lines.Add("目前這個管理器不是由服務啟動的；關閉它之後，執行 systemctl --user start processkeeper 或重新開機即可改由服務執行。");
			}
			return Results.Ok(new
			{
				ok = result2.Ok,
				message = string.Join("\n", result2.Lines),
				status = Systemd.Status()
			});
		});
		app.MapGet("/api/export", (Func<IResult>)delegate
		{
			string s = JsonSerializer.Serialize(_sup.Runners.Select((AppRunner r) => r.Config).ToList(), Json.Options);
			return Results.File(Encoding.UTF8.GetBytes(s), "application/json", $"ProcessKeeper_程式清單_{DateTime.Now:yyyyMMdd}.json");
		});
		app.MapPost("/api/import", (Func<HttpRequest, Task<IResult>>)async delegate(HttpRequest req)
		{
			using StreamReader reader = new StreamReader(req.Body);
			string text = await reader.ReadToEndAsync();
			try
			{
				List<AppConfig> list = (text.TrimStart().StartsWith('[') ? JsonSerializer.Deserialize<List<AppConfig>>(text, Json.Options) : JsonSerializer.Deserialize<ManagerSettings>(text, Json.Options)?.Apps);
				if (list == null || list.Count == 0)
				{
					return Results.BadRequest(new
					{
						error = "檔案中沒有程式資料"
					});
				}
				return Results.Ok(new
				{
					count = _sup.ImportApps(list)
				});
			}
			catch (Exception ex)
			{
				return Results.BadRequest(new
				{
					error = "格式錯誤：" + ex.Message
				});
			}
		});
	}

	private static IResult NotFound()
	{
		return Results.NotFound(new
		{
			error = "找不到這個程式"
		});
	}

	private static string? Validate(AppConfig c)
	{
		if (string.IsNullOrWhiteSpace(c.Path))
		{
			return "請填寫要執行的程式或腳本";
		}
		if (string.IsNullOrWhiteSpace(c.Name))
		{
			c.Name = Path.GetFileNameWithoutExtension(c.Path.Trim());
		}
		if (c.HealthCheck != 0 && string.IsNullOrWhiteSpace(c.HealthTarget))
		{
			return "已啟用健康檢查，請填寫檢查目標";
		}
		if (c.EnvironmentVariables == null)
		{
			Dictionary<string, string> dictionary2 = (c.EnvironmentVariables = new Dictionary<string, string>());
		}
		return null;
	}

	public static object Dto(AppRunner r)
	{
		AppConfig config = r.Config;
		DateTime now = DateTime.Now;
		Guid id = config.Id;
		string name = config.Name;
		string group = config.Group;
		string path = config.Path;
		string arguments = config.Arguments;
		bool enabled = config.Enabled;
		bool autoStart = config.AutoStart;
		bool autoRestart = config.AutoRestart;
		bool healthEnabled = config.HealthCheck != HealthCheckType.None;
		string state = r.State.ToString();
		bool isAdopted = r.IsAdopted;
		bool isCapturing = r.IsCapturing;
		int? pid = r.Pid;
		double cpu = Math.Round(r.CpuPercent, 1);
		long memoryBytes = r.MemoryBytes;
		int processCount = r.ProcessCount;
		double? uptime;
		DateTime? startedAt;
		if (r.State == RunState.Running)
		{
			startedAt = r.StartedAt;
			if (startedAt.HasValue)
			{
				DateTime valueOrDefault = startedAt.GetValueOrDefault();
				uptime = (now - valueOrDefault).TotalSeconds;
				goto IL_00ca;
			}
		}
		uptime = null;
		goto IL_00ca;
		IL_00ca:
		int restartCount = r.RestartCount;
		int? lastExitCode = r.LastExitCode;
		string lastMessage = r.LastMessage;
		string healthStatus = r.HealthStatus;
		string logFilePath = r.LogFilePath;
		startedAt = r.NextStartAt;
		double? nextStartIn;
		if (startedAt.HasValue)
		{
			DateTime valueOrDefault2 = startedAt.GetValueOrDefault();
			nextStartIn = Math.Max(0.0, Math.Ceiling((valueOrDefault2 - now).TotalSeconds));
		}
		else
		{
			nextStartIn = null;
		}
		return new
		{
			id = id,
			name = name,
			group = group,
			path = path,
			arguments = arguments,
			enabled = enabled,
			autoStart = autoStart,
			autoRestart = autoRestart,
			healthEnabled = healthEnabled,
			state = state,
			adopted = isAdopted,
			capturing = isCapturing,
			pid = pid,
			cpu = cpu,
			memory = memoryBytes,
			processCount = processCount,
			uptime = uptime,
			restarts = restartCount,
			lastExitCode = lastExitCode,
			message = lastMessage,
			health = healthStatus,
			logFile = logFilePath,
			nextStartIn = nextStartIn
		};
	}

	private object SettingsDto()
	{
		ManagerSettings settings = _sup.Settings;
		return new
		{
			stopAllOnExit = settings.StopAllOnExit,
			logRetentionDays = settings.LogRetentionDays,
			webUiEnabled = settings.WebUiEnabled,
			webHost = settings.WebHost,
			webPort = settings.WebPort,
			hasPassword = HasPassword,
			dataDir = _sup.Store.DataDir,
			version = "1.0.0",
			user = Environment.UserName,
			isRoot = UnixNative.IsRoot(),
			hostname = Environment.MachineName,
			service = Systemd.Status(),
			underSystemd = Systemd.RunningUnderSystemd,
			selfCommand = Paths.SelfCommand()
		};
	}

	private bool IsAuthorized(HttpContext ctx)
	{
		if (ctx.Request.Headers.TryGetValue("X-PK-Token", out var value) && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(value.ToString()), Encoding.UTF8.GetBytes(_cliToken)))
		{
			return true;
		}
		if (ctx.Request.Cookies.TryGetValue("pk_session", out string value2) && _sessions.TryGetValue(value2, out var value3) && value3 > DateTime.UtcNow)
		{
			return true;
		}
		if (!HasPassword)
		{
			IPAddress remoteIpAddress = ctx.Connection.RemoteIpAddress;
			if (remoteIpAddress != null)
			{
				return IPAddress.IsLoopback(remoteIpAddress);
			}
		}
		return false;
	}

	private void IssueSession(HttpContext ctx)
	{
		string text = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
		_sessions[text] = DateTime.UtcNow.AddDays(30.0);
		ctx.Response.Cookies.Append("pk_session", text, new CookieOptions
		{
			HttpOnly = true,
			SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Strict,
			Secure = ctx.Request.IsHttps,
			Expires = DateTimeOffset.UtcNow.AddDays(30.0)
		});
	}

	private static object BrowseFs(string? path)
	{
		try
		{
			string path2 = (string.IsNullOrWhiteSpace(path) ? Paths.Home : Path.GetFullPath(path));
			if (File.Exists(path2))
			{
				path2 = Path.GetDirectoryName(path2);
			}
			if (!Directory.Exists(path2))
			{
				path2 = Paths.Home;
			}
			DirectoryInfo directoryInfo = new DirectoryInfo(path2);
			List<object> list = new List<object>();
			foreach (DirectoryInfo item in directoryInfo.EnumerateDirectories().OrderBy<DirectoryInfo, string>((DirectoryInfo d) => d.Name, StringComparer.OrdinalIgnoreCase).Take(1000))
			{
				list.Add(new
				{
					name = item.Name,
					dir = true,
					exec = false
				});
			}
			foreach (FileInfo item2 in directoryInfo.EnumerateFiles().OrderBy<FileInfo, string>((FileInfo f) => f.Name, StringComparer.OrdinalIgnoreCase).Take(2000))
			{
				list.Add(new
				{
					name = item2.Name,
					dir = false,
					exec = UnixNative.IsExecutable(item2.FullName)
				});
			}
			return new
			{
				path = directoryInfo.FullName,
				parent = directoryInfo.Parent?.FullName,
				entries = list
			};
		}
		catch (Exception ex)
		{
			return new
			{
				path = (path ?? ""),
				parent = (string)null,
				entries = Array.Empty<object>(),
				error = ex.Message
			};
		}
	}
}
