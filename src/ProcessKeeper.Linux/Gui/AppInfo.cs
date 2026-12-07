using System;

namespace ProcessKeeper.Linux.Gui;

internal sealed record AppInfo(Guid Id, string Name, string Group, string Path, string Arguments, bool Enabled, bool AutoStart, bool AutoRestart, bool HealthEnabled, string State, bool Adopted, bool Capturing, int? Pid, double Cpu, long Memory, int ProcessCount, double? Uptime, int Restarts, int? LastExitCode, string Message, string Health, string LogFile, double? NextStartIn)
{
	public bool IsActive
	{
		get
		{
			switch (State)
			{
			case "Running":
			case "Waiting":
			case "Restarting":
			case "Stopping":
				return true;
			default:
				return false;
			}
		}
	}
}
