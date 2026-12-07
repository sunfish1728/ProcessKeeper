using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using ProcessKeeper.Core;

namespace ProcessKeeper.App;

internal sealed class AppEditForm : Form
{
	private readonly TextBox _name = new TextBox();

	private readonly ComboBox _group = new ComboBox
	{
		DropDownStyle = ComboBoxStyle.DropDown
	};

	private readonly TextBox _path;

	private readonly TextBox _workDir;

	private readonly TextBox _interp;

	private readonly TextBox _args = new TextBox();

	private readonly ComboBox _windowMode = new ComboBox
	{
		DropDownStyle = ComboBoxStyle.DropDownList
	};

	private readonly ComboBox _encoding = new ComboBox
	{
		DropDownStyle = ComboBoxStyle.DropDownList
	};

	private readonly CheckBox _admin = new CheckBox
	{
		Text = "以系統管理員身分執行",
		AutoSize = true
	};

	private readonly TextBox _notes = new TextBox
	{
		Multiline = true,
		Height = 50,
		ScrollBars = ScrollBars.Vertical
	};

	private readonly Label _preview = new Label
	{
		AutoSize = true,
		ForeColor = Ui.Blue,
		MaximumSize = new Size(560, 0)
	};

	private readonly CheckBox _enabled = new CheckBox
	{
		Text = "包含在「全部啟動」中",
		AutoSize = true
	};

	private readonly CheckBox _autoStart = new CheckBox
	{
		Text = "管理器開啟時自動啟動（搭配開機啟動 = 開機自動執行）",
		AutoSize = true
	};

	private readonly NumericUpDown _startDelay;

	private readonly CheckBox _adopt = new CheckBox
	{
		Text = "啟動前若發現同一個程式已在運行，直接接管（不重複開啟）",
		AutoSize = true
	};

	private readonly CheckBox _autoRestart = new CheckBox
	{
		Text = "程式結束後自動重新啟動",
		AutoSize = true
	};

	private readonly ComboBox _policy = new ComboBox
	{
		DropDownStyle = ComboBoxStyle.DropDownList
	};

	private readonly NumericUpDown _restartDelay;

	private readonly NumericUpDown _maxRestarts;

	private readonly NumericUpDown _window;

	private readonly NumericUpDown _stopTimeout;

	private readonly ComboBox _healthType = new ComboBox
	{
		DropDownStyle = ComboBoxStyle.DropDownList
	};

	private readonly TextBox _healthTarget = new TextBox();

	private readonly NumericUpDown _healthInterval;

	private readonly NumericUpDown _healthFails;

	private readonly NumericUpDown _healthGrace;

	private readonly NumericUpDown _memLimit;

	private readonly NumericUpDown _notResponding;

	private readonly NumericUpDown _periodicHours;

	private readonly CheckBox _dailyOn = new CheckBox
	{
		Text = "每天固定時間重啟：",
		AutoSize = true
	};

	private readonly DateTimePicker _dailyTime = new DateTimePicker
	{
		Format = DateTimePickerFormat.Custom,
		CustomFormat = "HH:mm",
		ShowUpDown = true,
		Width = 80
	};

	private readonly TextBox _env = new TextBox
	{
		Multiline = true,
		ScrollBars = ScrollBars.Both,
		Dock = DockStyle.Fill,
		Font = Ui.MonoFont,
		WordWrap = false
	};

	public AppConfig Result { get; private set; }

