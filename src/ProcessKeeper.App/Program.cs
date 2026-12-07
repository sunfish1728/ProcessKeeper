using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using ProcessKeeper.Core;

namespace ProcessKeeper.App;

internal static class Program
{
	private const string MutexName = "Local\\ProcessKeeper_SingleInstance";

	private const string ShowEventName = "Local\\ProcessKeeper_ShowWindow";

	private const string QuitEventName = "Local\\ProcessKeeper_Quit";

	[STAThread]
	private static int Main(string[] args)
	{
		if (args.Any((string a) => a.Equals("--quit", StringComparison.OrdinalIgnoreCase)))
		{
			return QuitRunning();
		}
		if (args.Any((string a) => a.Equals("--cleanup-startup", StringComparison.OrdinalIgnoreCase)))
		{
			StartupManager.Apply(enable: false, asAdmin: false);
			return 0;
		}
		bool launchedAtBoot = args.Any((string a) => a.Equals("--autostart", StringComparison.OrdinalIgnoreCase));
		bool flag = args.Any((string a) => a.Equals("--relaunch", StringComparison.OrdinalIgnoreCase));
		Guid result;
		List<Guid> resumeIds = (from s in args.Where((string a) => a.StartsWith("--resume=", StringComparison.OrdinalIgnoreCase)).SelectMany(delegate(string a)
			{
				int length = "--resume=".Length;
				return a.Substring(length, a.Length - length).Split(',', StringSplitOptions.RemoveEmptyEntries);
			})
			select (!Guid.TryParse(s, out result)) ? Guid.Empty : result into g
			where g != Guid.Empty
			select g).ToList();
		bool createdNew;
		using Mutex mutex = new Mutex(initiallyOwned: true, "Local\\ProcessKeeper_SingleInstance", out createdNew);
		if (!createdNew)
		{
			bool flag2 = false;
			if (flag)
			{
				try
				{
					flag2 = mutex.WaitOne(20000);
				}
				catch (AbandonedMutexException)
				{
					flag2 = true;
				}
			}
			if (!flag2)
			{
				try
				{
					using EventWaitHandle eventWaitHandle = EventWaitHandle.OpenExisting("Local\\ProcessKeeper_ShowWindow");
					eventWaitHandle.Set();
				}
				catch
				{
				}
				return 0;
			}
		}
		using EventWaitHandle showEvent = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, "Local\\ProcessKeeper_ShowWindow");
		using EventWaitHandle quitEvent = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, "Local\\ProcessKeeper_Quit");
		Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(defaultValue: false);
		Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
		string dataDir = ConfigStore.ResolveDataDir(AppContext.BaseDirectory);
		Application.ThreadException += delegate(object _, ThreadExceptionEventArgs e)
		{
			ReportCrash(dataDir, e.Exception, fatal: false);
		};
		AppDomain.CurrentDomain.UnhandledException += delegate(object _, UnhandledExceptionEventArgs e)
		{
			ReportCrash(dataDir, e.ExceptionObject as Exception, fatal: true);
		};
		LaunchResolver.ManagerIsElevated = AdminHelper.IsElevated();
		Supervisor sup;
		try
		{
			sup = new Supervisor(new ConfigStore(dataDir));
		}
		catch (Exception ex2)
		{
			MessageBox.Show("無法初始化資料夾：" + dataDir + "\n\n" + ex2.Message, "ProcessKeeper", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			return 1;
		}
		Application.Run(new MainForm(sup, launchedAtBoot, resumeIds, showEvent, quitEvent));
		return 0;
	}

	private static int QuitRunning()
	{
		try
		{
			using EventWaitHandle eventWaitHandle = EventWaitHandle.OpenExisting("Local\\ProcessKeeper_Quit");
			eventWaitHandle.Set();
		}
		catch
		{
			return 0;
		}
		try
		{
			using Mutex mutex = Mutex.OpenExisting("Local\\ProcessKeeper_SingleInstance");
			try
			{
				if (mutex.WaitOne(30000))
				{
					mutex.ReleaseMutex();
				}
			}
			catch (AbandonedMutexException)
			{
			}
		}
		catch
		{
		}
		return 0;
	}

	private static void ReportCrash(string dataDir, Exception? ex, bool fatal)
	{
		try
		{
			File.AppendAllText(Path.Combine(dataDir, "crash.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\r\n\r\n");
		}
		catch
		{
		}
		if (!fatal)
		{
			MessageBox.Show("發生未預期的錯誤（已記錄到 crash.log）：\n\n" + ex?.Message, "ProcessKeeper", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
		}
	}
}
