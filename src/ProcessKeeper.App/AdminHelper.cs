using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;

namespace ProcessKeeper.App;

internal static class AdminHelper
{
	public static bool IsElevated()
	{
		try
		{
			using WindowsIdentity ntIdentity = WindowsIdentity.GetCurrent();
			return new WindowsPrincipal(ntIdentity).IsInRole(WindowsBuiltInRole.Administrator);
		}
		catch
		{
			return false;
		}
	}

	public static bool RelaunchElevated(string extraArgs)
	{
		try
		{
			Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--relaunch " + extraArgs)
			{
				UseShellExecute = true,
				Verb = "runas"
			});
			return true;
		}
		catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
		{
			return false;
		}
	}
}
