using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;
using ProcessKeeper.Core;
using ProcessKeeper.Web;

namespace ProcessKeeper.App;

internal sealed class SettingsForm : Form
{
	private readonly Supervisor _sup;

	private readonly CheckBox _boot = new CheckBox
	{
		Text = "Windows 登入時自動啟動管理器",
		AutoSize = true
	};

	private readonly CheckBox _bootAdmin = new CheckBox
	{
		Text = "以系統管理員權限開機啟動（使用工作排程器，不會每次跳 UAC）",
		AutoSize = true
	};

	private readonly CheckBox _bootMin = new CheckBox
	{
		Text = "開機啟動時直接縮小到系統匣（右下角）",
		AutoSize = true
	};

	private readonly CheckBox _closeToTray = new CheckBox
	{
		Text = "按視窗右上角的關閉鈕時縮小到系統匣，而不是結束",
		AutoSize = true
	};

	private readonly CheckBox _stopOnExit = new CheckBox
	{
		Text = "結束管理器時，一併停止所有程式",
		AutoSize = true
	};

	private readonly CheckBox _notify = new CheckBox
	{
		Text = "程式崩潰 / 重啟失敗時顯示桌面通知",
		AutoSize = true
	};

	private readonly NumericUpDown _keepDays = FormGrid.Num(1m, 3650m, 7m);

	private readonly WebUiHost _web;

	private readonly CheckBox _webOn = new CheckBox
	{
		Text = "開啟網頁管理介面（用瀏覽器 / 手機管理）",
		AutoSize = true
	};

	private readonly ComboBox _webHost = new ComboBox
	{
		DropDownStyle = ComboBoxStyle.DropDownList,
		Width = 340
	};

	private readonly NumericUpDown _webPort = FormGrid.Num(1m, 65535m, ManagerSettings.DefaultWebPort);

	private readonly TextBox _webPw = new TextBox
	{
		UseSystemPasswordChar = true,
		Width = 180,
		PlaceholderText = "至少 6 個字元"
	};

	private readonly Label _webPwState = new Label
	{
		AutoSize = true,
		ForeColor = Ui.Gray
	};

	private readonly Label _webState = new Label
	{
		AutoSize = true,
		MaximumSize = new Size(440, 0)
	};

