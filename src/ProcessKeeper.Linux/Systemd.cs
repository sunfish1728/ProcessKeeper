using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using ProcessKeeper.Core;

namespace ProcessKeeper.Linux;

internal static class Systemd
{
	public sealed record Result(bool Ok, List<string> Lines);

	public const string Unit = "processkeeper.service";

	public const string SystemUnitPath = "/etc/systemd/system/processkeeper.service";

	public static string UserUnitPath => Path.Combine(Paths.Home, ".config", "systemd", "user", "processkeeper.service");

	public static bool RunningUnderSystemd => Environment.GetEnvironmentVariable("INVOCATION_ID") != null;

	public static Result Install(bool system, string dataDir, bool stopAllOnExit, string? runAsUser, bool startNow)
	{
		List<string> list = new List<string>();
		if (system && !UnixNative.IsRoot())
		{
			return new Result(Ok: false, new List<string> { "安裝系統服務需要 root 權限，請改用：sudo processkeeper install-service --system" });
		}
		if (UnixNative.Which("systemctl") == null)
		{
			return new Result(Ok: false, new List<string>
			{
				"這台電腦沒有 systemd（找不到 systemctl），無法設定開機啟動。",
				"可以改用 crontab：@reboot " + Paths.SelfCommand() + " run --data \"" + dataDir + "\""
			});
		}
		string text = (system ? "/etc/systemd/system/processkeeper.service" : UserUnitPath);
		Directory.CreateDirectory(Path.GetDirectoryName(text));
		File.WriteAllText(text, BuildUnit(system, dataDir, stopAllOnExit, runAsUser));
		list.Add("已寫入服務設定：" + text);
		string text2 = (system ? "systemctl" : "systemctl --user");
		var (num, text3) = Run(text2 + " daemon-reload");
		if (num != 0)
		{
			return new Result(Ok: false, list.Append("systemctl daemon-reload 失敗：" + text3).ToList());
		}
		var (num2, text4) = Run(text2 + " enable " + (startNow ? "--now " : "") + "processkeeper.service");
		if (num2 != 0)
		{
			return new Result(Ok: false, list.Append("啟用服務失敗：" + text4).ToList());
		}
		list.Add(startNow ? "已啟用並啟動服務。" : ("已啟用服務（下次開機或執行 `" + text2 + " start processkeeper` 時啟動）。"));
		if (!system)
		{
			string userName = Environment.UserName;
			var (num3, text5) = Run("loginctl enable-linger " + userName);
			if (num3 == 0)
			{
				list.Add("已開啟 linger：開機後不需要登入也會自動執行。");
			}
			else
			{
				list.Add("注意：無法開啟 linger（" + text5.Trim() + "）。開機後需要登入一次才會啟動；可手動執行：sudo loginctl enable-linger " + userName);
			}
		}
		return new Result(Ok: true, list);
	}

	public static Result Uninstall(bool system)
	{
		List<string> list = new List<string>();
		string text = (system ? "/etc/systemd/system/processkeeper.service" : UserUnitPath);
		if (system && !UnixNative.IsRoot())
		{
			return new Result(Ok: false, new List<string> { "移除系統服務需要 root 權限（sudo）。" });
		}
		string text2 = (system ? "systemctl" : "systemctl --user");
		Run(text2 + " disable --now processkeeper.service");
		if (File.Exists(text))
		{
			File.Delete(text);
			list.Add("已刪除：" + text);
		}
		else
		{
			list.Add("沒有找到已安裝的服務。");
		}
		Run(text2 + " daemon-reload");
		return new Result(Ok: true, list);
	}

	public static string Status()
	{
		if (File.Exists(UserUnitPath))
		{
			string item = Run("systemctl --user is-enabled processkeeper.service").output;
			return "已安裝為使用者服務（" + item.Trim() + "）";
		}
		if (File.Exists("/etc/systemd/system/processkeeper.service"))
		{
			string item2 = Run("systemctl is-enabled processkeeper.service").output;
			return "已安裝為系統服務（" + item2.Trim() + "）";
		}
		return "未設定";
	}

