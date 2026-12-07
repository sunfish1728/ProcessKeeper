using System;
using System.Collections.Generic;
using System.Text.Json;

namespace ProcessKeeper.Core;

public sealed class AppConfig
{
	public Guid Id { get; set; } = Guid.NewGuid();


	public string Name { get; set; } = "";


	public string Group { get; set; } = "";


	public string Path { get; set; } = "";


	public string Arguments { get; set; } = "";


	public string WorkingDirectory { get; set; } = "";


	public string Interpreter { get; set; } = "";


	public WindowMode WindowMode { get; set; }

	public OutputEncodingMode OutputEncoding { get; set; }

	public bool RunAsAdmin { get; set; }

	public Dictionary<string, string> EnvironmentVariables { get; set; } = new Dictionary<string, string>();


	public string Notes { get; set; } = "";


	public bool Enabled { get; set; } = true;


	public bool AutoStart { get; set; }

	public int StartDelaySeconds { get; set; }

	public bool AdoptExisting { get; set; } = true;


	public bool AutoRestart { get; set; } = true;


	public RestartPolicy RestartPolicy { get; set; }

	public int RestartDelaySeconds { get; set; } = 3;


	public int MaxRestarts { get; set; } = 5;


	public int RestartWindowMinutes { get; set; } = 10;


	public int StopTimeoutSeconds { get; set; } = 5;


	public HealthCheckType HealthCheck { get; set; }

	public string HealthTarget { get; set; } = "";


	public int HealthIntervalSeconds { get; set; } = 30;


	public int HealthFailThreshold { get; set; } = 3;


	public int HealthGraceSeconds { get; set; } = 30;


	public int MemoryLimitMB { get; set; }

	public int NotRespondingSeconds { get; set; }

	public double PeriodicRestartHours { get; set; }

	public string DailyRestartTime { get; set; } = "";


	public AppConfig Clone(bool newId = false)
	{
		AppConfig appConfig = JsonSerializer.Deserialize<AppConfig>(JsonSerializer.Serialize(this, Json.Options), Json.Options);
		if (newId)
		{
			appConfig.Id = Guid.NewGuid();
		}
		return appConfig;
	}
}
