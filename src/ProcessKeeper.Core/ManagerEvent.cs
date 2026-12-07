using System;

namespace ProcessKeeper.Core;

public readonly record struct ManagerEvent(long Seq, DateTime Time, EventLevel Level, string AppName, string Message, bool Notify);
