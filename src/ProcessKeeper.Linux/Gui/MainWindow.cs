using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ProcessKeeper.Core;

namespace ProcessKeeper.Linux.Gui;

internal sealed class MainWindow : Window
{
	private sealed class AppRow : Grid
	{
		private readonly TextBlock _name = new TextBlock
		{
			FontWeight = FontWeight.DemiBold,
			TextTrimming = TextTrimming.CharacterEllipsis
		};

		private readonly TextBlock _path = new TextBlock
		{
			FontSize = 11.5,
			Opacity = 0.6,
			FontFamily = Ui.Mono,
			TextTrimming = TextTrimming.CharacterEllipsis
		};

		private readonly Border _stateBox = new Border
		{
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(8.0, 1.0),
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Center
		};

		private readonly TextBlock _state = new TextBlock
		{
			FontSize = 12.0,
			FontWeight = FontWeight.DemiBold
		};

		private readonly TextBlock _pid = Num();

		private readonly TextBlock _cpu = Num();

		private readonly TextBlock _mem = Num();

		private readonly TextBlock _up = Num();

		private readonly TextBlock _rs = Num();

		private readonly WrapPanel _tags = new WrapPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};

		private readonly TextBlock _msg = new TextBlock
		{
			FontSize = 12.0,
			Opacity = 0.75,
			TextTrimming = TextTrimming.CharacterEllipsis,
			VerticalAlignment = VerticalAlignment.Center
		};

		private string _tagKey = "";

		public Guid Id { get; }

		private static TextBlock Num()
		{
			return new TextBlock
			{
				HorizontalAlignment = HorizontalAlignment.Right,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
			};
		}

		public AppRow(Guid id)
		{
			Id = id;
			base.ColumnDefinitions = new ColumnDefinitions("2*,140,70,64,90,90,52,170,2*");
			base.Margin = new Thickness(0.0, 2.0);
			StackPanel stackPanel = new StackPanel
			{
				Children = 
				{
					(Control)_name,
					(Control)_path
				},
				VerticalAlignment = VerticalAlignment.Center
			};
			_stateBox.Child = _state;
			Control[] array = new Control[9] { stackPanel, _stateBox, _pid, _cpu, _mem, _up, _rs, _tags, _msg };
			for (int i = 0; i < array.Length; i++)
			{
				Grid.SetColumn(array[i], i);
				base.Children.Add(array[i]);
			}
		}

		public void Update(AppInfo a)
		{
			bool flag = a.State == "Running";
			Set(_name, a.Name);
			_name.Opacity = (a.Enabled ? 1.0 : 0.55);
			Set(_path, string.IsNullOrEmpty(a.Arguments) ? a.Path : (a.Path + "  " + a.Arguments));
			Set(_state, Ui.StateText(a));
			IBrush brush = Ui.StateBrush(a.State);
			_state.Foreground = brush;
			_stateBox.Background = new SolidColorBrush(((ISolidColorBrush)brush).Color, 0.14);
			Set(_pid, a.Pid?.ToString() ?? "");
			Set(_cpu, flag ? $"{a.Cpu:0.0}%" : "");
			Set(_mem, flag ? Ui.Bytes(a.Memory) : "");
			Set(_up, flag ? Ui.Uptime(a.Uptime) : "");
			Set(_rs, (a.Restarts > 0) ? a.Restarts.ToString() : "");
			Ui.Fg(_rs, (a.Restarts > 0) ? Ui.Orange : null);
			string s = a.Message + ((flag && a.ProcessCount > 1) ? $"（共 {a.ProcessCount} 個行程）" : "");
			Set(_msg, s);
			Ui.Fg(_msg, (a.State == "Failed") ? Ui.Red : null);
			string text = $"{a.Group}|{a.AutoStart}|{a.AutoRestart}|{a.HealthEnabled}|{a.Health}";
			if (text != _tagKey)
			{
				_tagKey = text;
				_tags.Children.Clear();
				if (a.Group.Length > 0)
				{
					_tags.Children.Add(MakeTag(a.Group, Ui.Gray));
				}
				if (a.AutoStart)
				{
					_tags.Children.Add(MakeTag("自動啟動", Ui.Green));
				}
				if (a.AutoRestart)
				{
					_tags.Children.Add(MakeTag("自動重啟", Ui.Green));
				}
				if (a.HealthEnabled)
				{
					_tags.Children.Add(MakeTag("健康" + ((a.Health.Length > 0) ? ("：" + a.Health) : ""), a.Health.StartsWith("失敗") ? Ui.Red : Ui.Green));
				}
			}
		}

