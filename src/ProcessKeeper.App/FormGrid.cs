using System;
using System.Drawing;
using System.Windows.Forms;

namespace ProcessKeeper.App;

internal sealed class FormGrid : TableLayoutPanel
{
	public FormGrid()
	{
		Dock = DockStyle.Fill;
		base.ColumnCount = 2;
		base.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
		base.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
		AutoScroll = true;
		base.Padding = new Padding(10, 10, 14, 10);
	}

	public T Row<T>(string label, T control, string? hint = null) where T : Control
	{
		Label control2 = new Label
		{
			Text = label,
			AutoSize = true,
			Anchor = AnchorStyles.Left,
			Margin = new Padding(3, 7, 10, 3)
		};
		bool flag = ((control is NumericUpDown || control is FlowLayoutPanel || control is DateTimePicker || control is CheckBox) ? true : false);
		control.Anchor = (flag ? AnchorStyles.Left : (AnchorStyles.Left | AnchorStyles.Right));
		control.Margin = new Padding(3, 4, 3, 2);
		int row = base.RowCount++;
		base.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		base.Controls.Add(control2, 0, row);
		base.Controls.Add(control, 1, row);
		if (hint != null)
		{
			Hint(hint);
		}
		return control;
	}

	public T Full<T>(T control, string? hint = null) where T : Control
	{
		control.Margin = new Padding(3, 6, 3, 2);
		if (!(control is CheckBox))
		{
			control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
		}
		int row = base.RowCount++;
		base.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		base.Controls.Add(control, 0, row);
		SetColumnSpan(control, 2);
		if (hint != null)
		{
			Hint(hint);
		}
		return control;
	}

	public void Finish()
	{
		base.RowCount++;
		base.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
	}

	public Label Hint(string text)
	{
		Label label = new Label
		{
			Text = text,
			AutoSize = true,
			ForeColor = Ui.Gray,
			Margin = new Padding(3, 0, 3, 6),
			MaximumSize = new Size(560, 0)
		};
		int row = base.RowCount++;
		base.RowStyles.Add(new RowStyle(SizeType.AutoSize));
		base.Controls.Add(label, 1, row);
		return label;
	}

	public Label Section(string text)
	{
		Label control = new Label
		{
			Text = text,
			AutoSize = true,
			Font = new Font(Ui.BaseFont, FontStyle.Bold),
			Margin = new Padding(0, 12, 3, 4)
		};
		return Full(control);
	}

	public static (Panel panel, TextBox box, Button button) Browse(string buttonText = "瀏覽…")
	{
		TableLayoutPanel obj = new TableLayoutPanel
		{
			ColumnCount = 2,
			AutoSize = true,
			Height = 30,
			Margin = Padding.Empty,
			ColumnStyles = 
			{
				new ColumnStyle(SizeType.Percent, 100f),
				new ColumnStyle(SizeType.AutoSize)
			}
		};
		TextBox textBox = new TextBox
		{
			Dock = DockStyle.Fill,
			Margin = new Padding(0, 1, 4, 0)
		};
		Button button = new Button
		{
			Text = buttonText,
			AutoSize = true,
			Margin = Padding.Empty
		};
		obj.Controls.Add(textBox, 0, 0);
		obj.Controls.Add(button, 1, 0);
		return (panel: obj, box: textBox, button: button);
	}

	public static NumericUpDown Num(decimal min, decimal max, decimal value, int decimals = 0)
	{
		return new NumericUpDown
		{
			Minimum = min,
			Maximum = max,
			Value = Math.Clamp(value, min, max),
			DecimalPlaces = decimals,
			Width = 90,
			Anchor = AnchorStyles.Left,
			TextAlign = HorizontalAlignment.Right
		};
	}

	public static FlowLayoutPanel Inline(params Control[] parts)
	{
		FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
		{
			AutoSize = true,
			WrapContents = false,
			Margin = Padding.Empty
		};
		foreach (Control control in parts)
		{
			if (control is Label label)
			{
				label.AutoSize = true;
				label.Margin = new Padding(2, 6, 2, 0);
			}
			else
			{
				control.Margin = new Padding(2, 2, 2, 2);
			}
			flowLayoutPanel.Controls.Add(control);
		}
		return flowLayoutPanel;
	}

	public static Label L(string text)
	{
		return new Label
		{
			Text = text,
			AutoSize = true
		};
	}
}
