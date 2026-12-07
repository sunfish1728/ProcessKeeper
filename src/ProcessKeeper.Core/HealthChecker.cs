using System;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace ProcessKeeper.Core;

public static class HealthChecker
{
	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(8.0)
	};

	public static async Task<(bool ok, string detail)> CheckAsync(HealthCheckType type, string target)
	{
		_ = 1;
		try
		{
			switch (type)
			{
			case HealthCheckType.Http:
			{
				string text = target.Trim();
				if (!text.Contains("://"))
				{
					text = "http://" + text;
				}
				using HttpResponseMessage httpResponseMessage = await Http.GetAsync(text, HttpCompletionOption.ResponseHeadersRead);
				int statusCode = (int)httpResponseMessage.StatusCode;
				return (ok: statusCode < 400, detail: $"HTTP {statusCode}");
			}
			case HealthCheckType.Tcp:
			{
				var (host, port) = ParseHostPort(target);
				using TcpClient client = new TcpClient();
				using CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(5.0));
				await client.ConnectAsync(host, port, cts.Token);
				return (ok: true, detail: $"連接埠 {port} 可連線");
			}
			default:
				return (ok: true, detail: "");
			}
		}
		catch (OperationCanceledException)
		{
			return (ok: false, detail: "逾時");
		}
		catch (Exception ex2)
		{
			return (ok: false, detail: ex2.Message);
		}
	}

	public static (string host, int port) ParseHostPort(string target)
	{
		string text = target.Trim();
		if (int.TryParse(text, out var result))
		{
			return (host: "127.0.0.1", port: result);
		}
		int num = text.LastIndexOf(':');
		if (num > 0)
		{
			string text2 = text;
			int num2 = num + 1;
			if (int.TryParse(text2.Substring(num2, text2.Length - num2), out var result2))
			{
				return (host: text.Substring(0, num), port: result2);
			}
		}
		throw new FormatException("無法解析連接埠：" + target);
	}
}
