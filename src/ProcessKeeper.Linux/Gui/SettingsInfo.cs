namespace ProcessKeeper.Linux.Gui;

internal sealed record SettingsInfo(bool StopAllOnExit, int LogRetentionDays, bool WebUiEnabled, string WebHost, int WebPort, bool HasPassword, string DataDir, string Version, string User, bool IsRoot, string Hostname, string Service, bool UnderSystemd);