	public AppEditForm(AppConfig source, IEnumerable<string> groups, bool isNew)
	{
		Result = source.Clone();
		base.AutoScaleDimensions = new SizeF(96f, 96f);
		base.AutoScaleMode = AutoScaleMode.Dpi;
		Font = Ui.BaseFont;
		Text = (isNew ? "新增程式" : ("編輯：" + source.Name));
		base.StartPosition = FormStartPosition.CenterParent;
		base.Size = new Size(680, 640);
		MinimumSize = new Size(560, 480);
		base.ShowInTaskbar = false;
		base.MinimizeBox = false;
		base.Icon = IconFactory.Get(Ui.Green);
		TabControl tabControl = new TabControl
		{
			Dock = DockStyle.Fill,
			Padding = new Point(12, 5)
		};
		FormGrid formGrid = new FormGrid();
		formGrid.Row("名稱", _name);
		_group.Items.AddRange(groups.Cast<object>().ToArray());
		formGrid.Row("分組", _group, "可留空。同一分組的程式可以一起啟動 / 停止。");
		(Panel panel, TextBox box, Button button) tuple = FormGrid.Browse();
		Panel item = tuple.panel;
		TextBox item2 = tuple.box;
		Button item3 = tuple.button;
		_path = item2;
		formGrid.Row("程式 / 腳本", item, "支援 .exe .bat .cmd .ps1 .py .pyw .js .jar .vbs，其他檔案會用系統預設程式開啟。也可以直接把檔案拖曳到主視窗。");
		formGrid.Row("啟動參數", _args);
		(Panel panel, TextBox box, Button button) tuple2 = FormGrid.Browse();
		Panel item4 = tuple2.panel;
		TextBox item5 = tuple2.box;
		Button item6 = tuple2.button;
		_workDir = item5;
		formGrid.Row("工作目錄", item4, "空白 = 程式所在的資料夾");
		(Panel panel, TextBox box, Button button) tuple3 = FormGrid.Browse();
		Panel item7 = tuple3.panel;
		TextBox item8 = tuple3.box;
		Button item9 = tuple3.button;
		_interp = item8;
		formGrid.Row("直譯器（可選）", item7, "空白 = 依副檔名自動判斷（.py→python、.ps1→PowerShell、.js→node…）。可指定虛擬環境，例如 D:\\proj\\venv\\Scripts\\python.exe");
		_windowMode.Items.AddRange(new object[2] { "隱藏視窗，並在管理器中顯示輸出（建議）", "顯示程式自己的視窗" });
		formGrid.Row("視窗模式", _windowMode);
		_encoding.Items.AddRange(new object[4] { "自動判斷", "UTF-8", "主控台預設（OEM，繁中多為 Big5）", "系統預設（ANSI）" });
		formGrid.Row("輸出編碼", _encoding, "若輸出出現亂碼，試著切換這裡。");
		formGrid.Full(_admin, "若管理器本身沒有管理員權限，每次啟動都會跳出 UAC 確認，且無法擷取輸出。建議改用「設定 → 以系統管理員身分開機啟動」。");
		formGrid.Row("備註", _notes);
		formGrid.Row("實際命令", _preview);
		formGrid.Finish();
		tabControl.TabPages.Add(Page("基本", formGrid));
		FormGrid formGrid2 = new FormGrid();
		formGrid2.Section("啟動");
		formGrid2.Full(_enabled);
		formGrid2.Full(_autoStart);
		_startDelay = FormGrid.Num(0m, 3600m, 0m);
		formGrid2.Row("啟動延遲", FormGrid.Inline(_startDelay, FormGrid.L("秒")), "可用來控制啟動順序，例如資料庫先開、10 秒後再開網站。");
		formGrid2.Full(_adopt);
		formGrid2.Section("自動重啟");
		formGrid2.Full(_autoRestart);
		_policy.Items.AddRange(new object[2] { "只在異常結束時（結束代碼不是 0）", "不論如何結束都重啟" });
		formGrid2.Row("重啟條件", _policy);
		_restartDelay = FormGrid.Num(0m, 3600m, 3m);
		formGrid2.Row("重啟前等待", FormGrid.Inline(_restartDelay, FormGrid.L("秒")));
		_window = FormGrid.Num(1m, 1440m, 10m);
		_maxRestarts = FormGrid.Num(0m, 10000m, 5m);
		formGrid2.Row("防止無限重啟", FormGrid.Inline(FormGrid.L("在"), _window, FormGrid.L("分鐘內最多重啟"), _maxRestarts, FormGrid.L("次")), "超過就放棄並標示為「失敗」（0 = 不限次數）。避免設定錯誤的程式不停重開。");
		formGrid2.Section("停止");
		_stopTimeout = FormGrid.Num(1m, 300m, 5m);
		formGrid2.Row("停止時等待", FormGrid.Inline(_stopTimeout, FormGrid.L("秒後強制結束")), "有視窗的程式會先嘗試正常關閉，讓它有機會存檔。");
		formGrid2.Finish();
		tabControl.TabPages.Add(Page("啟動與重啟", formGrid2));
		FormGrid formGrid3 = new FormGrid();
		formGrid3.Section("健康檢查（程式活著，但服務可能已經卡死）");
		_healthType.Items.AddRange(new object[3] { "不檢查", "HTTP 網址（狀態碼 < 400 視為正常）", "TCP 連接埠（能連上視為正常）" });
		formGrid3.Row("檢查方式", _healthType);
		Button testBtn = new Button
		{
			Text = "測試",
			AutoSize = true
		};
		TableLayoutPanel tableLayoutPanel = new TableLayoutPanel
		{
			ColumnCount = 2,
			AutoSize = true,
			Margin = Padding.Empty
		};
		tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		_healthTarget.Dock = DockStyle.Fill;
		tableLayoutPanel.Controls.Add(_healthTarget, 0, 0);
		tableLayoutPanel.Controls.Add(testBtn, 1, 0);
		formGrid3.Row("檢查目標", tableLayoutPanel, "例：http://127.0.0.1:8080/health\u3000或\u3000127.0.0.1:3306\u3000或\u30003306");
		_healthInterval = FormGrid.Num(3m, 86400m, 30m);
		_healthFails = FormGrid.Num(1m, 100m, 3m);
		_healthGrace = FormGrid.Num(0m, 3600m, 30m);
		formGrid3.Row("檢查頻率", FormGrid.Inline(FormGrid.L("每"), _healthInterval, FormGrid.L("秒檢查一次，連續失敗"), _healthFails, FormGrid.L("次就重啟")));
		formGrid3.Row("啟動緩衝", FormGrid.Inline(FormGrid.L("啟動後"), _healthGrace, FormGrid.L("秒才開始檢查")));
		formGrid3.Section("資源與定時重啟（0 = 關閉）");
		_memLimit = FormGrid.Num(0m, 1000000m, 0m);
		formGrid3.Row("記憶體上限", FormGrid.Inline(_memLimit, FormGrid.L("MB，超過就重啟（適合有記憶體洩漏的程式）")));
		_notResponding = FormGrid.Num(0m, 3600m, 0m);
		formGrid3.Row("視窗無回應", FormGrid.Inline(_notResponding, FormGrid.L("秒，超過就重啟（僅限有視窗的程式）")));
		_periodicHours = FormGrid.Num(0m, 10000m, 0m, 1);
		formGrid3.Row("定時重啟", FormGrid.Inline(FormGrid.L("每運行"), _periodicHours, FormGrid.L("小時重啟一次")));
		formGrid3.Row("每日重啟", FormGrid.Inline(_dailyOn, _dailyTime));
		formGrid3.Finish();
		tabControl.TabPages.Add(Page("監控", formGrid3));
		Panel panel = new Panel
		{
			Dock = DockStyle.Fill,
			Padding = new Padding(10)
		};
		panel.Controls.Add(_env);
		panel.Controls.Add(new Label
		{
			Text = "每行一個，格式：名稱=值（可使用 %PATH% 這類變數）",
			Dock = DockStyle.Top,
			Height = 24,
			ForeColor = Ui.Gray
		});
		tabControl.TabPages.Add(Page("環境變數", panel));
		Button button = new Button
		{
			Text = "確定",
			DialogResult = DialogResult.None,
			Width = 90,
			Height = 30
		};
		Button button2 = new Button
		{
			Text = "取消",
			DialogResult = DialogResult.Cancel,
			Width = 90,
			Height = 30
		};
		FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
		{
			Dock = DockStyle.Bottom,
			FlowDirection = FlowDirection.RightToLeft,
			Height = 46,
			Padding = new Padding(8)
		};
		flowLayoutPanel.Controls.Add(button2);
		flowLayoutPanel.Controls.Add(button);
		base.Controls.Add(tabControl);
		base.Controls.Add(flowLayoutPanel);
		base.AcceptButton = button;
		base.CancelButton = button2;
		item3.Click += delegate
		{
			BrowseFile(_path, "選擇程式或腳本", "程式與腳本|*.exe;*.bat;*.cmd;*.ps1;*.py;*.pyw;*.js;*.mjs;*.jar;*.vbs;*.wsf;*.com;*.lnk|所有檔案|*.*", fillName: true);
		};
		item9.Click += delegate
		{
			BrowseFile(_interp, "選擇直譯器", "執行檔|*.exe|所有檔案|*.*", fillName: false);
		};
		item6.Click += delegate
		{
			using FolderBrowserDialog folderBrowserDialog = new FolderBrowserDialog
			{
				SelectedPath = _workDir.Text
			};
			if (folderBrowserDialog.ShowDialog(this) == DialogResult.OK)
			{
				_workDir.Text = folderBrowserDialog.SelectedPath;
			}
		};
		testBtn.Click += async delegate
		{
			await TestHealth(testBtn);
		};
		Control[] array = new Control[4] { _path, _args, _workDir, _interp };
		for (int i = 0; i < array.Length; i++)
		{
			array[i].TextChanged += delegate
			{
				UpdatePreview();
			};
		}
		_windowMode.SelectedIndexChanged += delegate
		{
			UpdatePreview();
		};
		_admin.CheckedChanged += delegate
		{
			UpdatePreview();
		};
		_autoRestart.CheckedChanged += delegate
		{
			UpdateEnabled();
		};
		_healthType.SelectedIndexChanged += delegate
		{
			UpdateEnabled();
		};
		_dailyOn.CheckedChanged += delegate
		{
			UpdateEnabled();
		};
		button.Click += delegate
		{
			OnOk();
		};
		LoadFrom(Result);
	}