		private static Border MakeTag(string text, IBrush brush)
		{
			return new Border
			{
				Background = new SolidColorBrush(((ISolidColorBrush)brush).Color, 0.14),
				CornerRadius = new CornerRadius(4.0),
				Padding = new Thickness(5.0, 0.0),
				Margin = new Thickness(0.0, 1.0, 4.0, 1.0),
				Child = new TextBlock
				{
					Text = text,
					FontSize = 11.0,
					Foreground = brush
				}
			};
		}

		private static void Set(TextBlock t, string s)
		{
			if (t.Text != s)
			{
				t.Text = s;
			}
		}
	}

	private const string Columns = "2*,140,70,64,90,90,52,170,2*";

	private readonly string _dataDir;

	private readonly ApiClient _api;

	private readonly ListBox _list = new ListBox
	{
		SelectionMode = SelectionMode.Multiple
	};

	private readonly Dictionary<Guid, AppRow> _rows = new Dictionary<Guid, AppRow>();

	private readonly ComboBox _group = new ComboBox
	{
		MinWidth = 140.0
	};

	private readonly TextBox _output = new TextBox
	{
		IsReadOnly = true,
		AcceptsReturn = true,
		TextWrapping = TextWrapping.NoWrap,
		FontFamily = Ui.Mono,
		FontSize = 12.5,
		Background = Brush.Parse("#1e1e1e"),
		Foreground = Brush.Parse("#dcdcdc"),
		BorderThickness = new Thickness(0.0)
	};

	private readonly ListBox _events = new ListBox();

	private readonly TextBlock _outputTitle = new TextBlock
	{
		FontWeight = FontWeight.Bold,
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly CheckBox _pause = new CheckBox
	{
		Content = "暫停捲動"
	};

	private readonly TextBlock _status = new TextBlock
	{
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly TextBlock _conn = new TextBlock
	{
		VerticalAlignment = VerticalAlignment.Center,
		HorizontalAlignment = HorizontalAlignment.Right
	};

	private readonly Border _offline = new Border
	{
		IsVisible = false
	};

	private readonly TextBlock _offlineText = new TextBlock
	{
		TextWrapping = TextWrapping.Wrap,
		HorizontalAlignment = HorizontalAlignment.Center,
		TextAlignment = TextAlignment.Center
	};

	private readonly TextBlock _empty = new TextBlock
	{
		IsVisible = false,
		HorizontalAlignment = HorizontalAlignment.Center,
		VerticalAlignment = VerticalAlignment.Center,
		TextAlignment = TextAlignment.Center,
		Opacity = 0.7
	};

	private Button _btnEdit;

	private Button _btnDelete;

	private Button _btnStart;

	private Button _btnStop;

	private Button _btnRestart;

	private List<AppInfo> _apps = new List<AppInfo>();

	private List<string> _groups = new List<string>();

	private Guid? _outputId;

	private long _outputSeq;

	private readonly List<string> _outputLines = new List<string>();

	private long _eventSeq;

	private bool _firstEvents = true;

	private bool _busy;

	private DateTime _lastConnectTry = DateTime.MinValue;

	public MainWindow(string dataDir)
	{
		_dataDir = dataDir;
		_api = new ApiClient(dataDir);
		base.Title = "ProcessKeeper 程式守護管家";
		base.Icon = Ui.AppIcon();
		base.Width = 1180.0;
		base.Height = 740.0;
		base.MinWidth = 760.0;
		base.MinHeight = 480.0;
		base.WindowStartupLocation = WindowStartupLocation.CenterScreen;
		base.Content = BuildLayout();
		_group.ItemsSource = new List<string> { "（全部）" };
		_group.SelectedIndex = 0;
		DispatcherTimer timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromSeconds(1.0)
		};
		timer.Tick += async delegate
		{
			await Tick();
		};
		base.Opened += async delegate
		{
			await EnsureConnected(startIfNeeded: true);
			await Tick();
			timer.Start();
		};
		base.KeyDown += OnKey;
	}

	private Control BuildLayout()
	{
		WrapPanel bar = new WrapPanel
		{
			Margin = new Thickness(10.0, 8.0),
			Orientation = Orientation.Horizontal
		};
		Add(Ui.IconButton("新增", "M7,1 H9 V7 H15 V9 H9 V15 H7 V9 H1 V7 H7 Z", Ui.Blue, "新增程式或腳本（Ctrl+N）"), async delegate
		{
			await AddNew();
		});
		_btnEdit = Add(Ui.IconButton("編輯", "M2,11.5 L10.5,3 L13,5.5 L4.5,14 H2 Z", null, "編輯選取的程式（Enter / 雙擊）"), async delegate
		{
			await EditSelected();
		});
		_btnDelete = Add(Ui.IconButton("刪除", "M3,1.5 L8,6.5 L13,1.5 L14.5,3 L9.5,8 L14.5,13 L13,14.5 L8,9.5 L3,14.5 L1.5,13 L6.5,8 L1.5,3 Z", Ui.Red, "刪除選取的程式（Delete）"), async delegate
		{
			await DeleteSelected();
		});
		Sep();
		_btnStart = Add(Ui.IconButton("啟動", "M3,1 L13,8 L3,15 Z", Ui.Green, "啟動選取的程式（可多選）"), async delegate
		{
			await ForSelected("start");
		});
		_btnStop = Add(Ui.IconButton("停止", "M2,2 H14 V14 H2 Z", Ui.Red, "停止選取的程式（可多選）"), async delegate
		{
			await ForSelected("stop");
		});
		_btnRestart = Add(Ui.IconButton("重啟", "M8,2 A6,6 0 1 0 14,8 L12,8 A4,4 0 1 1 8,4 L8,6.5 L11.5,3 L8,-0.5 Z", Ui.Orange, "重新啟動選取的程式"), async delegate
		{
			await ForSelected("restart");
		});
		Sep();
		Add(Ui.IconButton("全部啟動", "M0,1 L7,8 L0,15 Z M8,1 L15,8 L8,15 Z", Ui.Green, "啟動目前分組中所有程式"), async delegate
		{
			await All("start");
		});
		Add(Ui.IconButton("全部停止", "M1,1 H10 V10 H1 Z M6,6 H15 V15 H6 Z", Ui.Red, "停止目前分組中所有程式"), async delegate
		{
			await All("stop");
		});
		Add(Ui.IconButton("全部重啟", "M8,2 A6,6 0 1 0 14,8 L12,8 A4,4 0 1 1 8,4 L8,6.5 L11.5,3 L8,-0.5 Z", Ui.Orange, "重新啟動目前分組中所有程式"), async delegate
		{
			await All("restart");
		});
		Sep();
		bar.Children.Add(new TextBlock
		{
			Text = "分組：",
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 4.0, 4.0)
		});
		_group.Margin = new Thickness(0.0, 0.0, 10.0, 4.0);
		_group.SelectionChanged += delegate
		{
			RenderList();
		};
		bar.Children.Add(_group);
		Add(Ui.IconButton("設定", "F0 M7,0 H9 L9.4,2.1 L11.3,1 L12.9,2.6 L11.9,4.5 L14,5 L14,7 L14,9 L11.9,9.5 L12.9,11.4 L11.3,13 L9.4,11.9 L9,14 H7 L6.6,11.9 L4.7,13 L3.1,11.4 L4.1,9.5 L2,9 L2,7 L2,5 L4.1,4.5 L3.1,2.6 L4.7,1 L6.6,2.1 Z M8,4.6 A2.4,2.4 0 1 0 8.01,4.6 Z", null, "開機啟動、網頁介面、匯入匯出…"), async delegate
		{
			await OpenSettings();
		});
		Grid grid = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("2*,140,70,64,90,90,52,170,2*"),
			Margin = new Thickness(12.0, 4.0, 12.0, 4.0)
		};
		string[] array = new string[9] { "名稱", "狀態", "PID", "CPU", "記憶體", "運行時間", "重啟", "設定", "訊息" };
		for (int i = 0; i < array.Length; i++)
		{
			TextBlock textBlock = new TextBlock
			{
				Text = array[i],
				FontSize = 12.0,
				Opacity = 0.65,
				FontWeight = FontWeight.DemiBold
			};
			if (i >= 2 && i <= 6)
			{
				textBlock.HorizontalAlignment = HorizontalAlignment.Right;
			}
			if (i >= 2 && i <= 6)
			{
				textBlock.Margin = new Thickness(0.0, 0.0, 10.0, 0.0);
			}
			Grid.SetColumn(textBlock, i);
			grid.Children.Add(textBlock);
		}
		_list.SelectionChanged += delegate
		{
			OnSelectionChanged();
		};
		_list.DoubleTapped += async delegate
		{
			await EditSelected();
		};
		_list.KeyDown += async delegate(object? _, KeyEventArgs e)
		{
			if (e.Key == Key.Delete)
			{
				e.Handled = true;
				await DeleteSelected();
			}
			else if (e.Key == Key.Return)
			{
				e.Handled = true;
				await EditSelected();
			}
		};
		_list.ContextMenu = BuildContextMenu();
		_empty.Text = "還沒有任何程式\n\n按「新增」選擇要守護的程式或腳本\n（.sh、.py、.js、執行檔，或 node、npm 這類指令）";
		Grid grid2 = new Grid
		{
			RowDefinitions = new RowDefinitions("Auto,*")
		};
		Grid.SetRow(_list, 1);
		Grid.SetRow(_empty, 1);
		grid2.Children.Add(grid);
		grid2.Children.Add(_list);
		grid2.Children.Add(_empty);
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(8.0, 4.0)
		};
		Button button = new Button
		{
			Content = "清除"
		};
		button.Click += async delegate
		{
			_outputLines.Clear();
			_output.Text = "";
			Guid? outputId = _outputId;
			if (outputId.HasValue)
			{
				Guid id = outputId.GetValueOrDefault();
				await Try(() => _api.Post($"/api/apps/{id}/clear-output"));
			}
		};
		Button button2 = new Button
		{
			Content = "開啟記錄檔"
		};
		button2.Click += async delegate
		{
			AppInfo appInfo = Selected().FirstOrDefault();
			if (!(appInfo != null) || !File.Exists(appInfo.LogFile))
			{
				await Ui.Info(this, "今天還沒有記錄檔。");
			}
			else
			{
				Ui.OpenPath(appInfo.LogFile);
			}
		};
		Button button3 = new Button
		{
			Content = "記錄資料夾"
		};
		button3.Click += delegate
		{
			Ui.OpenPath(Path.Combine(_dataDir, "logs"));
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 6.0,
			Children = 
			{
				(Control)_pause,
				(Control)button,
				(Control)button2,
				(Control)button3
			}
		};
		DockPanel.SetDock(stackPanel, Dock.Right);
		dockPanel.Children.Add(stackPanel);
		dockPanel.Children.Add(_outputTitle);
		_pause.IsCheckedChanged += async delegate
		{
			if (!_pause.IsChecked.GetValueOrDefault())
			{
				await PollOutput();
			}
		};
		DockPanel dockPanel2 = new DockPanel();
		DockPanel.SetDock(dockPanel, Dock.Top);
		dockPanel2.Children.Add(dockPanel);
		dockPanel2.Children.Add(_output);
		TabControl tabControl = new TabControl
		{
			Items = 
			{
				(object?)new TabItem
				{
					Header = "程式輸出",
					Content = dockPanel2,
					FontSize = 14.0
				},
				(object?)new TabItem
				{
					Header = "事件記錄",
					Content = _events,
					FontSize = 14.0
				}
			}
		};
		Grid grid3 = new Grid
		{
			RowDefinitions = new RowDefinitions("*,6,*")
		};
		GridSplitter gridSplitter = new GridSplitter
		{
			ResizeDirection = GridResizeDirection.Rows,
			Background = Brushes.Transparent
		};
		Grid.SetRow(gridSplitter, 1);
		Grid.SetRow(tabControl, 2);
		grid3.Children.Add(new Border
		{
			Child = grid2,
			BorderBrush = Ui.Gray,
			BorderThickness = new Thickness(0.0, 1.0, 0.0, 1.0),
			Margin = new Thickness(0.0)
		});
		grid3.Children.Add(gridSplitter);
		grid3.Children.Add(tabControl);
		Button button4 = new Button
		{
			Content = "啟動背景管理器",
			HorizontalAlignment = HorizontalAlignment.Center
		};
		button4.Click += async delegate
		{
			await EnsureConnected(startIfNeeded: true);
		};
		_offline.Child = new StackPanel
		{
			Spacing = 14.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(30.0),
			Children = 
			{
				(Control)_offlineText,
				(Control)button4
			}
		};
		_offline.Background = Brushes.Transparent;
		Grid grid4 = new Grid();
		grid4.Children.Add(grid3);
		grid4.Children.Add(_offline);
		DockPanel dockPanel3 = new DockPanel
		{
			Margin = new Thickness(12.0, 4.0)
		};
		DockPanel.SetDock(_conn, Dock.Right);
		dockPanel3.Children.Add(_conn);
		dockPanel3.Children.Add(_status);
		DockPanel dockPanel4 = new DockPanel();
		DockPanel.SetDock(bar, Dock.Top);
		DockPanel.SetDock(dockPanel3, Dock.Bottom);
		dockPanel4.Children.Add(bar);
		dockPanel4.Children.Add(dockPanel3);
		dockPanel4.Children.Add(grid4);
		return dockPanel4;
		Button Add(Button b, EventHandler<RoutedEventArgs> click)
		{
			b.Margin = new Thickness(0.0, 0.0, 6.0, 4.0);
			b.Click += click;
			bar.Children.Add(b);
			return b;
		}
		void Sep()
		{
			bar.Children.Add(new Border
			{
				Width = 1.0,
				Margin = new Thickness(4.0, 4.0, 10.0, 8.0),
				Background = Ui.Gray,
				Opacity = 0.4
			});
		}
	}

	private ContextMenu BuildContextMenu()
	{
		ContextMenu contextMenu = new ContextMenu();
		contextMenu.Items.Add(Item("啟動", () => ForSelected("start"), "M3,1 L13,8 L3,15 Z", Ui.Green));
		contextMenu.Items.Add(Item("停止", () => ForSelected("stop"), "M2,2 H14 V14 H2 Z", Ui.Red));
		contextMenu.Items.Add(Item("重啟", () => ForSelected("restart"), "M8,2 A6,6 0 1 0 14,8 L12,8 A4,4 0 1 1 8,4 L8,6.5 L11.5,3 L8,-0.5 Z", Ui.Orange));
		contextMenu.Items.Add(new Separator());
		contextMenu.Items.Add(Item("編輯…", EditSelected, "M2,11.5 L10.5,3 L13,5.5 L4.5,14 H2 Z"));
		contextMenu.Items.Add(Item("複製一份", async delegate
		{
			AppInfo a = Selected().FirstOrDefault();
			if ((object)a != null)
			{
				await Try(() => _api.Post($"/api/apps/{a.Id}/duplicate"));
			}
			await Refresh();
		}));
		contextMenu.Items.Add(Item("上移", () => Move(-1)));
		contextMenu.Items.Add(Item("下移", () => Move(1)));
		contextMenu.Items.Add(new Separator());
		contextMenu.Items.Add(Item("開啟程式所在資料夾", delegate
		{
			AppInfo appInfo2 = Selected().FirstOrDefault();
			if ((object)appInfo2 != null)
			{
				string text = (File.Exists(appInfo2.Path) ? Path.GetDirectoryName(Path.GetFullPath(appInfo2.Path)) : null);
				if (text != null)
				{
					Ui.OpenPath(text);
				}
			}
			return Task.CompletedTask;
		}));
		contextMenu.Items.Add(Item("開啟今天的記錄檔", async delegate
		{
			AppInfo appInfo = Selected().FirstOrDefault();
			if ((object)appInfo == null || !File.Exists(appInfo.LogFile))
			{
				await Ui.Info(this, "今天還沒有記錄檔。");
			}
			else
			{
				Ui.OpenPath(appInfo.LogFile);
			}
		}));
		contextMenu.Items.Add(new Separator());
		contextMenu.Items.Add(Item("刪除", DeleteSelected, "M3,1.5 L8,6.5 L13,1.5 L14.5,3 L9.5,8 L14.5,13 L13,14.5 L8,9.5 L3,14.5 L1.5,13 L6.5,8 L1.5,3 Z", Ui.Red));
		return contextMenu;
		static MenuItem Item(string header, Func<Task> act, string? icon = null, IBrush? brush = null)
		{
			Func<Task> act2 = act;
			MenuItem menuItem = new MenuItem
			{
				Header = header
			};
			if (icon != null)
			{
				menuItem.Icon = Ui.Icon(icon, brush);
			}
			menuItem.Click += async delegate
			{
				await act2();
			};
			return menuItem;
		}
	}

	private async Task<bool> EnsureConnected(bool startIfNeeded)
	{
		if (_api.Connected)
		{
			return true;
		}
		if (!startIfNeeded && DateTime.Now - _lastConnectTry < TimeSpan.FromSeconds(3.0))
		{
			return false;
		}
		_lastConnectTry = DateTime.Now;
		if (_api.Connect())
		{
			ShowOffline(null);
			return true;
		}
		if (!startIfNeeded)
		{
			ShowOffline("背景管理器沒有在執行。\n被管理的程式需要背景管理器才能守護（自動重啟、開機啟動）。");
			return false;
		}
		ShowOffline("正在啟動背景管理器…");
		if (await Task.Run(() => Cli.StartInBackground(_dataDir)) != null && _api.Connect())
		{
			ShowOffline(null);
			return true;
		}
		ShowOffline("無法啟動背景管理器。\n可以在終端機執行 processkeeper run 查看錯誤訊息。\n資料夾：" + _dataDir);
		return false;
	}

	private void ShowOffline(string? message)
	{
		_offline.IsVisible = message != null;
		_offlineText.Text = message ?? "";
		if (message != null)
		{
			_offline.Background = ((IBrush)this.FindResource("SystemControlBackgroundAltHighBrush")) ?? Brushes.White;
			_conn.Text = "● 未連線";
			_conn.Foreground = Ui.Red;
		}
	}

	private async Task Tick()
	{
		if (_busy)
		{
			return;
		}
		_busy = true;
		try
		{
			if (await EnsureConnected(startIfNeeded: false))
			{
				await Refresh();
				await PollOutput();
				await PollEvents();
			}
		}
		catch (ApiException)
		{
		}
		finally
		{
			_busy = false;
		}
	}

	private async Task Refresh()
	{
		try
		{
			AppsResponse appsResponse = await _api.Get<AppsResponse>("/api/apps");
			_apps = appsResponse.Apps;
			if (!appsResponse.Groups.SequenceEqual(_groups))
			{
				_groups = appsResponse.Groups;
				string text = _group.SelectedItem as string;
				_group.ItemsSource = new string[1] { "（全部）" }.Concat(_groups).ToList();
				_group.SelectedItem = ((text != null && _groups.Contains(text)) ? text : "（全部）");
			}
			RenderList();
			int value = _apps.Count((AppInfo a) => a.State == "Running");
			int num = _apps.Count((AppInfo a) => a.State == "Failed");
			int num2 = _apps.Count(delegate(AppInfo a)
			{
				switch (a.State)
				{
				case "Waiting":
				case "Restarting":
				case "Stopping":
					return true;
				default:
					return false;
				}
			});
			_status.Text = $"共 {_apps.Count} 個程式\u3000運行中 {value}" + ((num2 > 0) ? $"\u3000等待中 {num2}" : "") + ((num > 0) ? $"\u3000失敗 {num}" : "");
			Ui.Fg(_status, (num > 0) ? Ui.Red : null);
			_conn.Text = $"● 已連線背景管理器（PID {_api.Info?.Pid}）";
			_conn.Foreground = Ui.Green;
			base.Title = ((num > 0) ? $"({num} 失敗) " : "") + "ProcessKeeper 程式守護管家";
		}
		catch (ApiException ex)
		{
			ShowOffline("與背景管理器的連線中斷：" + ex.Message + "\n正在嘗試重新連線…");
			throw;
		}
	}

	private string? CurrentGroup()
	{
		if (_group.SelectedIndex > 0)
		{
			return _group.SelectedItem as string;
		}
		return null;
	}

	private void RenderList()
	{
		string g = CurrentGroup();
		List<AppInfo> list = _apps.Where((AppInfo a) => g == null || a.Group == g).ToList();
		_empty.IsVisible = _apps.Count == 0;
		HashSet<Guid> ids = list.Select((AppInfo a) => a.Id).ToHashSet();
		foreach (Guid item in _rows.Keys.Where((Guid k) => !ids.Contains(k)).ToList())
		{
			_list.Items.Remove(_rows[item]);
			_rows.Remove(item);
		}
		for (int i = 0; i < list.Count; i++)
		{
			AppInfo appInfo = list[i];
			if (!_rows.TryGetValue(appInfo.Id, out AppRow value))
			{
				value = new AppRow(appInfo.Id);
				_rows[appInfo.Id] = value;
				_list.Items.Insert(Math.Min(i, _list.Items.Count), value);
			}
			else if (_list.Items.IndexOf(value) != i)
			{
				bool flag = _list.SelectedItems?.Contains(value) ?? false;
				_list.Items.Remove(value);
				_list.Items.Insert(i, value);
				if (flag)
				{
					_list.SelectedItems?.Add(value);
				}
			}
			value.Update(appInfo);
		}
		IList? selectedItems = _list.SelectedItems;
		if (selectedItems != null && selectedItems.Count == 0 && _list.Items.Count > 0 && !_outputId.HasValue)
		{
			_list.SelectedIndex = 0;
		}
		Guid? outputId = _outputId;
		if (outputId.HasValue)
		{
			Guid oid = outputId.GetValueOrDefault();
			AppInfo appInfo2 = _apps.FirstOrDefault((AppInfo x) => x.Id == oid);
			if ((object)appInfo2 != null)
			{
				_outputTitle.Text = appInfo2.Name + (appInfo2.Adopted ? "\u3000（接管的程式無法擷取輸出）" : "");
			}
		}
		UpdateButtons();
	}

	private List<AppInfo> Selected()
	{
		HashSet<Guid> sel = (from r in _list.SelectedItems?.OfType<AppRow>()
			select r.Id).ToHashSet() ?? new HashSet<Guid>();
		return _apps.Where((AppInfo a) => sel.Contains(a.Id)).ToList();
	}

	private void UpdateButtons()
	{
		List<AppInfo> list = Selected();
		_btnEdit.IsEnabled = list.Count == 1;
		_btnDelete.IsEnabled = list.Count > 0;
		_btnStart.IsEnabled = list.Any((AppInfo a) => !a.IsActive);
		_btnStop.IsEnabled = list.Any((AppInfo a) => a.State != "Stopped");
		_btnRestart.IsEnabled = list.Count > 0;
	}

	private async void OnSelectionChanged()
	{
		UpdateButtons();
		AppInfo appInfo = Selected().FirstOrDefault();
		if (appInfo?.Id == _outputId)
		{
			return;
		}
		_outputId = appInfo?.Id;
		_outputSeq = 0L;
		_outputLines.Clear();
		_output.Text = "";
		_outputTitle.Text = ((appInfo == null) ? "（請在上方選擇一個程式）" : (appInfo.Name + (appInfo.Adopted ? "\u3000（接管的程式無法擷取輸出）" : "")));
		try
		{
			await PollOutput();
		}
		catch (ApiException)
		{
		}
	}

	private async Task PollOutput()
	{
		Guid? outputId = _outputId;
		if (!outputId.HasValue)
		{
			return;
		}
		Guid id = outputId.GetValueOrDefault();
		if (_pause.IsChecked.GetValueOrDefault())
		{
			return;
		}
		OutputResponse outputResponse = await _api.Get<OutputResponse>($"/api/apps/{id}/output?after={_outputSeq}&max=2000");
		Guid value = id;
		outputId = _outputId;
		if (value != outputId || outputResponse.Lines.Count == 0)
		{
			return;
		}
		// 兩個輪詢同時進行時可能拿到同一批資料，只加入比目前更新的行
		long seen = _outputSeq;
		_outputSeq = Math.Max(_outputSeq, outputResponse.Last);
		foreach (OutputLine line in outputResponse.Lines)
		{
			if (line.Seq <= seen)
			{
				continue;
			}
			_outputLines.Add(line.T + " " + (line.Err ? "! " : "") + line.Text);
		}
		if (_outputLines.Count > 3000)
		{
			_outputLines.RemoveRange(0, _outputLines.Count - 3000);
		}
		_output.Text = string.Join("\n", _outputLines);
		_output.CaretIndex = _output.Text.Length;
	}

	private async Task PollEvents()
	{
		List<EventInfo> list = await _api.Get<List<EventInfo>>($"/api/events?after={_eventSeq}");
		if (list.Count == 0)
		{
			return;
		}
		_eventSeq = list[list.Count - 1].Seq;
		foreach (EventInfo item in list)
		{
			string level = item.Level;
			string text = ((level == "Warn") ? "警告" : ((!(level == "Error")) ? "資訊" : "錯誤"));
			string value = text;
			SelectableTextBlock selectableTextBlock = new SelectableTextBlock
			{
				Text = $"{item.Time}\u3000{value}\u3000{((item.App.Length > 0) ? ("[" + item.App + "] ") : "")}{item.Message}",
				TextWrapping = TextWrapping.Wrap,
				FontSize = 13.0
			};
			if (item.Level == "Warn")
			{
				selectableTextBlock.Foreground = Ui.Orange;
			}
			else if (item.Level == "Error")
			{
				selectableTextBlock.Foreground = Ui.Red;
			}
			_events.Items.Add(selectableTextBlock);
			if (item.Notify && !_firstEvents)
			{
				Ui.Notify("ProcessKeeper：" + ((item.App.Length > 0) ? item.App : "通知"), item.Message, item.Level == "Error");
			}
		}
		while (_events.Items.Count > 1000)
		{
			_events.Items.RemoveAt(0);
		}
		ListBox events = _events;
		ItemCollection items = _events.Items;
		events.ScrollIntoView(items[items.Count - 1]);
		_firstEvents = false;
	}

	private async Task Try(Func<Task> act)
	{
		try
		{
			await act();
		}
		catch (ApiException ex)
		{
			await Ui.Info(this, "操作失敗：" + ex.Message);
		}
	}

	private async Task ForSelected(string action)
	{
		string action2 = action;
		foreach (AppInfo a in Selected())
		{
			await Try(() => _api.Post($"/api/apps/{a.Id}/{action2}"));
		}
		await SafeRefresh();
	}

	private async Task All(string action)
	{
		string action2 = action;
		string g = CurrentGroup();
		Dictionary<string, string> dictionary = new Dictionary<string, string>
		{
			["start"] = "啟動",
			["stop"] = "停止",
			["restart"] = "重新啟動"
		};
		bool flag = action2 != "start";
		bool flag2 = flag;
		if (flag2)
		{
			flag2 = !(await Ui.Confirm(this, "確定要" + dictionary[action2] + ((g == null) ? "所有" : ("「" + g + "」分組的")) + "程式嗎？"));
		}
		if (!flag2)
		{
			await Try(() => _api.Post("/api/all/" + action2 + ((g != null) ? ("?group=" + Uri.EscapeDataString(g)) : "")));
			await SafeRefresh();
		}
	}

	private async Task Move(int delta)
	{
		AppInfo a = Selected().FirstOrDefault();
		if ((object)a != null)
		{
			await Try(() => _api.Post($"/api/apps/{a.Id}/move?delta={delta}"));
		}
		await SafeRefresh();
	}

	private async Task SafeRefresh()
	{
		try
		{
			await Refresh();
		}
		catch (ApiException)
		{
		}
	}

	private async Task AddNew()
	{
		if (!_api.Connected)
		{
			return;
		}
		AppConfig cfg = new AppConfig
		{
			Group = (CurrentGroup() ?? "")
		};
		EditWindow dlg = new EditWindow(_api, cfg, _groups, isNew: true);
		AppConfig result = await dlg.ShowDialog<AppConfig>(this);
		if (result == null)
		{
			return;
		}
		await Try(async delegate
		{
			JsonNode node = await _api.Post("/api/apps" + (dlg.StartAfterSave ? "?start=true" : ""), result);
			await Refresh();
			Guid? guid = node?["id"]?.GetValue<Guid>();
			if (guid.HasValue)
			{
				Guid valueOrDefault = guid.GetValueOrDefault();
				if (_rows.TryGetValue(valueOrDefault, out AppRow value))
				{
					_list.SelectedItems?.Clear();
					_list.SelectedItem = value;
				}
			}
		});
	}

	private async Task EditSelected()
	{
		AppInfo a = Selected().FirstOrDefault();
		if (a == null)
		{
			return;
		}
		AppConfig cfg;
		try
		{
			cfg = await _api.Get<AppConfig>($"/api/apps/{a.Id}");
		}
		catch (ApiException ex)
		{
			await Ui.Info(this, ex.Message);
			return;
		}
		AppConfig result = await new EditWindow(_api, cfg, _groups, isNew: false).ShowDialog<AppConfig>(this);
		if (result == null)
		{
			return;
		}
		await Try(async delegate
		{
			bool flag = (await _api.Send(HttpMethod.Put, $"/api/apps/{a.Id}", result))?["state"]?.GetValue<string>() == "Running";
			bool flag2 = flag;
			if (flag2)
			{
				flag2 = await Ui.Confirm(this, "程式正在運行中。要立即重新啟動以套用新設定嗎？\n（選「取消」則下次啟動時才生效）", "立即重啟");
			}
			if (flag2)
			{
				await _api.Post($"/api/apps/{a.Id}/restart");
			}
		});
		await SafeRefresh();
	}

	private async Task DeleteSelected()
	{
		List<AppInfo> sel = Selected();
		if (sel.Count == 0)
		{
			return;
		}
		string text = string.Join("、", from a in sel.Take(5)
			select a.Name) + ((sel.Count > 5) ? $" 等 {sel.Count} 個" : "");
		if (!(await Ui.Confirm(this, "確定要刪除「" + text + "」嗎？" + (sel.Any((AppInfo a) => a.IsActive) ? "\n\n正在運行的程式會先被停止。" : ""), "刪除", danger: true)))
		{
			return;
		}
		foreach (AppInfo a2 in sel)
		{
			await Try(() => _api.Send(HttpMethod.Delete, $"/api/apps/{a2.Id}"));
		}
		await SafeRefresh();
	}

	private async Task OpenSettings()
	{
		if (_api.Connected)
		{
			await new SettingsWindow(_api, _dataDir).ShowDialog(this);
			_api.Disconnect();
			await Tick();
		}
	}

	private async void OnKey(object? sender, KeyEventArgs e)
	{
		if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.N)
		{
			e.Handled = true;
			await AddNew();
		}
		else if (e.Key == Key.F5)
		{
			e.Handled = true;
			await Tick();
		}
	}
}
