using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace ProcessKeeper.Core;

public static class OutputReader
{
	private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	public static Task PumpAsync(Stream stream, Encoding fallback, bool autoDetect, Action<string> onLine)
	{
		Stream stream2 = stream;
		Encoding fallback2 = fallback;
		Action<string> onLine2 = onLine;
		return Task.Run(async delegate
		{
			byte[] buf = new byte[8192];
			MemoryStream line = new MemoryStream();
			try
			{
				while (true)
				{
					int num = await stream2.ReadAsync(buf.AsMemory(0, buf.Length)).ConfigureAwait(continueOnCapturedContext: false);
					if (num <= 0)
					{
						break;
					}
					for (int i = 0; i < num; i++)
					{
						byte b = buf[i];
						if (b == 10)
						{
							Emit(line, fallback2, autoDetect, onLine2);
						}
						else
						{
							line.WriteByte(b);
							if (line.Length > 65536)
							{
								Emit(line, fallback2, autoDetect, onLine2);
							}
						}
					}
				}
			}
			catch
			{
			}
			if (line.Length > 0)
			{
				Emit(line, fallback2, autoDetect, onLine2);
			}
		});
	}

	private static void Emit(MemoryStream line, Encoding fallback, bool autoDetect, Action<string> onLine)
	{
		Span<byte> span = line.GetBuffer().AsSpan(0, (int)line.Length);
		if (span.Length > 0)
		{
			if (span[span.Length - 1] == 13)
			{
				span = span.Slice(0, span.Length - 1);
			}
		}
		string text = Decode(span, fallback, autoDetect);
		line.SetLength(0L);
		int num = text.LastIndexOf('\r');
		if (num >= 0)
		{
			string text2 = text;
			int num2 = num + 1;
			text = text2.Substring(num2, text2.Length - num2);
		}
		try
		{
			onLine(text);
		}
		catch
		{
		}
	}

	public static string Decode(ReadOnlySpan<byte> bytes, Encoding fallback, bool autoDetect)
	{
		if (!autoDetect)
		{
			return fallback.GetString(bytes);
		}
		bool flag = true;
		ReadOnlySpan<byte> readOnlySpan = bytes;
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			if (readOnlySpan[i] >= 128)
			{
				flag = false;
				break;
			}
		}
		if (flag)
		{
			return Encoding.ASCII.GetString(bytes);
		}
		try
		{
			return StrictUtf8.GetString(bytes);
		}
		catch (DecoderFallbackException)
		{
			return fallback.GetString(bytes);
		}
	}
}
