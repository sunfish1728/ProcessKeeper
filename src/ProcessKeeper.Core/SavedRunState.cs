using System;

namespace ProcessKeeper.Core;

public sealed class SavedRunState
{
	public int Pid { get; set; }

	public DateTime StartTime { get; set; }
}
