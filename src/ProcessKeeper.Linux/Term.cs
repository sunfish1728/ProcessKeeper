using System;
using System.Text;

namespace ProcessKeeper.Linux;

internal static class Term
{
	public static bool Color = !Console.IsOutputRedirected && Environment.GetEnvironmentVariable("NO_COLOR") == null;

	public static int Width(string s)
	{
		int num = 0;
		foreach (char c in s)
		{
			num += ((!IsWide(c)) ? 1 : 2);
		}
		return num;
	}

	private static bool IsWide(char c)
	{
		if (c >= 'ᄀ')
		{
			if (c > 'ᅟ' && (c < '⺀' || c > '\ua4cf') && (c < '가' || c > '힣') && (c < '豈' || c > '\ufaff') && (c < '︰' || c > '\ufe4f') && (c < '\uff00' || c > '｠'))
			{
				if (c >= '￠')
				{
					return c <= '￦';
				}
				return false;
			}
			return true;
		}
		return false;
	}

	public static string Pad(string s, int width, bool right = false)
	{
		int num = Width(s);
		if (num > width)
		{
			StringBuilder stringBuilder = new StringBuilder();
			int num2 = 0;
			string text = s;
			foreach (char c in text)
			{
				int num3 = ((!IsWide(c)) ? 1 : 2);
				if (num2 + num3 > width - 1)
				{
					break;
				}
				stringBuilder.Append(c);
				num2 += num3;
			}
			s = stringBuilder.Append('…').ToString();
			num = Width(s);
		}
		string text2 = new string(' ', Math.Max(0, width - num));
		if (!right)
		{
			return s + text2;
		}
		return text2 + s;
	}

	public static string C(string text, string code)
	{
		if (!Color)
		{
			return text;
		}
		return $"\u001b[{code}m{text}\u001b[0m";
	}

	public static string Green(string t)
	{
		return C(t, "32");
	}

	public static string Red(string t)
	{
		return C(t, "31");
	}

	public static string Yellow(string t)
	{
		return C(t, "33");
	}

	public static string Gray(string t)
	{
		return C(t, "90");
	}

	public static string Bold(string t)
	{
		return C(t, "1");
	}

	public static string StateText(string state, bool adopted)
	{
		return state switch
		{
			"Running" => adopted ? "● 運行中(接管)" : "● 運行中", 
			"Waiting" => "◎ 等待啟動", 
			"Restarting" => "◎ 等待重啟", 
			"Stopping" => "◇ 停止中", 
			"Exited" => "○ 已結束", 
			"Failed" => "▲ 失敗", 
			_ => "○ 已停止", 
		};
	}

	public static string Colorize(string state, string text)
	{
		switch (state)
		{
		case "Running":
			return Green(text);
		case "Failed":
			return Red(text);
		case "Waiting":
		case "Restarting":
		case "Stopping":
			return Yellow(text);
		default:
			return Gray(text);
		}
	}

	public static string Bytes(long b)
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

	public static string Uptime(double? seconds)
	{
		if (seconds.HasValue)
		{
			double valueOrDefault = seconds.GetValueOrDefault();
			if (!(valueOrDefault <= 0.0))
			{
				TimeSpan timeSpan = TimeSpan.FromSeconds(valueOrDefault);
				if (!(timeSpan.TotalDays >= 1.0))
				{
					if (!(timeSpan.TotalHours >= 1.0))
					{
						return $"{timeSpan.Minutes}分{timeSpan.Seconds}秒";
					}
					return $"{(int)timeSpan.TotalHours}時{timeSpan.Minutes}分";
				}
				return $"{(int)timeSpan.TotalDays}天{timeSpan.Hours}時";
			}
		}
		return "";
	}

	public static string ReadSecret(string prompt)
	{
		Console.Write(prompt);
		if (Console.IsInputRedirected)
		{
			return Console.ReadLine() ?? "";
		}
		StringBuilder stringBuilder = new StringBuilder();
		while (true)
		{
			ConsoleKeyInfo consoleKeyInfo = Console.ReadKey(intercept: true);
			if (consoleKeyInfo.Key == ConsoleKey.Enter)
			{
				break;
			}
			if (consoleKeyInfo.Key == ConsoleKey.Backspace)
			{
				if (stringBuilder.Length > 0)
				{
					stringBuilder.Length--;
				}
			}
			else if (!char.IsControl(consoleKeyInfo.KeyChar))
			{
				stringBuilder.Append(consoleKeyInfo.KeyChar);
			}
		}
		Console.WriteLine();
		return stringBuilder.ToString();
	}
}