	public static string BuildUnit(bool system, string dataDir, bool stopAllOnExit, string? runAsUser)
	{
		string value = Environment.GetEnvironmentVariable("PATH") ?? "/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin";
		string environmentVariable = Environment.GetEnvironmentVariable("LANG");
		string value2 = ((environmentVariable != null && environmentVariable.Length > 0) ? environmentVariable : "C.UTF-8");
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("[Unit]");
		stringBuilder.AppendLine("Description=ProcessKeeper 程式守護管家");
		stringBuilder.AppendLine("After=network-online.target");
		stringBuilder.AppendLine("Wants=network-online.target");
		stringBuilder.AppendLine();
		stringBuilder.AppendLine("[Service]");
		stringBuilder.AppendLine("Type=simple");
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(24, 2, stringBuilder2);
		handler.AppendLiteral("ExecStart=");
		handler.AppendFormatted(Paths.SelfCommand());
		handler.AppendLiteral(" run --data \"");
		handler.AppendFormatted(dataDir);
		handler.AppendLiteral("\"");
		stringBuilder3.AppendLine(ref handler);
		stringBuilder.AppendLine("Restart=on-failure");
		stringBuilder.AppendLine("RestartSec=3");
		stringBuilder.AppendLine("KillMode=" + (stopAllOnExit ? "mixed" : "process"));
		stringBuilder.AppendLine("TimeoutStopSec=40");
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(19, 1, stringBuilder2);
		handler.AppendLiteral("Environment=\"PATH=");
		handler.AppendFormatted(value);
		handler.AppendLiteral("\"");
		stringBuilder4.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder5 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(19, 1, stringBuilder2);
		handler.AppendLiteral("Environment=\"LANG=");
		handler.AppendFormatted(value2);
		handler.AppendLiteral("\"");
		stringBuilder5.AppendLine(ref handler);
		if (system && !string.IsNullOrWhiteSpace(runAsUser))
		{
			string value3 = HomeOf(runAsUser);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder6 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(5, 1, stringBuilder2);
			handler.AppendLiteral("User=");
			handler.AppendFormatted(runAsUser);
			stringBuilder6.AppendLine(ref handler);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder7 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(19, 1, stringBuilder2);
			handler.AppendLiteral("Environment=\"HOME=");
			handler.AppendFormatted(value3);
			handler.AppendLiteral("\"");
			stringBuilder7.AppendLine(ref handler);
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder8 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(17, 1, stringBuilder2);
			handler.AppendLiteral("WorkingDirectory=");
			handler.AppendFormatted(value3);
			stringBuilder8.AppendLine(ref handler);
		}
		else
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder9 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(17, 1, stringBuilder2);
			handler.AppendLiteral("WorkingDirectory=");
			handler.AppendFormatted(Paths.Home);
			stringBuilder9.AppendLine(ref handler);
		}
		stringBuilder.AppendLine();
		stringBuilder.AppendLine("[Install]");
		stringBuilder.AppendLine("WantedBy=" + (system ? "multi-user.target" : "default.target"));
		return stringBuilder.ToString();
	}

	private static string HomeOf(string user)
	{
		try
		{
			foreach (string item in File.ReadLines("/etc/passwd"))
			{
				string[] array = item.Split(':');
				if (array.Length >= 6 && array[0] == user)
				{
					return array[5];
				}
			}
		}
		catch
		{
		}
		return "/home/" + user;
	}

	private static (int code, string output) Run(string command)
	{
		try
		{
			ProcessStartInfo startInfo = new ProcessStartInfo("/bin/sh", new string[2]
			{
				"-c",
				command + " 2>&1"
			})
			{
				RedirectStandardOutput = true,
				UseShellExecute = false
			};
			using Process process = Process.Start(startInfo);
			string item = process.StandardOutput.ReadToEnd();
			process.WaitForExit(20000);
			return (code: process.ExitCode, output: item);
		}
		catch (Exception ex)
		{
			return (code: -1, output: ex.Message);
		}
	}
}
