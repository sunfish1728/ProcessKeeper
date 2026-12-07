using System;
using System.IO;
using System.Runtime.InteropServices;

namespace ProcessKeeper.Core;

public static class UnixNative
{
	public const int SIGKILL = 9;

	public const int SIGTERM = 15;

	[DllImport("libc", EntryPoint = "kill", SetLastError = true)]
	private static extern int sys_kill(int pid, int sig);

	[DllImport("libc", EntryPoint = "geteuid")]
	private static extern uint sys_geteuid();

	public static bool Kill(int pid, int signal)
	{
		if (OperatingSystem.IsWindows() || pid <= 1)
		{
			return false;
		}
		try
		{
			return sys_kill(pid, signal) == 0;
		}
		catch
		{
			return false;
		}
	}

	public static bool IsAlive(int pid)
	{
		if (OperatingSystem.IsWindows())
		{
			return false;
		}
		try
		{
			return sys_kill(pid, 0) == 0;
		}
		catch
		{
			return false;
		}
	}

	public static bool IsRoot()
	{
		if (OperatingSystem.IsWindows())
		{
			return false;
		}
		try
		{
			return sys_geteuid() == 0;
		}
		catch
		{
			return false;
		}
	}

	public static bool IsElf(string path)
	{
		try
		{
			using FileStream fileStream = File.OpenRead(path);
			Span<byte> buffer = stackalloc byte[4];
			return fileStream.Read(buffer) == 4 && buffer[0] == 127 && buffer[1] == 69 && buffer[2] == 76 && buffer[3] == 70;
		}
		catch
		{
			return false;
		}
	}

	public static bool IsExecutable(string path)
	{
		if (OperatingSystem.IsWindows())
		{
			return true;
		}
		try
		{
			return (File.GetUnixFileMode(path) & (UnixFileMode.OtherExecute | UnixFileMode.GroupExecute | UnixFileMode.UserExecute)) != 0;
		}
		catch
		{
			return false;
		}
	}

	public static string? Which(string cmd)
	{
		if (cmd.Contains('/'))
		{
			if (!File.Exists(cmd))
			{
				return null;
			}
			return cmd;
		}
		string[] array = (Environment.GetEnvironmentVariable("PATH") ?? "/usr/local/bin:/usr/bin:/bin").Split(':');
		foreach (string text in array)
		{
			if (!string.IsNullOrEmpty(text))
			{
				string text2 = Path.Combine(text, cmd);
				if (File.Exists(text2))
				{
					return text2;
				}
			}
		}
		return null;
	}
}
