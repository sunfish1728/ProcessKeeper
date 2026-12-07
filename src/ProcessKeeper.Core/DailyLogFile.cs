using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ProcessKeeper.Core;

public sealed class DailyLogFile : IDisposable
{
	private readonly string _dir;

	private readonly string _prefix;

	private readonly object _sync = new object();

	private StreamWriter? _writer;

	private DateTime _day;

	private bool _dirty;

	public string CurrentPath => Path.Combine(_dir, $"{_prefix}_{DateTime.Now:yyyy-MM-dd}.log");

	public DailyLogFile(string dir, string prefix)
	{
		_dir = dir;
		_prefix = SafeFileName(prefix);
	}

	public void Write(DateTime time, string text)
	{
		lock (_sync)
		{
			try
			{
				if (_writer == null || _day != time.Date)
				{
					_writer?.Dispose();
					_day = time.Date;
					Directory.CreateDirectory(_dir);
					FileStream stream = new FileStream(Path.Combine(_dir, $"{_prefix}_{time:yyyy-MM-dd}.log"), FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
					_writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				}
				_writer.Write(time.ToString("HH:mm:ss "));
				_writer.WriteLine(text);
				_dirty = true;
			}
			catch
			{
			}
		}
	}

	public void Flush()
	{
		lock (_sync)
		{
			if (_dirty)
			{
				try
				{
					_writer?.Flush();
				}
				catch
				{
				}
				_dirty = false;
			}
		}
	}

	public void Dispose()
	{
		lock (_sync)
		{
			try
			{
				_writer?.Dispose();
			}
			catch
			{
			}
			_writer = null;
		}
	}

	public static string SafeFileName(string name)
	{
		HashSet<char> invalid = Path.GetInvalidFileNameChars().Concat(new char[9] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }).ToHashSet();
		string text = new string(name.Select((char c) => (!invalid.Contains(c)) ? c : '_').ToArray()).Trim();
		if (!string.IsNullOrEmpty(text))
		{
			return text;
		}
		return "app";
	}
}
