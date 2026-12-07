using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using ProcessKeeper.Core;

namespace ProcessKeeper.App;

internal static class Ui
{
	public static readonly Font BaseFont = new Font("Microsoft JhengHei UI", 9f);

	public static readonly Font MonoFont = new Font("Consolas", 9.5f);

	public static readonly Color Green = Color.FromArgb(22, 128, 92);

	public static readonly Color Orange = Color.FromArgb(196, 120, 0);

	public static readonly Color Red = Color.FromArgb(200, 40, 40);

	public static readonly Color Gray = Color.FromArgb(110, 110, 110);

	public static readonly Color Blue = Color.FromArgb(30, 100, 200);

	public static string StateText(AppRunner r)
	{
		AppRunner r2 = r;
		DateTime now = DateTime.Now;
		return r2.State switch
		{
			RunState.Running => r2.IsAdopted ? "● 運行中(接管)" : "● 運行中", 
			RunState.Waiting => "◎ 等待啟動" + Remain(), 
			RunState.Restarting => "◎ 等待重啟" + Remain(), 
			RunState.Stopping => "◇ 停止中", 
			RunState.Exited => "○ 已結束", 
			RunState.Failed => "▲ 失敗", 
			_ => "○ 已停止", 
		};
		string Remain()
		{
			DateTime? nextStartAt = r2.NextStartAt;
			if (nextStartAt.HasValue)
			{
				DateTime valueOrDefault = nextStartAt.GetValueOrDefault();
				return $" {Math.Max(0, (int)Math.Ceiling((valueOrDefault - now).TotalSeconds))}s";
			}
			return "";
		}
	}

	public static Color StateColor(RunState s)
	{
		switch (s)
		{
		case RunState.Running:
			return Green;
		case RunState.Waiting:
		case RunState.Stopping:
		case RunState.Restarting:
			return Orange;
		case RunState.Failed:
			return Red;
		default:
			return Gray;
		}
	}

	public static string FormatBytes(long b)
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

	public static string FormatUptime(DateTime? start)
	{
		if (!start.HasValue)
		{
			return "";
		}
		TimeSpan timeSpan = DateTime.Now - start.Value;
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

	public static void OpenInExplorer(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				Process.Start("explorer.exe", "/select,\"" + path + "\"");
				return;
			}
			if (Directory.Exists(path))
			{
				Process.Start("explorer.exe", "\"" + path + "\"");
				return;
			}
			string directoryName = Path.GetDirectoryName(path);
			if (directoryName != null && Directory.Exists(directoryName))
			{
				Process.Start("explorer.exe", "\"" + directoryName + "\"");
			}
		}
		catch (Exception ex)
		{
			Error("無法開啟資料夾：" + ex.Message);
		}
	}

	public static void OpenFile(string path)
	{
		try
		{
			Process.Start(new ProcessStartInfo(path)
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			Error("無法開啟檔案：" + ex.Message);
		}
	}

	public static void OpenUrl(string url)
	{
		try
		{
			Process.Start(new ProcessStartInfo(url)
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			Error("無法開啟瀏覽器：" + ex.Message + "\n\n請自行開啟：" + url);
		}
	}

	public static void Error(string msg)
	{
		MessageBox.Show(msg, "ProcessKeeper", MessageBoxButtons.OK, MessageBoxIcon.Hand);
	}

	public static void Info(string msg)
	{
		MessageBox.Show(msg, "ProcessKeeper", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
	}

	public static bool Confirm(string msg)
	{
		return MessageBox.Show(msg, "ProcessKeeper", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
	}
}
