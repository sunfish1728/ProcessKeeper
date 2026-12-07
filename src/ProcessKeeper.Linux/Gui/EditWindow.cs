using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ProcessKeeper.Core;

namespace ProcessKeeper.Linux.Gui;

internal sealed class EditWindow : Window
{
	private readonly ApiClient _api;

	private readonly AppConfig _cfg;

	private readonly TextBox _name = new TextBox
	{
		Watermark = "例如：我的機器人"
	};

	private readonly AutoCompleteBox _group = new AutoCompleteBox
	{
		Watermark = "可留空",
		FilterMode = AutoCompleteFilterMode.Contains,
		MinimumPrefixLength = 0
	};

	private readonly TextBox _path;

	private readonly TextBox _cwd;

	private readonly TextBox _interp;

	private readonly TextBox _args = new TextBox
	{
		FontFamily = Ui.Mono,
		Watermark = "例如：start 或 --port 8080"
	};

	private readonly ComboBox _enc = Combo("自動判斷（建議）", "UTF-8", "主控台預設", "系統預設");

	private readonly TextBox _notes = new TextBox
	{
		AcceptsReturn = true,
		Height = 60.0,
		TextWrapping = TextWrapping.Wrap
	};

	private readonly SelectableTextBlock _preview = new SelectableTextBlock
	{
		FontFamily = Ui.Mono,
		FontSize = 12.0,
		Foreground = Ui.Blue,
		TextWrapping = TextWrapping.Wrap
	};

	private readonly CheckBox _enabled = new CheckBox
	{
		Content = "包含在「全部啟動」中"
	};

	private readonly CheckBox _autoStart = new CheckBox
	{
		Content = "管理器開啟時自動啟動（搭配開機啟動 = 開機自動執行）"
	};

	private readonly NumericUpDown _delay = FormGrid.Num(0m, 3600m, 0m);

	private readonly CheckBox _adopt = new CheckBox
	{
		Content = "啟動前若發現同一個執行檔（相同參數）已在運行，直接接管"
	};

	private readonly CheckBox _autoRestart = new CheckBox
	{
		Content = "程式結束後自動重新啟動"
	};

	private readonly ComboBox _policy = Combo("只在異常結束時（結束代碼不是 0）", "不論如何結束都重啟");

	private readonly NumericUpDown _rdelay = FormGrid.Num(0m, 3600m, 3m);

	private readonly NumericUpDown _window = FormGrid.Num(1m, 1440m, 10m);

	private readonly NumericUpDown _max = FormGrid.Num(0m, 10000m, 5m);

	private readonly NumericUpDown _stop = FormGrid.Num(1m, 300m, 5m);

	private readonly ComboBox _htype = Combo("不檢查", "HTTP 網址（狀態碼 < 400 視為正常）", "TCP 連接埠（能連上視為正常）");

	private readonly TextBox _htarget = new TextBox
	{
		FontFamily = Ui.Mono,
		Watermark = "http://127.0.0.1:8080/health 或 3306"
	};

	private readonly Button _htest = new Button
	{
		Content = "測試",
		Margin = new Thickness(6.0, 0.0, 0.0, 0.0)
	};

	private readonly NumericUpDown _hint = FormGrid.Num(3m, 86400m, 30m);

	private readonly NumericUpDown _hfail = FormGrid.Num(1m, 100m, 3m);

	private readonly NumericUpDown _hgrace = FormGrid.Num(0m, 3600m, 30m);

	private readonly NumericUpDown _mem = FormGrid.Num(0m, 1000000m, 0m);

	private readonly NumericUpDown _periodic = FormGrid.Num(0m, 10000m, 0m, 0.5m, "0.#");

	private readonly CheckBox _dailyOn = new CheckBox
	{
		Content = "每天固定時間重啟："
	};

	private readonly TextBox _daily = new TextBox
	{
		Width = 80.0,
		Watermark = "04:00"
	};

	private readonly TextBox _env = new TextBox
	{
		AcceptsReturn = true,
		FontFamily = Ui.Mono,
		MinHeight = 220.0,
		TextWrapping = TextWrapping.NoWrap,
		Watermark = "NODE_ENV=production\nPORT=3000"
	};

	private readonly CheckBox _startAfter = new CheckBox
	{
		Content = "儲存後立即啟動",
		IsChecked = true
	};

