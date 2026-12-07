using System;
using System.Runtime.InteropServices;
using ProcessKeeper.Linux;

internal static class SslCheck
{
	public static bool Ok()
	{
		if (Environment.GetEnvironmentVariable("PK_SKIP_SSL_CHECK") == "1")
		{
			return true;
		}
		if (Found())
		{
			return true;
		}
		Console.Error.WriteLine(Term.Red("錯誤：這台電腦缺少 OpenSSL 函式庫（libssl），ProcessKeeper 需要它才能執行。"));
		Console.Error.WriteLine("請先安裝：");
		Console.Error.WriteLine("  Ubuntu 24.04 以後：sudo apt install libssl3t64");
		Console.Error.WriteLine("  Ubuntu / Debian / 樹莓派 OS：sudo apt install libssl3");
		Console.Error.WriteLine("  Fedora / RHEL：sudo dnf install openssl-libs");
		Console.Error.WriteLine("  Alpine：sudo apk add libssl3");
		Console.Error.WriteLine(Term.Gray("（如果確定已經安裝，可設定環境變數 PK_SKIP_SSL_CHECK=1 略過這個檢查）"));
		return false;
	}

	private static bool Found()
	{
		string[] array = new string[6] { "libssl.so.3", "libssl.so.1.1", "libssl.so.1.0.2", "libssl.so.1.0.0", "libssl.so.10", "libssl.so" };
		string[] array2 = array;
		foreach (string libraryPath in array2)
		{
			if (NativeLibrary.TryLoad(libraryPath, out var handle))
			{
				NativeLibrary.Free(handle);
				return true;
			}
		}
		return false;
	}
}
