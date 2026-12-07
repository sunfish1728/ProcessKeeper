using System;
using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace ProcessKeeper.Linux.Gui;

internal sealed class SettingsWindow : Window
{
	private readonly ApiClient _api;

	private readonly string _dataDir;

	private SettingsInfo? _s;

	private readonly TextBlock _service = new TextBlock
	{
		TextWrapping = TextWrapping.Wrap
	};

	private readonly SelectableTextBlock _serviceOut = new SelectableTextBlock
	{
		FontSize = 12.0,
		TextWrapping = TextWrapping.Wrap,
		IsVisible = false
	};

	private readonly CheckBox _stopAll = new CheckBox
	{
		Content = "關閉背景管理器時，一併停止所有程式"
	};

	private readonly NumericUpDown _keep = FormGrid.Num(1m, 3650m, 7m);

	private readonly CheckBox _webOn = new CheckBox
	{
		Content = "開啟網頁管理介面（用瀏覽器 / 手機管理）"
	};

	private readonly ComboBox _host = new ComboBox
	{
		ItemsSource = new string[2] { "只有這台電腦（127.0.0.1，最安全）", "區網其他裝置也可以（需設定密碼）" },
		HorizontalAlignment = HorizontalAlignment.Stretch
	};

	private readonly NumericUpDown _port = FormGrid.Num(1m, 65535m, 5763m);

	private readonly TextBox _pw = new TextBox
	{
		PasswordChar = '●',
		Watermark = "至少 6 個字元",
		Width = 220.0
	};

	private readonly TextBlock _pwState = Ui.Muted("");

	private readonly SelectableTextBlock _info = new SelectableTextBlock
	{
		FontSize = 12.0,
		Opacity = 0.7,
		TextWrapping = TextWrapping.Wrap
	};

