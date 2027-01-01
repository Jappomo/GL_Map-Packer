using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GLMapPacker;

// Vertical list of settings sections; the selected one gets the accent pill, like the tab strip.
public class SettingsNav : Control, IThemeable
{
	private string[] items = new string[0];

	private int selected;

	private int hoverIndex = -1;

	private readonly System.Collections.Generic.List<int> shown = new System.Collections.Generic.List<int>();

	public int ItemHeight => Ui.S(38);

	// A hidden section leaves the list; the others keep their index.
	public void SetHidden(int index, bool value)
	{
		if (value && shown.Count > 1 && shown.Remove(index))
		{
			base.Height = shown.Count * ItemHeight;
			if (selected == index)
			{
				SelectedIndex = shown[0];
			}
			Invalidate();
		}
	}

	public string[] Items
	{
		get
		{
			return items;
		}
		set
		{
			items = value ?? new string[0];
			shown.Clear();
			for (int i = 0; i < items.Length; i++) shown.Add(i);
			base.Height = items.Length * ItemHeight;
			Invalidate();
		}
	}

	public int SelectedIndex
	{
		get
		{
			return selected;
		}
		set
		{
			if (value != selected)
			{
				selected = value;
				Invalidate();
				SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
			}
		}
	}

	public event EventHandler SelectedIndexChanged;

	public SettingsNav()
	{
		SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, value: true);
		BackColor = Color.Transparent;
		Cursor = Cursors.Hand;
	}

	public void ApplyTheme(Palette p)
	{
		Invalidate();
	}

	private int IndexAt(int y)
	{
		int i = y / ItemHeight;
		return y < 0 || i >= shown.Count ? -1 : shown[i];
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		int i = IndexAt(e.Y);
		if (i != hoverIndex)
		{
			hoverIndex = i;
			Invalidate();
		}
		base.OnMouseMove(e);
	}

	protected override void OnMouseLeave(EventArgs e)
	{
		hoverIndex = -1;
		Invalidate();
		base.OnMouseLeave(e);
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
		int i = IndexAt(e.Y);
		if (i >= 0)
		{
			SelectedIndex = i;
		}
		base.OnMouseDown(e);
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Palette p = Theme.Current;
		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.Clear(GfxUtil.ResolveBack(this));
		int radius = Ui.S(8);
		for (int n = 0; n < shown.Count; n++)
		{
			int i = shown[n];
			Rectangle r = new Rectangle(0, n * ItemHeight + Ui.S(2), base.Width - 1, ItemHeight - Ui.S(4));
			Color fore = p.Text;
			if (i == selected)
			{
				GfxUtil.FillRounded(g, r, radius, p.Accent);
				fore = p.AccentText;
			}
			else if (i == hoverIndex)
			{
				GfxUtil.FillRounded(g, r, radius, Theme.Mix(p.Surface, p.Text, 0.06));
			}
			Rectangle text = new Rectangle(r.X + Ui.S(14), r.Y, r.Width - Ui.S(20), r.Height);
			TextRenderer.DrawText(g, items[i], i == selected ? Ui.Strong : Ui.Body, text, fore, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
		}
	}
}
