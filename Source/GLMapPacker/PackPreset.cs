using System;
using System.Collections.Generic;
using System.Linq;

namespace GLMapPacker;

// What goes in each channel of a packed texture, e.g. R = AO, G = Roughness, B = Metallic. Built in, or from
// the studio file. A channel is a map type, "Smoothness" (roughness inverted), "White", "Black" or empty;
// any other word is only a label for a map the app has no type for.
public sealed class PackPreset
{
	public string Name;

	public string[] Channels = new string[4] { "", "", "", "" };

	// Ends the packed file's name, e.g. "_ORM".
	public string Suffix = "";

	private static PackPreset Make(string name, string suffix, params string[] channels)
	{
		return new PackPreset { Name = name, Suffix = suffix, Channels = channels };
	}

	public static List<PackPreset> BuiltIn()
	{
		string orm = Settings.Primary(Settings.MapKind.ORM);
		return new List<PackPreset>
		{
			Make("Unreal ORM (R=AO, G=Rough, B=Metal)", orm, "AO", "Roughness", "Metallic", ""),
			Make("Unity HDRP mask (R=Metal, G=AO, B=Detail, A=Smooth)", "_Mask", "Metallic", "AO", "Detail", "Smoothness"),
			Make("glTF metallic-roughness (G=Rough, B=Metal)", "_MetallicRoughness", "", "Roughness", "Metallic", ""),
		};
	}

	// The studio's presets, then the built-in ones unless the studio only allows its own.
	public static List<PackPreset> Available()
	{
		List<PackPreset> list = new List<PackPreset>(Studio.PackPresets);
		if (!Studio.IsLocked("pack.preset"))
		{
			list.AddRange(BuiltIn());
		}
		return list;
	}

	public static bool IsKnown(string channel)
	{
		return channel.Length == 0 || Is(channel, "White") || Is(channel, "Black") || Is(channel, "Smoothness") || Enum.TryParse(channel, true, out Settings.MapKind _);
	}

	private static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

	public bool Inverted(int c) => Is(Channels[c], "Smoothness");

	public bool White(int c) => Is(Channels[c], "White");

	public bool Black(int c) => Is(Channels[c], "Black");

	// The map that fills channel c, or null.
	public Settings.MapKind? Kind(int c)
	{
		return Inverted(c) ? Settings.MapKind.Roughness : Enum.TryParse(Channels[c], true, out Settings.MapKind k) ? k : (Settings.MapKind?)null;
	}

	public void ApplyTo(BatchCore.PackOp op)
	{
		string[] suffix = new string[4];
		BatchCore.Pick[] pick = new BatchCore.Pick[4];
		BatchCore.Fill[] fill = new BatchCore.Fill[4];
		for (int c = 0; c < 4; c++)
		{
			Settings.MapKind? kind = Kind(c);
			suffix[c] = kind == null ? "" : Settings.SuffixText(kind.Value);
			pick[c] = Inverted(c) ? BatchCore.Pick.Inverted : BatchCore.Pick.Red;
			// A missing map takes its neutral value: no occlusion, rough, not metal. Alpha defaults to opaque.
			fill[c] = White(c) || (c == 3 && kind == null && !Black(c)) || kind == Settings.MapKind.AO || (kind == Settings.MapKind.Roughness && !Inverted(c)) || kind == Settings.MapKind.Opacity
				? BatchCore.Fill.White : BatchCore.Fill.Black;
		}
		(op.SuffixR, op.SuffixG, op.SuffixB, op.SuffixA) = (suffix[0], suffix[1], suffix[2], suffix[3]);
		(op.PickR, op.PickG, op.PickB, op.PickA) = (pick[0], pick[1], pick[2], pick[3]);
		(op.MissingR, op.MissingG, op.MissingB, op.MissingA) = (fill[0], fill[1], fill[2], fill[3]);
		if (Suffix.Length > 0)
		{
			op.OutputSuffix = Suffix;
		}
	}
}
