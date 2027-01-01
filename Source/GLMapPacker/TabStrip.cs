using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GLMapPacker;

// Segmented tab control: the selected pill slides to the clicked tab.
public class TabStrip : Control, IThemeable
{
	private string[] tabs = new string[0];

	private int selected;

	private int hoverIndex = -1;

	private readonly Tween slide;

	private readonly System.Collections.Generic.HashSet<int> hidden = new System.Collections.Generic.HashSet<int>();

	private int Inset => Ui.S(4);

	// Hidden tabs keep their index but take no room.
	public void SetHidden(int index, bool value)
	{
		if (value ? hidden.Add(index) : hidden.Remove(index))
		{
			slide.Snap(Place(selected));
			Invalidate();
		}
	}

	public int FirstVisible
	{
		get
		{
			for (int i = 0; i < tabs.Length; i++)
			{
				if (!hidden.Contains(i)) return i;
			}
			return 0;
		}
	}

	// Position among the visible tabs.
	private int Place(int index)
	{
		int n = 0;
		for (int i = 0; i < index; i++)
		{
			if (!hidden.Contains(i)) n++;
		}
		return n;
	}

	private int VisibleCount => tabs.Length - hidden.Count;

	public string[] Tabs
	{
		get
		{
			return tabs;
		}
		set
		{
			tabs = value ?? new string[0];
			base.Width = PreferredWidth;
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
				// -1 shows no selected tab (the settings page is open); coming back, the pill appears in place.
				bool fromNone = selected < 0;
				selected = value;
				if (value < 0)
				{
					Invalidate();
				}
				else if (fromNone)
				{
					slide.Snap(Place(value));
				}
				else
				{
					slide.To(Place(value));
				}
				if (this.SelectedIndexChanged != null)
				{
					this.SelectedIndexChanged(this, EventArgs.Empty);
				}
			}
		}
	}

	public int PillWidth { get; set; }

	// Index of the tab that sits after a small dotted separator (-1 for none).
	public int SeparatorBefore { get; set; } = -1;

	private bool HasSeparator => SeparatorBefore > 0 && SeparatorBefore < tabs.Length && !hidden.Contains(SeparatorBefore) && Place(SeparatorBefore) > 0;

	private int SeparatorGap => HasSeparator ? Ui.S(16) : 0;

	public int PreferredWidth => VisibleCount * PillWidth + SeparatorGap + Inset * 2;

	public event EventHandler SelectedIndexChanged;

	public TabStrip()
	{
		PillWidth = Ui.S(96);
		slide = new Tween(this, 220f);
		SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, value: true);
		BackColor = Color.Transparent;
		Cursor = Cursors.Hand;
		base.Height = Ui.S(38);
	}

	public void ApplyTheme(Palette p)
	{
		Invalidate();
	}

	private int IndexAt(int x)
	{
		for (int i = 0; i < tabs.Length; i++)
		{
			if (hidden.Contains(i)) continue;
			Rectangle r = PillRect(Place(i));
			if (x >= r.Left && x < r.Right)
			{
				return i;
			}
		}
		return -1;
	}

	// X of a (possibly fractional, while sliding) tab position; the pill glides across the gap.
	private float PillX(float index)
	{
		float x = Inset + index * PillWidth;
		if (HasSeparator)
		{
			x += SeparatorGap * Math.Max(0f, Math.Min(1f, index - (Place(SeparatorBefore) - 1)));
		}
		return x;
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		int num = IndexAt(e.X);
		if (num != hoverIndex)
		{
			hoverIndex = num;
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
		int num = IndexAt(e.X);
		if (num >= 0)
		{
			SelectedIndex = num;
		}
		base.OnMouseDown(e);
	}

	private Rectangle PillRect(float index)
	{
		return new Rectangle((int)Math.Round(PillX(index)), Inset, PillWidth, base.Height - Inset * 2 - 1);
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Palette current = Theme.Current;
		Graphics graphics = e.Graphics;
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		graphics.Clear(GfxUtil.ResolveBack(this));
		Rectangle track = new Rectangle(0, 0, PreferredWidth - 1, base.Height - 1);
		int radius = Ui.S(10);
		GfxUtil.FillRounded(graphics, track, radius, current.SurfaceAlt);
		GfxUtil.DrawRounded(graphics, track, radius, current.Border);
		if (hoverIndex >= 0 && hoverIndex != selected)
		{
			GfxUtil.FillRounded(graphics, PillRect(Place(hoverIndex)), radius - Inset, Theme.Mix(current.SurfaceAlt, current.Text, 0.06));
		}
		if (HasSeparator)
		{
			// Two small dots centred in the gap before the separated tab.
			float cx = Inset + Place(SeparatorBefore) * PillWidth + SeparatorGap / 2f;
			float cy = base.Height / 2f;
			float d = Ui.S(4);
			float off = Ui.S(4);
			using SolidBrush dot = new SolidBrush(Theme.Mix(current.SurfaceAlt, current.TextMuted, 0.7));
			graphics.FillEllipse(dot, cx - d / 2f, cy - off - d / 2f, d, d);
			graphics.FillEllipse(dot, cx - d / 2f, cy + off - d / 2f, d, d);
		}
		if (selected >= 0)
		{
			GfxUtil.FillRounded(graphics, PillRect(slide.Value), radius - Inset, current.Accent);
		}
		Font font = Ui.Strong;
		for (int i = 0; i < tabs.Length; i++)
		{
			if (hidden.Contains(i)) continue;
			// Text turns white as the sliding pill passes underneath it.
			float under = selected < 0 ? 0f : Math.Max(0f, 1f - Math.Abs(slide.Value - Place(i)));
			Color color = Theme.Mix(i == hoverIndex ? current.Text : current.TextMuted, current.AccentText, under);
			TextRenderer.DrawText(graphics, tabs[i], font, PillRect(Place(i)), color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
		}
	}
}
