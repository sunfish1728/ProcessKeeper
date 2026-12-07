using System.Collections.Generic;

internal sealed class Args
{
	public string Command = "run";

	public readonly List<string> Positional = new List<string>();

	private readonly Dictionary<string, string?> _named = new Dictionary<string, string>();

	private static readonly HashSet<string> Flags = new HashSet<string> { "system", "autostart", "no-restart", "start", "follow", "f", "y", "yes", "hidden-output-off" };

	public static Args Parse(string[] argv)
	{
		Args args = new Args();
		bool flag = false;
		for (int i = 0; i < argv.Length; i++)
		{
			string text = argv[i];
			if (text.StartsWith("--") || (text.StartsWith('-') && text.Length == 2 && !char.IsDigit(text[1])))
			{
				string text2 = text.TrimStart('-');
				string text3 = null;
				int num = text2.IndexOf('=');
				if (num > 0)
				{
					string text4 = text2;
					int num2 = num + 1;
					text3 = text4.Substring(num2, text4.Length - num2);
					text2 = text2.Substring(0, num);
				}
				else if (!Flags.Contains(text2) && i + 1 < argv.Length)
				{
					text3 = argv[++i];
				}
				bool flag2 = !flag;
				bool flag3 = flag2;
				if (flag3)
				{
					bool flag4;
					switch (text2)
					{
					case "help":
					case "h":
					case "version":
					case "v":
						flag4 = true;
						break;
					default:
						flag4 = false;
						break;
					}
					flag3 = flag4;
				}
				if (flag3)
				{
					args.Command = text;
					flag = true;
				}
				else
				{
					args._named[text2] = text3 ?? "true";
				}
			}
			else if (!flag)
			{
				args.Command = text.ToLowerInvariant();
				flag = true;
			}
			else
			{
				args.Positional.Add(text);
			}
		}
		return args;
	}

	public string? Get(string key)
	{
		if (!_named.TryGetValue(key, out string value))
		{
			return null;
		}
		return value;
	}

	public bool Has(string key)
	{
		return _named.ContainsKey(key);
	}

	public int GetInt(string key, int def)
	{
		if (!int.TryParse(Get(key), out var result))
		{
			return def;
		}
		return result;
	}
}
