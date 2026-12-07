using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using ProcessKeeper.Core;

namespace ProcessKeeper.App;

internal sealed class MainForm : Form
{
	private readonly Supervisor _sup;

	private readonly WebUiHost _web;

	private readonly bool _launchedAtBoot;

	private readonly List<Guid> _resumeIds;

	private readonly EventWaitHandle _showEvent;

	private readonly EventWaitHandle _quitEvent;

	private RegisteredWaitHandle? _quitWait;

	private readonly SmoothListView _list = new SmoothListView();

	private readonly ToolStripComboBox _groupFilter = new ToolStripComboBox
	{
		DropDownStyle = ComboBoxStyle.DropDownList,
		Width = 140,
		Font = Ui.BaseFont
	};

	private readonly TextBox _output = new TextBox();

	private readonly SmoothListView _events = new SmoothListView();

	private readonly ToolStripLabel _outputTitle = new ToolStripLabel
	{
		Text = "（請在上方選擇一個程式）"
	};

	private readonly ToolStripButton _pauseOutput = new ToolStripButton("暫停捲動")
	{
		CheckOnClick = true
	};

	private readonly ToolStripStatusLabel _statusLeft = new ToolStripStatusLabel
	{
		Spring = true,
		TextAlign = ContentAlignment.MiddleLeft
	};

	private readonly ToolStripStatusLabel _statusAdmin = new ToolStripStatusLabel();

	private readonly NotifyIcon _tray = new NotifyIcon();

	private readonly ContextMenuStrip _listMenu = new ContextMenuStrip();

	private readonly ContextMenuStrip _trayMenu = new ContextMenuStrip();

	private readonly System.Windows.Forms.Timer _listTimer = new System.Windows.Forms.Timer
	{
		Interval = 1000
	};

	private readonly System.Windows.Forms.Timer _logTimer = new System.Windows.Forms.Timer
	{
		Interval = 300
	};

	private ToolStripButton _btnStart;

	private ToolStripButton _btnStop;

	private ToolStripButton _btnRestart;

	private ToolStripButton _btnEdit;

	private ToolStripButton _btnDelete;

	private Guid? _outputRunnerId;

	private long _outputSeq;

	private long _eventSeq;

	private Color _trayColor = Color.Empty;

	private bool _initialized;

	private bool _startHidden;

	private bool _exiting;

	private bool _trayHintShown;

	private RegisteredWaitHandle? _showWait;

	private const int ColName = 0;

	private const int ColState = 1;

	private const int ColPid = 2;

	private const int ColCpu = 3;

	private const int ColMem = 4;

	private const int ColUptime = 5;

	private const int ColRestarts = 6;

	private const int ColHealth = 7;

	private const int ColAutoStart = 8;

	private const int ColAutoRestart = 9;

	private const int ColGroup = 10;

	private const int ColMessage = 11;

	private const int ColPath = 12;

	private bool _shutdownDone;

