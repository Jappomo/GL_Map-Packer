using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;

namespace GLMapPacker;

// The Map Packer wordmark (About page). The embedded PNG is a one-colour alpha mask, drawn in the
// theme's text colour so it reads on dark and light themes alike.
public class LogoView : Control, IThemeable
{
	private static Bitmap mask;

	private Bitmap tinted;

	private Color tint;

	public LogoView()
	{
		SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, value: true);
		BackColor = Color.Transparent;
		base.Height = Ui.S(104);
	}

	private static Bitmap Mask()
	{
		if (mask == null)
		{
			using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("GLMapPacker.Logo.png");
			if (s != null)
			{
				using Image img = Image.FromStream(s);
				mask = new Bitmap(img);
			}
		}
		return mask;
	}

	public void ApplyTheme(Palette p)
	{
		Invalidate();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Graphics g = e.Graphics;
		g.Clear(GfxUtil.ResolveBack(this));
		Bitmap m = Mask();
		if (m == null)
		{
			return;
		}
		Color c = Theme.Current.Text;
		if (tinted == null || tint != c)
		{
			tinted?.Dispose();
			tinted = new Bitmap(m.Width, m.Height, PixelFormat.Format32bppArgb);
			ColorMatrix cm = new ColorMatrix(new float[5][]
			{
				new float[5],
				new float[5],
				new float[5],
				new float[5] { 0f, 0f, 0f, 1f, 0f },
				new float[5] { c.R / 255f, c.G / 255f, c.B / 255f, 0f, 1f }
			});
			using ImageAttributes ia = new ImageAttributes();
			ia.SetColorMatrix(cm);
			using Graphics tg = Graphics.FromImage(tinted);
			tg.DrawImage(m, new Rectangle(0, 0, m.Width, m.Height), 0, 0, m.Width, m.Height, GraphicsUnit.Pixel, ia);
			tint = c;
		}
		int h = base.Height;
		int w = (int)Math.Round((double)h * m.Width / m.Height);
		g.InterpolationMode = InterpolationMode.HighQualityBicubic;
		g.PixelOffsetMode = PixelOffsetMode.HighQuality;
		g.DrawImage(tinted, new Rectangle(0, 0, Math.Min(w, base.Width), h), 0, 0, Math.Min(w, base.Width) * m.Width / Math.Max(1, w), m.Height, GraphicsUnit.Pixel);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			tinted?.Dispose();
		}
		base.Dispose(disposing);
	}
}
