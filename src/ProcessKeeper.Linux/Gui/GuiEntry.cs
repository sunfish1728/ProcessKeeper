using System;
using System.Linq;
using Avalonia;
using Avalonia.Media;

namespace ProcessKeeper.Linux.Gui;

internal static class GuiEntry
{
	public static string DataDir = "";

	public static int Run(string dataDir, string[] args)
	{
		DataDir = dataDir;
		if (Environment.GetEnvironmentVariable("DISPLAY") == null && Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") == null)
		{
			Console.Error.WriteLine("找不到桌面環境（沒有 DISPLAY）。在沒有桌面的伺服器上，請改用指令：processkeeper status / processkeeper help");
			return 1;
		}
		try
		{
			return AppBuilder.Configure<GuiApp>().UsePlatformDetect().With(new FontManagerOptions
			{
				FontFallbacks = new string[7] { "Noto Sans CJK TC", "Noto Sans TC", "Noto Sans CJK SC", "Source Han Sans TC", "WenQuanYi Micro Hei", "Droid Sans Fallback", "AR PL UMing TW" }.Select((string f) => new FontFallback
				{
					FontFamily = new FontFamily(f)
				}).ToArray()
			})
				.StartWithClassicDesktopLifetime(args);
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine("無法開啟視窗：" + ex.Message);
			return 1;
		}
	}
}
