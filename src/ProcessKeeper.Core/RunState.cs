namespace ProcessKeeper.Core;

public enum RunState
{
	Stopped,
	Waiting,
	Running,
	Stopping,
	Restarting,
	Exited,
	Failed
}
