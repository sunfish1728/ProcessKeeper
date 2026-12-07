using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ProcessKeeper.Core;

public sealed class AppRunner : IDisposable
{
	private readonly object _sync = new object();

	private readonly Supervisor _owner;

	private readonly string _logDir;

	private DailyLogFile _logFile;

	private Process? _proc;

	private bool _userStop;

	private bool _restartAfterStop;

	private string? _pendingRestartReason;

	private DateTime? _nextStartAt;

	private readonly Queue<DateTime> _recentRestarts = new Queue<DateTime>();

	private TimeSpan _lastCpuTotal;

	private DateTime _lastCpuAt;

	private int _healthFails;

	private DateTime _lastHealthAt;

	private int _healthBusy;

	private DateTime? _notRespondingSince;

	private int _memOverCount;

	private DateTime? _lastDailyRestartDay;

	public AppConfig Config { get; private set; }

	public LogBuffer Output { get; } = new LogBuffer();


	public RunState State { get; private set; }

	public int? Pid { get; private set; }

	public DateTime? StartedAt { get; private set; }

	public bool IsAdopted { get; private set; }

	public bool IsCapturing { get; private set; }

	public int RestartCount { get; private set; }

	public int? LastExitCode { get; private set; }

	public string LastMessage { get; private set; } = "";


	public double CpuPercent { get; private set; }

	public long MemoryBytes { get; private set; }

	public int ProcessCount { get; private set; }

	public string HealthStatus { get; private set; } = "";


	public string LaunchCommand { get; private set; } = "";


	public DateTime? NextStartAt
	{
		get
		{
			lock (_sync)
			{
				return _nextStartAt;
			}
		}
	}

	public bool IsActive
	{
		get
		{
			RunState state = State;
			if ((uint)(state - 1) <= 3u)
			{
				return true;
			}
			return false;
		}
	}

	public string LogFilePath => _logFile.CurrentPath;

	internal AppRunner(Supervisor owner, AppConfig config, string logDir)
	{
		_owner = owner;
		Config = config;
		_logDir = logDir;
		_logFile = new DailyLogFile(logDir, config.Name);
	}

	public void UpdateConfig(AppConfig config)
	{
		lock (_sync)
		{
			if (config.Name != Config.Name)
			{
				DailyLogFile logFile = _logFile;
				_logFile = new DailyLogFile(_logDir, config.Name);
				logFile.Dispose();
			}
			Config = config;
		}
	}

	public void Start(int delaySeconds = 0, string reason = "手動啟動")
	{
		lock (_sync)
		{
			if (_proc != null && State != RunState.Stopping)
			{
				return;
			}
			if (State == RunState.Stopping)
			{
				_restartAfterStop = true;
				return;
			}
			_recentRestarts.Clear();
			RestartCount = 0;
			_userStop = false;
			if (delaySeconds > 0)
			{
				State = RunState.Waiting;
				_nextStartAt = DateTime.Now.AddSeconds(delaySeconds);
				LastMessage = $"{delaySeconds} 秒後啟動";
				Event(EventLevel.Info, $"將在 {delaySeconds} 秒後啟動（{reason}）");
			}
			else
			{
				StartCore(reason);
			}
		}
	}

	public void Stop()
	{
		Process proc;
		lock (_sync)
		{
			_userStop = true;
			_restartAfterStop = false;
			_pendingRestartReason = null;
			_nextStartAt = null;
			if (_proc == null)
			{
				if (State != 0)
				{
					State = RunState.Stopped;
					LastMessage = "已停止";
					Event(EventLevel.Info, "已取消 / 已停止");
				}
				return;
			}
			if (State == RunState.Stopping)
			{
				return;
			}
			State = RunState.Stopping;
			LastMessage = "正在停止…";
			Event(EventLevel.Info, "正在停止");
			proc = _proc;
		}
		StopProcessAsync(proc);
	}

	public void Restart()
	{
		Process proc;
		lock (_sync)
		{
			if (_proc == null)
			{
				Start(0, "手動重啟");
				return;
			}
			_userStop = true;
			_restartAfterStop = true;
			_pendingRestartReason = null;
			if (State == RunState.Stopping)
			{
				return;
			}
			State = RunState.Stopping;
			LastMessage = "正在重啟…";
			Event(EventLevel.Info, "手動重啟");
			proc = _proc;
		}
		StopProcessAsync(proc);
	}

