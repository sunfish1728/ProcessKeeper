using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace ProcessKeeper.App;

internal static class IconFactory
{
	private static readonly Dictionary<Color, Icon> Cache = new Dictionary<Color, Icon>();

	private static readonly Dictionary<string, Bitmap> Glyphs = new Dictionary<string, Bitmap>();

	public static Icon Get(Color color)
	{
		if (Cache.TryGetValue(color, out Icon value))
		{
			return value;
		}
		using Bitmap bitmap = new Bitmap(32, 32);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.SmoothingMode = SmoothingMode.AntiAlias;
			graphics.Clear(Color.Transparent);
			using GraphicsPath path = RoundRect(new RectangleF(1f, 1f, 30f, 30f), 7f);
			using SolidBrush brush = new SolidBrush(color);
			graphics.FillPath(brush, path);
			using Pen pen = new Pen(Color.White, 3f)
			{
				LineJoin = LineJoin.Round,
				StartCap = LineCap.Round,
				EndCap = LineCap.Round
			};
			graphics.DrawLines(pen, new PointF[6]
			{
				new PointF(5f, 17.6f),
				new PointF(11.5f, 17.6f),
				new PointF(14.4f, 10.2f),
				new PointF(18.2f, 24f),
				new PointF(21.1f, 16f),
				new PointF(27f, 16f)
			});
		}
		value = Icon.FromHandle(bitmap.GetHicon());
		Cache[color] = value;
		return value;
	}

	public static Bitmap Glyph(string kind)
	{
		if (Glyphs.TryGetValue(kind, out Bitmap value))
		{
			return value;
		}
		Bitmap bitmap = new Bitmap(32, 32);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.SmoothingMode = SmoothingMode.AntiAlias;
			graphics.Clear(Color.Transparent);
			if (kind == "web")
			{
				// 地球：網頁管理介面
				using Pen web = P(Ui.Blue, 2.6f);
				graphics.DrawEllipse(web, 3f, 3f, 26f, 26f);
				graphics.DrawEllipse(web, 10f, 3f, 12f, 26f);
				graphics.DrawLine(web, 3.5f, 12f, 28.5f, 12f);
				graphics.DrawLine(web, 3.5f, 20f, 28.5f, 20f);
			}
			else if (kind != null)
			{
				switch (kind.Length)
				{
				default:
					goto end_IL_0022;
				case 4:
					switch (kind[0])
					{
					case 'e':
						if (kind == "edit")
						{
							using (Pen pen4 = P(Color.FromArgb(90, 90, 90), 6f))
							{
								graphics.DrawLine(pen4, 8, 24, 24, 8);
							}
							using SolidBrush brush7 = new SolidBrush(Color.FromArgb(90, 90, 90));
							graphics.FillPolygon(brush7, new PointF[3]
							{
								new PointF(3f, 29f),
								new PointF(5f, 21f),
								new PointF(11f, 27f)
							});
						}
						break;
					case 's':
					{
						if (!(kind == "stop"))
						{
							break;
						}
						using (SolidBrush brush6 = new SolidBrush(Ui.Red))
						{
							using GraphicsPath path3 = RoundRect(new RectangleF(6f, 6f, 20f, 20f), 3f);
							graphics.FillPath(brush6, path3);
						}
						break;
					}
					case 'h':
					{
						if (!(kind == "help"))
						{
							break;
						}
						using (SolidBrush brush5 = new SolidBrush(Ui.Blue))
						{
							graphics.FillEllipse(brush5, 2, 2, 28, 28);
						}
						using (Font font = new Font("Arial", 17f, FontStyle.Bold, GraphicsUnit.Pixel))
						{
							using StringFormat format = new StringFormat
							{
								Alignment = StringAlignment.Center,
								LineAlignment = StringAlignment.Center
							};
							graphics.DrawString("?", font, Brushes.White, new RectangleF(0f, 1f, 32f, 32f), format);
						}
						break;
					}
					}
					goto end_IL_0022;
				case 8:
					switch (kind[1])
					{
					case 't':
						if (kind == "startall")
						{
							using SolidBrush brush4 = new SolidBrush(Ui.Green);
							graphics.FillPolygon(brush4, new PointF[3]
							{
								new PointF(2f, 5f),
								new PointF(16f, 16f),
								new PointF(2f, 27f)
							});
							graphics.FillPolygon(brush4, new PointF[3]
							{
								new PointF(15f, 5f),
								new PointF(29f, 16f),
								new PointF(15f, 27f)
							});
						}
						break;
					case 'e':
					{
						if (!(kind == "settings"))
						{
							break;
						}
						using (Pen pen2 = P(Color.FromArgb(100, 100, 100), 5f))
						{
							for (int i = 0; i < 8; i++)
							{
								double num = (double)i * Math.PI / 4.0;
								graphics.DrawLine(pen2, 16f + (float)Math.Cos(num) * 9f, 16f + (float)Math.Sin(num) * 9f, 16f + (float)Math.Cos(num) * 13f, 16f + (float)Math.Sin(num) * 13f);
							}
							graphics.DrawEllipse(pen2, 8.5f, 8.5f, 15f, 15f);
						}
						break;
					}
					}
					goto end_IL_0022;
				case 7:
					switch (kind[0])
					{
					default:
						goto end_IL_0022;
					case 's':
						if (kind == "stopall")
						{
							using (SolidBrush brush2 = new SolidBrush(Color.FromArgb(150, Ui.Red)))
							{
								using GraphicsPath path = RoundRect(new RectangleF(2f, 2f, 18f, 18f), 3f);
								graphics.FillPath(brush2, path);
							}
							using SolidBrush brush3 = new SolidBrush(Ui.Red);
							using GraphicsPath path2 = RoundRect(new RectangleF(11f, 11f, 19f, 19f), 3f);
							graphics.FillPath(brush3, path2);
						}
						goto end_IL_0022;
					case 'r':
						if (kind == "restart")
						{
							break;
						}
						goto end_IL_0022;
					}
					break;
				case 3:
					if (kind == "add")
					{
						using Pen pen3 = P(Ui.Blue, 5f);
						graphics.DrawLine(pen3, 16, 5, 16, 27);
						graphics.DrawLine(pen3, 5, 16, 27, 16);
					}
					goto end_IL_0022;
				case 6:
					if (kind == "delete")
					{
						using Pen pen = P(Ui.Red, 5f);
						graphics.DrawLine(pen, 7, 7, 25, 25);
						graphics.DrawLine(pen, 25, 7, 7, 25);
					}
					goto end_IL_0022;
				case 5:
					if (kind == "start")
					{
						using SolidBrush brush = new SolidBrush(Ui.Green);
						graphics.FillPolygon(brush, new PointF[3]
						{
							new PointF(8f, 4f),
							new PointF(28f, 16f),
							new PointF(8f, 28f)
						});
					}
					goto end_IL_0022;
				case 10:
					if (kind == "restartall")
					{
						break;
					}
					goto end_IL_0022;
				case 9:
					goto end_IL_0022;
				}
				using (Pen pen5 = P(Ui.Orange, 4.5f))
				{
					graphics.DrawArc(pen5, 6, 6, 20, 20, -60, 290);
				}
				using (SolidBrush brush8 = new SolidBrush(Ui.Orange))
				{
					graphics.FillPolygon(brush8, new PointF[3]
					{
						new PointF(17f, 1f),
						new PointF(28f, 7f),
						new PointF(18f, 14f)
					});
				}
				if (kind == "restartall")
				{
					using SolidBrush brush9 = new SolidBrush(Ui.Orange);
					graphics.FillEllipse(brush9, 12, 12, 8, 8);
				}
			}
			end_IL_0022:;
		}
		Glyphs[kind] = bitmap;
		return bitmap;
		static Pen P(Color c, float w)
		{
			return new Pen(c, w)
			{
				StartCap = LineCap.Round,
				EndCap = LineCap.Round,
				LineJoin = LineJoin.Round
			};
		}
	}

	private static GraphicsPath RoundRect(RectangleF r, float rad)
	{
		GraphicsPath graphicsPath = new GraphicsPath();
		float num = rad * 2f;
		graphicsPath.AddArc(r.X, r.Y, num, num, 180f, 90f);
		graphicsPath.AddArc(r.Right - num, r.Y, num, num, 270f, 90f);
		graphicsPath.AddArc(r.Right - num, r.Bottom - num, num, num, 0f, 90f);
		graphicsPath.AddArc(r.X, r.Bottom - num, num, num, 90f, 90f);
		graphicsPath.CloseFigure();
		return graphicsPath;
	}
}
