using System;
using System.IO;
using System.Text.Json;
using ProcessKeeper.Core;

namespace ProcessKeeper.Linux;

internal sealed class DaemonInfo
{
	public int Pid { get; set; }

	public string Url { get; set; } = "";


	public string Token { get; set; } = "";


	public DateTime StartedAt { get; set; }

	public static string PathFor(string dataDir)
	{
		return Path.Combine(dataDir, "daemon.json");
	}

	public static DaemonInfo? Load(string dataDir)
	{
		try
		{
			string path = PathFor(dataDir);
			if (!File.Exists(path))
			{
				return null;
			}
			DaemonInfo daemonInfo = JsonSerializer.Deserialize<DaemonInfo>(File.ReadAllText(path), Json.Options);
			if (daemonInfo == null || !UnixNative.IsAlive(daemonInfo.Pid))
			{
				return null;
			}
			return daemonInfo;
		}
		catch
		{
			return null;
		}
	}

	public void Save(string dataDir)
	{
		string path = PathFor(dataDir);
		File.WriteAllText(path, JsonSerializer.Serialize(this, Json.Options));
		Paths.Private(path);
	}
}