	public SettingsForm(Supervisor sup, WebUiHost web)
	{
		_web = web;
		Supervisor sup2 = sup;
		SettingsForm settingsForm = this;
		_sup = sup2;
		base.AutoScaleDimensions = new SizeF(96f, 96f);
		base.AutoScaleMode = AutoScaleMode.Dpi;
		Font = Ui.BaseFont;
		Text = "設定";
		base.StartPosition = FormStartPosition.CenterParent;
		base.Size = new Size(680, 760);
		MinimumSize = new Size(520, 460);
		base.ShowInTaskbar = false;
		base.MinimizeBox = false;
		base.MaximizeBox = false;
		base.Icon = IconFactory.Get(Ui.Green);
		ManagerSettings settings = sup2.Settings;
		FormGrid formGrid = new FormGrid();
		formGrid.Section("開機啟動");
		formGrid.Full(_boot);
		formGrid.Full(_bootAdmin, "需要管理被保護的程式（服務、需要管理員的工具）時才勾選。由管理器啟動的程式也會一起擁有管理員權限。");
		formGrid.Full(_bootMin);
		formGrid.Section("視窗與結束");
		formGrid.Full(_closeToTray);
		formGrid.Full(_stopOnExit, "不勾選時，程式會在管理器關閉後繼續運行，下次開啟管理器會自動重新接管。\n注意：「隱藏視窗並擷取輸出」的程式在管理器關閉後可能因無法輸出而結束。");
		formGrid.Full(_notify);
		formGrid.Section("網頁管理介面");
		formGrid.Full(_webOn);
		_webHost.Items.AddRange(new object[2] { "只有這台電腦（127.0.0.1，最安全）", "區網其他裝置也可以（手機、其他電腦，需設定密碼）" });
		formGrid.Row("誰可以開啟", _webHost);
		formGrid.Row("連接埠", _webPort, $"預設 {ManagerSettings.DefaultWebPort}。開放區網時，Windows 防火牆可能會詢問是否允許，請選「允許」。");
		Button setPw = new Button
		{
			Text = "設定密碼",
			AutoSize = true
		};
		Button clearPw = new Button
		{
			Text = "移除密碼",
			AutoSize = true
		};
		formGrid.Row("管理密碼", FormGrid.Inline(_webPw, setPw, clearPw));
		formGrid.Full(_webPwState);
		LinkLabel openWeb = new LinkLabel
		{
			Text = "在瀏覽器開啟",
			AutoSize = true
		};
		formGrid.Row("目前狀態", FormGrid.Inline(_webState, openWeb));
		setPw.Click += delegate
		{
			settingsForm.SetWebPassword(settingsForm._webPw.Text);
		};
		clearPw.Click += delegate
		{
			if (Ui.Confirm("確定要移除網頁密碼嗎？"))
			{
				settingsForm.SetWebPassword("");
			}
		};
		openWeb.LinkClicked += delegate
		{
			if (settingsForm._web.Url != null)
			{
				Ui.OpenUrl(settingsForm._web.Url);
			}
		};
		formGrid.Section("記錄");
		formGrid.Row("記錄檔保留", FormGrid.Inline(_keepDays, FormGrid.L("天")));
		formGrid.Section("資料");
		LinkLabel linkLabel = new LinkLabel
		{
			Text = sup2.Store.DataDir,
			AutoSize = true,
			MaximumSize = new Size(480, 0)
		};
		linkLabel.LinkClicked += delegate
		{
			Ui.OpenInExplorer(sup2.Store.DataDir);
		};
		formGrid.Row("資料夾", linkLabel);
		formGrid.Row("版本", new Label
		{
			AutoSize = true,
			Text = (ConfigStore.IsInstalled(AppContext.BaseDirectory) ? "安裝版（資料存在使用者資料夾）" : "免安裝版（資料存在程式旁的 data 資料夾）")
		});
		Button button = new Button
		{
			Text = "匯出程式清單…",
			AutoSize = true
		};
		Button button2 = new Button
		{
			Text = "匯入程式清單…",
			AutoSize = true
		};
		formGrid.Row("備份", FormGrid.Inline(button, button2), "可用來備份，或把整套設定搬到另一台電腦。");
		formGrid.Finish();
		_boot.Checked = StartupManager.IsRegistryEnabled() || StartupManager.IsTaskEnabled();
		_bootAdmin.Checked = StartupManager.IsTaskEnabled() || (settings.StartupAsAdmin && !StartupManager.IsRegistryEnabled());
		_bootMin.Checked = settings.StartMinimizedOnBoot;
		_closeToTray.Checked = settings.CloseToTray;
		_stopOnExit.Checked = settings.StopAllOnExit;
		_notify.Checked = settings.ShowNotifications;
		_keepDays.Value = Math.Clamp(settings.LogRetentionDays, 1, 3650);
		_webOn.Checked = settings.WebUiEnabled;
		_webHost.SelectedIndex = ((!WebServer.IsLoopbackHost(settings.WebHost)) ? 1 : 0);
		_webPort.Value = Math.Clamp(settings.WebPort, 1, 65535);
		_webOn.CheckedChanged += delegate
		{
			settingsForm._webHost.Enabled = settingsForm._webPort.Enabled = settingsForm._webOn.Checked;
		};
		_webHost.Enabled = _webPort.Enabled = _webOn.Checked;
		UpdateWebState();
		_boot.CheckedChanged += delegate
		{
			settingsForm._bootAdmin.Enabled = settingsForm._boot.Checked;
			settingsForm._bootMin.Enabled = settingsForm._boot.Checked;
		};
		_bootAdmin.Enabled = (_bootMin.Enabled = _boot.Checked);
		Button button3 = new Button
		{
			Text = "確定",
			Width = 90,
			Height = 30
		};
		Button button4 = new Button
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
		flowLayoutPanel.Controls.Add(button4);
		flowLayoutPanel.Controls.Add(button3);
		base.Controls.Add(formGrid);
		base.Controls.Add(flowLayoutPanel);
		base.AcceptButton = button3;
		base.CancelButton = button4;
		button3.Click += delegate
		{
			settingsForm.Save();
		};
		button.Click += delegate
		{
			settingsForm.Export();
		};
		button2.Click += delegate
		{
			settingsForm.Import();
		};
	}

