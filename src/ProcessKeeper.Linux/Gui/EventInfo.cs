namespace ProcessKeeper.Linux.Gui;

internal sealed record EventInfo(long Seq, string Time, string Level, string App, string Message, bool Notify);
