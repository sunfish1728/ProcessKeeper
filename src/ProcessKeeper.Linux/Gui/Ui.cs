using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ProcessKeeper.Core;

namespace ProcessKeeper.Linux.Gui;

internal static class Ui
{
	public static readonly IBrush Green = Brush.Parse("#16805c");

	public static readonly IBrush Orange = Brush.Parse("#c47800");

	public static readonly IBrush Red = Brush.Parse("#c62828");

	public static readonly IBrush Gray = Brush.Parse("#808080");

	public static readonly IBrush Blue = Brush.Parse("#1e64c8");

	public static readonly FontFamily Mono = new FontFamily("DejaVu Sans Mono, Noto Sans Mono CJK TC, Liberation Mono, monospace");

	public const string IconPlay = "M3,1 L13,8 L3,15 Z";

	public const string IconStop = "M2,2 H14 V14 H2 Z";

	public const string IconRestart = "M8,2 A6,6 0 1 0 14,8 L12,8 A4,4 0 1 1 8,4 L8,6.5 L11.5,3 L8,-0.5 Z";

	public const string IconPlus = "M7,1 H9 V7 H15 V9 H9 V15 H7 V9 H1 V7 H7 Z";

	public const string IconEdit = "M2,11.5 L10.5,3 L13,5.5 L4.5,14 H2 Z";

	public const string IconDelete = "M3,1.5 L8,6.5 L13,1.5 L14.5,3 L9.5,8 L14.5,13 L13,14.5 L8,9.5 L3,14.5 L1.5,13 L6.5,8 L1.5,3 Z";

	public const string IconGear = "F0 M7,0 H9 L9.4,2.1 L11.3,1 L12.9,2.6 L11.9,4.5 L14,5 L14,7 L14,9 L11.9,9.5 L12.9,11.4 L11.3,13 L9.4,11.9 L9,14 H7 L6.6,11.9 L4.7,13 L3.1,11.4 L4.1,9.5 L2,9 L2,7 L2,5 L4.1,4.5 L3.1,2.6 L4.7,1 L6.6,2.1 Z M8,4.6 A2.4,2.4 0 1 0 8.01,4.6 Z";

	public const string IconAllPlay = "M0,1 L7,8 L0,15 Z M8,1 L15,8 L8,15 Z";

	public const string IconAllStop = "M1,1 H10 V10 H1 Z M6,6 H15 V15 H6 Z";

	public static string StateText(AppInfo a)
	{
		string text = a.State switch
		{
			"Running" => a.Adopted ? "● 運行中(接管)" : "● 運行中", 
			"Waiting" => "◎ 等待啟動", 
			"Restarting" => "◎ 等待重啟", 
			"Stopping" => "◇ 停止中", 
			"Exited" => "○ 已結束", 
			"Failed" => "▲ 失敗", 
			_ => "○ 已停止", 
		};
		double? nextStartIn = a.NextStartIn;
		if (nextStartIn.HasValue)
		{
			double valueOrDefault = nextStartIn.GetValueOrDefault();
			text += $" {valueOrDefault}s";
		}
		return text;
	}

	public static IBrush StateBrush(string state)
	{
		switch (state)
		{
		case "Running":
			return Green;
		case "Waiting":
		case "Restarting":
		case "Stopping":
			return Orange;
		case "Failed":
			return Red;
		default:
			return Gray;
		}
	}

	public static PathIcon Icon(string data, IBrush? brush = null, double size = 14.0)
	{
		PathIcon pathIcon = new PathIcon
		{
			Data = Geometry.Parse(data),
			Width = size,
			Height = size
		};
		if (brush != null)
		{
			pathIcon.Foreground = brush;
		}
		return pathIcon;
	}

	public static void Fg(TextBlock t, IBrush? brush)
	{
		if (brush == null)
		{
			t.ClearValue(TextBlock.ForegroundProperty);
		}
		else
		{
			t.Foreground = brush;
		}
	}

