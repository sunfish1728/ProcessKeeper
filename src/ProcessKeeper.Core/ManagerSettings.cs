using System.Collections.Generic;

namespace ProcessKeeper.Core;

public sealed class ManagerSettings
{
	public const int DefaultWebPort = 5763;

	public int Version { get; set; } = 2;


	public bool StartWithWindows { get; set; }

	public bool StartupAsAdmin { get; set; }

	public bool StartMinimizedOnBoot { get; set; } = true;


	public bool CloseToTray { get; set; } = true;


	public bool StopAllOnExit { get; set; } = true;


	public bool ShowNotifications { get; set; } = true;


	public int LogRetentionDays { get; set; } = 7;


	public bool WebUiEnabled { get; set; } = true;

	public string WebHost { get; set; } = "127.0.0.1";


	public int WebPort { get; set; } = DefaultWebPort;


	public string WebPasswordHash { get; set; } = "";


	public List<AppConfig> Apps { get; set; } = new List<AppConfig>();

}
