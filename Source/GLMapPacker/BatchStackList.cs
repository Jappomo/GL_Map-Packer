using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace GLMapPacker;

// The batch operation stack: one row per step with a drag grip, its number, title and summary,
// an on/off switch and × to remove. Steps run top to bottom; drag a row to reorder.
public class BatchStackList : Control, IThemeable
{
	private enum Part
	{
		None,
		Row,
		Toggle,
		Remove
	}

	private List<BatchCore.Op> ops = new List<BatchCore.Op>();

	private int scroll;

	private int hoverRow = -1;

	private Part hoverPart;

	private int pressIndex = -1;

	private Point pressPoint;

	private bool dragging;

	private int dragY;

	private int grabOffset;

	private int insertIndex;

	private readonly Timer autoScroll;

	private BatchCore.Op selected;

	public BatchCore.Op Selected
	{
		get
		{
			return selected;
		}
		set
		{
			if (selected != value)
			{
				selected = value;
				EnsureVisible(value);
				Invalidate();
				SelectionChanged?.Invoke(this, EventArgs.Empty);
			}
		}
	}

	// Order, on/off or removal changed.
	public event EventHandler StackChanged;

	public event EventHandler SelectionChanged;

	private static int RowH => Ui.S(60);

	public BatchStackList()
	{
		SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, value: true);
		BackColor = Color.Transparent;
		autoScroll = new Timer
		{
			Interval = 30
		};
		autoScroll.Tick += delegate
		{
			AutoScrollStep();
		};
	}

	public void SetOps(List<BatchCore.Op> list)
	{
		ops = list;
		if (selected != null && !ops.Contains(selected))
		{
			Selected = null;
		}
		ClampScroll();
		Invalidate();
	}

	public void ApplyTheme(Palette p)
	{
		Invalidate();
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			autoScroll.Dispose();
		}
		base.Dispose(disposing);
	}

	private int MaxScroll => Math.Max(0, ops.Count * RowH - base.Height);

	private void ClampScroll()
	{
		scroll = Math.Max(0, Math.Min(scroll, MaxScroll));
	}

	private void EnsureVisible(BatchCore.Op op)
	{
		int i = ops.IndexOf(op);
		if (i < 0)
		{
			return;
		}
		if (i * RowH < scroll)
		{
			scroll = i * RowH;
		}
		else if ((i + 1) * RowH > scroll + base.Height)
		{
			scroll = (i + 1) * RowH - base.Height;
		}
		ClampScroll();
	}

	private Rectangle SlotRect(int slot)
	{
		return new Rectangle(0, slot * RowH - scroll, base.Width - 1, RowH - Ui.S(6));
	}

	private static Rectangle RemoveRect(Rectangle row)
	{
		int s = Ui.S(24);
		return new Rectangle(row.Right - s - Ui.S(8), row.Y + (row.Height - s) / 2, s, s);
	}

	private static Rectangle ToggleRect(Rectangle row)
	{
		Rectangle rm = RemoveRect(row);
		return new Rectangle(rm.X - Ui.S(38), row.Y + (row.Height - Ui.S(18)) / 2, Ui.S(32), Ui.S(18));
	}

	private Part HitTest(Point p, out int row)
	{
		row = (p.Y + scroll) / RowH;
		if (row < 0 || row >= ops.Count || p.Y < 0)
		{
			row = -1;
			return Part.None;
		}
		Rectangle r = SlotRect(row);
		if (RemoveRect(r).Contains(p))
		{
			return Part.Remove;
		}
		if (Rectangle.Inflate(ToggleRect(r), Ui.S(3), Ui.S(6)).Contains(p))
		{
			return Part.Toggle;
		}
		return r.Contains(p) ? Part.Row : Part.None;
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
		Focus();
		if (e.Button != MouseButtons.Left)
		{
			base.OnMouseDown(e);
			return;
		}
		Part part = HitTest(e.Location, out var row);
		if (row >= 0)
		{
			BatchCore.Op op = ops[row];
			switch (part)
			{
			case Part.Remove:
				ops.RemoveAt(row);
				if (selected == op)
				{
					Selected = ops.Count == 0 ? null : ops[Math.Min(row, ops.Count - 1)];
				}
				ClampScroll();
				Changed();
				break;
			case Part.Toggle:
				op.Enabled = !op.Enabled;
				Changed();
				break;
			case Part.Row:
				pressIndex = row;
				pressPoint = e.Location;
				grabOffset = e.Y - SlotRect(row).Y;
				base.Capture = true;
				break;
			}
		}
		base.OnMouseDown(e);
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		if (pressIndex >= 0 && !dragging && Math.Abs(e.Y - pressPoint.Y) > Ui.S(5))
		{
			dragging = true;
			Cursor = Cursors.SizeNS;
			autoScroll.Start();
		}
		if (dragging)
		{
			dragY = e.Y;
			UpdateInsertIndex();
			Invalidate();
			base.OnMouseMove(e);
			return;
		}
		Part part = HitTest(e.Location, out var row);
		if (row != hoverRow || part != hoverPart)
		{
			hoverRow = row;
			hoverPart = part;
			Invalidate();
		}
		Cursor = part == Part.None ? Cursors.Default : (part == Part.Row ? Cursors.SizeNS : Cursors.Hand);
		base.OnMouseMove(e);
	}

	protected override void OnMouseUp(MouseEventArgs e)
	{
		if (dragging)
		{
			BatchCore.Op moved = ops[pressIndex];
			ops.RemoveAt(pressIndex);
			ops.Insert(Math.Max(0, Math.Min(ops.Count, insertIndex)), moved);
			EndDrag();
			Selected = moved;
			Changed();
		}
		else if (pressIndex >= 0)
		{
			BatchCore.Op op = ops[pressIndex];
			EndDrag();
			Selected = op;
		}
		base.OnMouseUp(e);
	}

	protected override void OnLostFocus(EventArgs e)
	{
		if (dragging)
		{
			EndDrag();
			Invalidate();
		}
		base.OnLostFocus(e);
	}

	private void EndDrag()
	{
		dragging = false;
		pressIndex = -1;
		autoScroll.Stop();
		base.Capture = false;
		Cursor = Cursors.Default;
	}

	private void UpdateInsertIndex()
	{
		int centre = dragY - grabOffset + (RowH - Ui.S(6)) / 2 + scroll;
		insertIndex = Math.Max(0, Math.Min(ops.Count - 1, centre / RowH));
	}

	private void AutoScrollStep()
	{
		if (!dragging)
		{
			return;
		}
		int edge = Ui.S(28);
		int step = dragY < edge ? -Ui.S(8) : (dragY > base.Height - edge ? Ui.S(8) : 0);
		if (step != 0)
		{
			int old = scroll;
			scroll += step;
			ClampScroll();
			if (scroll != old)
			{
				UpdateInsertIndex();
				Invalidate();
			}
		}
	}

	protected override void OnMouseLeave(EventArgs e)
	{
		hoverRow = -1;
		hoverPart = Part.None;
		Invalidate();
		base.OnMouseLeave(e);
	}

	private void Changed()
	{
		Invalidate();
		StackChanged?.Invoke(this, EventArgs.Empty);
	}

	protected override void OnMouseWheel(MouseEventArgs e)
	{
		scroll -= Math.Sign(e.Delta) * RowH;
		ClampScroll();
		Invalidate();
		base.OnMouseWheel(e);
	}

	protected override void OnResize(EventArgs e)
	{
		ClampScroll();
		base.OnResize(e);
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Palette p = Theme.Current;
		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.Clear(GfxUtil.ResolveBack(this));
		if (ops.Count == 0)
		{
			Rectangle r = new Rectangle(0, 0, base.Width - 1, base.Height - 1);
			GfxUtil.DrawRounded(g, Rectangle.Inflate(r, -Ui.S(2), -Ui.S(2)), Ui.S(10), Theme.Mix(p.Border, p.TextMuted, 0.35), Ui.S(1.2f), dashed: true);
			TextRenderer.DrawText(g, "No steps yet", Ui.Strong, new Rectangle(0, r.Height / 2 - Ui.S(22), r.Width, Ui.S(22)), p.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
			TextRenderer.DrawText(g, "Add an operation above; steps run top to bottom", Ui.Small, new Rectangle(Ui.S(8), r.Height / 2, r.Width - Ui.S(16), Ui.S(20)), p.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
			return;
		}
		if (!dragging)
		{
			for (int i = 0; i < ops.Count; i++)
			{
				PaintRow(g, p, ops[i], i, SlotRect(i), floating: false);
			}
		}
		else
		{
			BatchCore.Op moving = ops[pressIndex];
			List<BatchCore.Op> rest = ops.Where(x => x != moving).ToList();
			for (int k = 0; k < rest.Count; k++)
			{
				int slot = k < insertIndex ? k : k + 1;
				PaintRow(g, p, rest[k], slot, SlotRect(slot), floating: false);
			}
			GfxUtil.DrawRounded(g, SlotRect(insertIndex), Ui.S(8), p.Accent, Ui.S(1.5f), dashed: true);
			Rectangle floatRect = new Rectangle(0, dragY - grabOffset, base.Width - 1, RowH - Ui.S(6));
			using (SolidBrush shadow = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
			{
				using GraphicsPath path = GfxUtil.RoundedRect(new Rectangle(floatRect.X + Ui.S(2), floatRect.Y + Ui.S(4), floatRect.Width, floatRect.Height), Ui.S(8));
				g.FillPath(shadow, path);
			}
			PaintRow(g, p, moving, insertIndex, floatRect, floating: true);
		}
		if (ops.Count * RowH > base.Height)
		{
			int thumbH = Math.Max(Ui.S(20), base.Height * base.Height / (ops.Count * RowH));
			int thumbY = (base.Height - thumbH) * scroll / Math.Max(1, MaxScroll);
			GfxUtil.FillRounded(g, new Rectangle(base.Width - Ui.S(4), thumbY, Ui.S(3), thumbH), Ui.S(1), Theme.Mix(p.Border, p.TextMuted, 0.4));
		}
	}

	private void PaintRow(Graphics g, Palette p, BatchCore.Op op, int position, Rectangle row, bool floating)
	{
		if (row.Bottom < 0 || row.Top > base.Height)
		{
			return;
		}
		int index = ops.IndexOf(op);
		bool sel = op == selected;
		bool hover = !dragging && index == hoverRow;
		Color fill = floating ? Theme.Mix(p.SurfaceAlt, p.Accent, 0.12) : (sel ? Theme.Mix(p.SurfaceAlt, p.Accent, 0.16) : (hover ? Theme.Mix(p.SurfaceAlt, p.Text, 0.04) : p.SurfaceAlt));
		GfxUtil.FillRounded(g, row, Ui.S(8), fill);
		GfxUtil.DrawRounded(g, row, Ui.S(8), (sel || floating) ? p.Accent : p.Border, floating ? Ui.S(1.5f) : 1f);
		using (SolidBrush dots = new SolidBrush(Theme.Mix(p.TextMuted, fill, hover || floating ? 0.1 : 0.45)))
		{
			float gx = row.X + Ui.S(10);
			float gy = row.Y + (row.Height - Ui.S(13f)) / 2f;
			float d = Ui.S(3f);
			for (int c = 0; c < 2; c++)
			{
				for (int r = 0; r < 3; r++)
				{
					g.FillEllipse(dots, gx + c * Ui.S(5f), gy + r * Ui.S(5f), d, d);
				}
			}
		}
		Color text = op.Enabled ? p.Text : p.TextMuted;
		Rectangle badge = new Rectangle(row.X + Ui.S(24), row.Y + (row.Height - Ui.S(22)) / 2, Ui.S(22), Ui.S(22));
		using (SolidBrush b = new SolidBrush(op.Enabled ? p.Accent : Theme.Mix(p.SurfaceAlt, p.TextMuted, 0.5)))
		{
			g.FillEllipse(b, badge);
		}
		TextRenderer.DrawText(g, (position + 1).ToString(), Ui.Label, badge, op.Enabled ? p.AccentText : Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
		Rectangle toggle = ToggleRect(row);
		int textX = badge.Right + Ui.S(10);
		int textW = toggle.X - Ui.S(8) - textX;
		TextRenderer.DrawText(g, op.Title + (op.Enabled ? "" : "  (off)"), Ui.Strong, new Rectangle(textX, row.Y + Ui.S(8), textW, Ui.S(22)), text, TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
		TextRenderer.DrawText(g, op.Summary, Ui.Small, new Rectangle(textX, row.Y + Ui.S(29), textW, Ui.S(18)), p.TextMuted, TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
		// On/off switch.
		Color track = op.Enabled ? p.Accent : Theme.Mix(p.SurfaceAlt, p.TextMuted, 0.35);
		GfxUtil.FillRounded(g, toggle, toggle.Height / 2, track);
		int knob = toggle.Height - Ui.S(4);
		int kx = op.Enabled ? toggle.Right - Ui.S(2) - knob : toggle.X + Ui.S(2);
		using (SolidBrush kb = new SolidBrush(Color.White))
		{
			g.FillEllipse(kb, kx, toggle.Y + Ui.S(2), knob, knob);
		}
		Rectangle rm = RemoveRect(row);
		bool hr = hover && hoverPart == Part.Remove;
		if (hr)
		{
			using SolidBrush hb = new SolidBrush(Theme.Mix(fill, p.Danger, 0.2));
			g.FillEllipse(hb, rm);
		}
		using Pen pen = new Pen(hr ? p.Danger : p.TextMuted, Ui.S(1.4f));
		float cc = Ui.S(4f);
		float mx = rm.X + rm.Width / 2f;
		float my = rm.Y + rm.Height / 2f;
		g.DrawLine(pen, mx - cc, my - cc, mx + cc, my + cc);
		g.DrawLine(pen, mx + cc, my - cc, mx - cc, my + cc);
	}
}
