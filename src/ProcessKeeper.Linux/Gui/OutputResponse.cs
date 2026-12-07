using System.Collections.Generic;

namespace ProcessKeeper.Linux.Gui;

internal sealed record OutputResponse(long Last, List<OutputLine> Lines);