	public MainForm(Supervisor sup, bool launchedAtBoot, List<Guid> resumeIds, EventWaitHandle showEvent, EventWaitHandle quitEvent)
	{
		_sup = sup;
		_launchedAtBoot = launchedAtBoot;
		_resumeIds = resumeIds;
		_showEvent = showEvent;
		_quitEvent = quitEvent;
		_web = new WebUiHost(sup, new WindowsWebPlatform(sup, delegate
		{
			try
			{
				BeginInvoke(QuitSilently);
			}
			catch
			{
			}
		}));
		base.AutoScaleDimensions = new SizeF(96f, 96f);
		base.AutoScaleMode = AutoScaleMode.Dpi;
		Font = Ui.BaseFont;
		Text = "ProcessKeeper 程式守護管家" + (LaunchResolver.ManagerIsElevated ? "（系統管理員）" : "");
		base.Size = new Size(1180, 720);
		MinimumSize = new Size(760, 480);
		base.StartPosition = FormStartPosition.CenterScreen;
		base.KeyPreview = true;
		try
		{
			base.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath) ?? IconFactory.Get(Ui.Green);
		}
		catch
		{
			base.Icon = IconFactory.Get(Ui.Green);
		}
		BuildLayout();
		BuildTray();
		BuildListMenu();
		_listTimer.Tick += delegate
		{
			RefreshList();
			UpdateStatus();
		};
		_logTimer.Tick += delegate
		{
			PumpOutput();
			PumpEvents();
		};
		base.KeyDown += OnFormKeyDown;
	}

	private void BuildLayout()
	{
		ToolStrip tool = new ToolStrip
		{
			GripStyle = ToolStripGripStyle.Hidden,
			Padding = new Padding(6, 3, 6, 3),
			Font = Ui.BaseFont,
			ImageScalingSize = new Size(LogicalToDeviceUnits(18), LogicalToDeviceUnits(18))
		};
		B("新增", "add", "新增一個程式或腳本（Ctrl+N）。也可以直接把檔案拖曳進清單。", delegate
		{
			AddNew();
		});
		_btnEdit = B("編輯", "edit", "編輯選取的程式（Enter / 雙擊）", delegate
		{
			EditSelected();
		});
		_btnDelete = B("刪除", "delete", "刪除選取的程式（Delete）", delegate
		{
			DeleteSelected();
		});
		tool.Items.Add(new ToolStripSeparator());
		_btnStart = B("啟動", "start", "啟動選取的程式（可多選）", delegate
		{
			ForSelected(delegate(AppRunner r)
			{
				r.Start();
			});
		});
		_btnStop = B("停止", "stop", "停止選取的程式（可多選）", delegate
		{
			ForSelected(delegate(AppRunner r)
			{
				r.Stop();
			});
		});
		_btnRestart = B("重啟", "restart", "重新啟動選取的程式（可多選）", delegate
		{
			ForSelected(delegate(AppRunner r)
			{
				r.Restart();
			});
		});
		tool.Items.Add(new ToolStripSeparator());
		B("全部啟動", "startall", "啟動目前分組中所有勾選「包含在全部啟動」的程式（依各自的啟動延遲）", delegate
		{
			_sup.StartAll(CurrentGroup());
		});
		B("全部停止", "stopall", "停止目前分組中的所有程式", delegate
		{
			if (Ui.Confirm("確定要停止" + ((CurrentGroup() == null) ? "所有" : ("「" + CurrentGroup() + "」分組的")) + "程式嗎？"))
			{
				_sup.StopAll(CurrentGroup());
			}
		});
		B("全部重啟", "restartall", "重新啟動目前分組中的所有程式", delegate
		{
			if (Ui.Confirm("確定要重新啟動" + ((CurrentGroup() == null) ? "所有" : ("「" + CurrentGroup() + "」分組的")) + "程式嗎？"))
			{
				_sup.RestartAll(CurrentGroup());
			}
		});
		tool.Items.Add(new ToolStripSeparator());
		B("網頁", "web", "用瀏覽器開啟網頁管理介面（手機也能用，需在設定中開放區網連線）", delegate
		{
			OpenWebUi();
		});
		B("設定", "settings", "開機啟動、網頁介面、系統匣、匯入匯出…", delegate
		{
			OpenSettings();
		});
		ToolStripButton toolStripButton = new ToolStripButton("說明", IconFactory.Glyph("help"))
		{
			Alignment = ToolStripItemAlignment.Right
		};
		toolStripButton.Click += delegate
		{
			ShowHelp();
		};
		tool.Items.Add(toolStripButton);
		_groupFilter.Alignment = ToolStripItemAlignment.Right;
		tool.Items.Add(_groupFilter);
		tool.Items.Add(new ToolStripLabel("分組：")
		{
			Alignment = ToolStripItemAlignment.Right
		});
		_groupFilter.SelectedIndexChanged += delegate
		{
			RefreshList(force: true);
		};
		_list.Dock = DockStyle.Fill;
		_list.View = View.Details;
		_list.FullRowSelect = true;
		_list.HideSelection = false;
		_list.MultiSelect = true;
		_list.AllowDrop = true;
		_list.BorderStyle = BorderStyle.None;
		_list.ContextMenuStrip = _listMenu;
		(string, int, HorizontalAlignment)[] array = new(string, int, HorizontalAlignment)[13]
		{
			("名稱", 170, HorizontalAlignment.Left),
			("狀態", 120, HorizontalAlignment.Left),
			("PID", 64, HorizontalAlignment.Right),
			("CPU", 60, HorizontalAlignment.Right),
			("記憶體", 84, HorizontalAlignment.Right),
			("運行時間", 90, HorizontalAlignment.Right),
			("重啟", 48, HorizontalAlignment.Right),
			("健康", 80, HorizontalAlignment.Left),
			("自動啟動", 66, HorizontalAlignment.Center),
			("自動重啟", 66, HorizontalAlignment.Center),
			("分組", 80, HorizontalAlignment.Left),
			("訊息", 240, HorizontalAlignment.Left),
			("路徑", 320, HorizontalAlignment.Left)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (text2, value, textAlign) = array[i];
			_list.Columns.Add(text2, LogicalToDeviceUnits(value), textAlign);
		}
		_list.SelectedIndexChanged += delegate
		{
			OnSelectionChanged();
		};
		_list.DoubleClick += delegate
		{
			EditSelected();
		};
		_list.KeyDown += delegate(object? _, KeyEventArgs e)
		{
			if (e.KeyCode == Keys.Delete)
			{
				DeleteSelected();
				e.Handled = true;
			}
			else if (e.KeyCode == Keys.Return)
			{
				EditSelected();
				e.Handled = true;
			}
			else if (e.Control && e.KeyCode == Keys.A)
			{
				foreach (ListViewItem item in _list.Items)
				{
					item.Selected = true;
				}
				e.Handled = true;
			}
		};
		_list.DragEnter += delegate(object? _, DragEventArgs e)
		{
			IDataObject? data = e.Data;
			e.Effect = ((data != null && data.GetDataPresent(DataFormats.FileDrop)) ? DragDropEffects.Copy : DragDropEffects.None);
		};
		_list.DragDrop += delegate(object? _, DragEventArgs e)
		{
			if (e.Data?.GetData(DataFormats.FileDrop) is string[] files)
			{
				AddFiles(files);
			}
		};
		ToolStrip toolStrip = new ToolStrip
		{
			GripStyle = ToolStripGripStyle.Hidden,
			Dock = DockStyle.Top,
			Font = Ui.BaseFont
		};
		_outputTitle.Font = new Font(Ui.BaseFont, FontStyle.Bold);
		toolStrip.Items.Add(_outputTitle);
		ToolStripButton toolStripButton2 = new ToolStripButton("開啟記錄檔")
		{
			Alignment = ToolStripItemAlignment.Right
		};
		toolStripButton2.Click += delegate
		{
			AppRunner appRunner = SelectedRunner();
			if (appRunner != null && File.Exists(appRunner.LogFilePath))
			{
				Ui.OpenFile(appRunner.LogFilePath);
			}
			else
			{
				Ui.Info("今天還沒有記錄檔。");
			}
		};
		ToolStripButton toolStripButton3 = new ToolStripButton("記錄資料夾")
		{
			Alignment = ToolStripItemAlignment.Right
		};
		toolStripButton3.Click += delegate
		{
			Ui.OpenInExplorer(_sup.Store.LogDir);
		};
		ToolStripButton toolStripButton4 = new ToolStripButton("清除畫面")
		{
			Alignment = ToolStripItemAlignment.Right
		};
		toolStripButton4.Click += delegate
		{
			_output.Clear();
		};
		_pauseOutput.Alignment = ToolStripItemAlignment.Right;
		_pauseOutput.CheckedChanged += delegate
		{
			if (!_pauseOutput.Checked)
			{
				PumpOutput();
			}
		};
		toolStrip.Items.AddRange(new ToolStripItem[4] { toolStripButton3, toolStripButton2, toolStripButton4, _pauseOutput });
		_output.Multiline = true;
		_output.ReadOnly = true;
		_output.ScrollBars = ScrollBars.Both;
		_output.WordWrap = false;
		_output.Dock = DockStyle.Fill;
		_output.Font = Ui.MonoFont;
		_output.BackColor = Color.FromArgb(30, 30, 30);
		_output.ForeColor = Color.FromArgb(220, 220, 220);
		_output.BorderStyle = BorderStyle.None;
		_output.MaxLength = 0;
		TabPage tabPage = new TabPage("程式輸出");
		tabPage.Controls.Add(_output);
		tabPage.Controls.Add(toolStrip);
		_events.Dock = DockStyle.Fill;
		_events.View = View.Details;
		_events.FullRowSelect = true;
		_events.BorderStyle = BorderStyle.None;
		_events.Columns.Add("時間", LogicalToDeviceUnits(140));
		_events.Columns.Add("程式", LogicalToDeviceUnits(150));
		_events.Columns.Add("類型", LogicalToDeviceUnits(56));
		_events.Columns.Add("內容", LogicalToDeviceUnits(700));
		TabPage tabPage2 = new TabPage("事件記錄（啟動 / 停止 / 崩潰 / 重啟）");
		tabPage2.Controls.Add(_events);
		TabControl tabControl = new TabControl
		{
			Dock = DockStyle.Fill
		};
		tabControl.TabPages.Add(tabPage);
		tabControl.TabPages.Add(tabPage2);
		SplitContainer split = new SplitContainer
		{
			Dock = DockStyle.Fill,
			Orientation = Orientation.Horizontal,
			SplitterWidth = 6
		};
		split.Panel1.Controls.Add(_list);
		split.Panel2.Controls.Add(tabControl);
		base.Load += delegate
		{
			try
			{
				split.SplitterDistance = (int)((double)split.Height * 0.52);
			}
			catch
			{
			}
		};
		StatusStrip statusStrip = new StatusStrip
		{
			Font = Ui.BaseFont
		};
		_statusAdmin.IsLink = !LaunchResolver.ManagerIsElevated;
		_statusAdmin.Text = (LaunchResolver.ManagerIsElevated ? "權限：系統管理員" : "權限：一般（點此以系統管理員身分重新開啟）");
		_statusAdmin.Click += delegate
		{
			if (!LaunchResolver.ManagerIsElevated)
			{
				RelaunchAsAdmin();
			}
		};
		statusStrip.Items.Add(_statusLeft);
		statusStrip.Items.Add(_statusAdmin);
		base.Controls.Add(split);
		base.Controls.Add(tool);
		base.Controls.Add(statusStrip);
		ToolStripButton B(string text, string glyph, string tip, EventHandler click)
		{
			ToolStripButton toolStripButton5 = new ToolStripButton(text, IconFactory.Glyph(glyph))
			{
				ToolTipText = tip,
				DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
				Padding = new Padding(3, 2, 3, 2),
				ImageScaling = ToolStripItemImageScaling.SizeToFit
			};
			toolStripButton5.Click += click;
			tool.Items.Add(toolStripButton5);
			return toolStripButton5;
		}
	}

	private void BuildTray()
	{
		_trayMenu.Font = Ui.BaseFont;
		_listMenu.Font = Ui.BaseFont;
		_tray.Icon = IconFactory.Get(Ui.Gray);
		_tray.Text = "ProcessKeeper";
		_tray.ContextMenuStrip = _trayMenu;
		_tray.DoubleClick += delegate
		{
			ShowMain();
		};
		_tray.BalloonTipClicked += delegate
		{
			ShowMain();
		};
		_trayMenu.Opening += delegate
		{
			BuildTrayMenu();
		};
		BuildTrayMenu();
	}

	private void BuildTrayMenu()
	{
		_trayMenu.Items.Clear();
		ToolStripMenuItem value = new ToolStripMenuItem("開啟主視窗", null, delegate
		{
			ShowMain();
		})
		{
			Font = new Font(Ui.BaseFont, FontStyle.Bold)
		};
		_trayMenu.Items.Add(value);
		_trayMenu.Items.Add("開啟網頁管理介面", IconFactory.Glyph("web"), delegate
		{
			OpenWebUi();
		});
		_trayMenu.Items.Add(new ToolStripSeparator());
		_trayMenu.Items.Add("全部啟動", IconFactory.Glyph("startall"), delegate
		{
			_sup.StartAll();
		});
		_trayMenu.Items.Add("全部停止", IconFactory.Glyph("stopall"), delegate
		{
			_sup.StopAll();
		});
		_trayMenu.Items.Add("全部重啟", IconFactory.Glyph("restartall"), delegate
		{
			_sup.RestartAll();
		});
		IReadOnlyList<AppRunner> runners = _sup.Runners;
		if (runners.Count > 0)
		{
			_trayMenu.Items.Add(new ToolStripSeparator());
			foreach (AppRunner item in runners.Take(30))
			{
				ToolStripMenuItem toolStripMenuItem = new ToolStripMenuItem(item.Config.Name + "\u3000" + Ui.StateText(item))
				{
					ForeColor = Ui.StateColor(item.State)
				};
				AppRunner rr = item;
				toolStripMenuItem.DropDownItems.Add("啟動", IconFactory.Glyph("start"), delegate
				{
					rr.Start();
				});
				toolStripMenuItem.DropDownItems.Add("停止", IconFactory.Glyph("stop"), delegate
				{
					rr.Stop();
				});
				toolStripMenuItem.DropDownItems.Add("重啟", IconFactory.Glyph("restart"), delegate
				{
					rr.Restart();
				});
				_trayMenu.Items.Add(toolStripMenuItem);
			}
		}
		_trayMenu.Items.Add(new ToolStripSeparator());
		_trayMenu.Items.Add("結束 ProcessKeeper", null, delegate
		{
			ExitApp();
		});
	}

	private void BuildListMenu()
	{
		ToolStripMenuItem start = new ToolStripMenuItem("啟動", IconFactory.Glyph("start"), delegate
		{
			ForSelected(delegate(AppRunner r)
			{
				r.Start();
			});
		});
		ToolStripMenuItem stop = new ToolStripMenuItem("停止", IconFactory.Glyph("stop"), delegate
		{
			ForSelected(delegate(AppRunner r)
			{
				r.Stop();
			});
		});
		ToolStripMenuItem restart = new ToolStripMenuItem("重啟", IconFactory.Glyph("restart"), delegate
		{
			ForSelected(delegate(AppRunner r)
			{
				r.Restart();
			});
		});
		ToolStripMenuItem edit = new ToolStripMenuItem("編輯…", IconFactory.Glyph("edit"), delegate
		{
			EditSelected();
		});
		ToolStripMenuItem dup = new ToolStripMenuItem("複製一份", null, delegate
		{
			DuplicateSelected();
		});
		ToolStripMenuItem del = new ToolStripMenuItem("刪除", IconFactory.Glyph("delete"), delegate
		{
			DeleteSelected();
		});
		ToolStripMenuItem up = new ToolStripMenuItem("上移", null, delegate
		{
			MoveSelected(-1);
		});
		ToolStripMenuItem down = new ToolStripMenuItem("下移", null, delegate
		{
			MoveSelected(1);
		});
		ToolStripMenuItem folder = new ToolStripMenuItem("開啟程式所在資料夾", null, delegate
		{
			AppRunner appRunner6 = SelectedRunner();
			if (appRunner6 != null)
			{
				Ui.OpenInExplorer(LaunchResolver.ExpandPath(appRunner6.Config.Path));
			}
		});
		ToolStripMenuItem log = new ToolStripMenuItem("開啟今天的記錄檔", null, delegate
		{
			AppRunner appRunner5 = SelectedRunner();
			if (appRunner5 != null && File.Exists(appRunner5.LogFilePath))
			{
				Ui.OpenFile(appRunner5.LogFilePath);
			}
			else
			{
				Ui.Info("今天還沒有記錄檔。");
			}
		});
		ToolStripMenuItem cmd = new ToolStripMenuItem("複製實際啟動命令", null, delegate
		{
			AppRunner appRunner4 = SelectedRunner();
			if (appRunner4 == null)
			{
				return;
			}
			try
			{
				Clipboard.SetText(LaunchResolver.Build(appRunner4.Config).Display);
			}
			catch (Exception ex)
			{
				Ui.Error(ex.Message);
			}
		});
		ToolStripMenuItem groupStart = new ToolStripMenuItem("啟動此分組全部程式", null, delegate
		{
			AppRunner appRunner3 = SelectedRunner();
			if (appRunner3 != null)
			{
				_sup.StartAll(appRunner3.Config.Group);
			}
		});
		ToolStripMenuItem groupStop = new ToolStripMenuItem("停止此分組全部程式", null, delegate
		{
			AppRunner appRunner2 = SelectedRunner();
			if (appRunner2 != null)
			{
				_sup.StopAll(appRunner2.Config.Group);
			}
		});
		ToolStripMenuItem toolStripMenuItem = new ToolStripMenuItem("新增程式…", IconFactory.Glyph("add"), delegate
		{
			AddNew();
		});
		_listMenu.Items.AddRange(new ToolStripItem[19]
		{
			start,
			stop,
			restart,
			new ToolStripSeparator(),
			edit,
			dup,
			del,
			new ToolStripSeparator(),
			up,
			down,
			new ToolStripSeparator(),
			folder,
			log,
			cmd,
			new ToolStripSeparator(),
			groupStart,
			groupStop,
			new ToolStripSeparator(),
			toolStripMenuItem
		});
		_listMenu.Opening += delegate
		{
			AppRunner appRunner = SelectedRunner();
			bool flag = appRunner != null;
			ToolStripMenuItem[] array = new ToolStripMenuItem[11]
			{
				start, stop, restart, edit, dup, del, up, down, folder, log,
				cmd
			};
			for (int i = 0; i < array.Length; i++)
			{
				array[i].Enabled = flag;
			}
			bool flag2 = flag && !string.IsNullOrEmpty(appRunner.Config.Group);
			ToolStripMenuItem toolStripMenuItem2 = groupStart;
			bool enabled = (groupStop.Enabled = flag2);
			toolStripMenuItem2.Enabled = enabled;
		};
	}

	protected override void SetVisibleCore(bool value)
	{
		if (!_initialized)
		{
			_initialized = true;
			_startHidden = _launchedAtBoot && _sup.Settings.StartMinimizedOnBoot;
			InitRuntime();
			if (_startHidden)
			{
				if (!base.IsHandleCreated)
				{
					CreateHandle();
				}
				value = false;
			}
		}
		base.SetVisibleCore(value);
	}

	private void InitRuntime()
	{
		if (!base.IsHandleCreated)
		{
			CreateHandle();
		}
		_tray.Visible = true;
		_sup.Begin();
		foreach (Guid resumeId in _resumeIds)
		{
			_sup.Find(resumeId)?.Start(0, "重新開啟後恢復");
		}
		_sup.RunAutoStart();
		_ = _web.ApplyAsync();
		RefreshGroups();
		RefreshList(force: true);
		UpdateStatus();
		_listTimer.Start();
		_logTimer.Start();
		_showWait = ThreadPool.RegisterWaitForSingleObject(_showEvent, delegate
		{
			try
			{
				BeginInvoke(ShowMain);
			}
			catch
			{
			}
		}, null, -1, executeOnlyOnce: false);
		_quitWait = ThreadPool.RegisterWaitForSingleObject(_quitEvent, delegate
		{
			try
			{
				BeginInvoke(QuitSilently);
			}
			catch
			{
			}
		}, null, -1, executeOnlyOnce: true);
		if (_sup.Runners.Count == 0)
		{
			_outputTitle.Text = "還沒有任何程式：按「新增」或把 .exe / .bat / .py 拖曳到上方清單";
		}
	}

	public void ShowMain()
	{
		if (!_exiting)
		{
			Show();
			if (base.WindowState == FormWindowState.Minimized)
			{
				base.WindowState = FormWindowState.Normal;
			}
			Activate();
			BringToFront();
		}
	}

	private string? CurrentGroup()
	{
		if (_groupFilter.SelectedIndex > 0)
		{
			return _groupFilter.SelectedItem as string;
		}
		return null;
	}

	private void RefreshGroups()
	{
		string text = CurrentGroup();
		IReadOnlyList<string> groups = _sup.Groups;
		List<object> list = new List<object> { "（全部）" };
		list.AddRange(groups);
		if (_groupFilter.Items.Count != list.Count || !list.Select((object x, int i) => object.Equals(_groupFilter.Items[i], x)).All((bool b) => b))
		{
			_groupFilter.Items.Clear();
			_groupFilter.Items.AddRange(list.ToArray());
		}
		int val = ((text != null) ? _groupFilter.Items.IndexOf(text) : 0);
		_groupFilter.SelectedIndex = Math.Max(0, val);
	}

	private List<AppRunner> VisibleRunners()
	{
		string g = CurrentGroup();
		return _sup.Runners.Where((AppRunner r) => g == null || r.Config.Group == g).ToList();
	}

	private void RefreshList(bool force = false)
	{
		if (!base.Visible && !force)
		{
			return;
		}
		List<AppRunner> list = VisibleRunners();
		bool flag = force || _list.Items.Count != list.Count;
		if (!flag)
		{
			for (int i = 0; i < list.Count; i++)
			{
				if (!(_list.Items[i].Tag is Guid guid) || !(guid == list[i].Config.Id))
				{
					flag = true;
					break;
				}
			}
		}
		if (flag)
		{
			HashSet<Guid> hashSet = SelectedIds().ToHashSet();
			_list.BeginUpdate();
			_list.Items.Clear();
			foreach (AppRunner item in list)
			{
				ListViewItem listViewItem = new ListViewItem(item.Config.Name)
				{
					Tag = item.Config.Id,
					UseItemStyleForSubItems = false
				};
				for (int j = 1; j < _list.Columns.Count; j++)
				{
					listViewItem.SubItems.Add("");
				}
				listViewItem.Selected = hashSet.Contains(item.Config.Id);
				_list.Items.Add(listViewItem);
			}
			_list.EndUpdate();
		}
		for (int k = 0; k < list.Count; k++)
		{
			UpdateItem(_list.Items[k], list[k]);
		}
		UpdateButtons();
	}

	private static void Set(ListViewItem it, int col, string text, Color? color = null)
	{
		ListViewItem.ListViewSubItem listViewSubItem = it.SubItems[col];
		if (listViewSubItem.Text != text)
		{
			listViewSubItem.Text = text;
		}
		if (color.HasValue)
		{
			Color valueOrDefault = color.GetValueOrDefault();
			if (listViewSubItem.ForeColor != valueOrDefault)
			{
				listViewSubItem.ForeColor = valueOrDefault;
			}
		}
	}

	private void UpdateItem(ListViewItem it, AppRunner r)
	{
		AppConfig config = r.Config;
		bool flag = r.State == RunState.Running;
		Set(it, 0, config.Name, config.Enabled ? SystemColors.WindowText : Ui.Gray);
		Set(it, 1, Ui.StateText(r), Ui.StateColor(r.State));
		Set(it, 2, r.Pid?.ToString() ?? "");
		Set(it, 3, flag ? $"{r.CpuPercent:0.0}%" : "");
		Set(it, 4, flag ? Ui.FormatBytes(r.MemoryBytes) : "");
		Set(it, 5, flag ? Ui.FormatUptime(r.StartedAt) : "");
		Set(it, 6, (r.RestartCount > 0) ? r.RestartCount.ToString() : "", (r.RestartCount > 0) ? new Color?(Ui.Orange) : null);
		string text = ((config.HealthCheck == HealthCheckType.None) ? "" : ((!flag) ? "—" : ((r.HealthStatus == "") ? "檢查中…" : r.HealthStatus)));
		Set(it, 7, text, r.HealthStatus.StartsWith("失敗") ? Ui.Red : Ui.Green);
		Set(it, 8, config.AutoStart ? "是" : "", Ui.Green);
		Set(it, 9, config.AutoRestart ? "是" : "", Ui.Green);
		Set(it, 10, config.Group);
		string text2 = r.LastMessage;
		if (flag && r.ProcessCount > 1)
		{
			text2 += $"（共 {r.ProcessCount} 個行程）";
		}
		Set(it, 11, text2, (r.State == RunState.Failed) ? Ui.Red : SystemColors.WindowText);
		Set(it, 12, string.IsNullOrEmpty(config.Arguments) ? config.Path : (config.Path + "  " + config.Arguments), Ui.Gray);
	}

	private void UpdateStatus()
	{
		IReadOnlyList<AppRunner> runners = _sup.Runners;
		int num = runners.Count((AppRunner r) => r.State == RunState.Running);
		int num2 = runners.Count((AppRunner r) => r.State == RunState.Failed);
		int num3 = runners.Count(delegate(AppRunner r)
		{
			RunState state = r.State;
			return (state == RunState.Waiting || state == RunState.Restarting) ? true : false;
		});
		string text = $"共 {runners.Count} 個程式\u3000運行中 {num}";
		if (num3 > 0)
		{
			text += $"\u3000等待中 {num3}";
		}
		if (num2 > 0)
		{
			text += $"\u3000失敗 {num2}";
		}
		_statusLeft.Text = text;
		_statusLeft.ForeColor = ((num2 > 0) ? Ui.Red : SystemColors.ControlText);
		Color color = ((num2 > 0) ? Ui.Red : ((num > 0) ? Ui.Green : Ui.Gray));
		if (color != _trayColor)
		{
			_trayColor = color;
			_tray.Icon = IconFactory.Get(color);
		}
		string text2 = $"ProcessKeeper\n運行中 {num} / {runners.Count}" + ((num2 > 0) ? $"，失敗 {num2}" : "");
		_tray.Text = ((text2.Length > 120) ? text2.Substring(0, 120) : text2);
	}

	private void UpdateButtons()
	{
		List<AppRunner> list = SelectedRunners();
		bool enabled = list.Count > 0;
		_btnEdit.Enabled = list.Count == 1;
		_btnDelete.Enabled = enabled;
		_btnStart.Enabled = list.Any((AppRunner r) => !r.IsActive);
		_btnStop.Enabled = list.Any((AppRunner r) => r.State != RunState.Stopped);
		_btnRestart.Enabled = enabled;
	}

	private void OnSelectionChanged()
	{
		UpdateButtons();
		AppRunner appRunner = SelectedRunner();
		if (appRunner?.Config.Id == _outputRunnerId)
		{
			return;
		}
		_outputRunnerId = appRunner?.Config.Id;
		_output.Clear();
		_outputSeq = 0L;
		if (appRunner == null)
		{
			_outputTitle.Text = "（請在上方選擇一個程式）";
			return;
		}
		_outputTitle.Text = appRunner.Config.Name;
		if (appRunner.Config.WindowMode == WindowMode.Visible || (appRunner.Config.RunAsAdmin && !LaunchResolver.ManagerIsElevated))
		{
			_outputTitle.Text += "\u3000（此程式顯示自己的視窗，輸出不會擷取；這裡只顯示管理器訊息）";
		}
		else if (appRunner.IsAdopted)
		{
			_outputTitle.Text += "\u3000（接管的程式無法擷取輸出）";
		}
		PumpOutput(initial: true);
	}

	private void PumpOutput(bool initial = false)
	{
		Guid? outputRunnerId = _outputRunnerId;
		if (!outputRunnerId.HasValue)
		{
			return;
		}
		Guid valueOrDefault = outputRunnerId.GetValueOrDefault();
		if ((_pauseOutput.Checked && !initial) || (!base.Visible && !initial))
		{
			return;
		}
		AppRunner appRunner = _sup.Find(valueOrDefault);
		if (appRunner == null)
		{
			return;
		}
		List<LogLine> since = appRunner.Output.GetSince(_outputSeq, 1500);
		if (since.Count == 0)
		{
			return;
		}
		_outputSeq = since[since.Count - 1].Seq;
		StringBuilder stringBuilder = new StringBuilder();
		foreach (LogLine item in since)
		{
			stringBuilder.Append(item.Time.ToString("HH:mm:ss "));
			if (item.IsError)
			{
				stringBuilder.Append("! ");
			}
			stringBuilder.Append(item.Text).Append("\r\n");
		}
		if (_output.TextLength > 1500000)
		{
			string text = _output.Text;
			int length = text.Length;
			int num = length - 500000;
			string text2 = text.Substring(num, length - num);
			_output.Text = text2;
		}
		_output.AppendText(stringBuilder.ToString());
	}

	private void PumpEvents()
	{
		List<ManagerEvent> eventsSince = _sup.GetEventsSince(_eventSeq);
		if (eventsSince.Count == 0)
		{
			return;
		}
		_eventSeq = eventsSince[eventsSince.Count - 1].Seq;
		_events.BeginUpdate();
		foreach (ManagerEvent item in eventsSince)
		{
			ListViewItem listViewItem = new ListViewItem(item.Time.ToString("MM-dd HH:mm:ss"));
			listViewItem.SubItems.Add(item.AppName);
			ListViewItem.ListViewSubItemCollection subItems = listViewItem.SubItems;
			subItems.Add(item.Level switch
			{
				EventLevel.Warn => "警告", 
				EventLevel.Error => "錯誤", 
				_ => "資訊", 
			});
			listViewItem.SubItems.Add(item.Message);
			ListViewItem listViewItem2 = listViewItem;
			listViewItem2.ForeColor = item.Level switch
			{
				EventLevel.Warn => Ui.Orange, 
				EventLevel.Error => Ui.Red, 
				_ => SystemColors.WindowText, 
			};
			_events.Items.Add(listViewItem);
		}
		while (_events.Items.Count > 1000)
		{
			_events.Items.RemoveAt(0);
		}
		_events.EndUpdate();
		if (_events.Items.Count > 0)
		{
			_events.EnsureVisible(_events.Items.Count - 1);
		}
		List<ManagerEvent> list = eventsSince.Where((ManagerEvent e) => e.Notify).ToList();
		if (list.Count > 0 && _sup.Settings.ShowNotifications)
		{
			ManagerEvent managerEvent = list[list.Count - 1];
			string tipTitle = ((list.Count == 1) ? ("ProcessKeeper：" + managerEvent.AppName) : $"ProcessKeeper：{list.Count} 則通知");
			string text = ((list.Count == 1) ? managerEvent.Message : string.Join("\n", from n in list.TakeLast(3)
				select n.AppName + "：" + n.Message));
			_tray.ShowBalloonTip(5000, tipTitle, (text.Length > 250) ? text.Substring(0, 250) : text, (managerEvent.Level == EventLevel.Error) ? ToolTipIcon.Error : ToolTipIcon.Warning);
		}
	}

	private IEnumerable<Guid> SelectedIds()
	{
		foreach (ListViewItem selectedItem in _list.SelectedItems)
		{
			object tag = selectedItem.Tag;
			if (tag is Guid)
			{
				yield return (Guid)tag;
			}
		}
	}

	private List<AppRunner> SelectedRunners()
	{
		return (from r in SelectedIds().Select(_sup.Find)
			where r != null
			select r).ToList();
	}

	private AppRunner? SelectedRunner()
	{
		return SelectedRunners().FirstOrDefault();
	}

	private void ForSelected(Action<AppRunner> action)
	{
		foreach (AppRunner item in SelectedRunners())
		{
			action(item);
		}
		RefreshList();
	}

	private void AddNew(string? path = null)
	{
		AppConfig appConfig = new AppConfig();
		if (path != null)
		{
			appConfig.Path = path;
			appConfig.Name = Path.GetFileNameWithoutExtension(path);
		}
		string text = CurrentGroup();
		if (text != null)
		{
			appConfig.Group = text;
		}
		using AppEditForm appEditForm = new AppEditForm(appConfig, _sup.Groups, isNew: true);
		if (appEditForm.ShowDialog(this) == DialogResult.OK)
		{
			AppRunner appRunner = _sup.AddApp(appEditForm.Result);
			AfterListChanged(appRunner.Config.Id);
			if (Ui.Confirm("已新增「" + appRunner.Config.Name + "」。要現在啟動它嗎？"))
			{
				appRunner.Start();
			}
		}
	}

	private void AddFiles(string[] files)
	{
		if (files.Length == 1)
		{
			AddNew(files[0]);
			return;
		}
		Guid? select = null;
		foreach (string item in files.Where(File.Exists))
		{
			select = _sup.AddApp(new AppConfig
			{
				Path = item,
				Name = Path.GetFileNameWithoutExtension(item),
				Group = (CurrentGroup() ?? "")
			}).Config.Id;
		}
		AfterListChanged(select);
	}

	private void EditSelected()
	{
		AppRunner appRunner = SelectedRunner();
		if (appRunner == null)
		{
			return;
		}
		using AppEditForm appEditForm = new AppEditForm(appRunner.Config, _sup.Groups, isNew: false);
		if (appEditForm.ShowDialog(this) == DialogResult.OK)
		{
			_sup.UpdateApp(appEditForm.Result);
			AfterListChanged(appRunner.Config.Id);
			if (appRunner.State == RunState.Running && Ui.Confirm("程式正在運行中。要立即重新啟動以套用新設定嗎？\n（選「否」則下次啟動時才會生效）"))
			{
				appRunner.Restart();
			}
		}
	}

	private void DuplicateSelected()
	{
		AppRunner appRunner = SelectedRunner();
		if (appRunner != null)
		{
			AppConfig appConfig = appRunner.Config.Clone(newId: true);
			appConfig.Name += "（複製）";
			AfterListChanged(_sup.AddApp(appConfig).Config.Id);
		}
	}

	private void DeleteSelected()
	{
		List<AppRunner> list = SelectedRunners();
		if (list.Count == 0)
		{
			return;
		}
		string text = string.Join("、", from r in list.Take(5)
			select r.Config.Name) + ((list.Count > 5) ? $" 等 {list.Count} 個" : "");
		bool flag = list.Any((AppRunner r) => r.IsActive);
		if (!Ui.Confirm("確定要刪除「" + text + "」嗎？" + (flag ? "\n\n正在運行的程式會先被停止。" : "")))
		{
			return;
		}
		foreach (AppRunner item in list)
		{
			_sup.RemoveApp(item.Config.Id);
		}
		AfterListChanged(null);
	}

	private void MoveSelected(int delta)
	{
		AppRunner appRunner = SelectedRunner();
		if (appRunner != null)
		{
			_sup.Move(appRunner.Config.Id, delta);
			AfterListChanged(appRunner.Config.Id);
		}
	}

	private void AfterListChanged(Guid? select)
	{
		RefreshGroups();
		RefreshList(force: true);
		if (!select.HasValue)
		{
			return;
		}
		Guid valueOrDefault = select.GetValueOrDefault();
		foreach (ListViewItem item in _list.Items)
		{
			item.Selected = item.Tag is Guid guid && guid == valueOrDefault;
			if (item.Selected)
			{
				item.EnsureVisible();
			}
		}
	}

	private void OpenSettings()
	{
		using SettingsForm settingsForm = new SettingsForm(_sup, _web);
		settingsForm.ShowDialog(this);
		AfterListChanged(null);
	}

	/// <summary>用預設瀏覽器開啟網頁管理介面；沒開啟就先問要不要開。</summary>
	private async void OpenWebUi()
	{
		if (!_sup.Settings.WebUiEnabled)
		{
			if (!Ui.Confirm("網頁管理介面目前是關閉的。\n\n要開啟嗎？（預設只有這台電腦可以連線；要讓手機連線，請到「設定」開放區網並設定密碼）"))
			{
				return;
			}
			_sup.Settings.WebUiEnabled = true;
			_sup.Save();
		}
		if (!_web.IsRunning)
		{
			Cursor = Cursors.WaitCursor;
			await _web.ApplyAsync();
			Cursor = Cursors.Default;
		}
		if (_web.Url == null)
		{
			Ui.Error("網頁管理介面無法啟動：" + (_web.LastError ?? "未知的原因"));
			return;
		}
		Ui.OpenUrl(_web.Url);
	}

	private void ShowHelp()
	{
		Ui.Info("【基本用法】\n1. 按「新增」或把程式 / 腳本拖曳到清單中。\n2. 勾選「自動重啟」→ 程式崩潰時會自動重新開啟。\n3. 勾選「管理器開啟時自動啟動」，再到「設定」開啟「Windows 登入時自動啟動管理器」→ 開機就會自動執行。\n4. 「全部啟動 / 全部停止」會依上方「分組」篩選。\n\n【狀態說明】\n● 運行中\u3000◎ 等待啟動 / 等待重啟\u3000◇ 停止中\u3000○ 已停止 / 已結束\u3000▲ 失敗\n\n【小技巧】\n• 啟動延遲可以控制順序（例如資料庫先開）。\n• 健康檢查可以發現「沒當掉但已經卡死」的服務。\n• 關閉視窗時會縮小到右下角系統匣，雙擊圖示可再開啟。\n• 系統匣圖示：綠 = 正常、紅 = 有程式失敗、灰 = 都沒在跑。\n• 按「網頁」可用瀏覽器管理（預設 http://127.0.0.1:5763）；到「設定」開放區網並設定密碼後，手機也能連線。\n\n資料夾：" + _sup.Store.DataDir);
	}

	private void OnFormKeyDown(object? sender, KeyEventArgs e)
	{
		if (e.Control && e.KeyCode == Keys.N)
		{
			AddNew();
			e.Handled = true;
		}
		else if (e.KeyCode == Keys.F5)
		{
			RefreshList(force: true);
			e.Handled = true;
		}
	}

	private void RelaunchAsAdmin()
	{
		if (Ui.Confirm("要以系統管理員身分重新開啟管理器嗎？\n\n目前運行中的程式會先停止，並在重新開啟後自動恢復。"))
		{
			IEnumerable<string> values = from r in _sup.Runners
				where r.IsActive
				select r.Config.Id.ToString();
			if (!AdminHelper.RelaunchElevated("--resume=" + string.Join(",", values)))
			{
				Ui.Info("已取消。");
				return;
			}
			_exiting = true;
			Hide();
			DoShutdown(stopAll: true);
			Close();
			Application.Exit();
		}
	}

	private void ExitApp()
	{
		ManagerSettings settings = _sup.Settings;
		int num = _sup.Runners.Count((AppRunner r) => r.IsActive);
		if (num <= 0 || Ui.Confirm(settings.StopAllOnExit ? $"目前有 {num} 個程式在運行，結束管理器會一併停止它們。\n\n確定要結束嗎？" : $"目前有 {num} 個程式在運行，結束後它們會繼續運行（下次開啟管理器時重新接管）。\n\n確定要結束嗎？"))
		{
			_exiting = true;
			Hide();
			DoShutdown(settings.StopAllOnExit);
			Close();
			Application.Exit();
		}
	}

	private void QuitSilently()
	{
		if (!_exiting)
		{
			_exiting = true;
			Hide();
			DoShutdown(_sup.Settings.StopAllOnExit);
			Close();
			Application.Exit();
		}
	}

	private void DoShutdown(bool stopAll)
	{
		if (!_shutdownDone)
		{
			_shutdownDone = true;
			_listTimer.Stop();
			_logTimer.Stop();
			_showWait?.Unregister(null);
			_quitWait?.Unregister(null);
			Cursor = Cursors.WaitCursor;
			_web.Dispose();
			try
			{
				_sup.Shutdown(stopAll);
			}
			catch
			{
			}
			_tray.Visible = false;
		}
	}

	protected override void OnFormClosing(FormClosingEventArgs e)
	{
		if (!_exiting)
		{
			if (e.CloseReason == CloseReason.UserClosing)
			{
				if (_sup.Settings.CloseToTray)
				{
					e.Cancel = true;
					Hide();
					if (!_trayHintShown)
					{
						_trayHintShown = true;
						_tray.ShowBalloonTip(3000, "ProcessKeeper 仍在背景運行", "程式會繼續被守護。雙擊右下角圖示可再次開啟，右鍵圖示可結束。", ToolTipIcon.Info);
					}
				}
				else
				{
					e.Cancel = true;
					BeginInvoke(ExitApp);
				}
				return;
			}
			_exiting = true;
			DoShutdown(_sup.Settings.StopAllOnExit && e.CloseReason != CloseReason.WindowsShutDown);
		}
		base.OnFormClosing(e);
	}

	protected override void OnFormClosed(FormClosedEventArgs e)
	{
		_tray.Visible = false;
		_tray.Dispose();
		_sup.Dispose();
		base.OnFormClosed(e);
	}
}
