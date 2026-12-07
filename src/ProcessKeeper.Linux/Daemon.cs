using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using ProcessKeeper.Core;
using ProcessKeeper.Linux;

internal static class Daemon
{
	public static async Task<int> Run(string dataDir, Args opts)
	{
		string dataDir2 = dataDir;
		if (!SslCheck.Ok())
		{
			return 1;
		}
		Directory.CreateDirectory(dataDir2);
		FileStream fileStream;
		try
		{
			fileStream = new FileStream(Path.Combine(dataDir2, "daemon.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
		}
		catch (IOException)
		{
			DaemonInfo daemonInfo = DaemonInfo.Load(dataDir2);
			Console.Error.WriteLine("已經有一個 ProcessKeeper 在執行" + ((daemonInfo != null) ? $"（PID {daemonInfo.Pid}），管理頁面：{daemonInfo.Url}" : "") + "\n資料夾：" + dataDir2);
			return 1;
		}
		using (fileStream)
		{
			LaunchResolver.ManagerIsElevated = UnixNative.IsRoot();
			Supervisor sup = new Supervisor(new ConfigStore(dataDir2));
			ManagerSettings settings = sup.Settings;
			string host = opts.Get("host") ?? settings.WebHost;
			int port = opts.GetInt("port", settings.WebPort);
			if (!Paths.IsLoopbackHost(host) && string.IsNullOrEmpty(settings.WebPasswordHash))
			{
				Console.Error.WriteLine(Term.Yellow("警告：尚未設定密碼，為了安全只開放本機連線（127.0.0.1）。請先執行 processkeeper passwd 設定密碼。"));
				host = "127.0.0.1";
			}
			string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
			WebApplicationBuilder webApplicationBuilder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
			{
				Args = Array.Empty<string>(),
				ContentRootPath = dataDir2
			});
			webApplicationBuilder.Logging.ClearProviders();
			webApplicationBuilder.Logging.AddSimpleConsole(delegate(SimpleConsoleFormatterOptions o)
			{
				o.SingleLine = true;
			}).SetMinimumLevel(LogLevel.Warning);
			webApplicationBuilder.Services.ConfigureHttpJsonOptions(delegate(JsonOptions o)
			{
				o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
				o.SerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
			});
			webApplicationBuilder.Services.Configure(delegate(HostOptions o)
			{
				o.ShutdownTimeout = TimeSpan.FromSeconds(30.0);
			});
			webApplicationBuilder.WebHost.ConfigureKestrel(delegate(KestrelServerOptions k)
			{
				if (host == "localhost")
				{
					k.ListenLocalhost(port);
				}
				else
				{
					string text4 = host;
					if ((text4 == "0.0.0.0" || text4 == "*") ? true : false)
					{
						k.ListenAnyIP(port);
					}
					else
					{
						k.Listen(IPAddress.Parse(host.Trim('[', ']')), port);
					}
				}
			});
			WebApplication webApplication = webApplicationBuilder.Build();
			new WebServer(sup, token).Map(webApplication);
			string text = host;
			bool flag = ((text == "0.0.0.0" || text == "*") ? true : false);
			string text2 = (flag ? "127.0.0.1" : host);
			string url = $"http://{(text2.Contains(':') ? ("[" + text2 + "]") : text2)}:{port}";
			webApplication.Lifetime.ApplicationStarted.Register(delegate
			{
				DaemonInfo daemonInfo2 = new DaemonInfo();
				daemonInfo2.Pid = Environment.ProcessId;
				daemonInfo2.Url = url;
				daemonInfo2.Token = token;
				daemonInfo2.StartedAt = DateTime.Now;
				daemonInfo2.Save(dataDir2);
				sup.Begin();
				sup.RunAutoStart();
				Console.WriteLine("ProcessKeeper 1.0.0 已啟動");
				Console.WriteLine("  管理頁面：" + url);
				string text3 = host;
				if ((text3 == "0.0.0.0" || text3 == "*") ? true : false)
				{
					Console.WriteLine($"  區網連線：http://{Environment.MachineName}:{port}（或本機 IP）");
				}
				Console.WriteLine("  資料夾\u3000：" + dataDir2);
				Console.WriteLine("  按 Ctrl+C 結束");
			});
			webApplication.Lifetime.ApplicationStopping.Register(delegate
			{
				Console.WriteLine("正在關閉管理器…");
				sup.Shutdown(sup.Settings.StopAllOnExit);
			});
			CancellationTokenSource cts = new CancellationTokenSource();
			Task.Run(async delegate
			{
				long seq = 0L;
				while (!cts.IsCancellationRequested)
				{
					foreach (ManagerEvent item in sup.GetEventsSince(seq))
					{
						seq = item.Seq;
						string value = item.Level switch
						{
							EventLevel.Error => Term.Red("錯誤"), 
							EventLevel.Warn => Term.Yellow("警告"), 
							_ => "資訊", 
						};
						Console.WriteLine($"{item.Time:HH:mm:ss} [{value}] {((item.AppName.Length > 0) ? ("[" + item.AppName + "] ") : "")}{item.Message}");
					}
					try
					{
						await Task.Delay(500, cts.Token);
					}
					catch
					{
					}
				}
			});
			try
			{
				await webApplication.RunAsync();
			}
			catch (IOException ex2) when (ex2.InnerException is SocketException || ex2.Message.Contains("address already in use", StringComparison.OrdinalIgnoreCase))
			{
				Console.Error.WriteLine($"無法使用連接埠 {port}（可能被其他程式占用）。可用 --port 8766 換一個，或在設定中修改。");
				return 1;
			}
			finally
			{
				cts.Cancel();
				try
				{
					File.Delete(DaemonInfo.PathFor(dataDir2));
				}
				catch
				{
				}
				sup.Dispose();
			}
			return 0;
		}
	}
}
