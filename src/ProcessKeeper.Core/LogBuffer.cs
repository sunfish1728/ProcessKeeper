using System;
using System.Collections.Generic;

namespace ProcessKeeper.Core;

public sealed class LogBuffer
{
	private readonly LogLine[] _items;

	private readonly object _sync = new object();

	private long _nextSeq = 1L;

	private int _count;

	public long LastSeq
	{
		get
		{
			lock (_sync)
			{
				return _nextSeq - 1;
			}
		}
	}

	public LogBuffer(int capacity = 5000)
	{
		_items = new LogLine[capacity];
	}

	public LogLine Add(string text, bool isError = false)
	{
		lock (_sync)
		{
			LogLine logLine = new LogLine(_nextSeq++, DateTime.Now, text, isError);
			_items[(int)(logLine.Seq % _items.Length)] = logLine;
			if (_count < _items.Length)
			{
				_count++;
			}
			return logLine;
		}
	}

	public List<LogLine> GetSince(long afterSeq, int max = int.MaxValue)
	{
		lock (_sync)
		{
			long num = _nextSeq - 1;
			long val = Math.Max(afterSeq + 1, num - _count + 1);
			val = Math.Max(val, num - max + 1);
			List<LogLine> list = new List<LogLine>((int)Math.Max(0L, num - val + 1));
			for (long num2 = val; num2 <= num; num2++)
			{
				list.Add(_items[(int)(num2 % _items.Length)]);
			}
			return list;
		}
	}

	public void Clear()
	{
		lock (_sync)
		{
			_count = 0;
		}
	}
}