	private static TabPage Page(string title, Control content)
	{
		return new TabPage(title)
		{
			UseVisualStyleBackColor = true,
			Controls = { content }
		};
	}

	private void BrowseFile(TextBox target, string title, string filter, bool fillName)
	{
		using OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Title = title,
			Filter = filter,
			DereferenceLinks = true
		};
		try
		{
			if (File.Exists(target.Text))
			{
				openFileDialog.InitialDirectory = Path.GetDirectoryName(target.Text);
			}
		}
		catch
		{
		}
		if (openFileDialog.ShowDialog(this) == DialogResult.OK)
		{
			target.Text = openFileDialog.FileName;
			if (fillName && string.IsNullOrWhiteSpace(_name.Text))
			{
				_name.Text = Path.GetFileNameWithoutExtension(openFileDialog.FileName);
			}
		}
	}

	private void LoadFrom(AppConfig c)
	{
		_name.Text = c.Name;
		_group.Text = c.Group;
		_path.Text = c.Path;
		_args.Text = c.Arguments;
		_workDir.Text = c.WorkingDirectory;
		_interp.Text = c.Interpreter;
		_windowMode.SelectedIndex = ((c.WindowMode == WindowMode.Visible) ? 1 : 0);
		_encoding.SelectedIndex = (int)c.OutputEncoding;
		_admin.Checked = c.RunAsAdmin;
		_notes.Text = c.Notes;
		_enabled.Checked = c.Enabled;
		_autoStart.Checked = c.AutoStart;
		_startDelay.Value = Math.Clamp(c.StartDelaySeconds, 0, 3600);
		_adopt.Checked = c.AdoptExisting;
		_autoRestart.Checked = c.AutoRestart;
		_policy.SelectedIndex = ((c.RestartPolicy == RestartPolicy.Always) ? 1 : 0);
		_restartDelay.Value = Math.Clamp(c.RestartDelaySeconds, 0, 3600);
		_maxRestarts.Value = Math.Clamp(c.MaxRestarts, 0, 10000);
		_window.Value = Math.Clamp(c.RestartWindowMinutes, 1, 1440);
		_stopTimeout.Value = Math.Clamp(c.StopTimeoutSeconds, 1, 300);
		_healthType.SelectedIndex = (int)c.HealthCheck;
		_healthTarget.Text = c.HealthTarget;
		_healthInterval.Value = Math.Clamp(c.HealthIntervalSeconds, 3, 86400);
		_healthFails.Value = Math.Clamp(c.HealthFailThreshold, 1, 100);
		_healthGrace.Value = Math.Clamp(c.HealthGraceSeconds, 0, 3600);
		_memLimit.Value = Math.Clamp(c.MemoryLimitMB, 0, 1000000);
		_notResponding.Value = Math.Clamp(c.NotRespondingSeconds, 0, 3600);
		_periodicHours.Value = (decimal)Math.Clamp(c.PeriodicRestartHours, 0.0, 10000.0);
		_dailyOn.Checked = TimeSpan.TryParse(c.DailyRestartTime, out var result);
		_dailyTime.Value = DateTime.Today + (_dailyOn.Checked ? result : new TimeSpan(4, 0, 0));
		_env.Text = string.Join(Environment.NewLine, c.EnvironmentVariables.Select<KeyValuePair<string, string>, string>((KeyValuePair<string, string> kv) => kv.Key + "=" + kv.Value));
		UpdateEnabled();
		UpdatePreview();
	}

	private AppConfig Collect()
	{
		AppConfig appConfig = Result.Clone();
		appConfig.Name = _name.Text.Trim();
		appConfig.Group = _group.Text.Trim();
		appConfig.Path = _path.Text.Trim().Trim('"');
		appConfig.Arguments = _args.Text.Trim();
		appConfig.WorkingDirectory = _workDir.Text.Trim().Trim('"');
		appConfig.Interpreter = _interp.Text.Trim().Trim('"');
		appConfig.WindowMode = ((_windowMode.SelectedIndex == 1) ? WindowMode.Visible : WindowMode.HiddenCapture);
		appConfig.OutputEncoding = (OutputEncodingMode)Math.Max(0, _encoding.SelectedIndex);
		appConfig.RunAsAdmin = _admin.Checked;
		appConfig.Notes = _notes.Text;
		appConfig.Enabled = _enabled.Checked;
		appConfig.AutoStart = _autoStart.Checked;
		appConfig.StartDelaySeconds = (int)_startDelay.Value;
		appConfig.AdoptExisting = _adopt.Checked;
		appConfig.AutoRestart = _autoRestart.Checked;
		appConfig.RestartPolicy = ((_policy.SelectedIndex == 1) ? RestartPolicy.Always : RestartPolicy.OnFailure);
		appConfig.RestartDelaySeconds = (int)_restartDelay.Value;
		appConfig.MaxRestarts = (int)_maxRestarts.Value;
		appConfig.RestartWindowMinutes = (int)_window.Value;
		appConfig.StopTimeoutSeconds = (int)_stopTimeout.Value;
		appConfig.HealthCheck = (HealthCheckType)Math.Max(0, _healthType.SelectedIndex);
		appConfig.HealthTarget = _healthTarget.Text.Trim();
		appConfig.HealthIntervalSeconds = (int)_healthInterval.Value;
		appConfig.HealthFailThreshold = (int)_healthFails.Value;
		appConfig.HealthGraceSeconds = (int)_healthGrace.Value;
		appConfig.MemoryLimitMB = (int)_memLimit.Value;
		appConfig.NotRespondingSeconds = (int)_notResponding.Value;
		appConfig.PeriodicRestartHours = (double)_periodicHours.Value;
		appConfig.DailyRestartTime = (_dailyOn.Checked ? _dailyTime.Value.ToString("HH:mm") : "");
		appConfig.EnvironmentVariables = new Dictionary<string, string>();
		string[] lines = _env.Lines;
		for (int i = 0; i < lines.Length; i++)
		{
			string text = lines[i].Trim();
			if (text.Length != 0 && !text.StartsWith('#'))
			{
				int num = text.IndexOf('=');
				if (num > 0)
				{
					Dictionary<string, string> environmentVariables = appConfig.EnvironmentVariables;
					string key = text.Substring(0, num).Trim();
					string text2 = text;
					int num2 = num + 1;
					environmentVariables[key] = text2.Substring(num2, text2.Length - num2);
				}
			}
		}
		return appConfig;
	}

	private void UpdateEnabled()
	{
		Control[] array = new Control[4] { _policy, _restartDelay, _maxRestarts, _window };
		for (int i = 0; i < array.Length; i++)
		{
			array[i].Enabled = _autoRestart.Checked;
		}
		bool enabled = _healthType.SelectedIndex > 0;
		array = new Control[4] { _healthTarget, _healthInterval, _healthFails, _healthGrace };
		for (int i = 0; i < array.Length; i++)
		{
			array[i].Enabled = enabled;
		}
		_dailyTime.Enabled = _dailyOn.Checked;
	}

	private void UpdatePreview()
	{
		try
		{
			AppConfig appConfig = Collect();
			if (string.IsNullOrWhiteSpace(appConfig.Path))
			{
				_preview.Text = "（請先選擇程式）";
				return;
			}
			LaunchPlan launchPlan = LaunchResolver.Build(appConfig);
			_preview.Text = launchPlan.Display + "\n工作目錄：" + launchPlan.StartInfo.WorkingDirectory;
		}
		catch (Exception ex)
		{
			_preview.Text = ex.Message;
		}
	}

	private async Task TestHealth(Button btn)
	{
		HealthCheckType selectedIndex = (HealthCheckType)_healthType.SelectedIndex;
		if (selectedIndex == HealthCheckType.None || string.IsNullOrWhiteSpace(_healthTarget.Text))
		{
			Ui.Info("請先選擇檢查方式並填寫目標。");
			return;
		}
		btn.Enabled = false;
		btn.Text = "測試中…";
		try
		{
			var (flag, text) = await HealthChecker.CheckAsync(selectedIndex, _healthTarget.Text);
			MessageBox.Show(this, (flag ? "正常：" : "失敗：") + text, "健康檢查測試", MessageBoxButtons.OK, flag ? MessageBoxIcon.Asterisk : MessageBoxIcon.Exclamation);
		}
		finally
		{
			btn.Enabled = true;
			btn.Text = "測試";
		}
	}

	private void OnOk()
	{
		AppConfig appConfig = Collect();
		if (string.IsNullOrWhiteSpace(appConfig.Path))
		{
			Ui.Error("請選擇要執行的程式或腳本。");
			return;
		}
		if (string.IsNullOrWhiteSpace(appConfig.Name))
		{
			appConfig.Name = Path.GetFileNameWithoutExtension(appConfig.Path);
		}
		if (appConfig.HealthCheck != 0 && string.IsNullOrWhiteSpace(appConfig.HealthTarget))
		{
			Ui.Error("已啟用健康檢查，請填寫檢查目標。");
			return;
		}
		string text = LaunchResolver.ExpandPath(appConfig.Path);
		if ((!text.Contains('\\') && !text.Contains('/') && !text.Contains(':')) || File.Exists(text) || Ui.Confirm("找不到檔案：\n" + text + "\n\n仍要儲存嗎？"))
		{
			Result = appConfig;
			base.DialogResult = DialogResult.OK;
			Close();
		}
	}
}
