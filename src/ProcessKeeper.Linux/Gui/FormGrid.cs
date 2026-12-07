using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProcessKeeper.Linux.Gui;

internal sealed class FormGrid : Grid
{
	public FormGrid()
	{
		base.ColumnDefinitions = new ColumnDefinitions("Auto,*");
		base.Margin = new Thickness(16.0, 12.0, 16.0, 16.0);
	}

	private int Next()
	{
		base.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
		return base.RowDefinitions.Count - 1;
	}

	public T Row<T>(string label, T control, string? hint = null) where T : Control
	{
		int value = Next();
		TextBlock textBlock = new TextBlock
		{
			Text = label,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 6.0, 14.0, 6.0)
		};
		Grid.SetRow(textBlock, value);
		control.Margin = new Thickness(0.0, 4.0);
		Grid.SetRow(control, value);
		Grid.SetColumn(control, 1);
		base.Children.Add(textBlock);
		base.Children.Add(control);
		if (hint != null)
		{
			Hint(hint);
		}
		return control;
	}

	public T Full<T>(T control, string? hint = null) where T : Control
	{
		int value = Next();
		control.Margin = new Thickness(0.0, 5.0);
		Grid.SetRow(control, value);
		Grid.SetColumnSpan(control, 2);
		base.Children.Add(control);
		if (hint != null)
		{
			Hint(hint);
		}
		return control;
	}

	public void Hint(string text)
	{
		int value = Next();
		TextBlock textBlock = Ui.Muted(text);
		textBlock.Margin = new Thickness(0.0, 0.0, 0.0, 6.0);
		Grid.SetRow(textBlock, value);
		Grid.SetColumn(textBlock, 1);
		base.Children.Add(textBlock);
	}

	public void Section(string text)
	{
		int value = Next();
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			FontWeight = FontWeight.Bold,
			Margin = new Thickness(0.0, 14.0, 0.0, 4.0)
		};
		Grid.SetRow(textBlock, value);
		Grid.SetColumnSpan(textBlock, 2);
		base.Children.Add(textBlock);
	}

	public static NumericUpDown Num(decimal min, decimal max, decimal value, decimal increment = 1m, string format = "0")
	{
		return new NumericUpDown
		{
			Minimum = min,
			Maximum = max,
			Value = Math.Clamp(value, min, max),
			Increment = increment,
			FormatString = format,
			Width = 140.0,
			HorizontalAlignment = HorizontalAlignment.Left
		};
	}

	public static StackPanel Inline(params Control[] parts)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 8.0
		};
		foreach (Control control in parts)
		{
			if (control is TextBlock textBlock)
			{
				textBlock.VerticalAlignment = VerticalAlignment.Center;
			}
			stackPanel.Children.Add(control);
		}
		return stackPanel;
	}

	public static TextBlock L(string t)
	{
		return new TextBlock
		{
			Text = t
		};
	}

	public static (Grid panel, TextBox box, Button button) Browse(string? watermark = null)
	{
		Grid grid = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("*,Auto")
		};
		TextBox textBox = new TextBox
		{
			Watermark = watermark,
			FontFamily = Ui.Mono
		};
		Button button = new Button
		{
			Content = "瀏覽…",
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0)
		};
		Grid.SetColumn(button, 1);
		grid.Children.Add(textBox);
		grid.Children.Add(button);
		return (panel: grid, box: textBox, button: button);
	}
}
