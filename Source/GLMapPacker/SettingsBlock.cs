using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GLMapPacker;

// A bordered box that groups related settings (Maya, Blender); its rows are laid out by the settings page.
public class SettingsBlock : Panel, IThemeable
{
	public static int Inset => Ui.S(16);

	public SettingsBlock()
	{
		SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, value: true);
		BackColor = Color.Transparent;
	}

	public void ApplyTheme(Palette p)
	{
		Invalidate();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.Clear(GfxUtil.ResolveBack(this));
		GfxUtil.DrawRounded(g, new Rectangle(0, 0, base.Width - 1, base.Height - 1), Ui.S(10), Theme.Current.Border);
	}
}

// One line of code (a run command) in a rounded, monospaced box.
public class CodeLine : Control, IThemeable
{
	public CodeLine()
	{
		SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, value: true);
		BackColor = Color.Transparent;
		base.Height = Ui.S(40);
	}

	public void ApplyTheme(Palette p)
	{
		Invalidate();
	}

	protected override void OnTextChanged(System.EventArgs e)
	{
		base.OnTextChanged(e);
		Invalidate();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Palette p = Theme.Current;
		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.Clear(GfxUtil.ResolveBack(this));
		Rectangle r = new Rectangle(0, 0, base.Width - 1, base.Height - 1);
		GfxUtil.FillRounded(g, r, Ui.S(7), Theme.Mix(p.SurfaceAlt, p.AppBackground, 0.5));
		GfxUtil.DrawRounded(g, r, Ui.S(7), p.Border);
		Rectangle text = new Rectangle(Ui.S(10), 0, base.Width - Ui.S(20), base.Height);
		TextRenderer.DrawText(g, Text, Ui.Mono, text, p.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
	}
}
