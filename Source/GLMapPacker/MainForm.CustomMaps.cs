using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace GLMapPacker;

// Custom maps in the window: the Settings > Naming page where they are named, and the slot lists in the
// Injector, Merge and Transfer, which grow with them and scroll when they no longer fit.
public partial class MainForm
{
	private SegmentedToggle stNamingPage;

	private readonly List<ThemedTextBox> stCustomNames = new List<ThemedTextBox>();

	private readonly List<ThemedTextBox> stCustomSuffixes = new List<ThemedTextBox>();

	private readonly List<SegmentedToggle> stCustomTypes = new List<SegmentedToggle>();

	private Label stCustomNote;

	// A column of slots that scrolls with the mouse wheel once it is taller than its room.
	private sealed class SlotList : Panel
	{
		private readonly ThinScrollBar bar = new ThinScrollBar();

		private readonly HashSet<Control> hooked = new HashSet<Control>();

		private int offset;

		private List<KeyValuePair<Control, int>> shown = new List<KeyValuePair<Control, int>>();

		public SlotList()
		{
			SetStyle(ControlStyles.SupportsTransparentBackColor, value: true);
			BackColor = Color.Transparent;
			Controls.Add(bar);
			MouseWheel += Wheel;
			bar.Cursor = Cursors.Hand;
			bar.Scrolled += delegate(int to)
			{
				offset = to;
				Place();
			};
		}

		// The controls to show from top to bottom, each with the gap after it; the rest are hidden.
		public void Arrange(List<KeyValuePair<Control, int>> items)
		{
			shown = items;
			foreach (Control c in Controls)
			{
				if (c != bar)
				{
					c.Visible = items.Any(i => i.Key == c);
				}
			}
			foreach (KeyValuePair<Control, int> i in items)
			{
				Hook(i.Key);
			}
			Place();
		}

		private void Hook(Control c)
		{
			if (hooked.Add(c))
			{
				c.MouseWheel += Wheel;
				foreach (Control child in c.Controls)
				{
					Hook(child);
				}
			}
		}

		private void Wheel(object sender, MouseEventArgs e)
		{
			offset -= Math.Sign(e.Delta) * Ui.S(46);
			Place();
		}

		private void Place()
		{
			int content = shown.Sum(i => i.Key.Height + i.Value) - (shown.Count > 0 ? shown[shown.Count - 1].Value : 0);
			bool scrolls = content > Height;
			offset = Math.Max(0, Math.Min(offset, content - Height));
			int width = Width - (scrolls ? Ui.S(14) : 0);
			int y = -offset;
			foreach (KeyValuePair<Control, int> i in shown)
			{
				i.Key.Location = new Point(0, y);
				i.Key.Width = width;
				y += i.Key.Height + i.Value;
			}
			bar.Visible = scrolls;
			bar.SetBounds(Width - Ui.S(7), 0, Ui.S(7), Height);
			bar.Content = content;
			bar.View = Height;
			bar.Offset = offset;
			bar.Invalidate();
		}
	}

	private static List<KeyValuePair<Control, int>> SlotItems(IEnumerable<Control> controls, int gap)
	{
		return controls.Select(c => new KeyValuePair<Control, int>(c, gap)).ToList();
	}

	// ---------------------------------------------------------------- Settings > Naming

	private void BuildCustomMapRows()
	{
		StHint("Your own map types, such as masks or shader maps. Once named, they are sorted by suffix like the built-in ones in Pack presets, Atlas, Merge, Transfer and the Injector.", 14);
		Label slot = StText("", Ui.Small), name = CustomCaption("Name"), suffix = CustomCaption("Suffixes"), type = CustomCaption("Holds");
		StRow(12, CustomWeights, slot, name, suffix, type);
		for (int i = 0; i < CustomMaps.Count; i++)
		{
			CustomMaps.Slot s = CustomMaps.Slots[i];
			Label l = new Label { Name = "capStSlot", AutoSize = false, Text = "User " + i, Font = Ui.Body, Height = Ui.S(34), TextAlign = ContentAlignment.MiddleLeft };
			ThemedTextBox n = CustomBox(v => s.Name = v, i == 0 ? "For example: Wetness" : "");
			n.Box.MaxLength = 24;
			ThemedTextBox x = CustomBox(v => s.Suffix = v, i == 0 ? "For example: _Wet, _Wetness" : "");
			SegmentedToggle t = StToggle(new[] { "Mask / data", "Color" }, k => s.Color = k == 1);
			stCustomNames.Add(n);
			stCustomSuffixes.Add(x);
			stCustomTypes.Add(t);
			StRow(i == 0 ? 2 : 6, CustomWeights, l, n, x, t);
		}
		StHint("", 10);
		stCustomNote = (Label)stRows[stBuilding].Last().Cells[0];
	}

	private static float[] CustomWeights => new[] { 0.55f, 1.5f, 2.2f, 1.5f };

	private static Label CustomCaption(string text)
	{
		Label l = Caption(text);
		l.AutoSize = false;
		l.Height = Ui.S(18);
		return l;
	}

	private ThemedTextBox CustomBox(Action<string> set, string placeholder)
	{
		ThemedTextBox b = new ThemedTextBox { Placeholder = placeholder };
		b.TextChanged += delegate
		{
			if (!stSyncing)
			{
				set(b.Text);
				SettingsChanged();
				CustomMapsChanged();
			}
		};
		return b;
	}

	private void SyncCustomMaps()
	{
		for (int i = 0; i < CustomMaps.Count; i++)
		{
			stCustomNames[i].Text = CustomMaps.Slots[i].Name;
			stCustomSuffixes[i].Text = CustomMaps.Slots[i].Suffix;
			stCustomTypes[i].SelectedIndex = CustomMaps.Slots[i].Color ? 1 : 0;
		}
		CustomMapsChanged();
	}

	// Names and slots follow at once in every tab.
	private void CustomMapsChanged()
	{
		if (stCustomNote == null)
		{
			return;
		}
		string conflict = CustomMaps.Conflict();
		stCustomNote.Text = conflict ?? "Without suffixes, the name is used: Wetness finds files ending in _Wetness. The first suffix names new files.";
		foreach (Settings.MapKind k in CustomMaps.All)
		{
			mgSlots[k].Caption = tfSlots[k].Caption = CustomMaps.Name(k);
			mgSlots[k].Invalidate();
			tfSlots[k].Invalidate();
		}
		foreach (MapSlotRow row in slotRows.Values)
		{
			row.Invalidate();
		}
		foreach (Control row in mgListPanel.Controls)
		{
			if (row.Tag is int id && row.Controls.Count == 2 && row.Controls[1] is Label text)
			{
				text.Text = MergeRowText(mgModel.Materials[id]);
			}
		}
		LayoutInjectorPage();
		LayoutMergePage();
		LayoutSettingsPage();
		OnInjectorChanged();
	}

	private static IEnumerable<Settings.MapKind> MeshSlots => MergeSlots.Concat(CustomMaps.All);

	private static IEnumerable<Settings.MapKind> ShownMeshSlots => MergeSlots.Concat(CustomMaps.Active);
}
