using System.Collections.Generic;

namespace ProcessKeeper.Linux.Gui;

internal sealed record AppsResponse(List<AppInfo> Apps, List<string> Groups);