	private readonly DispatcherTimer _previewTimer = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(400.0)
	};

	public bool StartAfterSave => _startAfter.IsChecked.GetValueOrDefault();

	private static ComboBox Combo(params string[] items)
	{
		return new ComboBox
		{
			ItemsSource = items,
			SelectedIndex = 0,
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
	}

	public EditWindow(ApiClient api, AppConfig cfg, List<string> groups, bool isNew)
	{
		EditWindow editWindow = this;
		_api = api;
		_cfg = cfg.Clone();
		base.Title = (isNew ? "新增程式" : ("編輯：" + cfg.Name));
		base.Icon = Ui.AppIcon();
		base.Width = 720.0;
		base.Height = 660.0;
		base.MinWidth = 560.0;
		base.MinHeight = 460.0;
		base.WindowStartupLocation = WindowStartupLocation.CenterOwner;
		base.ShowInTaskbar = false;
		_group.ItemsSource = groups;
		FormGrid formGrid = new FormGrid();
		formGrid.Row("名稱", _name);
		formGrid.Row("分組", _group, "同一分組的程式可以一起啟動 / 停止。");
		(Grid panel, TextBox box, Button button) tuple = FormGrid.Browse("/home/me/app/main.py 或 node、npm 等指令");
		Grid item = tuple.panel;
		TextBox item2 = tuple.box;
		Button item3 = tuple.button;
		_path = item2;
		formGrid.Row("程式 / 腳本", item, ".sh → bash、.py → python3、.js → node、.jar → java；執行檔直接執行；也可以直接填指令名稱。");
		formGrid.Row("啟動參數", _args);
		(Grid panel, TextBox box, Button button) tuple2 = FormGrid.Browse("空白 = 程式所在資料夾");
		Grid item4 = tuple2.panel;
		TextBox item5 = tuple2.box;
		Button item6 = tuple2.button;
		_cwd = item5;
		formGrid.Row("工作目錄", item4);
		(Grid panel, TextBox box, Button button) tuple3 = FormGrid.Browse("例如 /home/me/venv/bin/python");
		Grid item7 = tuple3.panel;
		TextBox item8 = tuple3.box;
		Button item9 = tuple3.button;
		_interp = item8;
		formGrid.Row("直譯器（可選）", item7, "空白 = 依副檔名自動判斷。可指定 Python 虛擬環境。");
		formGrid.Row("輸出編碼", _enc);
		formGrid.Row("備註", _notes);
		formGrid.Row("實際命令", new Border
		{
			Child = _preview,
			Padding = new Thickness(8.0, 6.0),
			CornerRadius = new CornerRadius(6.0),
			Background = new SolidColorBrush(Colors.Gray, 0.12)
		});
		FormGrid formGrid2 = new FormGrid();
		formGrid2.Section("啟動");
		formGrid2.Full(_enabled);
		formGrid2.Full(_autoStart);
		formGrid2.Row("啟動延遲", FormGrid.Inline(_delay, FormGrid.L("秒")), "可控制啟動順序，例如資料庫先開、10 秒後再開網站。");
		formGrid2.Full(_adopt);
		formGrid2.Section("自動重啟");
		formGrid2.Full(_autoRestart);
		formGrid2.Row("重啟條件", _policy);
		formGrid2.Row("重啟前等待", FormGrid.Inline(_rdelay, FormGrid.L("秒")));
		formGrid2.Row("防止無限重啟", FormGrid.Inline(FormGrid.L("在"), _window, FormGrid.L("分鐘內最多重啟"), _max, FormGrid.L("次")), "超過就放棄並標示為「失敗」（0 = 不限次數）。");
		formGrid2.Section("停止");
		formGrid2.Row("停止時等待", FormGrid.Inline(_stop, FormGrid.L("秒後強制結束")), "停止時會先送出「請結束」信號（SIGTERM），讓程式有機會存檔收尾。");
		FormGrid formGrid3 = new FormGrid();
		formGrid3.Section("健康檢查（程式活著，但服務可能已經卡死）");
		formGrid3.Row("檢查方式", _htype);
		Grid grid = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("*,Auto")
		};
		Grid.SetColumn(_htest, 1);
		grid.Children.Add(_htarget);
		grid.Children.Add(_htest);
		formGrid3.Row("檢查目標", grid);
		formGrid3.Row("檢查頻率", FormGrid.Inline(FormGrid.L("每"), _hint, FormGrid.L("秒，連續失敗"), _hfail, FormGrid.L("次就重啟")));
		formGrid3.Row("啟動緩衝", FormGrid.Inline(FormGrid.L("啟動後"), _hgrace, FormGrid.L("秒才開始檢查")));
		formGrid3.Section("資源與定時重啟（0 = 關閉）");
		formGrid3.Row("記憶體上限", FormGrid.Inline(_mem, FormGrid.L("MB，超過就重啟")));
		formGrid3.Row("定時重啟", FormGrid.Inline(FormGrid.L("每運行"), _periodic, FormGrid.L("小時重啟一次")));
		formGrid3.Row("每日重啟", FormGrid.Inline(_dailyOn, _daily, FormGrid.L("（24 小時制，例如 04:00）")));
		FormGrid formGrid4 = new FormGrid();
		formGrid4.Full(Ui.Muted("每行一個，格式：名稱=值；# 開頭為註解。"));
		formGrid4.Full(_env);
		TabControl item10 = new TabControl
		{
			Items = 
			{
				(object?)new TabItem
				{
					Header = "基本",
					Content = new ScrollViewer
					{
						Content = formGrid
					},
					FontSize = 14.0
				},
				(object?)new TabItem
				{
					Header = "啟動與重啟",
					Content = new ScrollViewer
					{
						Content = formGrid2
					},
					FontSize = 14.0
				},
				(object?)new TabItem
				{
					Header = "監控",
					Content = new ScrollViewer
					{
						Content = formGrid3
					},
					FontSize = 14.0
				},
				(object?)new TabItem
				{
					Header = "環境變數",
					Content = new ScrollViewer
					{
						Content = formGrid4
					},
					FontSize = 14.0
				}
			}
		};
		Button button = new Button
		{
			Content = "儲存",
			IsDefault = true,
			MinWidth = 90.0,
			HorizontalContentAlignment = HorizontalAlignment.Center,
			Classes = { "accent" }
		};
		Button button2 = new Button
		{
			Content = "取消",
			IsCancel = true,
			MinWidth = 90.0,
			HorizontalContentAlignment = HorizontalAlignment.Center
		};
		button.Click += async delegate
		{
			await editWindow.OnSave();
		};
		button2.Click += delegate
		{
			editWindow.Close(null);
		};
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(16.0, 10.0)
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 8.0,
			Children = 
			{
				(Control)button2,
				(Control)button
			}
		};
		DockPanel.SetDock(stackPanel, Dock.Right);
		dockPanel.Children.Add(stackPanel);
		_startAfter.IsVisible = isNew;
		dockPanel.Children.Add(_startAfter);
		DockPanel dockPanel2 = new DockPanel();
		DockPanel.SetDock(dockPanel, Dock.Bottom);
		dockPanel2.Children.Add(dockPanel);
		dockPanel2.Children.Add(item10);
		base.Content = dockPanel2;
		item3.Click += async delegate
		{
			string text3 = await Ui.PickFile(editWindow, "選擇程式或腳本", StartDir(editWindow._path.Text));
			if (text3 != null)
			{
				editWindow._path.Text = text3;
				if (string.IsNullOrWhiteSpace(editWindow._name.Text))
				{
					editWindow._name.Text = Path.GetFileNameWithoutExtension(text3);
				}
			}
		};
		item6.Click += async delegate
		{
			string text2 = await Ui.PickFolder(editWindow, "選擇工作目錄", StartDir(editWindow._cwd.Text ?? editWindow._path.Text));
			if (text2 != null)
			{
				editWindow._cwd.Text = text2;
			}
		};
		item9.Click += async delegate
		{
			string text = await Ui.PickFile(editWindow, "選擇直譯器", "/usr/bin");
			if (text != null)
			{
				editWindow._interp.Text = text;
			}
		};
		_htest.Click += async delegate
		{
			await editWindow.TestHealth();
		};
		TextBox[] array = new TextBox[4] { _path, _args, _cwd, _interp };
		foreach (TextBox textBox in array)
		{
			textBox.TextChanged += delegate
			{
				editWindow._previewTimer.Stop();
				editWindow._previewTimer.Start();
			};
		}
		_previewTimer.Tick += async delegate
		{
			editWindow._previewTimer.Stop();
			await editWindow.UpdatePreview();
		};
		_autoRestart.IsCheckedChanged += delegate
		{
			editWindow.UpdateEnabled();
		};
		_htype.SelectionChanged += delegate
		{
			editWindow.UpdateEnabled();
		};
		_dailyOn.IsCheckedChanged += delegate
		{
			editWindow.UpdateEnabled();
		};
		Load(_cfg);
		base.Opened += async delegate
		{
			await editWindow.UpdatePreview();
			(isNew ? editWindow._path : editWindow._name).Focus();
		};
	}

	private static string? StartDir(string? p)
	{
		if (string.IsNullOrWhiteSpace(p))
		{
			return Paths.Home;
		}
		try
		{
			return Directory.Exists(p) ? p : Path.GetDirectoryName(Path.GetFullPath(p));
		}
		catch
		{
			return Paths.Home;
		}
	}

	private void Load(AppConfig c)
	{
		_name.Text = c.Name;
		_group.Text = c.Group;
		_path.Text = c.Path;
		_args.Text = c.Arguments;
		_cwd.Text = c.WorkingDirectory;
		_interp.Text = c.Interpreter;
		_enc.SelectedIndex = (int)c.OutputEncoding;
		_notes.Text = c.Notes;
		_enabled.IsChecked = c.Enabled;
		_autoStart.IsChecked = c.AutoStart;
		_delay.Value = c.StartDelaySeconds;
		_adopt.IsChecked = c.AdoptExisting;
		_autoRestart.IsChecked = c.AutoRestart;
		_policy.SelectedIndex = ((c.RestartPolicy == RestartPolicy.Always) ? 1 : 0);
		_rdelay.Value = c.RestartDelaySeconds;
		_window.Value = Math.Max(1, c.RestartWindowMinutes);
		_max.Value = c.MaxRestarts;
		_stop.Value = Math.Max(1, c.StopTimeoutSeconds);
		_htype.SelectedIndex = (int)c.HealthCheck;
		_htarget.Text = c.HealthTarget;
		_hint.Value = Math.Max(3, c.HealthIntervalSeconds);
		_hfail.Value = Math.Max(1, c.HealthFailThreshold);
		_hgrace.Value = c.HealthGraceSeconds;
		_mem.Value = c.MemoryLimitMB;
		_periodic.Value = (decimal)c.PeriodicRestartHours;
		_dailyOn.IsChecked = !string.IsNullOrEmpty(c.DailyRestartTime);
		_daily.Text = (string.IsNullOrEmpty(c.DailyRestartTime) ? "04:00" : c.DailyRestartTime);
		_env.Text = string.Join("\n", c.EnvironmentVariables.Select<KeyValuePair<string, string>, string>((KeyValuePair<string, string> kv) => kv.Key + "=" + kv.Value));
		UpdateEnabled();
	}

	private AppConfig Collect()
	{
		AppConfig appConfig = _cfg.Clone();
		appConfig.Name = (_name.Text ?? "").Trim();
		appConfig.Group = (_group.Text ?? "").Trim();
		appConfig.Path = (_path.Text ?? "").Trim().Trim('"');
		appConfig.Arguments = (_args.Text ?? "").Trim();
		appConfig.WorkingDirectory = (_cwd.Text ?? "").Trim().Trim('"');
		appConfig.Interpreter = (_interp.Text ?? "").Trim().Trim('"');
		appConfig.WindowMode = WindowMode.HiddenCapture;
		appConfig.OutputEncoding = (OutputEncodingMode)Math.Max(0, _enc.SelectedIndex);
		appConfig.Notes = _notes.Text ?? "";
		appConfig.Enabled = _enabled.IsChecked.GetValueOrDefault();
		appConfig.AutoStart = _autoStart.IsChecked.GetValueOrDefault();
		appConfig.StartDelaySeconds = I(_delay);
		appConfig.AdoptExisting = _adopt.IsChecked.GetValueOrDefault();
		appConfig.AutoRestart = _autoRestart.IsChecked.GetValueOrDefault();
		appConfig.RestartPolicy = ((_policy.SelectedIndex == 1) ? RestartPolicy.Always : RestartPolicy.OnFailure);
		appConfig.RestartDelaySeconds = I(_rdelay);
		appConfig.RestartWindowMinutes = I(_window);
		appConfig.MaxRestarts = I(_max);
		appConfig.StopTimeoutSeconds = I(_stop);
		appConfig.HealthCheck = (HealthCheckType)Math.Max(0, _htype.SelectedIndex);
		appConfig.HealthTarget = (_htarget.Text ?? "").Trim();
		appConfig.HealthIntervalSeconds = I(_hint);
		appConfig.HealthFailThreshold = I(_hfail);
		appConfig.HealthGraceSeconds = I(_hgrace);
		appConfig.MemoryLimitMB = I(_mem);
		appConfig.PeriodicRestartHours = (double)_periodic.Value.GetValueOrDefault();
		appConfig.DailyRestartTime = (_dailyOn.IsChecked.GetValueOrDefault() ? (_daily.Text ?? "").Trim() : "");
		appConfig.EnvironmentVariables = new Dictionary<string, string>();
		string[] array = (_env.Text ?? "").Split('\n');
		foreach (string text in array)
		{
			string text2 = text.Trim();
			if (text2.Length != 0 && !text2.StartsWith('#'))
			{
				int num = text2.IndexOf('=');
				if (num > 0)
				{
					Dictionary<string, string> environmentVariables = appConfig.EnvironmentVariables;
					string key = text2.Substring(0, num).Trim();
					string text3 = text2;
					int num2 = num + 1;
					environmentVariables[key] = text3.Substring(num2, text3.Length - num2);
				}
			}
		}
		return appConfig;
		static int I(NumericUpDown n)
		{
			return (int)n.Value.GetValueOrDefault();
		}
	}

	private void UpdateEnabled()
	{
		bool valueOrDefault = _autoRestart.IsChecked.GetValueOrDefault();
		Control[] array = new Control[4] { _policy, _rdelay, _window, _max };
		foreach (Control control in array)
		{
			control.IsEnabled = valueOrDefault;
		}
		bool isEnabled = _htype.SelectedIndex > 0;
		Control[] array2 = new Control[5] { _htarget, _htest, _hint, _hfail, _hgrace };
		foreach (Control control2 in array2)
		{
			control2.IsEnabled = isEnabled;
		}
		_daily.IsEnabled = _dailyOn.IsChecked.GetValueOrDefault();
	}

	private async Task UpdatePreview()
	{
		AppConfig appConfig = Collect();
		if (string.IsNullOrWhiteSpace(appConfig.Path))
		{
			_preview.Text = "（請先填寫程式）";
			_preview.Foreground = Ui.Gray;
			return;
		}
		try
		{
			JsonNode jsonNode = await _api.Post("/api/preview", appConfig);
			string text = jsonNode?["error"]?.GetValue<string>();
			_preview.Foreground = ((text != null) ? Ui.Red : Ui.Blue);
			_preview.Text = text ?? $"{jsonNode?["command"]}\n工作目錄：{jsonNode?["workDir"]}";
		}
		catch (ApiException ex)
		{
			_preview.Text = ex.Message;
		}
	}

	private async Task TestHealth()
	{
		_htest.IsEnabled = false;
		_htest.Content = "測試中…";
		try
		{
			JsonNode jsonNode = await _api.Post("/api/health-test", new
			{
				type = ((HealthCheckType)_htype.SelectedIndex).ToString(),
				target = _htarget.Text
			});
			bool flag = jsonNode != null && (jsonNode["ok"]?.GetValue<bool>()).GetValueOrDefault();
			await Ui.Info(this, (flag ? "正常：" : "失敗：") + jsonNode?["detail"]);
		}
		catch (ApiException ex)
		{
			await Ui.Info(this, ex.Message);
		}
		finally
		{
			_htest.IsEnabled = true;
			_htest.Content = "測試";
		}
	}

	private async Task OnSave()
	{
		AppConfig c = Collect();
		if (string.IsNullOrWhiteSpace(c.Path))
		{
			await Ui.Info(this, "請選擇要執行的程式或腳本。");
			return;
		}
		if (string.IsNullOrWhiteSpace(c.Name))
		{
			c.Name = Path.GetFileNameWithoutExtension(c.Path);
		}
		if (c.HealthCheck != 0 && string.IsNullOrWhiteSpace(c.HealthTarget))
		{
			await Ui.Info(this, "已啟用健康檢查，請填寫檢查目標。");
			return;
		}
		if (c.DailyRestartTime.Length > 0 && !TimeSpan.TryParse(c.DailyRestartTime, out var _))
		{
			await Ui.Info(this, "每日重啟時間格式不正確，請用 HH:mm，例如 04:00。");
			return;
		}
		string path = c.Path;
		bool flag = path.Contains('/') && !File.Exists(path);
		bool flag2 = flag;
		if (flag2)
		{
			flag2 = !(await Ui.Confirm(this, "找不到檔案：\n" + path + "\n\n仍要儲存嗎？", "仍要儲存"));
		}
		if (!flag2)
		{
			Close(c);
		}
	}
}