	public SettingsWindow(ApiClient api, string dataDir)
	{
		_api = api;
		_dataDir = dataDir;
		base.Title = "設定";
		base.Icon = Ui.AppIcon();
		base.Width = 680.0;
		base.Height = 700.0;
		base.MinWidth = 520.0;
		base.WindowStartupLocation = WindowStartupLocation.CenterOwner;
		base.ShowInTaskbar = false;
		FormGrid formGrid = new FormGrid();
		formGrid.Section("開機自動啟動");
		formGrid.Row("目前狀態", _service);
		Button button = new Button
		{
			Content = "設定為開機自動啟動"
		};
		Button button2 = new Button
		{
			Content = "取消開機啟動",
			Foreground = Ui.Red
		};
		button.Click += delegate
		{
			Service(install: true);
		};
		button2.Click += delegate
		{
			Service(install: false);
		};
		formGrid.Row("", FormGrid.Inline(button, button2), "使用 systemd 使用者服務。需要管理 root 權限的程式時，可改在終端機執行：sudo processkeeper install-service --system --user 帳號");
		formGrid.Full(_serviceOut);
		formGrid.Section("背景管理器");
		formGrid.Full(_stopAll, "不勾選時，關閉背景管理器後程式會繼續運行。");
		formGrid.Row("記錄檔保留", FormGrid.Inline(_keep, FormGrid.L("天")));
		Button button3 = new Button
		{
			Content = "關閉背景管理器",
			Foreground = Ui.Red
		};
		button3.Click += async delegate
		{
			await Shutdown();
		};
		formGrid.Row("", button3, "關掉這個視窗不會影響被管理的程式；只有按這個按鈕才會真正關閉背景管理器。");
		formGrid.Section("網頁管理介面");
		formGrid.Full(_webOn, "預設開啟，網址 http://127.0.0.1:5763（只有這台電腦能開）。");
		Button openWeb = new Button
		{
			Content = "在瀏覽器開啟"
		};
		openWeb.Click += delegate
		{
			if (_api.Info?.Url is string url)
			{
				Ui.OpenPath(url);
			}
		};
		formGrid.Row("", openWeb);
		formGrid.Row("誰可以開啟", _host);
		formGrid.Row("連接埠", _port, "修改監聽位址或連接埠後，需要重新啟動背景管理器才會生效。");
		Button button4 = new Button
		{
			Content = "設定密碼"
		};
		Button button5 = new Button
		{
			Content = "移除密碼",
			Foreground = Ui.Red
		};
		button4.Click += async delegate
		{
			await SetPassword(_pw.Text ?? "");
		};
		button5.Click += async delegate
		{
			if (await Ui.Confirm(this, "確定要移除密碼嗎？", "移除", danger: true))
			{
				await SetPassword("");
			}
		};
		formGrid.Row("管理密碼", FormGrid.Inline(_pw, button4, button5));
		formGrid.Full(_pwState);
		formGrid.Section("備份");
		Button button6 = new Button
		{
			Content = "匯出程式清單…"
		};
		Button button7 = new Button
		{
			Content = "匯入程式清單…"
		};
		button6.Click += async delegate
		{
			await Export();
		};
		button7.Click += async delegate
		{
			await Import();
		};
		formGrid.Row("程式清單", FormGrid.Inline(button6, button7), "格式與 Windows 版相同，可以互相匯入。");
		Button button8 = new Button
		{
			Content = "開啟資料夾"
		};
		button8.Click += delegate
		{
			Ui.OpenPath(_dataDir);
		};
		formGrid.Row("資料夾", FormGrid.Inline(button8, new SelectableTextBlock
		{
			Text = _dataDir,
			FontFamily = Ui.Mono,
			FontSize = 12.0,
			VerticalAlignment = VerticalAlignment.Center
		}));
		formGrid.Section("資訊");
		formGrid.Full(_info);
		Button button9 = new Button
		{
			Content = "儲存",
			IsDefault = true,
			MinWidth = 90.0,
			HorizontalContentAlignment = HorizontalAlignment.Center,
			Classes = { "accent" }
		};
		Button button10 = new Button
		{
			Content = "取消",
			IsCancel = true,
			MinWidth = 90.0,
			HorizontalContentAlignment = HorizontalAlignment.Center
		};
		button9.Click += async delegate
		{
			await Save();
		};
		button10.Click += delegate
		{
			Close();
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 8.0,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(16.0, 10.0),
			Children = 
			{
				(Control)button10,
				(Control)button9
			}
		};
		DockPanel dockPanel = new DockPanel();
		DockPanel.SetDock(stackPanel, Dock.Bottom);
		dockPanel.Children.Add(stackPanel);
		dockPanel.Children.Add(new ScrollViewer
		{
			Content = formGrid
		});
		base.Content = dockPanel;
		base.Opened += async delegate
		{
			await LoadSettings();
		};
	}

	private async Task LoadSettings()
	{
		try
		{
			_s = await _api.Get<SettingsInfo>("/api/settings");
		}
		catch (ApiException ex)
		{
			await Ui.Info(this, ex.Message);
			Close();
			return;
		}
		_service.Text = _s.Service + (_s.UnderSystemd ? "\u3000· 目前由服務執行" : "");
		_stopAll.IsChecked = _s.StopAllOnExit;
		_keep.Value = _s.LogRetentionDays;
		_webOn.IsChecked = _s.WebUiEnabled;
		_host.SelectedIndex = ((_s.WebHost == "0.0.0.0") ? 1 : 0);
		_port.Value = _s.WebPort;
		_pwState.Text = (_s.HasPassword ? "已設定密碼。" : "尚未設定密碼（網頁只能從這台電腦開啟）。");
		_info.Text = $"ProcessKeeper {_s.Version}\u3000·\u3000使用者 {_s.User}@{_s.Hostname}{(_s.IsRoot ? "（root）" : "")}\n背景管理器：PID {_api.Info?.Pid}\u3000{_api.Info?.Url}";
	}

