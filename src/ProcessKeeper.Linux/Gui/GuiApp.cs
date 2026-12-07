using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace ProcessKeeper.Linux.Gui;

internal sealed class GuiApp : Application
{
	public override void Initialize()
	{
		base.Styles.Add(new FluentTheme());
		base.RequestedThemeVariant = ThemeVariant.Default;
	}

	public override void OnFrameworkInitializationCompleted()
	{
		if (base.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime classicDesktopStyleApplicationLifetime)
		{
			classicDesktopStyleApplicationLifetime.MainWindow = new MainWindow(GuiEntry.DataDir);
		}
		base.OnFrameworkInitializationCompleted();
	}
}
