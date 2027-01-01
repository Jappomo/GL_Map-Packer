using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

using AppSettings = GLMapPacker.Settings;
using MapKind = GLMapPacker.Settings.MapKind;

namespace GLMapPacker;

// Batch processing: a stack of operations run over every image in a folder.
// Planning works on file names only. Each operation rewrites the list of items, and every item carries a
// recipe (a Node tree whose leaves are source files), so the preview is instant. Run evaluates the recipes.
public static class BatchCore
{
	public static readonly string[] ImageExtensions = new string[7] { ".png", ".tga", ".jpg", ".jpeg", ".bmp", ".tif", ".tiff" };

	private const string SeparatorChars = "_-. ";

	// ---------------------------------------------------------------- recipes

	public sealed class Node
	{
		// Set on a leaf: the file it reads.
		public string SourcePath;

		public Node[] Inputs = new Node[0];

		public Func<FloatImage[], FloatImage> Compute;

		// Short description for the preview, e.g. "Flip green".
		public string Step;

		public static Node Op(string step, Func<FloatImage[], FloatImage> compute, params Node[] inputs)
		{
			return new Node
			{
				Step = step,
				Compute = compute,
				Inputs = inputs
			};
		}
	}

	public sealed class Item
	{
		public string Folder;

		// File name without extension.
		public string Name;

		// Extension of the (first) source file, with the dot.
		public string Ext;

		public Node Node;

		// Name of the file this item still is; null once its pixels have been changed.
		public string OriginalName;

		// A Rename step changed its name (shown in the preview).
		public bool Renamed;

		// Changed pixels or a new name: it has to be written.
		public bool Changed => Node.SourcePath == null || !string.Equals(Name, OriginalName, StringComparison.Ordinal);

		public Item With(Node node, string name = null)
		{
			return new Item
			{
				Folder = Folder,
				Name = name ?? Name,
				Ext = Ext,
				Node = node,
				OriginalName = null,
				Renamed = name == null && Renamed
			};
		}
	}

	// ---------------------------------------------------------------- name matching

