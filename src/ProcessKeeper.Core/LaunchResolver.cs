using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ProcessKeeper.Core;

public static class LaunchResolver
{
	public static bool ManagerIsElevated { get; set; }

	static LaunchResolver()
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
	}

	public static string ExpandPath(string p)
	{
		return Environment.ExpandEnvironmentVariables((p ?? "").Trim().Trim('"'));
	}

	public static LaunchPlan Build(AppConfig c)
	{
		string text = ExpandPath(c.Path);
		if (string.IsNullOrWhiteSpace(text))
		{
			throw new InvalidOperationException("尚未設定程式路徑");
		}
		string text2 = c.Arguments ?? "";
		string text3 = Path.GetExtension(text).ToLowerInvariant();
		string text4 = (string.IsNullOrWhiteSpace(c.Interpreter) ? null : ExpandPath(c.Interpreter));
		bool flag = false;
		string text5 = "other";
		string text6;
		string text7;
		switch (text3)
		{
		case "":
			if (!OperatingSystem.IsWindows() && text4 == null && File.Exists(text) && !UnixNative.IsExecutable(text))
			{
				text6 = (File.Exists("/bin/bash") ? "/bin/bash" : "/bin/sh");
				text7 = Join(Q(text), text2);
				text5 = "sh";
				break;
			}
			goto case ".exe";
		case ".exe":
		case ".com":
			text6 = text;
			text7 = text2;
			text5 = "exe";
			if (text4 != null)
			{
				text7 = Join(Q(text), text2);
				text6 = text4;
			}
			break;
		case ".bat":
		case ".cmd":
			text6 = text4 ?? "cmd.exe";
			text7 = "/d /c \"" + Join(Q(text), text2) + "\"";
			text5 = "cmd";
			break;
		case ".ps1":
			text6 = text4 ?? (OperatingSystem.IsWindows() ? "powershell.exe" : "pwsh");
			text7 = Join("-NoProfile -ExecutionPolicy Bypass -File " + Q(text), text2);
			text5 = "powershell";
			break;
		case ".py":
			text6 = text4 ?? (OperatingSystem.IsWindows() ? "python" : "python3");
			text7 = Join(Q(text), text2);
			text5 = "python";
			break;
		case ".pyw":
			text6 = text4 ?? (OperatingSystem.IsWindows() ? "pythonw" : "python3");
			text7 = Join(Q(text), text2);
			text5 = "python";
			break;
		case ".mjs":
		case ".cjs":
		case ".js":
			text6 = text4 ?? "node";
			text7 = Join(Q(text), text2);
			text5 = "node";
			break;
		case ".jar":
			text6 = text4 ?? "java";
			text7 = Join("-jar " + Q(text), text2);
			text5 = "java";
			break;
		case ".vbs":
		case ".wsf":
			text6 = text4 ?? "cscript.exe";
			text7 = Join("//nologo " + Q(text), text2);
			text5 = "wsh";
			break;
		case ".sh":
		case ".bash":
			text6 = text4 ?? (OperatingSystem.IsWindows() ? "bash" : (File.Exists("/bin/bash") ? "/bin/bash" : "/bin/sh"));
			text7 = Join(Q(text), text2);
			text5 = "sh";
			break;
		default:
			if (text4 != null)
			{
				text6 = text4;
				text7 = Join(Q(text), text2);
			}
			else if (!OperatingSystem.IsWindows())
			{
				text6 = text;
				text7 = text2;
				text5 = "exe";
			}
			else
			{
				text6 = text;
				text7 = text2;
				flag = true;
			}
			break;
		}
		string text8;
		if (!string.IsNullOrWhiteSpace(c.WorkingDirectory))
		{
			text8 = ExpandPath(c.WorkingDirectory);
		}
		else
		{
			try
			{
				text8 = Path.GetDirectoryName(Path.GetFullPath(text)) ?? Environment.CurrentDirectory;
			}
			catch
			{
				text8 = Environment.CurrentDirectory;
			}
		}
		if (!Directory.Exists(text8))
		{
			text8 = Environment.CurrentDirectory;
		}
		bool flag2 = c.RunAsAdmin && OperatingSystem.IsWindows() && !ManagerIsElevated;
		if (flag2)
		{
			flag = true;
		}
		ProcessStartInfo processStartInfo = new ProcessStartInfo
		{
			FileName = text6,
			Arguments = text7,
			WorkingDirectory = text8,
			UseShellExecute = flag
		};
		bool flag3 = false;
		Encoding outputEncoding = Encoding.UTF8;
		if (flag)
		{
			if (flag2)
			{
				processStartInfo.Verb = "runas";
			}
			if (c.WindowMode == WindowMode.HiddenCapture && text5 != "other")
			{
				processStartInfo.WindowStyle = ProcessWindowStyle.Hidden;
			}
		}
		else
		{
			flag3 = (processStartInfo.CreateNoWindow = c.WindowMode == WindowMode.HiddenCapture);
			processStartInfo.RedirectStandardOutput = flag3;
			processStartInfo.RedirectStandardError = flag3;
			if (flag3)
			{
				outputEncoding = ResolveEncoding(c.OutputEncoding);
			}
			if (text5 == "python")
			{
				processStartInfo.Environment.TryAdd("PYTHONUNBUFFERED", "1");
				if (flag3)
				{
					processStartInfo.Environment.TryAdd("PYTHONIOENCODING", "utf-8");
				}
			}
			foreach (KeyValuePair<string, string> environmentVariable in c.EnvironmentVariables)
			{
				if (!string.IsNullOrWhiteSpace(environmentVariable.Key))
				{
					processStartInfo.Environment[environmentVariable.Key.Trim()] = Environment.ExpandEnvironmentVariables(environmentVariable.Value ?? "");
				}
			}
		}
		return new LaunchPlan
		{
			StartInfo = processStartInfo,
			CaptureOutput = flag3,
			OutputEncoding = outputEncoding,
			AutoDetectEncoding = (c.OutputEncoding == OutputEncodingMode.Auto),
			Display = Join(text6.Contains(' ') ? Q(text6) : text6, text7) + (flag2 ? "   [以系統管理員身分]" : "")
		};
	}

	private static string Q(string s)
	{
		return "\"" + s + "\"";
	}

	private static string Join(string a, string b)
	{
		if (!string.IsNullOrWhiteSpace(b))
		{
			return a + " " + b;
		}
		return a;
	}

	[DllImport("kernel32.dll")]
	private static extern uint GetOEMCP();

	[DllImport("kernel32.dll")]
	private static extern uint GetACP();

	public static Encoding ResolveEncoding(OutputEncodingMode mode)
	{
		if (!OperatingSystem.IsWindows())
		{
			return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
		}
		try
		{
			return mode switch
			{
				OutputEncodingMode.Utf8 => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), 
				OutputEncodingMode.ConsoleOem => Encoding.GetEncoding((int)GetOEMCP()), 
				OutputEncodingMode.SystemAnsi => Encoding.GetEncoding((int)GetACP()), 
				_ => Encoding.GetEncoding((int)GetOEMCP()), 
			};
		}
		catch
		{
			return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
		}
	}
}