	private void Service(bool install)
	{
		Systemd.Result result = (install ? Systemd.Install(system: false, _dataDir, _stopAll.IsChecked.GetValueOrDefault(), null, startNow: false) : Systemd.Uninstall(system: false));
		if (result.Ok && install && !Systemd.RunningUnderSystemd)
		{
			result.Lines.Add("目前的背景管理器不是由服務啟動的；下次開機會改由服務自動執行。");
		}
		_serviceOut.Text = string.Join("\n", result.Lines);
		Ui.Fg(_serviceOut, result.Ok ? null : Ui.Red);
		_serviceOut.IsVisible = true;
		_service.Text = Systemd.Status();
	}

	private async Task Save()
	{
		try
		{
			JsonNode jsonNode = await _api.Send(HttpMethod.Put, "/api/settings", new
			{
				webHost = ((_host.SelectedIndex == 1) ? "0.0.0.0" : "127.0.0.1"),
				webPort = (int)_port.Value.GetValueOrDefault(5763m),
				stopAllOnExit = _stopAll.IsChecked.GetValueOrDefault(),
				logRetentionDays = (int)_keep.Value.GetValueOrDefault(7m),
				webUiEnabled = _webOn.IsChecked.GetValueOrDefault()
			});
			if (jsonNode != null && (jsonNode["restartNeeded"]?.GetValue<bool>()).GetValueOrDefault())
			{
				await Ui.Info(this, "網頁位址或連接埠的變更，需要重新啟動背景管理器後才會生效。");
			}
			Close();
		}
		catch (ApiException ex)
		{
			await Ui.Info(this, "儲存失敗：" + ex.Message);
		}
	}

	private async Task SetPassword(string pw)
	{
		int length = pw.Length;
		if (length > 0 && length < 6)
		{
			await Ui.Info(this, "密碼至少需要 6 個字元。");
			return;
		}
		try
		{
			await _api.Post("/api/password", new
			{
				password = pw
			});
			_pw.Text = "";
			await LoadSettings();
			await Ui.Info(this, (pw.Length == 0) ? "已移除密碼。" : "已設定密碼。");
		}
		catch (ApiException ex)
		{
			await Ui.Info(this, ex.Message);
		}
	}

	private async Task Shutdown()
	{
		bool valueOrDefault = _stopAll.IsChecked.GetValueOrDefault();
		if (await Ui.Confirm(this, valueOrDefault ? "確定要關閉背景管理器嗎？\n\n所有被管理的程式會一併停止，也不會再自動重啟。" : "確定要關閉背景管理器嗎？\n\n程式會繼續運行，但不會再被監控與自動重啟。", "關閉", danger: true))
		{
			try
			{
				await _api.Post("/api/shutdown");
			}
			catch (ApiException)
			{
			}
			Close();
		}
	}

	private async Task Export()
	{
		if (!base.StorageProvider.CanSave)
		{
			await Ui.Info(this, "這個桌面環境無法開啟儲存檔案視窗。");
			return;
		}
		string path = (await base.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
		{
			Title = "匯出程式清單",
			SuggestedFileName = $"ProcessKeeper_程式清單_{DateTime.Now:yyyyMMdd}.json",
			DefaultExtension = "json"
		}))?.TryGetLocalPath();
		if (path != null)
		{
			try
			{
				string path2 = path;
				await File.WriteAllTextAsync(path2, await _api.GetText("/api/export"));
				await Ui.Info(this, "已匯出到：\n" + path);
			}
			catch (Exception ex)
			{
				await Ui.Info(this, "匯出失敗：" + ex.Message);
			}
		}
	}

	private async Task Import()
	{
		string text = await Ui.PickFile(this, "選擇要匯入的程式清單（.json）", Paths.Home);
		if (text != null)
		{
			try
			{
				ApiClient api = _api;
				HttpMethod post = HttpMethod.Post;
				JsonNode jsonNode = await api.Send(post, "/api/import", null, await File.ReadAllTextAsync(text));
				await Ui.Info(this, $"已匯入 {jsonNode?["count"]} 個程式（不會自動啟動）。");
			}
			catch (Exception ex)
			{
				await Ui.Info(this, "匯入失敗：" + ex.Message);
			}
		}
	}
}
