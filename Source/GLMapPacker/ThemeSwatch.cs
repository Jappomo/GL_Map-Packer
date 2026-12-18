using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GLMapPacker;

// A clickable miniature of a theme: its background, a card, an accent pill and text lines, with the name below.
public class ThemeSwatch : Control, IThemeable
{
	private readonly Tween hover;

	private bool selected;

	public Palette Palette { get; }

	public bool Selected
	{
		get
		{
			return selected;
		}
		set
		{
			selected = value;
			Invalidate();
		}
	}

	public ThemeSwatch(Palette palette)
	{
		Palette = palette;
		hover = new Tween(this, 120f);
		SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, value: true);
		BackColor = Color.Transparent;
		Cursor = Cursors.Hand;
		base.Height = Ui.S(104);
	}

	public void ApplyTheme(Palette p)
	{
		Invalidate();
	}

	protected override void OnMouseEnter(EventArgs e)
	{
		hover.To(1f);
		base.OnMouseEnter(e);
	}

	protected override void OnMouseLeave(EventArgs e)
	{
		hover.To(0f);
		base.OnMouseLeave(e);
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Palette ui = Theme.Current;
		Palette t = Palette;
		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.Clear(GfxUtil.ResolveBack(this));
		int labelH = Ui.S(24);
		Rectangle frame = new Rectangle(1, 1, base.Width - 3, base.Height - labelH - 2);
		int radius = Ui.S(10);
		// Preview: app background with a card, an accent pill and a few text lines.
		GfxUtil.FillRounded(g, frame, radius, t.AppBackground);
		Rectangle card = new Rectangle(frame.X + Ui.S(10), frame.Y + Ui.S(10), frame.Width - Ui.S(20), frame.Height - Ui.S(20));
		GfxUtil.FillRounded(g, card, Ui.S(6), t.Surface);
		GfxUtil.DrawRounded(g, card, Ui.S(6), t.Border);
		int lineH = Ui.S(5);
		using (SolidBrush text = new SolidBrush(t.Text))
		{
			g.FillRectangle(text, card.X + Ui.S(10), card.Y + Ui.S(10), card.Width * 45 / 100, lineH);
		}
		using (SolidBrush muted = new SolidBrush(t.TextMuted))
		{
			g.FillRectangle(muted, card.X + Ui.S(10), card.Y + Ui.S(21), card.Width * 30 / 100, lineH - Ui.S(1));
		}
		Rectangle pill = new Rectangle(card.X + Ui.S(10), card.Bottom - Ui.S(18), card.Width * 40 / 100, Ui.S(10));
		GfxUtil.FillRounded(g, pill, pill.Height / 2, t.Accent);
		Rectangle alt = new Rectangle(pill.Right + Ui.S(6), pill.Y, card.Width * 25 / 100, pill.Height);
		GfxUtil.FillRounded(g, alt, alt.Height / 2, t.SurfaceAlt);
		// Outline: accent when chosen, a hint of it on hover.
		Color border = selected ? ui.Accent : Theme.Mix(ui.Border, ui.Accent, hover.Value * 0.6);
		using (Pen pen = new Pen(border, selected ? Ui.S(2f) : Ui.S(1f)))
		{
			using GraphicsPath path = GfxUtil.RoundedRect(frame, radius);
			g.DrawPath(pen, path);
		}
		Rectangle label = new Rectangle(0, base.Height - labelH, base.Width, labelH);
		if (selected)
		{
			// Check mark in an accent dot before the name.
			int d = Ui.S(14);
			Size ts = TextRenderer.MeasureText(t.Name, Ui.Small);
			int x = (base.Width - ts.Width - d - Ui.S(6)) / 2;
			Rectangle dot = new Rectangle(x, label.Y + (labelH - d) / 2, d, d);
			using (SolidBrush b = new SolidBrush(ui.Accent))
			{
				g.FillEllipse(b, dot);
			}
			using (Pen check = new Pen(ui.AccentText, Ui.S(1.6f)))
			{
				check.StartCap = LineCap.Round;
				check.EndCap = LineCap.Round;
				g.DrawLines(check, new PointF[3]
				{
					new PointF(dot.X + d * 0.28f, dot.Y + d * 0.52f),
					new PointF(dot.X + d * 0.45f, dot.Y + d * 0.68f),
					new PointF(dot.X + d * 0.74f, dot.Y + d * 0.34f)
				});
			}
			TextRenderer.DrawText(g, t.Name, Ui.Small, new Point(dot.Right + Ui.S(6), label.Y + (labelH - ts.Height) / 2), ui.Text, TextFormatFlags.NoPrefix);
		}
		else
		{
			TextRenderer.DrawText(g, t.Name, Ui.Small, label, ui.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
		}
	}
}