	public static Button IconButton(string text, string icon, IBrush? brush, string tip)
	{
		Button button = new Button
		{
			Content = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Spacing = 6.0,
				Children = 
				{
					(Control)Icon(icon, brush),
					(Control)new TextBlock
					{
						Text = text,
						VerticalAlignment = VerticalAlignment.Center
					}
				}
			},
			Padding = new Thickness(10.0, 5.0)
		};
		ToolTip.SetTip(button, tip);
		return button;
	}

	public static TextBlock Muted(string text, double size = 12.0)
	{
		return new TextBlock
		{
			Text = text,
			FontSize = size,
			Opacity = 0.65,
			TextWrapping = TextWrapping.Wrap
		};
	}

	public static WindowIcon? AppIcon()
	{
		try
		{
			Stream manifestResourceStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.png");
			return (manifestResourceStream == null) ? null : new WindowIcon(manifestResourceStream);
		}
		catch
		{
			return null;
		}
	}

	public static void OpenPath(string path)
	{
		try
		{
			Process.Start(new ProcessStartInfo("xdg-open", new string[1] { path })
			{
				UseShellExecute = false
			});
		}
		catch
		{
		}
	}

	public static void Notify(string title, string body, bool error)
	{
		if (UnixNative.Which("notify-send") == null)
		{
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo("notify-send", new string[6]
			{
				"-a",
				"ProcessKeeper",
				"-u",
				error ? "critical" : "normal",
				title,
				body
			})
			{
				UseShellExecute = false
			});
		}
		catch
		{
		}
	}

	public static string Bytes(long b)
	{
		if (b <= 0)
		{
			return "";
		}
		double num = (double)b / 1024.0 / 1024.0;
		if (num >= 1024.0)
		{
			return $"{num / 1024.0:0.00} GB";
		}
		return $"{num:0.0} MB";
	}

	public static string Uptime(double? s)
	{
		if (s.HasValue)
		{
			double valueOrDefault = s.GetValueOrDefault();
			if (!(valueOrDefault <= 0.0))
			{
				TimeSpan timeSpan = TimeSpan.FromSeconds(valueOrDefault);
				if (!(timeSpan.TotalDays >= 1.0))
				{
					if (!(timeSpan.TotalHours >= 1.0))
					{
						return $"{timeSpan.Minutes}分 {timeSpan.Seconds}秒";
					}
					return $"{(int)timeSpan.TotalHours}時 {timeSpan.Minutes}分";
				}
				return $"{(int)timeSpan.TotalDays}天 {timeSpan.Hours}時";
			}
		}
		return "";
	}

	public static async Task<bool> Confirm(Window owner, string message, string ok = "確定", bool danger = false)
	{
		StackPanel buttons;
		Window w = MessageWindow(message, out buttons);
		Button button = new Button
		{
			Content = ok,
			IsDefault = true,
			MinWidth = 80.0,
			HorizontalContentAlignment = HorizontalAlignment.Center
		};
		if (danger)
		{
			button.Foreground = Red;
		}
		Button button2 = new Button
		{
			Content = "取消",
			IsCancel = true,
			MinWidth = 80.0,
			HorizontalContentAlignment = HorizontalAlignment.Center
		};
		button.Click += delegate
		{
			w.Close(true);
		};
		button2.Click += delegate
		{
			w.Close(false);
		};
		buttons.Children.Add(button2);
		buttons.Children.Add(button);
		return await w.ShowDialog<bool>(owner);
	}

	public static async Task Info(Window owner, string message)
	{
		StackPanel buttons;
		Window w = MessageWindow(message, out buttons);
		Button button = new Button
		{
			Content = "確定",
			IsDefault = true,
			IsCancel = true,
			MinWidth = 80.0,
			HorizontalContentAlignment = HorizontalAlignment.Center
		};
		button.Click += delegate
		{
			w.Close(true);
		};
		buttons.Children.Add(button);
		await w.ShowDialog<bool>(owner);
	}

	private static Window MessageWindow(string message, out StackPanel buttons)
	{
		buttons = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 8.0,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		return new Window
		{
			Title = "ProcessKeeper",
			Icon = AppIcon(),
			SizeToContent = SizeToContent.WidthAndHeight,
			MaxWidth = 560.0,
			CanResize = false,
			ShowInTaskbar = false,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			Content = new StackPanel
			{
				Margin = new Thickness(22.0, 20.0, 22.0, 16.0),
				Spacing = 18.0,
				Children = 
				{
					(Control)new SelectableTextBlock
					{
						Text = message,
						TextWrapping = TextWrapping.Wrap,
						MinWidth = 300.0
					},
					(Control)buttons
				}
			}
		};
	}

	public static async Task<string?> PickFile(Window owner, string title, string? startDir = null)
	{
		IStorageProvider sp = owner.StorageProvider;
		if (!sp.CanOpen)
		{
			await Info(owner, "這個桌面環境無法開啟選擇檔案視窗，請直接輸入完整路徑。");
			return null;
		}
		FilePickerOpenOptions opt = new FilePickerOpenOptions
		{
			Title = title,
			AllowMultiple = false
		};
		if (startDir != null && Directory.Exists(startDir))
		{
			FilePickerOpenOptions filePickerOpenOptions = opt;
			filePickerOpenOptions.SuggestedStartLocation = await sp.TryGetFolderFromPathAsync(startDir);
		}
		IReadOnlyList<IStorageFile> readOnlyList = await sp.OpenFilePickerAsync(opt);
		return (readOnlyList.Count > 0) ? readOnlyList[0].TryGetLocalPath() : null;
	}

	public static async Task<string?> PickFolder(Window owner, string title, string? startDir = null)
	{
		IStorageProvider sp = owner.StorageProvider;
		if (!sp.CanPickFolder)
		{
			await Info(owner, "這個桌面環境無法開啟選擇資料夾視窗，請直接輸入完整路徑。");
			return null;
		}
		FolderPickerOpenOptions opt = new FolderPickerOpenOptions
		{
			Title = title
		};
		if (startDir != null && Directory.Exists(startDir))
		{
			FolderPickerOpenOptions folderPickerOpenOptions = opt;
			folderPickerOpenOptions.SuggestedStartLocation = await sp.TryGetFolderFromPathAsync(startDir);
		}
		IReadOnlyList<IStorageFolder> readOnlyList = await sp.OpenFolderPickerAsync(opt);
		return (readOnlyList.Count > 0) ? readOnlyList[0].TryGetLocalPath() : null;
	}
}
