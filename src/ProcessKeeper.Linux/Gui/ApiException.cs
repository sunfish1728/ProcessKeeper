using System;

namespace ProcessKeeper.Linux.Gui;

internal sealed class ApiException : Exception
{
	public ApiException(string message)
		: base(message)
	{
	}
}
