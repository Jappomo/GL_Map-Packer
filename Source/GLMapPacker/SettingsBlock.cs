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
