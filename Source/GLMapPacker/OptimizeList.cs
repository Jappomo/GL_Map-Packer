using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GLMapPacker;

// The textures inside a model: a tick to shrink each one, what it is now, what it becomes and the saving.
public class OptimizeList : Control, IThemeable
{
	private List<OptimizeCore.Texture> items = new List<OptimizeCore.Texture>();

	private int scroll;

	private int hover = -1;

	public int SelectedIndex { get; private set; } = -1;

	public string EmptyText { get; set; } = "";

	public event EventHandler SelectionChanged;

	public event EventHandler TicksChanged;

	private static int RowH => Ui.S(62);

	public OptimizeList()
	{
		SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, value: true);
		BackColor = Color.Transparent;
	}

	public void ApplyTheme(Palette p)
	{
		Invalidate();
	}

	public void SetItems(List<OptimizeCore.Texture> list)
	{
		items = list;
		scroll = 0;
		SelectedIndex = list.Count > 0 ? 0 : -1;
		Invalidate();
	}

	private int MaxScroll => Math.Max(0, items.Count * RowH - Ui.S(6) - Height);

	private Rectangle Row(int i) => new Rectangle(0, i * RowH - scroll, Width - 1 - (MaxScroll > 0 ? Ui.S(10) : 0), RowH - Ui.S(6));

	private static Rectangle Box(Rectangle row) => new Rectangle(row.X + Ui.S(10), row.Y + (row.Height - Ui.S(18)) / 2, Ui.S(18), Ui.S(18));

	private int At(Point p)
	{
		int i = (p.Y + scroll) / RowH;
		return p.Y >= 0 && i < items.Count && Row(i).Contains(p) ? i : -1;
	}

	private void Toggle(int i)
	{
		if (items[i].Kept == null)
		{
			items[i].Use = !items[i].Use;
			Invalidate();
			TicksChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	private void SelectRow(int i)
	{
		if (i < 0 || i >= items.Count || i == SelectedIndex)
		{
			return;
		}
		SelectedIndex = i;
		Rectangle r = Row(i);
		ScrollTo(r.Top < 0 ? scroll + r.Top : r.Bottom > Height ? scroll + r.Bottom - Height : scroll);
		Invalidate();
		SelectionChanged?.Invoke(this, EventArgs.Empty);
	}

	private void ScrollTo(int to)
	{
		scroll = Math.Max(0, Math.Min(MaxScroll, to));
		Invalidate();
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
		base.OnMouseDown(e);
		Focus();
		int i = At(e.Location);
		if (i < 0 || e.Button != MouseButtons.Left)
		{
			return;
		}
		if (e.X < Box(Row(i)).Right + Ui.S(8))
		{
			Toggle(i);
		}
		else
		{
			SelectRow(i);
		}
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		base.OnMouseMove(e);
		int i = At(e.Location);
		if (i != hover)
		{
			hover = i;
			Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
			Invalidate();
		}
	}

	protected override void OnMouseLeave(EventArgs e)
	{
		base.OnMouseLeave(e);
		hover = -1;
		Invalidate();
	}

	protected override void OnMouseWheel(MouseEventArgs e)
	{
		base.OnMouseWheel(e);
		ScrollTo(scroll - Math.Sign(e.Delta) * RowH);
	}

	protected override void OnResize(EventArgs e)
	{
		base.OnResize(e);
		ScrollTo(scroll);
	}

	protected override bool IsInputKey(Keys k) => k == Keys.Up || k == Keys.Down || base.IsInputKey(k);

	protected override void OnKeyDown(KeyEventArgs e)
	{
		base.OnKeyDown(e);
		if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
		{
			SelectRow(SelectedIndex + (e.KeyCode == Keys.Up ? -1 : 1));
		}
		else if (e.KeyCode == Keys.Space && SelectedIndex >= 0)
		{
			Toggle(SelectedIndex);
		}
	}

	public static string RoleName(OptimizeCore.Role r) => r == OptimizeCore.Role.Color ? "Color" : r == OptimizeCore.Role.Normal ? "Normal" : "Mask / data";

	protected override void OnPaint(PaintEventArgs e)
	{
		Palette p = Theme.Current;
		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.Clear(GfxUtil.ResolveBack(this));
		if (items.Count == 0)
		{
			TextRenderer.DrawText(g, EmptyText, Ui.Small, ClientRectangle, p.TextMuted, TextFormatFlags.WordBreak);
			return;
		}
		for (int i = 0; i < items.Count; i++)
		{
			Rectangle r = Row(i);
			if (r.Bottom < 0 || r.Top > Height)
			{
				continue;
			}
			OptimizeCore.Texture t = items[i];
			bool selected = i == SelectedIndex, active = t.Use && t.Kept == null;
			GfxUtil.FillRounded(g, r, Ui.S(8), selected ? Theme.Mix(p.SurfaceAlt, p.Accent, 0.18) : i == hover ? Theme.Mix(p.SurfaceAlt, p.Border, 0.5) : p.SurfaceAlt);
			GfxUtil.DrawRounded(g, r, Ui.S(8), selected ? p.Accent : p.Border, Ui.S(selected ? 1.4f : 1f));
			Rectangle box = Box(r);
			GfxUtil.FillRounded(g, box, Ui.S(5), active ? p.Accent : p.Surface);
			GfxUtil.DrawRounded(g, box, Ui.S(5), active ? p.Accent : p.Border, Ui.S(1.2f));
			if (active)
			{
				using Pen pen = new Pen(p.AccentText, Ui.S(2f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
				float s = box.Width / 18f;
				g.DrawLines(pen, new[] { new PointF(box.X + 4.5f * s, box.Y + 9.2f * s), new PointF(box.X + 7.8f * s, box.Y + 12.4f * s), new PointF(box.X + 13.5f * s, box.Y + 5.8f * s) });
			}
			string gain = t.Changes ? "-" + Math.Max(0, 100 - (int)Math.Ceiling(100.0 * t.NewData.Length / t.Data.Length)) + "%" : "";
			int gainW = Ui.S(52), x = box.Right + Ui.S(10), w = r.Right - x - Ui.S(10);
			TextRenderer.DrawText(g, t.Name, Ui.Label, new Rectangle(x, r.Y + Ui.S(7), w - gainW, Ui.S(18)), p.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
			TextRenderer.DrawText(g, gain, Ui.Label, new Rectangle(r.Right - gainW - Ui.S(10), r.Y + Ui.S(7), gainW, Ui.S(18)), p.Accent, TextFormatFlags.Right | TextFormatFlags.NoPadding);
			TextRenderer.DrawText(g, Describe(t), Ui.Small, new Rectangle(x, r.Y + Ui.S(28), w, Ui.S(20)), p.TextMuted, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
		}
		if (MaxScroll > 0)
		{
			int content = items.Count * RowH, thumb = Math.Max(Ui.S(24), Height * Height / content);
			GfxUtil.FillRounded(g, new Rectangle(Width - Ui.S(5), (Height - thumb) * scroll / MaxScroll, Ui.S(4), thumb), Ui.S(2), Theme.Mix(p.Border, p.TextMuted, 0.4));
		}
	}

	// Square textures, the usual case, by one side, so the line fits a narrow window.
	private static string Side(int w, int h) => w == h ? w + " px" : w + "×" + h;

	private static string Describe(OptimizeCore.Texture t)
	{
		if (t.Kept != null)
		{
			return OptimizeCore.Bytes(t.Data.Length) + ", " + t.Kept;
		}
		string before = Side(t.Width, t.Height) + " " + OptimizeCore.FormatName(t.Mime) + " " + OptimizeCore.Bytes(t.Data.Length);
		if (!t.Done)
		{
			return before;
		}
		if (!t.Changes)
		{
			return before + ", kept" + (t.Use && t.Note.Length > 0 ? ": " + t.Note : "");
		}
		string size = t.NewWidth == t.Width && t.NewHeight == t.Height ? "" : Side(t.NewWidth, t.NewHeight) + " ";
		return before + " → " + size + OptimizeCore.FormatName(t.NewMime) + " " + OptimizeCore.Bytes(t.NewData.Length);
	}
}