	// "_N, _Normal" -> ["_Normal", "_N"]: longest first so the most specific suffix wins.
	public static string[] SplitList(string s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return new string[0];
		}
		return s.Split(new char[2] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).OrderByDescending(x => x.Length).ToArray();
	}

	// True when the name ends with one of the suffixes (any case); baseName is the rest, without trailing separators.
	public static bool MatchSuffix(string name, string[] suffixes, out string baseName)
	{
		foreach (string suf in suffixes)
		{
			if (name.Length > suf.Length && name.EndsWith(suf, StringComparison.OrdinalIgnoreCase))
			{
				baseName = name.Substring(0, name.Length - suf.Length).TrimEnd(SeparatorChars.ToCharArray());
				return baseName.Length > 0;
			}
		}
		baseName = null;
		return false;
	}

	// An empty filter matches every item.
	public static bool MatchFilter(Item item, string[] filter, out string baseName)
	{
		if (filter.Length == 0)
		{
			baseName = item.Name;
			return true;
		}
		return MatchSuffix(item.Name, filter, out baseName);
	}

	// base + suffix; an underscore goes between them when the suffix doesn't start with a separator.
	public static string Join(string baseName, string suffix)
	{
		suffix = (suffix ?? "").Trim();
		if (suffix.Length == 0)
		{
			return baseName;
		}
		return SeparatorChars.IndexOf(suffix[0]) >= 0 ? baseName + suffix : baseName + "_" + suffix;
	}

	private static string GroupKey(Item item, string baseName)
	{
		return item.Folder + "|" + baseName;
	}

	// ---------------------------------------------------------------- pixel helpers

	public enum Pick
	{
		Red,
		Green,
		Blue,
		Alpha,
		Gray,
		// Grey turned over: roughness read as smoothness.
		Inverted
	}

	public enum Fill
	{
		Black,
		White,
		Skip
	}

	private static float Sample(FloatImage img, int i, Pick pick)
	{
		int c = img.Channels;
		int s = i * c;
		switch (pick)
		{
		case Pick.Alpha:
			return c == 4 ? img.Data[s + 3] : 1f;
		case Pick.Inverted:
			return 1f - Sample(img, i, Pick.Gray);
		case Pick.Gray:
			return c >= 3 ? 0.2126f * img.Data[s] + 0.7152f * img.Data[s + 1] + 0.0722f * img.Data[s + 2] : img.Data[s];
		default:
			return c >= 3 ? img.Data[s + (int)pick] : img.Data[s];
		}
	}

	private static FloatImage Sized(FloatImage img, int w, int h)
	{
		return img.Width == w && img.Height == h ? img : img.Resize(w, h);
	}

	// Copy with 3 or 4 channels, so RGB operations can work on greyscale files too.
	private static FloatImage ToColor(FloatImage img)
	{
		if (img.Channels >= 3)
		{
			return img.Clone();
		}
		FloatImage o = new FloatImage(img.Width, img.Height, 3);
		for (int i = 0; i < img.Width * img.Height; i++)
		{
			float v = img.Data[i];
			o.Data[i * 3] = v;
			o.Data[i * 3 + 1] = v;
			o.Data[i * 3 + 2] = v;
		}
		o.SourceBitDepth = img.SourceBitDepth;
		return o;
	}

	// ---------------------------------------------------------------- operations

	public abstract class Op
	{
		public bool Enabled = true;

		// Stable name used in saved stacks.
		public abstract string Kind { get; }

		public abstract string Title { get; }

		public abstract string Summary { get; }

		public abstract void Apply(List<Item> items, List<string> notes);

		public Op Clone()
		{
			return (Op)MemberwiseClone();
		}
	}

	// Packs matching greyscale maps (T_Rock_AO, T_Rock_Roughness, T_Rock_Metallic) into one texture (T_Rock_ORM).
	public sealed class PackOp : Op
	{
		public string SuffixR = AppSettings.Primary(MapKind.AO);

		public string SuffixG = AppSettings.Primary(MapKind.Roughness);

		public string SuffixB = AppSettings.Primary(MapKind.Metallic);

		public string SuffixA = "";

		public Pick PickR;

		public Pick PickG;

		public Pick PickB;

		public Pick PickA;

		public Fill MissingR = Fill.White;

		public Fill MissingG = Fill.White;

		public Fill MissingB = Fill.Black;

		public Fill MissingA = Fill.White;

		public string OutputSuffix = AppSettings.Primary(MapKind.ORM);

		public override string Kind => "Pack";

		public override string Title => "Pack channels";

		public override string Summary
		{
			get
			{
				List<string> parts = new List<string>();
				string[] names = new string[4] { "R", "G", "B", "A" };
				string[] sufs = Suffixes();
				for (int c = 0; c < 4; c++)
				{
					if (SplitList(sufs[c]).Length > 0)
					{
						parts.Add(names[c] + " " + sufs[c].Trim());
					}
				}
				return (parts.Count == 0 ? "no channel suffixes" : string.Join(" · ", parts)) + " → " + Display(OutputSuffix);
			}
		}

		public string[] Suffixes()
		{
			return new string[4] { SuffixR, SuffixG, SuffixB, SuffixA };
		}

		public Pick[] Picks()
		{
			return new Pick[4] { PickR, PickG, PickB, PickA };
		}

		public Fill[] Missing()
		{
			return new Fill[4] { MissingR, MissingG, MissingB, MissingA };
		}

		private sealed class Group
		{
			public string Base;

			public Item[] Inputs = new Item[4];

			public int FirstIndex = int.MaxValue;
		}

		public override void Apply(List<Item> items, List<string> notes)
		{
			string[][] sufs = Suffixes().Select(SplitList).ToArray();
			if (sufs.All(s => s.Length == 0))
			{
				notes.Add("Pack channels: type at least one channel suffix.");
				return;
			}
			Pick[] picks = Picks();
			Fill[] missing = Missing();
			Dictionary<string, Group> groups = new Dictionary<string, Group>(StringComparer.OrdinalIgnoreCase);
			for (int i = 0; i < items.Count; i++)
			{
				Item item = items[i];
				for (int c = 0; c < 4; c++)
				{
					if (sufs[c].Length == 0 || !MatchSuffix(item.Name, sufs[c], out var b))
					{
						continue;
					}
					string key = GroupKey(item, b);
					if (!groups.TryGetValue(key, out var g))
					{
						g = groups[key] = new Group
						{
							Base = b
						};
					}
					if (g.Inputs[c] != null)
					{
						notes.Add("Pack: " + item.Name + " and " + g.Inputs[c].Name + " both match channel " + "RGBA"[c] + "; using " + g.Inputs[c].Name + ".");
						continue;
					}
					g.Inputs[c] = item;
					g.FirstIndex = Math.Min(g.FirstIndex, i);
				}
			}
			HashSet<Item> used = new HashSet<Item>();
			List<KeyValuePair<int, Item>> made = new List<KeyValuePair<int, Item>>();
			foreach (Group g in groups.Values.OrderBy(x => x.FirstIndex))
			{
				List<string> filled = new List<string>();
				string skipFor = null;
				for (int c = 0; c < 4; c++)
				{
					if (sufs[c].Length > 0 && g.Inputs[c] == null)
					{
						if (missing[c] == Fill.Skip)
						{
							skipFor = sufs[c].Last();
						}
						else
						{
							filled.Add("no " + sufs[c].Last() + " map, " + "RGBA"[c] + " filled " + (missing[c] == Fill.White ? "white" : "black"));
						}
					}
				}
				string outName = Join(g.Base, OutputSuffix);
				if (skipFor != null)
				{
					notes.Add("Pack: skipped " + outName + " (no " + skipFor + " map).");
					continue;
				}
				if (filled.Count > 0)
				{
					notes.Add("Pack " + outName + ": " + string.Join("; ", filled) + ".");
				}
				Item[] inputs = g.Inputs;
				Item first = inputs.First(x => x != null);
				List<Node> nodes = new List<Node>();
				int[] slot = new int[4];
				for (int c = 0; c < 4; c++)
				{
					slot[c] = -1;
					if (inputs[c] != null)
					{
						int k = nodes.IndexOf(inputs[c].Node);
						if (k < 0)
						{
							k = nodes.Count;
							nodes.Add(inputs[c].Node);
						}
						slot[c] = k;
						used.Add(inputs[c]);
					}
				}
				bool alpha = sufs[3].Length > 0;
				Node node = Node.Op("Pack", imgs => PackPixels(imgs, slot, picks, missing, alpha), nodes.ToArray());
				made.Add(new KeyValuePair<int, Item>(g.FirstIndex, first.With(node, outName)));
			}
			Replace(items, used, made);
		}

		private static FloatImage PackPixels(FloatImage[] imgs, int[] slot, Pick[] picks, Fill[] missing, bool alpha)
		{
			int w = imgs.Max(x => x.Width);
			int h = imgs.Max(x => x.Height);
			FloatImage[] sized = imgs.Select(x => Sized(x, w, h)).ToArray();
			int oc = alpha ? 4 : 3;
			FloatImage o = new FloatImage(w, h, oc);
			for (int c = 0; c < oc; c++)
			{
				FloatImage src = slot[c] >= 0 ? sized[slot[c]] : null;
				float fill = missing[c] == Fill.White ? 1f : 0f;
				for (int i = 0; i < w * h; i++)
				{
					o.Data[i * oc + c] = src != null ? Sample(src, i, picks[c]) : fill;
				}
			}
			o.SourceBitDepth = imgs.Max(x => x.SourceBitDepth);
			return o;
		}
	}

	// Splits matching textures (T_Rock_ORM) into greyscale maps (T_Rock_AO, T_Rock_Roughness, T_Rock_Metallic).
	public sealed class UnpackOp : Op
	{
		public string Filter = AppSettings.SuffixText(MapKind.ORM);

		public string OutputR = AppSettings.Primary(MapKind.AO);

		public string OutputG = AppSettings.Primary(MapKind.Roughness);

		public string OutputB = AppSettings.Primary(MapKind.Metallic);

		public string OutputA = "";

		public override string Kind => "Unpack";

		public override string Title => "Unpack channels";

		public override string Summary
		{
			get
			{
				string[] outs = Outputs();
				List<string> parts = new List<string>();
				for (int c = 0; c < 4; c++)
				{
					if (outs[c].Trim().Length > 0)
					{
						parts.Add("RGBA"[c] + " " + outs[c].Trim());
					}
				}
				return FilterText(Filter) + " → " + (parts.Count == 0 ? "nothing" : string.Join(" · ", parts));
			}
		}

		public string[] Outputs()
		{
			return new string[4] { OutputR, OutputG, OutputB, OutputA };
		}

		public override void Apply(List<Item> items, List<string> notes)
		{
			string[] outs = Outputs();
			if (outs.All(o => o.Trim().Length == 0))
			{
				notes.Add("Unpack channels: give at least one channel an output suffix.");
				return;
			}
			string[] filter = SplitList(Filter);
			HashSet<Item> used = new HashSet<Item>();
			List<KeyValuePair<int, Item>> made = new List<KeyValuePair<int, Item>>();
			for (int i = 0; i < items.Count; i++)
			{
				Item item = items[i];
				if (!MatchFilter(item, filter, out var b))
				{
					continue;
				}
				used.Add(item);
				for (int c = 0; c < 4; c++)
				{
					if (outs[c].Trim().Length == 0)
					{
						continue;
					}
					int ch = c;
					Node node = Node.Op("Unpack " + "RGBA"[c], imgs => ExtractChannel(imgs[0], ch), item.Node);
					made.Add(new KeyValuePair<int, Item>(i, item.With(node, Join(b, outs[c]))));
				}
			}
			Replace(items, used, made);
		}

		private static FloatImage ExtractChannel(FloatImage img, int c)
		{
			FloatImage o = new FloatImage(img.Width, img.Height, 1);
			for (int i = 0; i < img.Width * img.Height; i++)
			{
				o.Data[i] = Sample(img, i, (Pick)c);
			}
			o.SourceBitDepth = img.SourceBitDepth;
			return o;
		}
	}

	public enum PixelAction
	{
		FlipGreen,
		FlipVertical,
		FlipHorizontal,
		InvertRgb
	}

	// The Utility tab's operations, in place (the file keeps its name).
	public sealed class PixelOp : Op
	{
		public PixelAction Action;

		public string Filter = AppSettings.SuffixText(MapKind.Normal);

		public override string Kind => "Pixel";

		public override string Title => Action switch
		{
			PixelAction.FlipVertical => "Flip vertical",
			PixelAction.FlipHorizontal => "Flip horizontal",
			PixelAction.InvertRgb => "Invert RGB",
			_ => "Flip green",
		};

		public override string Summary => FilterText(Filter) + (Action == PixelAction.FlipGreen ? " · OpenGL ↔ DirectX" : "");

		public override void Apply(List<Item> items, List<string> notes)
		{
			string[] filter = SplitList(Filter);
			PixelAction action = Action;
			string step = Title;
			for (int i = 0; i < items.Count; i++)
			{
				if (MatchFilter(items[i], filter, out _))
				{
					items[i] = items[i].With(Node.Op(step, imgs => Run(imgs[0], action), items[i].Node));
				}
			}
		}

		public static FloatImage Run(FloatImage src, PixelAction action)
		{
			int w = src.Width;
			int h = src.Height;
			int c = src.Channels;
			switch (action)
			{
			case PixelAction.FlipVertical:
			case PixelAction.FlipHorizontal:
			{
				FloatImage o = new FloatImage(w, h, c);
				for (int y = 0; y < h; y++)
				{
					for (int x = 0; x < w; x++)
					{
						int sx = action == PixelAction.FlipHorizontal ? w - 1 - x : x;
						int sy = action == PixelAction.FlipVertical ? h - 1 - y : y;
						Array.Copy(src.Data, ((long)sy * w + sx) * c, o.Data, ((long)y * w + x) * c, c);
					}
				}
				o.SourceBitDepth = src.SourceBitDepth;
				return o;
			}
			default:
			{
				FloatImage o = ToColor(src);
				int oc = o.Channels;
				for (int i = 0; i < w * h; i++)
				{
					if (action == PixelAction.FlipGreen)
					{
						o.Data[i * oc + 1] = 1f - o.Data[i * oc + 1];
						continue;
					}
					for (int k = 0; k < 3; k++)
					{
						o.Data[i * oc + k] = 1f - o.Data[i * oc + k];
					}
				}
				return o;
			}
			}
		}
	}

	public enum ResizeMode
	{
		Percent,
		LongestSide
	}

	public sealed class ResizeOp : Op
	{
		public string Filter = "";

		public ResizeMode Mode = ResizeMode.LongestSide;

		public int Percent = 50;

		public int LongestSide = 2048;

		// Longest side mode: leave smaller textures as they are.
		public bool OnlyShrink = true;

		public override string Kind => "Resize";

		public override string Title => "Resize";

		public override string Summary => FilterText(Filter) + " · " + (Mode == ResizeMode.Percent ? Percent + "%" : "longest side " + LongestSide + " px" + (OnlyShrink ? ", shrink only" : ""));

		public override void Apply(List<Item> items, List<string> notes)
		{
			string[] filter = SplitList(Filter);
			ResizeMode mode = Mode;
			int pct = Math.Max(1, Math.Min(400, Percent));
			int side = Math.Max(1, LongestSide);
			bool shrink = OnlyShrink;
			for (int i = 0; i < items.Count; i++)
			{
				if (MatchFilter(items[i], filter, out _))
				{
					items[i] = items[i].With(Node.Op("Resize", imgs => Run(imgs[0], mode, pct, side, shrink), items[i].Node));
				}
			}
		}

		private static FloatImage Run(FloatImage src, ResizeMode mode, int pct, int side, bool shrink)
		{
			Size s;
			if (mode == ResizeMode.Percent)
			{
				s = new Size(Math.Max(1, (int)Math.Round(src.Width * pct / 100.0)), Math.Max(1, (int)Math.Round(src.Height * pct / 100.0)));
			}
			else if (shrink && Math.Max(src.Width, src.Height) <= side)
			{
				return src;
			}
			else
			{
				s = FloatImage.FitSize(src.Width, src.Height, side);
			}
			return src.Resize(s.Width, s.Height);
		}
	}

	// The Convert tab's conversions. The result is a new file next to its input, which stays as it is.
	public sealed class ConvertOp : Op
	{
		public ConvertCore.Mode Mode;

		public string Filter = AppSettings.SuffixText(MapKind.Normal);

		public string OutputSuffix = AppSettings.Primary(MapKind.Height);

		// Normal map convention: input for Normal -> Height, output for Height -> Normal.
		public bool DirectX = AppSettings.DirectX;

		public float HeightIntensity = 1f;

		public float Baseline = 0.5f;

		public float Contrast;

		public float DetailBoost = 1f;

		public float SurfaceBlur;

		public float NormalStrength = 2f;

		public float NormalSmoothing;

		public bool InvertHeight;

		public float AoRadius = 32f;

		public float AoDepth = 3f;

		public float AoIntensity = 1f;

		public float AoContrast = 1f;

		public override string Kind => "Convert";

		public override string Title => Mode switch
		{
			ConvertCore.Mode.HeightToNormal => "Height → Normal",
			ConvertCore.Mode.HeightToAO => "Height → AO",
			_ => "Normal → Height",
		};

		public override string Summary => FilterText(Filter) + " → " + Display(OutputSuffix);

		// Suggested suffixes when the conversion changes.
		public void SetDefaultsFor(ConvertCore.Mode mode)
		{
			Mode = mode;
			Filter = mode == ConvertCore.Mode.NormalToHeight ? AppSettings.SuffixText(MapKind.Normal) : AppSettings.SuffixText(MapKind.Height);
			OutputSuffix = mode switch
			{
				ConvertCore.Mode.HeightToNormal => AppSettings.Primary(MapKind.Normal),
				ConvertCore.Mode.HeightToAO => AppSettings.Primary(MapKind.AO),
				_ => AppSettings.Primary(MapKind.Height),
			};
		}

		public ConvertCore.Settings Settings()
		{
			return new ConvertCore.Settings
			{
				Mode = Mode,
				Integration = ConvertCore.Integration.Tileable,
				DirectX = DirectX,
				HeightIntensity = HeightIntensity,
				Baseline = Baseline,
				Contrast = Contrast,
				DetailBoost = DetailBoost,
				SurfaceBlur = SurfaceBlur,
				NormalStrength = NormalStrength,
				NormalSmoothing = NormalSmoothing,
				InvertHeight = InvertHeight,
				AoRadius = AoRadius,
				AoDepth = AoDepth,
				AoIntensity = AoIntensity,
				AoContrast = AoContrast
			};
		}

		public override void Apply(List<Item> items, List<string> notes)
		{
			if (SplitList(OutputSuffix).Length == 0)
			{
				notes.Add(Title + ": give the result an output suffix.");
				return;
			}
			string[] filter = SplitList(Filter);
			ConvertCore.Settings s = Settings();
			bool deep = Mode != ConvertCore.Mode.HeightToNormal;
			List<KeyValuePair<int, Item>> made = new List<KeyValuePair<int, Item>>();
			for (int i = 0; i < items.Count; i++)
			{
				if (!MatchFilter(items[i], filter, out var b))
				{
					continue;
				}
				Node node = Node.Op(Title, delegate(FloatImage[] imgs)
				{
					FloatImage r = ConvertCore.Run(imgs[0], s, 1.0, null);
					// Height and AO are smooth gradients: 16-bit keeps them free of banding.
					r.SourceBitDepth = deep ? 16 : Math.Max(8, imgs[0].SourceBitDepth);
					return r;
				}, items[i].Node);
				made.Add(new KeyValuePair<int, Item>(i + 1, items[i].With(node, Join(b, OutputSuffix))));
			}
			Replace(items, new HashSet<Item>(), made);
		}
	}

	// The Validator's Auto-correct on each albedo (+ ORM) set.
	public sealed class PbrFixOp : Op
	{
		public string AlbedoSuffix = AppSettings.SuffixText(MapKind.Albedo);

		public string OrmSuffix = AppSettings.SuffixText(MapKind.ORM);

		public bool Metal60 = Studio.NewValidatorSettings().MetalMinPercent < 65f;

		public override string Kind => "PbrFix";

		public override string Title => "PBR auto-correct";

		public override string Summary => "albedo " + FirstOf(AlbedoSuffix) + (SplitList(OrmSuffix).Length > 0 ? " + " + FirstOf(OrmSuffix) : "") + " · metal " + (Metal60 ? "60" : "70") + "%";

		public override void Apply(List<Item> items, List<string> notes)
		{
			string[] albedo = SplitList(AlbedoSuffix);
			string[] orm = SplitList(OrmSuffix);
			if (albedo.Length == 0)
			{
				notes.Add("PBR auto-correct: type the albedo suffix.");
				return;
			}
			Dictionary<string, int> albedoAt = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, int> ormAt = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
			for (int i = 0; i < items.Count; i++)
			{
				if (MatchSuffix(items[i].Name, albedo, out var b))
				{
					albedoAt[GroupKey(items[i], b)] = i;
				}
				else if (orm.Length > 0 && MatchSuffix(items[i].Name, orm, out b))
				{
					ormAt[GroupKey(items[i], b)] = i;
				}
			}
			float metal = Metal60 ? 60f : 70f;
			foreach (KeyValuePair<string, int> kv in albedoAt)
			{
				int ai = kv.Value;
				Item a = items[ai];
				int oi = ormAt.TryGetValue(kv.Key, out var o) ? o : -1;
				if (oi < 0)
				{
					notes.Add("PBR auto-correct: " + a.Name + " has no ORM; everything is treated as non-metal.");
					items[ai] = a.With(Node.Op(Title, imgs => FixSet(imgs[0], null, metal, PbrCore.Slot.Albedo), a.Node));
					continue;
				}
				Item m = items[oi];
				items[ai] = a.With(Node.Op(Title, imgs => FixSet(imgs[0], imgs[1], metal, PbrCore.Slot.Albedo), a.Node, m.Node));
				items[oi] = m.With(Node.Op(Title, imgs => FixSet(imgs[0], imgs[1], metal, PbrCore.Slot.ORM), a.Node, m.Node));
			}
		}

		// Auto-correct is worked out at preview size (as on the Validator tab), then applied at full size.
		private static FloatImage FixSet(FloatImage albedo, FloatImage orm, float metalPercent, PbrCore.Slot slot)
		{
			Dictionary<PbrCore.Slot, FloatImage> full = new Dictionary<PbrCore.Slot, FloatImage> { [PbrCore.Slot.Albedo] = albedo };
			if (orm != null)
			{
				full[PbrCore.Slot.ORM] = orm;
			}
			Size ps = FloatImage.FitSize(albedo.Width, albedo.Height, Math.Min(1024, Math.Max(albedo.Width, albedo.Height)));
			Dictionary<PbrCore.Slot, FloatImage> small = full.ToDictionary(kv => kv.Key, kv => Sized(kv.Value, ps.Width, ps.Height));
			PbrCore.Settings s = Studio.NewValidatorSettings();
			s.MetalMinPercent = metalPercent;
			PbrCore.AutoCorrect(PbrCore.Build(small, ps.Width, ps.Height), s);
			FloatImage r = PbrCore.FixedMap(full, slot, s);
			r.SourceBitDepth = full[slot].SourceBitDepth;
			return r;
		}
	}

	// Renames every item (or only the processed ones): search and replace, then prefix, then suffix.
	public sealed class RenameOp : Op
	{
		public string Filter = "";

		public bool OnlyProcessed;

		public string Search = "";

		public string ReplaceWith = "";

		public bool MatchCase;

		// Prefix -> NewPrefix; an empty Prefix adds NewPrefix to every name.
		public string Prefix = "";

		public string NewPrefix = "";

		public string Suffix = "";

		public string NewSuffix = "";

		public override string Kind => "Rename";

		public override string Title => "Rename";

		public override string Summary
		{
			get
			{
				List<string> parts = new List<string>();
				if (Search.Length > 0)
				{
					parts.Add("\"" + Search + "\" → \"" + ReplaceWith + "\"");
				}
				if (Prefix.Length > 0 || NewPrefix.Length > 0)
				{
					parts.Add(Prefix.Length > 0 ? "prefix " + Prefix + " → " + Display(NewPrefix) : "add prefix " + NewPrefix);
				}
				if (Suffix.Length > 0 || NewSuffix.Length > 0)
				{
					parts.Add(Suffix.Length > 0 ? "suffix " + Suffix + " → " + Display(NewSuffix) : "add suffix " + NewSuffix);
				}
				return (parts.Count == 0 ? "no rules yet" : string.Join(" · ", parts)) + (OnlyProcessed ? " · processed only" : "");
			}
		}

		public override void Apply(List<Item> items, List<string> notes)
		{
			string[] filter = SplitList(Filter);
			for (int i = 0; i < items.Count; i++)
			{
				Item item = items[i];
				if ((OnlyProcessed && !item.Changed) || !MatchFilter(item, filter, out _))
				{
					continue;
				}
				string name = NewName(item.Name);
				if (name.Length == 0)
				{
					notes.Add("Rename: " + item.Name + " would get an empty name; left as is.");
				}
				else if (name != item.Name)
				{
					item.Name = name;
					item.Renamed = true;
				}
			}
		}

		public string NewName(string name)
		{
			StringComparison cmp = MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
			if (Search.Length > 0)
			{
				name = ReplaceAll(name, Search, ReplaceWith ?? "", cmp);
			}
			if (Prefix.Length == 0)
			{
				name = NewPrefix + name;
			}
			else if (name.StartsWith(Prefix, cmp))
			{
				name = NewPrefix + name.Substring(Prefix.Length);
			}
			if (Suffix.Length == 0)
			{
				name += NewSuffix;
			}
			else if (name.EndsWith(Suffix, cmp))
			{
				name = name.Substring(0, name.Length - Suffix.Length) + NewSuffix;
			}
			return name.Trim();
		}

		private static string ReplaceAll(string s, string find, string with, StringComparison cmp)
		{
			StringBuilder sb = new StringBuilder();
			int at = 0;
			int hit;
			while ((hit = s.IndexOf(find, at, cmp)) >= 0)
			{
				sb.Append(s, at, hit - at).Append(with);
				at = hit + find.Length;
			}
			return sb.Append(s, at, s.Length - at).ToString();
		}
	}

	private static string FilterText(string filter)
	{
		string[] f = SplitList(filter);
		return f.Length == 0 ? "all files" : string.Join(", ", filter.Split(',', ';').Select(x => x.Trim()).Where(x => x.Length > 0));
	}

	private static string FirstOf(string list)
	{
		string first = (list ?? "").Split(',', ';').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0);
		return first ?? "?";
	}

	private static string Display(string suffix)
	{
		return string.IsNullOrWhiteSpace(suffix) ? "(nothing)" : suffix.Trim();
	}

	// Removes the used items and puts the new ones where their first source was.
	private static void Replace(List<Item> items, HashSet<Item> used, List<KeyValuePair<int, Item>> made)
	{
		List<Item> result = new List<Item>();
		for (int i = 0; i <= items.Count; i++)
		{
			foreach (KeyValuePair<int, Item> kv in made)
			{
				if (kv.Key == i)
				{
					result.Add(kv.Value);
				}
			}
			if (i < items.Count && !used.Contains(items[i]))
			{
				result.Add(items[i]);
			}
		}
		items.Clear();
		items.AddRange(result);
	}

	public static Op Create(string kind)
	{
		return kind switch
		{
			"Pack" => new PackOp(),
			"Unpack" => new UnpackOp(),
			"Pixel" => new PixelOp(),
			"Resize" => new ResizeOp(),
			"Convert" => new ConvertOp(),
			"PbrFix" => new PbrFixOp(),
			"Rename" => new RenameOp(),
			_ => null,
		};
	}

	// ---------------------------------------------------------------- export settings

	public enum FormatChoice
	{
		SameAsSource,
		Png,
		Tga,
		Tiff,
		Jpeg
	}

	public enum DepthChoice
	{
		FollowSource,
		Eight,
		Sixteen
	}

	public enum OutputPlace
	{
		NextToSource,
		Subfolder,
		Folder
	}

	public enum SourceAction
	{
		Keep,
		MoveToRaw,
		Delete
	}

	public sealed class Export
	{
		public FormatChoice Format;

		public DepthChoice Depth;

		public OutputPlace Place;

		public string SubfolderName = "Processed";

		public string FolderPath = "";

		public SourceAction Sources;
	}

	// Name of the folder sources move into (Settings > Files, "RAW" by default).
	public static string RawFolder => AppSettings.SafeRawFolder;

	// Image files in the folder; the RAW and output subfolders are skipped so a second run doesn't pick them up.
	public static List<string> Scan(string folder, bool recurse, Export ex)
	{
		List<string> files = new List<string>();
		if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
		{
			return files;
		}
		HashSet<string> skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { RawFolder };
		if (ex.Place == OutputPlace.Subfolder && !string.IsNullOrWhiteSpace(ex.SubfolderName))
		{
			skip.Add(ex.SubfolderName.Trim());
		}
		Stack<string> dirs = new Stack<string>();
		dirs.Push(folder);
		while (dirs.Count > 0)
		{
			string dir = dirs.Pop();
			try
			{
				files.AddRange(Directory.GetFiles(dir).Where(f => ImageExtensions.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
				if (recurse)
				{
					foreach (string sub in Directory.GetDirectories(dir).OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase))
					{
						if (!skip.Contains(Path.GetFileName(sub)))
						{
							dirs.Push(sub);
						}
					}
				}
			}
			catch (Exception)
			{
			}
		}
		return files;
	}

	// ---------------------------------------------------------------- plan

	public sealed class Output
	{
		public Item Item;

		public string Target;

		public ImageCore.OutputFormat Format;

		public List<string> Sources;

		public string Steps;

		// A renamed file that keeps its format: copied byte for byte instead of re-encoded.
		public bool CopyOnly;

		// Replaces a file that isn't one of this batch's sources.
		public bool Overwrites;
	}

	public sealed class Plan
	{
		public int FileCount;

		public List<Output> Outputs = new List<Output>();

		// Sources the outputs replace: these are moved to RAW or deleted when asked.
		public List<string> Consumed = new List<string>();

		public List<string> Notes = new List<string>();
	}

	public static Plan MakePlan(IList<string> files, IList<Op> ops, Export ex)
	{
		Plan plan = new Plan
		{
			FileCount = files.Count
		};
		List<Item> items = files.Select(f => new Item
		{
			Folder = Path.GetDirectoryName(f),
			Name = Path.GetFileNameWithoutExtension(f),
			Ext = Path.GetExtension(f),
			OriginalName = Path.GetFileNameWithoutExtension(f),
			Node = new Node
			{
				SourcePath = f,
				Step = "Source"
			}
		}).ToList();
		foreach (Op op in ops)
		{
			if (!op.Enabled)
			{
				continue;
			}
			try
			{
				op.Apply(items, plan.Notes);
			}
			catch (Exception e)
			{
				plan.Notes.Add(op.Title + ": " + e.Message);
			}
		}
		// Sources still present unchanged stay where they are.
		HashSet<string> untouched = new HashSet<string>(items.Where(i => !i.Changed).Select(i => i.Node.SourcePath), StringComparer.OrdinalIgnoreCase);
		Dictionary<string, Output> byTarget = new Dictionary<string, Output>(StringComparer.OrdinalIgnoreCase);
		foreach (Item item in items.Where(i => i.Changed))
		{
			ImageCore.OutputFormat fmt = ex.Format switch
			{
				FormatChoice.Png => ImageCore.OutputFormat.Png,
				FormatChoice.Tga => ImageCore.OutputFormat.Tga,
				FormatChoice.Tiff => ImageCore.OutputFormat.Tiff,
				FormatChoice.Jpeg => ImageCore.OutputFormat.Jpeg,
				_ => ImageCore.FormatFromExtension(item.Ext, ImageCore.OutputFormat.Png),
			};
			string ext = ex.Format == FormatChoice.SameAsSource ? item.Ext.ToLowerInvariant() : ImageCore.ExtensionFor(fmt);
			string dir = ex.Place switch
			{
				OutputPlace.Subfolder => Path.Combine(item.Folder, string.IsNullOrWhiteSpace(ex.SubfolderName) ? "Processed" : ex.SubfolderName.Trim()),
				OutputPlace.Folder => string.IsNullOrWhiteSpace(ex.FolderPath) ? item.Folder : ex.FolderPath,
				_ => item.Folder,
			};
			string target = Path.Combine(dir, item.Name + ext);
			string src = item.Node.SourcePath;
			Output o = new Output
			{
				Item = item,
				Target = target,
				Format = fmt,
				Sources = Leaves(item.Node),
				Steps = string.Join(" → ", StepsOf(item.Node, item.Renamed)),
				CopyOnly = src != null && ex.Depth == DepthChoice.FollowSource && string.Equals(Path.GetExtension(src), ext, StringComparison.OrdinalIgnoreCase)
			};
			if (byTarget.TryGetValue(target, out var earlier))
			{
				plan.Notes.Add(Path.GetFileName(target) + " is made twice; the later one is kept.");
				plan.Outputs.Remove(earlier);
			}
			byTarget[target] = o;
			plan.Outputs.Add(o);
		}
		HashSet<string> consumed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (Output o in plan.Outputs)
		{
			foreach (string s in o.Sources)
			{
				if (!untouched.Contains(s))
				{
					consumed.Add(s);
				}
			}
		}
		plan.Consumed = consumed.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
		bool sourcesLeave = ex.Sources != SourceAction.Keep;
		foreach (Output o in plan.Outputs)
		{
			o.Overwrites = File.Exists(o.Target) && !(sourcesLeave && consumed.Contains(o.Target));
		}
		if (ex.Depth == DepthChoice.Sixteen && ex.Format != FormatChoice.Png && plan.Outputs.Any(o => o.Format != ImageCore.OutputFormat.Png))
		{
			plan.Notes.Add("16-bit is saved for PNG only; other formats are written at 8 bits.");
		}
		return plan;
	}

	public static List<string> Leaves(Node n)
	{
		List<string> list = new List<string>();
		void Walk(Node x)
		{
			if (x.SourcePath != null)
			{
				if (!list.Contains(x.SourcePath))
				{
					list.Add(x.SourcePath);
				}
				return;
			}
			foreach (Node i in x.Inputs)
			{
				Walk(i);
			}
		}
		Walk(n);
		return list;
	}

	private static List<string> StepsOf(Node n, bool renamed)
	{
		List<string> steps = new List<string>();
		void Walk(Node x)
		{
			foreach (Node i in x.Inputs)
			{
				Walk(i);
			}
			if (x.SourcePath == null && (steps.Count == 0 || steps[steps.Count - 1] != x.Step))
			{
				steps.Add(x.Step);
			}
		}
		Walk(n);
		if (renamed || steps.Count == 0)
		{
			steps.Add("Rename");
		}
		return steps;
	}

	// ---------------------------------------------------------------- run

	public sealed class Result
	{
		public int Written;

		public int Moved;

		public int Deleted;

		public bool Cancelled;

		// The first file written, for "open the output folder".
		public string FirstOutput;

		public List<string> Errors = new List<string>();
	}

	// Writes every output to a temporary file first; sources are moved or deleted only after their outputs
	// were written, and only then do the temporary files take their final names. A failed output keeps its sources.
	public static Result Run(Plan plan, Export ex, IProgress<int> progress, CancellationToken cancel)
	{
		Result result = new Result();
		// How many times each recipe node is still needed, so shared inputs are read once and freed after.
		Dictionary<Node, int> refs = new Dictionary<Node, int>();
		void Count(Node n)
		{
			refs.TryGetValue(n, out var c);
			refs[n] = c + 1;
			if (c == 0)
			{
				foreach (Node i in n.Inputs)
				{
					Count(i);
				}
			}
		}
		foreach (Output o in plan.Outputs.Where(x => !x.CopyOnly))
		{
			Count(o.Item.Node);
		}
		Dictionary<Node, FloatImage> cache = new Dictionary<Node, FloatImage>();
		FloatImage Get(Node n)
		{
			if (cache.TryGetValue(n, out var hit))
			{
				if (--refs[n] <= 0)
				{
					cache.Remove(n);
				}
				return hit;
			}
			FloatImage img = n.SourcePath != null ? FloatImage.Load(n.SourcePath) : n.Compute(n.Inputs.Select(Get).ToArray());
			if (--refs[n] > 0)
			{
				cache[n] = img;
			}
			return img;
		}
		List<KeyValuePair<Output, string>> written = new List<KeyValuePair<Output, string>>();
		HashSet<string> keepSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		for (int k = 0; k < plan.Outputs.Count; k++)
		{
			if (cancel.IsCancellationRequested)
			{
				result.Cancelled = true;
				break;
			}
			Output o = plan.Outputs[k];
			string temp = o.Target + ".glbatch~";
			try
			{
				Directory.CreateDirectory(Path.GetDirectoryName(o.Target));
				if (o.CopyOnly)
				{
					File.Copy(o.Item.Node.SourcePath, temp, overwrite: true);
				}
				else
				{
					FloatImage img = DropOpaqueAlpha(Get(o.Item.Node));
					if (o.Format == ImageCore.OutputFormat.Png)
					{
						bool sixteen = ex.Depth == DepthChoice.Sixteen || (ex.Depth == DepthChoice.FollowSource && img.SourceBitDepth >= 16);
						PngIO.Write(temp, img, sixteen);
					}
					else
					{
						using Bitmap bmp = img.ToBitmap();
						ImageCore.Save(bmp, temp, o.Format);
					}
				}
				written.Add(new KeyValuePair<Output, string>(o, temp));
			}
			catch (Exception e)
			{
				result.Errors.Add(Path.GetFileName(o.Target) + ": " + e.Message);
				keepSources.UnionWith(o.Sources);
				TryDelete(temp);
			}
			progress?.Report((k + 1) * 90 / Math.Max(1, plan.Outputs.Count));
		}
		if (result.Cancelled)
		{
			foreach (KeyValuePair<Output, string> w in written)
			{
				TryDelete(w.Value);
			}
			return result;
		}
		// Sources of outputs that weren't written (cancelled or failed) stay.
		HashSet<Output> done = new HashSet<Output>(written.Select(w => w.Key));
		foreach (Output o in plan.Outputs.Where(x => !done.Contains(x)))
		{
			keepSources.UnionWith(o.Sources);
		}
		if (ex.Sources != SourceAction.Keep)
		{
			foreach (string s in plan.Consumed.Where(x => !keepSources.Contains(x)))
			{
				try
				{
					if (ex.Sources == SourceAction.MoveToRaw)
					{
						string raw = Path.Combine(Path.GetDirectoryName(s), RawFolder);
						Directory.CreateDirectory(raw);
						File.Move(s, Unique(Path.Combine(raw, Path.GetFileName(s))));
						result.Moved++;
					}
					else
					{
						if (AppSettings.DeletePermanently)
						{
							File.Delete(s);
						}
						else
						{
							RecycleFile(s);
						}
						result.Deleted++;
					}
				}
				catch (Exception e)
				{
					result.Errors.Add(Path.GetFileName(s) + ": " + e.Message);
				}
			}
		}
		foreach (KeyValuePair<Output, string> w in written)
		{
			try
			{
				if (File.Exists(w.Key.Target))
				{
					File.Delete(w.Key.Target);
				}
				File.Move(w.Value, w.Key.Target);
				result.Written++;
				result.FirstOutput ??= w.Key.Target;
			}
			catch (Exception e)
			{
				result.Errors.Add(Path.GetFileName(w.Key.Target) + ": " + e.Message);
			}
		}
		progress?.Report(100);
		return result;
	}

	// The loaders always return RGBA; an alpha that is fully opaque isn't written, so RGB files stay RGB.
	private static FloatImage DropOpaqueAlpha(FloatImage img)
	{
		if (img.Channels != 4)
		{
			return img;
		}
		int n = img.Width * img.Height;
		for (int i = 0; i < n; i++)
		{
			if (img.Data[i * 4 + 3] < 0.999f)
			{
				return img;
			}
		}
		FloatImage o = new FloatImage(img.Width, img.Height, 3);
		for (int i = 0; i < n; i++)
		{
			o.Data[i * 3] = img.Data[i * 4];
			o.Data[i * 3 + 1] = img.Data[i * 4 + 1];
			o.Data[i * 3 + 2] = img.Data[i * 4 + 2];
		}
		o.SourceBitDepth = img.SourceBitDepth;
		return o;
	}

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct ShFileOp
	{
		public IntPtr Hwnd;

		public uint Func;

		public string From;

		public string To;

		public ushort Flags;

		public bool Aborted;

		public IntPtr NameMappings;

		public string ProgressTitle;
	}

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern int SHFileOperation(ref ShFileOp op);

	// Sends a file to the Recycle Bin (silently), so a Delete can still be undone.
	private static void RecycleFile(string path)
	{
		const uint FO_DELETE = 3;
		const ushort FOF_SILENT = 0x4, FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40, FOF_NOERRORUI = 0x400;
		ShFileOp op = new ShFileOp
		{
			Func = FO_DELETE,
			From = Path.GetFullPath(path) + "\0\0",
			Flags = FOF_SILENT | FOF_NOCONFIRMATION | FOF_ALLOWUNDO | FOF_NOERRORUI
		};
		int rc = SHFileOperation(ref op);
		if (rc != 0 || op.Aborted || File.Exists(path))
		{
			throw new IOException("couldn't move it to the Recycle Bin (code " + rc + ")");
		}
	}

	private static void TryDelete(string path)
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch (Exception)
		{
		}
	}

	// "RAW/T_Rock_AO.png" -> "RAW/T_Rock_AO (2).png" when the name is taken.
	private static string Unique(string path)
	{
		if (!File.Exists(path))
		{
			return path;
		}
		string dir = Path.GetDirectoryName(path);
		string name = Path.GetFileNameWithoutExtension(path);
		string ext = Path.GetExtension(path);
		for (int i = 2; ; i++)
		{
			string p = Path.Combine(dir, name + " (" + i + ")" + ext);
			if (!File.Exists(p))
			{
				return p;
			}
		}
	}

	// ---------------------------------------------------------------- saved stacks

	// Plain text: a [Kind] line per operation (and [Export] for the export settings), then Field=Value lines.
	public static string Serialize(IEnumerable<Op> ops, Export ex)
	{
		StringBuilder sb = new StringBuilder("# GL Map Packer batch stack\r\n");
		foreach (Op op in ops)
		{
			WriteFields(sb, op.Kind, op);
		}
		if (ex != null)
		{
			WriteFields(sb, "Export", ex);
		}
		return sb.ToString();
	}

	private static void WriteFields(StringBuilder sb, string section, object obj)
	{
		sb.Append('[').Append(section).Append("]\r\n");
		foreach (FieldInfo f in obj.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
		{
			object v = f.GetValue(obj);
			string text = v is IFormattable fv ? fv.ToString(null, CultureInfo.InvariantCulture) : (v?.ToString() ?? "");
			sb.Append(f.Name).Append('=').Append(text.Replace("\r", "").Replace("\n", " ")).Append("\r\n");
		}
	}

	public static List<Op> Deserialize(string text, Export ex)
	{
		List<Op> ops = new List<Op>();
		object current = null;
		foreach (string raw in text.Split('\n'))
		{
			string line = raw.TrimEnd('\r');
			if (line.StartsWith("#") || line.Trim().Length == 0)
			{
				continue;
			}
			if (line.StartsWith("[") && line.EndsWith("]"))
			{
				string kind = line.Substring(1, line.Length - 2);
				if (kind == "Export")
				{
					current = ex;
					continue;
				}
				Op op = Create(kind);
				if (op != null)
				{
					ops.Add(op);
				}
				current = op;
				continue;
			}
			int eq = line.IndexOf('=');
			if (current == null || eq <= 0)
			{
				continue;
			}
			FieldInfo f = current.GetType().GetField(line.Substring(0, eq), BindingFlags.Public | BindingFlags.Instance);
			if (f == null)
			{
				continue;
			}
			string value = line.Substring(eq + 1);
			try
			{
				object v = f.FieldType.IsEnum ? Enum.Parse(f.FieldType, value, ignoreCase: true) : (f.FieldType == typeof(string) ? value : Convert.ChangeType(value, f.FieldType, CultureInfo.InvariantCulture));
				f.SetValue(current, v);
			}
			catch (Exception)
			{
			}
		}
		return ops;
	}
}
