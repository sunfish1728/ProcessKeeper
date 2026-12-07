using System;

namespace ProcessKeeper.Core;

public readonly record struct LogLine(long Seq, DateTime Time, string Text, bool IsError);
