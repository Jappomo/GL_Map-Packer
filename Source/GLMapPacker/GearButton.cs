using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GLMapPacker;

// Round header button with a gear; filled with the accent while the settings page is open.
public class GearButton : Control, IThemeable
{
	private readonly Tween hover;

	private bool active;

	public bool Active
	{
		get
		{
			return active;
		}
		set
		{
			active = value;
			Invalidate();
		}
	}

	public GearButton()
	{
		hover = new Tween(this, 120f);
		SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, value: true);
		BackColor = Color.Transparent;
		Cursor = Cursors.Hand;
		base.Size = Ui.S(38, 38);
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
		Palette p = Theme.Current;
		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.Clear(GfxUtil.ResolveBack(this));
		Rectangle r = new Rectangle(0, 0, base.Width - 1, base.Height - 1);
		int radius = Ui.S(10);
		Color fill = active ? p.Accent : Theme.Mix(p.SurfaceAlt, Theme.Mix(p.SurfaceAlt, p.Accent, 0.25), hover.Value);
		GfxUtil.FillRounded(g, r, radius, fill);
		if (!active)
		{
			GfxUtil.DrawRounded(g, r, radius, p.Border);
		}
		Color ink = active ? p.AccentText : Theme.Mix(p.TextMuted, p.Text, hover.Value);
		float cx = base.Width / 2f;
		float cy = base.Height / 2f;
		float outer = Ui.S(9.5f);
		float inner = Ui.S(7f);
		float hole = Ui.S(3f);
		// Eight teeth: alternate between the outer and inner radius, with flat tops.
		using GraphicsPath gear = new GraphicsPath();
		const int teeth = 8;
		PointF[] pts = new PointF[teeth * 4];
		for (int i = 0; i < teeth; i++)
		{
			double a = i * Math.PI * 2.0 / teeth;
			double half = Math.PI / teeth;
			double tip = half * 0.45;
			pts[i * 4] = Polar(cx, cy, inner, a - half * 0.95);
			pts[i * 4 + 1] = Polar(cx, cy, outer, a - tip);
			pts[i * 4 + 2] = Polar(cx, cy, outer, a + tip);
			pts[i * 4 + 3] = Polar(cx, cy, inner, a + half * 0.95);
		}
		gear.AddPolygon(pts);
		gear.AddEllipse(cx - hole, cy - hole, hole * 2f, hole * 2f);
		gear.FillMode = FillMode.Alternate;
		using SolidBrush brush = new SolidBrush(ink);
		g.FillPath(brush, gear);
	}

	private static PointF Polar(float cx, float cy, float r, double a)
	{
		return new PointF(cx + (float)(Math.Cos(a) * r), cy + (float)(Math.Sin(a) * r));
	}
}
