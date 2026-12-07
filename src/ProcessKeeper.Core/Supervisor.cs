using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ProcessKeeper.Core;

public sealed class Supervisor : IDisposable
{
	private readonly object _listLock = new object();

	private readonly List<AppRunner> _runners = new List<AppRunner>();

	private readonly object _eventLock = new object();

	private readonly List<ManagerEvent> _events = new List<ManagerEvent>();

	private long _eventSeq;

	private readonly DailyLogFile _eventLog;

	private Timer? _timer;

	private int _ticking;

	private volatile bool _stateDirty;

	public ConfigStore Store { get; }

	public ManagerSettings Settings { get; private set; }

	public IReadOnlyList<AppRunner> Runners
	{
		get
		{
			lock (_listLock)
			{
				return _runners.ToList();
			}
		}
	}

	public IReadOnlyList<string> Groups => (from g in (from r in Runners
			select r.Config.Group into g
			where !string.IsNullOrWhiteSpace(g)
			select g).Distinct()
		orderby g
		select g).ToList();

	public Supervisor(ConfigStore store)
	{
		Store = store;
		Settings = store.Load();
		_eventLog = new DailyLogFile(store.LogDir, "_manager");
		foreach (AppConfig app in Settings.Apps)
		{
			_runners.Add(new AppRunner(this, app, store.LogDir));
		}
		if (store.LastLoadError != null)
		{
			AddEvent(EventLevel.Error, "", "設定檔讀取失敗，已建立備份並使用空白設定：" + store.LastLoadError, notify: true);
		}
	}

	public AppRunner? Find(Guid id)
	{
		lock (_listLock)
		{
			return _runners.FirstOrDefault((AppRunner r) => r.Config.Id == id);
		}
	}

	public void Begin(int tickMs = 1000)
	{
		Store.CleanupLogs(Settings.LogRetentionDays);
		Dictionary<Guid, SavedRunState> dictionary = Store.LoadState();
		foreach (AppRunner runner in Runners)
		{
			if (dictionary.TryGetValue(runner.Config.Id, out var value))
			{
				runner.TryAdopt(value.Pid, value.StartTime);
			}
		}
		_timer = new Timer(delegate
		{
			Tick();
		}, null, tickMs, tickMs);
		AddEvent(EventLevel.Info, "", "管理器已啟動（資料夾：" + Store.DataDir + "）");
	}

	public void RunAutoStart()
	{
		foreach (AppRunner runner in Runners)
		{
			if (runner.Config.AutoStart && !runner.IsActive)
			{
				runner.Start(runner.Config.StartDelaySeconds, "隨管理器自動啟動");
			}
		}
	}

	public void StartAll(string? group = null)
	{
		foreach (AppRunner item in Filter(group))
		{
			if (item.Config.Enabled && !item.IsActive)
			{
				item.Start(item.Config.StartDelaySeconds, "全部啟動");
			}
		}
	}

	public void StopAll(string? group = null)
	{
		foreach (AppRunner item in Filter(group))
		{
			item.Stop();
		}
	}

	public void RestartAll(string? group = null)
	{
		foreach (AppRunner item in Filter(group))
		{
			if (item.State == RunState.Running)
			{
				item.Restart();
			}
			else if (item.Config.Enabled && !item.IsActive)
			{
				item.Start(item.Config.StartDelaySeconds, "全部重啟");
			}
		}
	}

	private IEnumerable<AppRunner> Filter(string? group)
	{
		string group2 = group;
		return Runners.Where((AppRunner r) => group2 == null || r.Config.Group == group2);
	}

	public AppRunner AddApp(AppConfig cfg)
	{
		AppRunner appRunner;
		lock (_listLock)
		{
			Settings.Apps.Add(cfg);
			appRunner = new AppRunner(this, cfg, Store.LogDir);
			_runners.Add(appRunner);
		}
		Save();
		AddEvent(EventLevel.Info, cfg.Name, "已新增");
		return appRunner;
	}

	public void UpdateApp(AppConfig cfg)
	{
		AppConfig cfg2 = cfg;
		lock (_listLock)
		{
			int num = Settings.Apps.FindIndex((AppConfig a) => a.Id == cfg2.Id);
			if (num < 0)
			{
				return;
			}
			Settings.Apps[num] = cfg2;
			_runners.FirstOrDefault((AppRunner r) => r.Config.Id == cfg2.Id)?.UpdateConfig(cfg2);
		}
		Save();
	}

	public void RemoveApp(Guid id)
	{
		AppRunner r;
		lock (_listLock)
		{
			r = _runners.FirstOrDefault((AppRunner x) => x.Config.Id == id);
			if (r == null)
			{
				return;
			}
			_runners.Remove(r);
			Settings.Apps.RemoveAll((AppConfig a) => a.Id == id);
		}
		r.Stop();
		AddEvent(EventLevel.Info, r.Config.Name, "已刪除");
		Save();
		Task.Delay(10000).ContinueWith(delegate
		{
			r.Dispose();
		});
	}

