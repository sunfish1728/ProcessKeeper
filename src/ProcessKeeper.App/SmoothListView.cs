using System.Windows.Forms;

namespace ProcessKeeper.App;

internal sealed class SmoothListView : ListView
{
	public SmoothListView()
	{
		DoubleBuffered = true;
		SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, value: true);
	}
}
