namespace ProcessKeeper.Linux.Gui;

internal sealed record OutputLine(long Seq, string T, string Text, bool Err);
