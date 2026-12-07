using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ProcessKeeper.App;

internal static class StartupManager
{
	private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

	private const string ValueName = "ProcessKeeper";

	private const string TaskName = "ProcessKeeper_AutoStart";

	private static string ExePath => Environment.ProcessPath ?? Application.ExecutablePath;

	public static bool IsRegistryEnabled()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
			return registryKey?.GetValue("ProcessKeeper") is string text && text.Contains(ExePath, StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	public static bool IsTaskEnabled()
	{
		return RunSchtasks("/Query /TN \"ProcessKeeper_AutoStart\"", elevate: false) == 0;
	}

	public static string? Apply(bool enable, bool asAdmin)
	{
		try
		{
			SetRegistry(enable && !asAdmin);
			bool flag = IsTaskEnabled();
			if (enable && asAdmin)
			{
				string text = Path.Combine(Path.GetTempPath(), "ProcessKeeper_task.xml");
				File.WriteAllText(text, BuildTaskXml(), Encoding.Unicode);
				int num = RunSchtasks($"/Create /TN \"{"ProcessKeeper_AutoStart"}\" /XML \"{text}\" /F", !AdminHelper.IsElevated());
				try
				{
					File.Delete(text);
				}
				catch
				{
				}
				switch (num)
				{
				case -1223:
					return "已取消系統管理員權限要求，開機啟動未設定。";
				default:
					return $"建立工作排程失敗（代碼 {num}）。";
				case 0:
					break;
				}
			}
			else if (flag && RunSchtasks("/Delete /TN \"ProcessKeeper_AutoStart\" /F", !AdminHelper.IsElevated()) == -1223)
			{
				return "已取消系統管理員權限要求，舊的工作排程未刪除。";
			}
			return null;
		}
		catch (Exception ex)
		{
			return ex.Message;
		}
	}

	private static void SetRegistry(bool enable)
	{
		using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true);
		if (enable)
		{
			registryKey.SetValue("ProcessKeeper", "\"" + ExePath + "\" --autostart");
		}
		else if (registryKey.GetValue("ProcessKeeper") != null)
		{
			registryKey.DeleteValue("ProcessKeeper", throwOnMissingValue: false);
		}
	}

	private static int RunSchtasks(string args, bool elevate)
	{
		try
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo("schtasks.exe", args)
			{
				UseShellExecute = elevate,
				CreateNoWindow = true,
				WindowStyle = ProcessWindowStyle.Hidden
			};
			if (elevate)
			{
				processStartInfo.Verb = "runas";
			}
			else
			{
				processStartInfo.RedirectStandardOutput = true;
				processStartInfo.RedirectStandardError = true;
			}
			using Process process = Process.Start(processStartInfo);
			if (!elevate)
			{
				process.StandardOutput.ReadToEnd();
				process.StandardError.ReadToEnd();
			}
			process.WaitForExit(15000);
			return process.HasExited ? process.ExitCode : (-2);
		}
		catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
		{
			return -1223;
		}
		catch
		{
			return -1;
		}
	}

	private static string BuildTaskXml()
	{
		string value = SecurityElement.Escape(Environment.UserDomainName + "\\" + Environment.UserName);
		string value2 = SecurityElement.Escape(ExePath);
		string value3 = SecurityElement.Escape(Path.GetDirectoryName(ExePath) ?? "");
		return $"<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\n  <RegistrationInfo>\n    <Description>ProcessKeeper 程式守護管家 - 登入時以系統管理員權限自動啟動</Description>\n  </RegistrationInfo>\n  <Triggers>\n    <LogonTrigger>\n      <Enabled>true</Enabled>\n      <UserId>{value}</UserId>\n      <Delay>PT10S</Delay>\n    </LogonTrigger>\n  </Triggers>\n  <Principals>\n    <Principal id=\"Author\">\n      <UserId>{value}</UserId>\n      <LogonType>InteractiveToken</LogonType>\n      <RunLevel>HighestAvailable</RunLevel>\n    </Principal>\n  </Principals>\n  <Settings>\n    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\n    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\n    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\n    <AllowHardTerminate>true</AllowHardTerminate>\n    <StartWhenAvailable>false</StartWhenAvailable>\n    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\n    <IdleSettings>\n      <StopOnIdleEnd>false</StopOnIdleEnd>\n      <RestartOnIdle>false</RestartOnIdle>\n    </IdleSettings>\n    <AllowStartOnDemand>true</AllowStartOnDemand>\n    <Enabled>true</Enabled>\n    <Hidden>false</Hidden>\n    <RunOnlyIfIdle>false</RunOnlyIfIdle>\n    <WakeToRun>false</WakeToRun>\n    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\n    <Priority>4</Priority>\n  </Settings>\n  <Actions Context=\"Author\">\n    <Exec>\n      <Command>{value2}</Command>\n      <Arguments>--autostart</Arguments>\n      <WorkingDirectory>{value3}</WorkingDirectory>\n    </Exec>\n  </Actions>\n</Task>";
	}
}