	public void Detach()
	{
		lock (_sync)
		{
			_proc = null;
			State = RunState.Stopped;
		}
	}

	public bool TryAdopt(int pid, DateTime startTime)
	{
		lock (_sync)
		{
			if (_proc != null)
			{
				return false;
			}
			try
			{
				Process processById = Process.GetProcessById(pid);
				if (Math.Abs((processById.StartTime - startTime).TotalSeconds) > 2.0)
				{
					processById.Dispose();
					return false;
				}
				Attach(processById, adopted: true, captured: false);
				Event(EventLevel.Info, $"重新接管運行中的程式（PID {pid}）");
				return true;
			}
			catch
			{
				return false;
			}
		}
	}

	public SavedRunState? GetSavedState()
	{
		lock (_sync)
		{
			if (_proc == null || !Pid.HasValue || !StartedAt.HasValue)
			{
				return null;
			}
			return new SavedRunState
			{
				Pid = Pid.Value,
				StartTime = StartedAt.Value
			};
		}
	}

	public void AppendOutput(string text, bool isError = false)
	{
		LogLine logLine = Output.Add(text, isError);
		_logFile.Write(logLine.Time, isError ? ("[錯誤] " + text) : text);
	}

	private void StartCore(string reason)
	{
		_nextStartAt = null;
		_userStop = false;
		_healthFails = 0;
		_lastHealthAt = DateTime.Now;
		_notRespondingSince = null;
		_memOverCount = 0;
		HealthStatus = "";
		if (Config.AdoptExisting && TryFindExisting(out Process found))
		{
			Attach(found, adopted: true, captured: false);
			Event(EventLevel.Info, $"偵測到已在運行，直接接管（PID {Pid}）");
			return;
		}
		LaunchPlan launchPlan;
		try
		{
			launchPlan = LaunchResolver.Build(Config);
		}
		catch (Exception ex)
		{
			Fail("設定錯誤：" + ex.Message);
			return;
		}
		LaunchCommand = launchPlan.Display;
		Process p = new Process
		{
			StartInfo = launchPlan.StartInfo,
			EnableRaisingEvents = true
		};
		p.Exited += delegate
		{
			OnProcessExited(p);
		};
		try
		{
			if (!p.Start())
			{
				State = RunState.Stopped;
				LastMessage = "已開啟（無法追蹤行程）";
				Event(EventLevel.Warn, "已交由系統開啟，但無法追蹤其行程");
				return;
			}
		}
		catch (Win32Exception ex2) when (ex2.NativeErrorCode == 1223)
		{
			Fail("使用者取消了系統管理員權限要求（UAC）");
			return;
		}
		catch (Exception ex3)
		{
			Fail("啟動失敗：" + ex3.Message);
			return;
		}
		if (launchPlan.CaptureOutput)
		{
			try
			{
				OutputReader.PumpAsync(p.StandardOutput.BaseStream, launchPlan.OutputEncoding, launchPlan.AutoDetectEncoding, delegate(string l)
				{
					AppendOutput(l);
				});
				OutputReader.PumpAsync(p.StandardError.BaseStream, launchPlan.OutputEncoding, launchPlan.AutoDetectEncoding, delegate(string l)
				{
					AppendOutput(l, isError: true);
				});
			}
			catch
			{
			}
		}
		Attach(p, adopted: false, launchPlan.CaptureOutput);
		AppendOutput($"──── {reason}：{launchPlan.Display}（PID {Pid}）────");
		Event(EventLevel.Info, $"已啟動（PID {Pid}，{reason}）");
	}

