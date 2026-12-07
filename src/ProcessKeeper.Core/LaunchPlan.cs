using System.Diagnostics;
using System.Text;

namespace ProcessKeeper.Core;

public sealed class LaunchPlan
{
	public required ProcessStartInfo StartInfo { get; init; }

	public bool CaptureOutput { get; init; }

	public Encoding OutputEncoding { get; init; } = Encoding.UTF8;


	public bool AutoDetectEncoding { get; init; }

	public required string Display { get; init; }
}
