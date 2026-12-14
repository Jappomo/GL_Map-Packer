using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GLMapPacker;

// Version history shown in Settings > About, newest first.
public static class PatchNotes
{
	public sealed class Release
	{
		public string Version;

		public string Date;

		public string Title;

		public string[] Notes;

		// Extra chips after the version, e.g. "AI Edited".
		public string[] Tags = new string[0];
	}

	public static readonly Release[] All = new Release[14]
	{
		new Release
		{
			Version = "2.1",
			Tags = new string[1] { "AI Edited" },
			Date = "December 2026",
			Title = "Batch, Blender and Settings",
			Notes = new string[14]
			{
				"New Map Packer logo and app icon; the full logo is in Settings > About.",
				"Convert: Base Color to Luminance (Rec. 709, 601, 2020, average or CIE L*), Base Color to Normal with DeepBump AI, and Normal to AO.",
				"Utility: Edit size tools (tiling, resize, AI or filter upscale, fill alpha in 5% steps).",
				"Settings page behind the gear: six themes (Original Light, Original Dark, Paper, Mint, Midnight, Graphite) or Follow Windows, interface size, reduce motion.",
				"Your own map suffixes and prefixes, used by Batch, Atlas, Convert and the Injector; default normal convention, output format and bit depth.",
				"Batch tab: a stack of steps over a whole folder (pack by suffix, unpack, flip, resize, convert, PBR auto-correct, rename) with a live preview; sources kept, moved or deleted.",
				"Injector for Blender: Software choice in the Injector tab and the Injector_Blender.py add-on (Principled BSDF), with Import as ORM or a ready-made ORM slot; drop several maps at once to sort them by suffix.",
				"Validator tab: albedo, metal and roughness checks with warnings on the textures, manual fixes and Auto-correct.",
				"Atlas tab: layer stack of texture sets packed into one atlas per map type, with a UV layout file.",
				"Convert tab: Normal to Height (tileable, UV islands, mesh-aware), Height to Normal and Height to AO, in Float32 with 16-bit PNG.",
				"New interface: cards, segmented tabs, custom controls, toasts, status bar, high-DPI and a themed title bar.",
				"Previews: wheel zoom, pan, Fit, single-channel view and a before/after divider.",
				"TGA files open everywhere, with a built-in reader.",
				"Fixed: Pack and Unpack could crash with \"Bitmap region is already locked\"."
			}
		},
		new Release
		{
			Version = "2.0",
			Date = "July 2025",
			Title = "64-bit",
			Notes = new string[4]
			{
				"64-bit build, so very large maps fit in memory.",
				"Faster packing and unpacking on multi-core CPUs.",
				"Unpack can save all four channels next to the source in one click.",
				"The app remembers the last folder in every file dialog."
			}
		},
		new Release
		{
			Version = "1.3",
			Date = "February 2025",
			Title = "Richer materials",
			Notes = new string[3]
			{
				"Injector: optional AO, Opacity and Emission maps.",
				"Injector.py falls back to aiStandardSurface, standardSurface, then lambert when a shader is missing.",
				"Color spaces set per map in Maya (sRGB for color, Raw for data maps)."
			}
		},
		new Release
		{
			Version = "1.2",
			Date = "September 2024",
			Title = "Pack presets",
			Notes = new string[3]
			{
				"Pack presets for ORM, mask maps and other common layouts.",
				"Long jobs run in the background, so the window stays responsive.",
				"Clearer messages when a file can't be read or saved."
			}
		},
		new Release
		{
			Version = "1.1",
			Date = "June 2024",
			Title = "Polish",
			Notes = new string[3]
			{
				"Renamer: the preview marks conflicts in red and skips them.",
				"Utility: output format remembered between saves.",
				"Smaller fixes across all tabs."
			}
		},
		new Release
		{
			Version = "1.0",
			Date = "March 2024",
			Title = "GL Map Packer",
			Notes = new string[4]
			{
				"GL FileRenamer becomes GL Map Packer: Pack, Unpack, Utility, Renamer and Injector in one window.",
				"One portable .exe, no installer.",
				"New app icon.",
				"Drag and drop onto every slot and preview."
			}
		},
		new Release
		{
			Version = "0.8",
			Date = "October 2023",
			Title = "Material injector",
			Notes = new string[3]
			{
				"Injector tab: pick a material's maps and export a preset.",
				"Injector.py builds an OpenPBR or USD Preview Surface network in Maya.",
				"Material name worked out from the file names (T_Rock_Albedo.png gives M_Rock)."
			}
		},
		new Release
		{
			Version = "0.7",
			Date = "May 2023",
			Title = "Utility",
			Notes = new string[2]
			{
				"Utility tab: flip the green channel (OpenGL and DirectX normals), flip vertically or horizontally, invert RGB.",
				"Save as PNG, TGA, TIFF, BMP or JPEG."
			}
		},
		new Release
		{
			Version = "0.6",
			Date = "January 2023",
			Title = "Unpack",
			Notes = new string[2]
			{
				"Unpack tab: split a packed texture into four grayscale channel images.",
				"Editable suffix per channel (_R, _G, _B, _A by default)."
			}
		},
		new Release
		{
			Version = "0.5",
			Date = "August 2022",
			Title = "Channel packing",
			Notes = new string[2]
			{
				"Pack tab: combine up to four grayscale maps into the R, G, B and A channels of one texture.",
				"Missing channels filled with white or black."
			}
		},
		new Release
		{
			Version = "0.4",
			Date = "May 2022",
			Title = "Faster folders",
			Notes = new string[2]
			{
				"Large folders preview much faster.",
				"The status line shows how many files will be renamed."
			}
		},
		new Release
		{
			Version = "0.3",
			Date = "February 2022",
			Title = "Safer renaming",
			Notes = new string[2]
			{
				"Two-step renaming, so files can swap names without clashing.",
				"Keep file extension option."
			}
		},
		new Release
		{
			Version = "0.2",
			Date = "August 2021",
			Title = "Live preview",
			Notes = new string[3]
			{
				"Live preview of current and new names before anything changes.",
				"Increment index numbering (_01, _02 and so on).",
				"Include subfolders."
			}
		},
		new Release
		{
			Version = "0.1",
			Date = "March 2021",
			Title = "GL FileRenamer",
			Notes = new string[2]
			{
				"First release: batch-rename the texture files in a folder.",
				"Search and replace, prefix and suffix."
			}
		}
	};
}

