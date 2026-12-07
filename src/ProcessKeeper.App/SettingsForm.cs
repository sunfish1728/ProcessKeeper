using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;
using ProcessKeeper.Core;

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

	public SettingsForm(Supervisor sup)
	{
		Supervisor sup2 = sup;
		SettingsForm settingsForm = this;
		_sup = sup2;
		base.AutoScaleDimensions = new SizeF(96f, 96f);
		base.AutoScaleMode = AutoScaleMode.Dpi;
		Font = Ui.BaseFont;
		Text = "設定";
		base.StartPosition = FormStartPosition.CenterParent;
		base.Size = new Size(660, 660);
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
		_sup.Save();
		base.DialogResult = DialogResult.OK;
		Close();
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