	private void Attach(Process p, bool adopted, bool captured)
	{
		Process p2 = p;
		_proc = p2;
		IsAdopted = adopted;
		IsCapturing = captured;
		try
		{
			Pid = p2.Id;
		}
		catch
		{
			Pid = null;
		}
		try
		{
			StartedAt = (adopted ? p2.StartTime : DateTime.Now);
		}
		catch
		{
			StartedAt = DateTime.Now;
		}
		if (adopted)
		{
			try
			{
				p2.EnableRaisingEvents = true;
				p2.Exited += delegate
				{
					OnProcessExited(p2);
				};
			}
			catch
			{
			}
		}
		State = RunState.Running;
		LastMessage = (adopted ? "運行中（接管）" : "運行中");
		LastExitCode = null;
		_lastCpuTotal = TimeSpan.Zero;
		_lastCpuAt = DateTime.MinValue;
		CpuPercent = 0.0;
		_owner.MarkStateDirty();
	}

	private bool TryFindExisting(out Process? found)
	{
		found = null;
		string text = LaunchResolver.ExpandPath(Config.Path);
		if (!string.IsNullOrWhiteSpace(Config.Interpreter))
		{
			return false;
		}
		if (!OperatingSystem.IsWindows())
		{
			return TryFindExistingUnix(text, out found);
		}
		if (!text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}
		string fullPath;
		try
		{
			fullPath = Path.GetFullPath(text);
		}
		catch
		{
			return false;
		}
		Process[] processesByName = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(fullPath));
		foreach (Process process in processesByName)
		{
			try
			{
				if (string.Equals(process.MainModule?.FileName, fullPath, StringComparison.OrdinalIgnoreCase) && !_owner.IsPidManaged(process.Id))
				{
					found = process;
					return true;
				}
			}
			catch
			{
			}
			process.Dispose();
		}
		return false;
	}

	private bool TryFindExistingUnix(string path, out Process? found)
	{
		found = null;
		if (!OperatingSystem.IsLinux())
		{
			return false;
		}
		string text;
		try
		{
			text = Path.GetFullPath(path);
		}
		catch
		{
			return false;
		}
		if (!File.Exists(text) || !UnixNative.IsElf(text))
		{
			return false;
		}
		try
		{
			text = new FileInfo(text).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? text;
		}
		catch
		{
		}
		string text2 = NormalizeArgs(Config.Arguments);
		foreach (string item in Directory.EnumerateDirectories("/proc"))
		{
			if (!int.TryParse(Path.GetFileName(item), out var result) || result == Environment.ProcessId)
			{
				continue;
			}
			try
			{
				if (!(new FileInfo(Path.Combine(item, "exe")).LinkTarget != text) && !_owner.IsPidManaged(result))
				{
					string[] source = File.ReadAllText(Path.Combine(item, "cmdline")).Split('\0', StringSplitOptions.RemoveEmptyEntries);
					if (!(NormalizeArgs(string.Join(' ', source.Skip(1))) != text2))
					{
						found = Process.GetProcessById(result);
						return true;
					}
				}
			}
			catch
			{
			}
		}
		return false;
	}

	private static string NormalizeArgs(string? a)
	{
		return string.Join(' ', (a ?? "").Replace("\"", "").Replace("'", "").Split(' ', StringSplitOptions.RemoveEmptyEntries));
	}

	private void Fail(string message)
	{
		State = RunState.Failed;
		LastMessage = message;
		AppendOutput("[管理器] " + message, isError: true);
		Event(EventLevel.Error, message, notify: true);
	}

	private void StopProcessAsync(Process p)
	{
		Process p2 = p;
		int timeout = Math.Max(1, Config.StopTimeoutSeconds);
		bool tryGraceful = Config.WindowMode == WindowMode.Visible || IsAdopted;
		Task.Run(delegate
		{
			try
			{
				if (p2.HasExited)
				{
					OnProcessExited(p2);
					return;
				}
				if (!OperatingSystem.IsWindows())
				{
					StopUnix(p2, timeout);
					try
					{
						if (p2.HasExited)
						{
							OnProcessExited(p2);
						}
						return;
					}
					catch
					{
						return;
					}
				}
				if (tryGraceful && OperatingSystem.IsWindows())
				{
					bool flag = false;
					try
					{
						flag = p2.CloseMainWindow();
					}
					catch
					{
					}
					if (flag && p2.WaitForExit(timeout * 1000))
					{
						OnProcessExited(p2);
						return;
					}
				}
				p2.Kill(entireProcessTree: true);
				p2.WaitForExit(3000);
			}
			catch (Exception ex)
			{
				lock (_sync)
				{
					if (_proc == p2 && !SafeHasExited(p2))
					{
						State = RunState.Running;
						LastMessage = "運行中（停止失敗）";
						_userStop = false;
						_restartAfterStop = false;
						_pendingRestartReason = null;
						AppendOutput("[管理器] 停止失敗：" + ex.Message, isError: true);
						Event(EventLevel.Error, "停止失敗：" + ex.Message + "（可能需要以系統管理員身分執行管理器）");
					}
				}
			}
			try
			{
				if (p2.HasExited)
				{
					OnProcessExited(p2);
				}
			}
			catch
			{
			}
		});
	}

	private void StopUnix(Process p, int timeoutSeconds)
	{
		List<int> list = new List<int> { p.Id };
		list.AddRange(ProcessTree.Snapshot().GetDescendants(p.Id));
		foreach (int item in list)
		{
			UnixNative.Kill(item, 15);
		}
		DateTime dateTime = DateTime.Now.AddSeconds(timeoutSeconds);
		while (DateTime.Now < dateTime && list.Any(UnixNative.IsAlive))
		{
			Thread.Sleep(100);
		}
		List<int> list2 = list.Where(UnixNative.IsAlive).ToList();
		if (list2.Count > 0)
		{
			AppendOutput($"[管理器] {timeoutSeconds} 秒內沒有結束，強制結束 {list2.Count} 個行程", isError: true);
			foreach (int item2 in list2)
			{
				UnixNative.Kill(item2, 9);
			}
		}
		try
		{
			p.WaitForExit(3000);
		}
		catch
		{
		}
		if ((SafeHasExited(p) || UnixNative.IsAlive(p.Id)) && !SafeHasExited(p))
		{
			throw new InvalidOperationException("無法結束行程（權限不足？）");
		}
	}

	private static bool SafeHasExited(Process p)
	{
		try
		{
			return p.HasExited;
		}
		catch
		{
			return false;
		}
	}

	private void OnProcessExited(Process p)
	{
		lock (_sync)
		{
			if (p != _proc)
			{
				return;
			}
			int? num = null;
			try
			{
				num = p.ExitCode;
			}
			catch
			{
			}
			_proc = null;
			Pid = null;
			LastExitCode = num;
			CpuPercent = 0.0;
			MemoryBytes = 0L;
			ProcessCount = 0;
			IsCapturing = false;
			_owner.MarkStateDirty();
			string text = (num.HasValue ? num.Value.ToString() : "未知");
			if (_userStop)
			{
				State = RunState.Stopped;
				LastMessage = "已停止";
				AppendOutput("──── 已停止（結束代碼 " + text + "）────");
				Event(EventLevel.Info, "已停止（結束代碼 " + text + "）");
				if (_restartAfterStop)
				{
					_restartAfterStop = false;
					StartCore("手動重啟");
				}
				return;
			}
			if (_pendingRestartReason != null)
			{
				string pendingRestartReason = _pendingRestartReason;
				_pendingRestartReason = null;
				RestartCount++;
				State = RunState.Restarting;
				_nextStartAt = DateTime.Now.AddSeconds(1.0);
				LastMessage = "重啟中：" + pendingRestartReason;
				return;
			}
			bool flag = num != 0;
			AppendOutput("──── 程式結束（結束代碼 " + text + "）────", flag);
			if (Config.AutoRestart && (flag || Config.RestartPolicy == RestartPolicy.Always))
			{
				DateTime now = DateTime.Now;
				TimeSpan timeSpan = TimeSpan.FromMinutes(Math.Max(1, Config.RestartWindowMinutes));
				while (_recentRestarts.Count > 0 && now - _recentRestarts.Peek() > timeSpan)
				{
					_recentRestarts.Dequeue();
				}
				if (Config.MaxRestarts > 0 && _recentRestarts.Count >= Config.MaxRestarts)
				{
					Fail($"{Config.RestartWindowMinutes} 分鐘內已重啟 {_recentRestarts.Count} 次仍然失敗，停止自動重啟");
					return;
				}
				_recentRestarts.Enqueue(now);
				RestartCount++;
				State = RunState.Restarting;
				int num2 = Math.Max(0, Config.RestartDelaySeconds);
				_nextStartAt = now.AddSeconds(num2);
				LastMessage = $"{(flag ? "異常結束" : "已結束")}（代碼 {text}），{num2} 秒後重啟";
				Event(flag ? EventLevel.Warn : EventLevel.Info, $"{(flag ? "異常結束" : "程式結束")}（代碼 {text}），{num2} 秒後自動重啟（第 {RestartCount} 次）", flag);
			}
			else
			{
				State = (flag ? RunState.Failed : RunState.Exited);
				LastMessage = (flag ? ("異常結束（代碼 " + text + "）") : "已結束（代碼 0）");
				Event(flag ? EventLevel.Error : EventLevel.Info, LastMessage, flag);
			}
		}
	}

	private void RequestInternalRestart(string reason, EventLevel level = EventLevel.Warn)
	{
		Process proc;
		lock (_sync)
		{
			if (_proc == null || State != RunState.Running || _pendingRestartReason != null)
			{
				return;
			}
			_pendingRestartReason = reason;
			State = RunState.Stopping;
			LastMessage = "重啟中：" + reason;
			AppendOutput("[管理器] 觸發重啟：" + reason, level != EventLevel.Info);
			Event(level, "觸發重啟：" + reason, level != EventLevel.Info);
			proc = _proc;
		}
		StopProcessAsync(proc);
	}

	internal void Tick(DateTime now, ProcessTree? tree)
	{
		string text = null;
		EventLevel level = EventLevel.Warn;
		lock (_sync)
		{
			if ((State == RunState.Waiting || State == RunState.Restarting) && _proc == null && _nextStartAt.HasValue)
			{
				DateTime value = now;
				DateTime? nextStartAt = _nextStartAt;
				if (value >= nextStartAt)
				{
					StartCore((State == RunState.Waiting) ? "延遲啟動" : "自動重啟");
				}
			}
			if (_proc == null)
			{
				return;
			}
			bool flag;
			try
			{
				flag = _proc.HasExited;
			}
			catch
			{
				flag = false;
			}
			if (flag)
			{
				OnProcessExited(_proc);
				return;
			}
			if (State != RunState.Running)
			{
				return;
			}
			UpdateStats(now, tree);
			if (Config.MemoryLimitMB > 0 && MemoryBytes > (long)Config.MemoryLimitMB * 1024L * 1024)
			{
				if (++_memOverCount >= 5)
				{
					text = $"記憶體 {MemoryBytes / 1024 / 1024} MB 超過上限 {Config.MemoryLimitMB} MB";
				}
			}
			else
			{
				_memOverCount = 0;
			}
			if (text == null && Config.NotRespondingSeconds > 0 && OperatingSystem.IsWindows())
			{
				bool flag2 = true;
				try
				{
					_proc.Refresh();
					if (_proc.MainWindowHandle != IntPtr.Zero)
					{
						flag2 = _proc.Responding;
					}
				}
				catch
				{
				}
				if (flag2)
				{
					_notRespondingSince = null;
				}
				else
				{
					DateTime value = _notRespondingSince.GetValueOrDefault();
					if (!_notRespondingSince.HasValue)
					{
						value = now;
						_notRespondingSince = value;
					}
					if ((now - _notRespondingSince.Value).TotalSeconds >= (double)Config.NotRespondingSeconds)
					{
						text = $"視窗超過 {Config.NotRespondingSeconds} 秒沒有回應";
					}
				}
			}
			if (text == null && Config.PeriodicRestartHours > 0.0 && StartedAt.HasValue && now - StartedAt.Value >= TimeSpan.FromHours(Config.PeriodicRestartHours))
			{
				text = $"定時重啟（每 {Config.PeriodicRestartHours:0.##} 小時）";
				level = EventLevel.Info;
			}
			if (text == null && TimeSpan.TryParse(Config.DailyRestartTime, out var result) && StartedAt.HasValue)
			{
				DateTime dateTime = now.Date + result;
				if (now >= dateTime && now - dateTime < TimeSpan.FromMinutes(5.0))
				{
					DateTime? nextStartAt = StartedAt;
					DateTime value = dateTime;
					if (nextStartAt.HasValue && nextStartAt.GetValueOrDefault() < value && _lastDailyRestartDay != now.Date)
					{
						_lastDailyRestartDay = now.Date;
						text = "每日 " + Config.DailyRestartTime + " 定時重啟";
						level = EventLevel.Info;
					}
				}
			}
			if (text == null && Config.HealthCheck != 0 && !string.IsNullOrWhiteSpace(Config.HealthTarget) && StartedAt.HasValue && (now - StartedAt.Value).TotalSeconds >= (double)Config.HealthGraceSeconds && (now - _lastHealthAt).TotalSeconds >= (double)Math.Max(3, Config.HealthIntervalSeconds) && Interlocked.CompareExchange(ref _healthBusy, 1, 0) == 0)
			{
				_lastHealthAt = now;
				HealthCheckType type = Config.HealthCheck;
				string target = Config.HealthTarget;
				Process proc = _proc;
				Task.Run(async delegate
				{
					try
					{
						var (ok, detail) = await HealthChecker.CheckAsync(type, target);
						OnHealthResult(proc, ok, detail);
					}
					finally
					{
						Interlocked.Exchange(ref _healthBusy, 0);
					}
				});
			}
		}
		if (text != null)
		{
			RequestInternalRestart(text, level);
		}
		_logFile.Flush();
	}

	private void OnHealthResult(Process proc, bool ok, string detail)
	{
		string text = null;
		lock (_sync)
		{
			if (proc != _proc || State != RunState.Running)
			{
				return;
			}
			if (ok)
			{
				if (_healthFails > 0)
				{
					Event(EventLevel.Info, "健康檢查恢復正常");
				}
				_healthFails = 0;
				HealthStatus = "正常";
			}
			else
			{
				_healthFails++;
				HealthStatus = $"失敗 {_healthFails}/{Config.HealthFailThreshold}";
				AppendOutput($"[管理器] 健康檢查失敗（{_healthFails}/{Config.HealthFailThreshold}）：{detail}", isError: true);
				if (_healthFails >= Math.Max(1, Config.HealthFailThreshold))
				{
					text = $"健康檢查連續失敗 {_healthFails} 次（{detail}）";
				}
			}
		}
		if (text != null)
		{
			RequestInternalRestart(text);
		}
	}

	private void UpdateStats(DateTime now, ProcessTree? tree)
	{
		if (_proc == null)
		{
			return;
		}
		long num = 0L;
		TimeSpan zero = TimeSpan.Zero;
		int num2 = 0;
		try
		{
			_proc.Refresh();
			num += _proc.WorkingSet64;
			zero += _proc.TotalProcessorTime;
			num2++;
		}
		catch
		{
		}
		if (tree != null && Pid.HasValue)
		{
			foreach (int descendant in tree.GetDescendants(Pid.Value))
			{
				try
				{
					using Process process = Process.GetProcessById(descendant);
					if (ProcessTree.IsPlausibleChild(_proc, process))
					{
						num += process.WorkingSet64;
						try
						{
							zero += process.TotalProcessorTime;
						}
						catch
						{
						}
						num2++;
					}
				}
				catch
				{
				}
			}
		}
		if (_lastCpuAt != DateTime.MinValue)
		{
			double totalMilliseconds = (now - _lastCpuAt).TotalMilliseconds;
			double totalMilliseconds2 = (zero - _lastCpuTotal).TotalMilliseconds;
			if (totalMilliseconds > 0.0)
			{
				CpuPercent = Math.Clamp(totalMilliseconds2 / totalMilliseconds / (double)Environment.ProcessorCount * 100.0, 0.0, 100.0);
			}
		}
		_lastCpuTotal = zero;
		_lastCpuAt = now;
		MemoryBytes = num;
		ProcessCount = num2;
	}

	private void Event(EventLevel level, string message, bool notify = false)
	{
		_owner.AddEvent(level, Config.Name, message, notify);
	}

	public void Dispose()
	{
		_logFile.Dispose();
	}
}