// Scrollable, themed list of releases: version chip, date and title, then bullet points.
public class PatchNotesView : Control, IThemeable
{
	private int scroll;

	private int contentHeight;

	public PatchNotesView()
	{
		SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, value: true);
		BackColor = Color.Transparent;
	}

	public void ApplyTheme(Palette p)
	{
		Invalidate();
	}

	private int MaxScroll => Math.Max(0, contentHeight - base.Height);

	protected override void OnMouseEnter(EventArgs e)
	{
		// Take focus so the wheel scrolls this list.
		Focus();
		base.OnMouseEnter(e);
	}

	protected override void OnMouseWheel(MouseEventArgs e)
	{
		scroll = Math.Max(0, Math.Min(MaxScroll, scroll - e.Delta * Ui.S(48) / 120));
		Invalidate();
		base.OnMouseWheel(e);
	}

	protected override void OnResize(EventArgs e)
	{
		base.OnResize(e);
		scroll = Math.Min(scroll, MaxScroll);
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Palette p = Theme.Current;
		Graphics g = e.Graphics;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.Clear(GfxUtil.ResolveBack(this));
		Rectangle frame = new Rectangle(0, 0, base.Width - 1, base.Height - 1);
		int radius = Ui.S(10);
		GfxUtil.FillRounded(g, frame, radius, p.SurfaceAlt);
		GfxUtil.DrawRounded(g, frame, radius, p.Border);
		using (GraphicsPath clip = GfxUtil.RoundedRect(new Rectangle(1, 1, base.Width - 3, base.Height - 3), radius))
		{
			g.SetClip(clip);
		}
		int pad = Ui.S(16);
		int barW = Ui.S(4);
		int textW = base.Width - pad * 2 - barW - Ui.S(6);
		int y = pad - scroll;
		TextFormatFlags wrap = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
		using SolidBrush dot = new SolidBrush(p.TextMuted);
		using Pen rule = new Pen(p.Border);
		for (int r = 0; r < PatchNotes.All.Length; r++)
		{
			PatchNotes.Release rel = PatchNotes.All[r];
			if (r > 0)
			{
				y += Ui.S(10);
				g.DrawLine(rule, pad, y, pad + textW, y);
				y += Ui.S(12);
			}
			// Version chip, then the date and title.
			string chipText = "v" + rel.Version;
			Size cs = TextRenderer.MeasureText(chipText, Ui.Label);
			Rectangle chip = new Rectangle(pad, y, cs.Width + Ui.S(10), Ui.S(22));
			bool latest = r == 0;
			GfxUtil.FillRounded(g, chip, chip.Height / 2, latest ? p.Accent : Theme.Mix(p.SurfaceAlt, p.Text, 0.12));
			TextRenderer.DrawText(g, chipText, Ui.Label, chip, latest ? p.AccentText : p.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
			int tx = chip.Right + Ui.S(10);
			foreach (string tag in rel.Tags)
			{
				// Orange in every theme, so it reads as a label rather than a theme accent.
				Size tgs = TextRenderer.MeasureText(tag, Ui.Label);
				Rectangle tagChip = new Rectangle(tx - Ui.S(4), y, tgs.Width + Ui.S(10), chip.Height);
				GfxUtil.FillRounded(g, tagChip, tagChip.Height / 2, Color.FromArgb(240, 132, 36));
				TextRenderer.DrawText(g, tag, Ui.Label, tagChip, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
				tx = tagChip.Right + Ui.S(10);
			}
			TextRenderer.DrawText(g, rel.Title, Ui.Strong, new Rectangle(tx, y, pad + textW - tx, chip.Height), p.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
			Size ts = TextRenderer.MeasureText(rel.Title, Ui.Strong);
			TextRenderer.DrawText(g, rel.Date, Ui.Small, new Rectangle(tx + ts.Width + Ui.S(6), y, Math.Max(0, pad + textW - tx - ts.Width - Ui.S(6)), chip.Height), p.TextMuted, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
			y += chip.Height + Ui.S(8);
			foreach (string note in rel.Notes)
			{
				int bx = pad + Ui.S(14);
				int bw = pad + textW - bx;
				int h = TextRenderer.MeasureText(note, Ui.Small, new Size(bw, int.MaxValue), wrap).Height;
				int d = Ui.S(4);
				g.FillEllipse(dot, pad + Ui.S(3), y + Ui.S(7), d, d);
				TextRenderer.DrawText(g, note, Ui.Small, new Rectangle(bx, y, bw, h), p.Text, wrap);
				y += h + Ui.S(4);
			}
		}
		contentHeight = y + scroll + pad;
		g.ResetClip();
		// Scroll indicator.
		if (contentHeight > base.Height)
		{
			int track = base.Height - Ui.S(16);
			int thumb = Math.Max(Ui.S(24), track * base.Height / contentHeight);
			int ty = Ui.S(8) + (track - thumb) * scroll / Math.Max(1, MaxScroll);
			GfxUtil.FillRounded(g, new Rectangle(base.Width - Ui.S(8) - barW, ty, barW, thumb), barW / 2, Theme.Mix(p.Border, p.TextMuted, 0.4));
		}
	}
}