	public void Move(Guid id, int delta)
	{
		lock (_listLock)
		{
			int num = _runners.FindIndex((AppRunner r) => r.Config.Id == id);
			int num2 = num + delta;
			if (num < 0 || num2 < 0 || num2 >= _runners.Count)
			{
				return;
			}
			List<AppRunner> runners = _runners;
			int index = num;
			List<AppRunner> runners2 = _runners;
			int index2 = num2;
			AppRunner value = _runners[num2];
			AppRunner value2 = _runners[num];
			runners[index] = value;
			runners2[index2] = value2;
			Settings.Apps = _runners.Select((AppRunner r) => r.Config).ToList();
		}
		Save();
	}

	public void Save()
	{
		lock (_listLock)
		{
			Settings.Apps = _runners.Select((AppRunner r) => r.Config).ToList();
			Store.Save(Settings);
		}
	}

	public int ImportApps(IEnumerable<AppConfig> apps)
	{
		int num = 0;
		foreach (AppConfig app in apps)
		{
			if (Find(app.Id) != null)
			{
				app.Id = Guid.NewGuid();
			}
			AddApp(app);
			num++;
		}
		return num;
	}

	public bool IsPidManaged(int pid)
	{
		return Runners.Any((AppRunner r) => r.Pid == pid);
	}

	public void AddEvent(EventLevel level, string appName, string message, bool notify = false)
	{
		ManagerEvent item;
		lock (_eventLock)
		{
			item = new ManagerEvent(++_eventSeq, DateTime.Now, level, appName, message, notify);
			_events.Add(item);
			if (_events.Count > 2000)
			{
				_events.RemoveRange(0, 500);
			}
		}
		string value = level switch
		{
			EventLevel.Warn => "警告", 
			EventLevel.Error => "錯誤", 
			_ => "資訊", 
		};
		_eventLog.Write(item.Time, $"[{value}] {(string.IsNullOrEmpty(appName) ? "" : ("[" + appName + "] "))}{message}");
	}

	public List<ManagerEvent> GetEventsSince(long seq)
	{
		lock (_eventLock)
		{
			return _events.Where((ManagerEvent e) => e.Seq > seq).ToList();
		}
	}

	internal void MarkStateDirty()
	{
		_stateDirty = true;
	}

	private void Tick()
	{
		if (Interlocked.Exchange(ref _ticking, 1) == 1)
		{
			return;
		}
		try
		{
			IReadOnlyList<AppRunner> runners = Runners;
			DateTime now = DateTime.Now;
			ProcessTree tree = (runners.Any((AppRunner r) => r.State == RunState.Running) ? ProcessTree.Snapshot() : null);
			foreach (AppRunner item in runners)
			{
				try
				{
					item.Tick(now, tree);
				}
				catch (Exception ex)
				{
					AddEvent(EventLevel.Error, item.Config.Name, "監控發生錯誤：" + ex.Message);
				}
			}
			if (_stateDirty)
			{
				_stateDirty = false;
				SaveRunState();
			}
			_eventLog.Flush();
		}
		finally
		{
			Interlocked.Exchange(ref _ticking, 0);
		}
	}

	private void SaveRunState()
	{
		Dictionary<Guid, SavedRunState> dictionary = new Dictionary<Guid, SavedRunState>();
		foreach (AppRunner runner in Runners)
		{
			SavedRunState savedState = runner.GetSavedState();
			if (savedState != null)
			{
				dictionary[runner.Config.Id] = savedState;
			}
		}
		Store.SaveState(dictionary);
	}

	public void Shutdown(bool stopAll, int waitMs = 8000)
	{
		_timer?.Dispose();
		_timer = null;
		if (stopAll)
		{
			StopAll();
			DateTime dateTime = DateTime.Now.AddMilliseconds(waitMs);
			while (DateTime.Now < dateTime && Runners.Any((AppRunner r) => r.State == RunState.Stopping))
			{
				Thread.Sleep(100);
			}
			Store.SaveState(new Dictionary<Guid, SavedRunState>());
		}
		else
		{
			SaveRunState();
			foreach (AppRunner runner in Runners)
			{
				runner.Detach();
			}
		}
		AddEvent(EventLevel.Info, "", stopAll ? "管理器已關閉（已停止所有程式）" : "管理器已關閉（程式保持運行）");
		_eventLog.Flush();
	}

	public void Dispose()
	{
		_timer?.Dispose();
		foreach (AppRunner runner in Runners)
		{
			runner.Dispose();
		}
		_eventLog.Dispose();
	}
}
