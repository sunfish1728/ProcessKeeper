using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace ProcessKeeper.Core;

public sealed class ConfigStore
{
	public const string InstalledMarker = "installed.marker";

	public string DataDir { get; }

	public string ConfigPath => Path.Combine(DataDir, "config.json");

	public string StatePath => Path.Combine(DataDir, "state.json");

	public string LogDir => Path.Combine(DataDir, "logs");

	public string? LastLoadError { get; private set; }

	public ConfigStore(string dataDir)
	{
		DataDir = dataDir;
		Directory.CreateDirectory(DataDir);
		Directory.CreateDirectory(LogDir);
	}

	public static bool IsInstalled(string exeDir)
	{
		return File.Exists(Path.Combine(exeDir, "installed.marker"));
	}

	public static string UserDataDir()
	{
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ProcessKeeper");
	}

	public static string ResolveDataDir(string exeDir)
	{
		if (IsInstalled(exeDir))
		{
			return UserDataDir();
		}
		string text = Path.Combine(exeDir, "data");
		try
		{
			Directory.CreateDirectory(text);
			string path = Path.Combine(text, ".write_test");
			File.WriteAllText(path, "ok");
			File.Delete(path);
			return text;
		}
		catch
		{
			return UserDataDir();
		}
	}

	public ManagerSettings Load()
	{
		try
		{
			if (File.Exists(ConfigPath))
			{
				ManagerSettings managerSettings = JsonSerializer.Deserialize<ManagerSettings>(File.ReadAllText(ConfigPath), Json.Options);
				if (managerSettings != null)
				{
					ManagerSettings managerSettings2 = managerSettings;
					if (managerSettings2.Apps == null)
					{
						List<AppConfig> list2 = (managerSettings2.Apps = new List<AppConfig>());
					}
					return managerSettings;
				}
			}
		}
		catch (Exception ex)
		{
			try
			{
				File.Copy(ConfigPath, ConfigPath + $".broken_{DateTime.Now:yyyyMMddHHmmss}", overwrite: true);
			}
			catch
			{
			}
			LastLoadError = ex.Message;
		}
		return new ManagerSettings();
	}

	public void Save(ManagerSettings settings)
	{
		AtomicWrite(ConfigPath, JsonSerializer.Serialize(settings, Json.Options));
	}

	public Dictionary<Guid, SavedRunState> LoadState()
	{
		try
		{
			if (File.Exists(StatePath))
			{
				return JsonSerializer.Deserialize<Dictionary<Guid, SavedRunState>>(File.ReadAllText(StatePath), Json.Options) ?? new Dictionary<Guid, SavedRunState>();
			}
		}
		catch
		{
		}
		return new Dictionary<Guid, SavedRunState>();
	}

	public void SaveState(Dictionary<Guid, SavedRunState> state)
	{
		try
		{
			AtomicWrite(StatePath, JsonSerializer.Serialize(state, Json.Options));
		}
		catch
		{
		}
	}

	public static void AtomicWrite(string path, string content)
	{
		string text = path + ".tmp";
		File.WriteAllText(text, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		if (File.Exists(path))
		{
			File.Replace(text, path, null);
		}
		else
		{
			File.Move(text, path);
		}
	}

	public void CleanupLogs(int keepDays)
	{
		if (keepDays <= 0)
		{
			return;
		}
		try
		{
			DateTime dateTime = DateTime.Now.AddDays(-keepDays);
			foreach (string item in Directory.EnumerateFiles(LogDir, "*.log"))
			{
				if (File.GetLastWriteTime(item) < dateTime)
				{
					try
					{
						File.Delete(item);
					}
					catch
					{
					}
				}
			}
		}
		catch
		{
		}
	}
}
