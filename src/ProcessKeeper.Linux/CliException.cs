using System;

internal sealed class CliException : Exception
{
	public CliException(string message)
		: base(message)
	{
	}
}
