using System;
using System.IO;
using ProcessKeeper.Core;

namespace ProcessKeeper.Linux;

internal static class Paths
{
	public const string Version = "1.0.0";

	public static string Home
	{
		get
		{
			string environmentVariable = Environment.GetEnvironmentVariable("HOME");
			if (environmentVariable == null || environmentVariable.Length <= 0)
			{
				return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
			}
			return environmentVariable;
		}
	}

	public static string ResolveDataDir(string? explicitDir)
	{
		if (!string.IsNullOrWhiteSpace(explicitDir))
		{
			return Path.GetFullPath(explicitDir);
		}
		string environmentVariable = Environment.GetEnvironmentVariable("PK_DATA_DIR");
		if (!string.IsNullOrWhiteSpace(environmentVariable))
		{
			return Path.GetFullPath(environmentVariable);
		}
		string text = Path.Combine(AppContext.BaseDirectory, "data");
		if (!ConfigStore.IsInstalled(AppContext.BaseDirectory) && Directory.Exists(text))
		{
			return text;
		}
		string text2 = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
		if (string.IsNullOrWhiteSpace(text2))
		{
			text2 = Path.Combine(Home, ".config");
		}
		return Path.Combine(text2, "processkeeper");
	}

	public static void Private(string path)
	{
		try
		{
			File.SetUnixFileMode(path, UnixFileMode.UserWrite | UnixFileMode.UserRead);
		}
		catch
		{
		}
	}

	public static string SelfCommand()
	{
		string text = Environment.ProcessPath ?? "processkeeper";
		if (Path.GetFileNameWithoutExtension(text) == "dotnet")
		{
			return $"\"{text}\" \"{Path.Combine(AppContext.BaseDirectory, "processkeeper.dll")}\"";
		}
		return "\"" + text + "\"";
	}

	public static bool IsLoopbackHost(string host)
	{
		switch (host)
		{
		case "127.0.0.1":
		case "localhost":
		case "::1":
		case "[::1]":
			return true;
		default:
			return false;
		}
	}
}