	private void Save()
	{
		ManagerSettings settings = _sup.Settings;
		if (_boot.Checked != (StartupManager.IsRegistryEnabled() || StartupManager.IsTaskEnabled()) || (_boot.Checked && _bootAdmin.Checked != StartupManager.IsTaskEnabled()))
		{
			Cursor = Cursors.WaitCursor;
			string text = StartupManager.Apply(_boot.Checked, _bootAdmin.Checked);
			Cursor = Cursors.Default;
			if (text != null)
			{
				Ui.Error("開機啟動設定失敗：" + text);
				return;
			}
		}
		settings.StartWithWindows = _boot.Checked;
		settings.StartupAsAdmin = _bootAdmin.Checked;
		settings.StartMinimizedOnBoot = _bootMin.Checked;
		settings.CloseToTray = _closeToTray.Checked;
		settings.StopAllOnExit = _stopOnExit.Checked;
		settings.ShowNotifications = _notify.Checked;
		settings.LogRetentionDays = (int)_keepDays.Value;
		string webHost = ((_webHost.SelectedIndex == 1) ? "0.0.0.0" : "127.0.0.1");
		if (_webOn.Checked && webHost == "0.0.0.0" && string.IsNullOrEmpty(settings.WebPasswordHash))
		{
			Ui.Error("要讓區網其他裝置連線，請先設定管理密碼。");
			return;
		}
		bool webChanged = settings.WebUiEnabled != _webOn.Checked || settings.WebHost != webHost || settings.WebPort != (int)_webPort.Value;
		settings.WebUiEnabled = _webOn.Checked;
		settings.WebHost = webHost;
		settings.WebPort = (int)_webPort.Value;
		_sup.Save();
		if (webChanged || (settings.WebUiEnabled && !_web.IsRunning))
		{
			_ = _web.ApplyAsync();
		}
		base.DialogResult = DialogResult.OK;
		Close();
	}

	private void UpdateWebState()
	{
		ManagerSettings settings = _sup.Settings;
		_webPwState.Text = (string.IsNullOrEmpty(settings.WebPasswordHash) ? "尚未設定密碼（網頁只能從這台電腦開啟）。" : "已設定密碼。");
		if (_web.Url != null)
		{
			_webState.Text = "執行中：" + _web.Url;
			_webState.ForeColor = Ui.Green;
		}
		else
		{
			_webState.Text = (settings.WebUiEnabled ? ("沒有在執行" + ((_web.LastError != null) ? ("：" + _web.LastError) : "")) : "已關閉");
			_webState.ForeColor = (settings.WebUiEnabled ? Ui.Red : Ui.Gray);
		}
	}

	private void SetWebPassword(string pw)
	{
		ManagerSettings settings = _sup.Settings;
		if (pw.Length == 0)
		{
			if (!WebServer.IsLoopbackHost(settings.WebHost))
			{
				Ui.Error("目前開放區網連線，不能移除密碼。請先把「誰可以開啟」改回「只有這台電腦」並按確定。");
				return;
			}
			settings.WebPasswordHash = "";
		}
		else
		{
			if (pw.Length < 6)
			{
				Ui.Error("密碼至少需要 6 個字元。");
				return;
			}
			settings.WebPasswordHash = PasswordHash.Create(pw);
		}
		_sup.Save();
		_sup.AddEvent(EventLevel.Info, "", (pw.Length == 0) ? "已移除網頁密碼" : "已設定網頁密碼");
		_webPw.Text = "";
		UpdateWebState();
		Ui.Info((pw.Length == 0) ? "已移除密碼。" : "已設定密碼。");
	}

	private void Export()
	{
		using SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			Filter = "JSON 檔|*.json",
			FileName = $"ProcessKeeper_程式清單_{DateTime.Now:yyyyMMdd}.json"
		};
		if (saveFileDialog.ShowDialog(this) != DialogResult.OK)
		{
			return;
		}
		try
		{
			List<AppConfig> list = _sup.Runners.Select((AppRunner r) => r.Config).ToList();
			File.WriteAllText(saveFileDialog.FileName, JsonSerializer.Serialize(list, Json.Options));
			Ui.Info($"已匯出 {list.Count} 個程式。");
		}
		catch (Exception ex)
		{
			Ui.Error("匯出失敗：" + ex.Message);
		}
	}

	private void Import()
	{
		using OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Filter = "JSON 檔|*.json|所有檔案|*.*"
		};
		if (openFileDialog.ShowDialog(this) != DialogResult.OK)
		{
			return;
		}
		try
		{
			string text = File.ReadAllText(openFileDialog.FileName);
			List<AppConfig> list = ((!text.TrimStart().StartsWith('[')) ? JsonSerializer.Deserialize<ManagerSettings>(text, Json.Options)?.Apps : JsonSerializer.Deserialize<List<AppConfig>>(text, Json.Options));
			if (list == null || list.Count == 0)
			{
				Ui.Error("檔案中沒有程式資料。");
				return;
			}
			int value = _sup.ImportApps(list);
			Ui.Info($"已匯入 {value} 個程式（不會自動啟動）。");
		}
		catch (Exception ex)
		{
			Ui.Error("匯入失敗：" + ex.Message);
		}
	}
}
