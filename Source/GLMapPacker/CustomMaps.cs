using System;
using System.Collections.Generic;
using System.Linq;

namespace GLMapPacker;

// The studio's own map types (Settings > Naming > Custom maps): masks or shader maps the app has no built-in
// type for. Eight fixed slots, User 0 to User 7. Once one has a name or a suffix, every tool that sorts files
// by suffix knows it. Its pixels are carried as they are, alpha included.
public static class CustomMaps
{
	public const int Count = 8;

	public sealed class Slot
	{
		public string Name = "";
		// Comma separated like the built-in lists; empty uses "_" and the name.
		public string Suffix = "";
		// Colour (sRGB) rather than mask or data. Only matters to the programs that import it.
		public bool Color;
	}

	public static readonly Slot[] Slots = Enumerable.Range(0, Count).Select(_ => new Slot()).ToArray();

	public static readonly Settings.MapKind[] All = Enumerable.Range(0, Count).Select(i => Settings.MapKind.User0 + i).ToArray();

	public static bool Is(Settings.MapKind k) => k >= Settings.MapKind.User0;

	public static Slot Of(Settings.MapKind k) => Slots[k - Settings.MapKind.User0];

	public static bool InUse(Settings.MapKind k) => Is(k) && (Of(k).Name.Trim().Length > 0 || Of(k).Suffix.Trim().Length > 0);

	public static IEnumerable<Settings.MapKind> Active => All.Where(InUse);

	public static string Name(Settings.MapKind k)
	{
		string name = Of(k).Name.Trim();
		return name.Length > 0 ? name : "User " + (k - Settings.MapKind.User0);
	}

	public static string[] Suffixes(Settings.MapKind k)
	{
		string[] list = Of(k).Suffix.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
		return list.Length > 0 ? list : new[] { "_" + new string(Name(k).Where(char.IsLetterOrDigit).ToArray()) };
	}

	// The name used in exported presets: "Wetness Mask" -> "wetness_mask".
	public static string Key(Settings.MapKind k)
	{
		string Plain(Settings.MapKind x) => new string(Name(x).ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray()).Trim('_');
		string key = Plain(k);
		bool taken = key.Length == 0 || BuiltInKeys.Contains(key) || All.Any(x => x < k && InUse(x) && Plain(x) == key);
		return taken ? "user" + (k - Settings.MapKind.User0) + (key.Length > 0 ? "_" + key : "") : key;
	}

	private static readonly string[] BuiltInKeys = { "albedo", "roughness", "metallic", "normal", "ao", "opacity", "emission", "orm", "height" };

	// A map type by name: a built-in one, a custom one's own name, or "User 0".
	public static Settings.MapKind? Find(string text)
	{
		text = (text ?? "").Trim();
		foreach (Settings.MapKind k in Settings.MapKinds)
		{
			if (string.Equals(k.ToString(), text, StringComparison.OrdinalIgnoreCase))
			{
				return k;
			}
		}
		foreach (Settings.MapKind k in All)
		{
			if (InUse(k) && (string.Equals(Name(k), text, StringComparison.OrdinalIgnoreCase) || string.Equals(Key(k), text, StringComparison.OrdinalIgnoreCase)))
			{
				return k;
			}
		}
		foreach (Settings.MapKind k in All)
		{
			if (string.Equals(k.ToString(), text.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
			{
				return k;
			}
		}
		return null;
	}

	// The first suffix two maps share, explained, or null. A custom map wins over a built-in one.
	public static string Conflict()
	{
		Dictionary<string, Settings.MapKind> seen = new Dictionary<string, Settings.MapKind>(StringComparer.OrdinalIgnoreCase);
		foreach (Settings.MapKind k in Active)
		{
			foreach (string s in Suffixes(k))
			{
				string key = s.TrimStart('_', '-', '.', ' ');
				if (seen.TryGetValue(key, out Settings.MapKind other) && other != k)
				{
					return Name(other) + " and " + Name(k) + " both use " + s + ". " + Name(other) + " gets those files.";
				}
				seen[key] = k;
			}
		}
		foreach (Settings.MapKind k in Settings.MapKinds)
		{
			foreach (string s in Settings.SuffixList(k))
			{
				if (seen.TryGetValue(s.TrimStart('_', '-', '.', ' '), out Settings.MapKind custom))
				{
					return Name(custom) + " and " + Settings.KindLabel(k) + " both use " + s + ". " + Name(custom) + " gets those files.";
				}
			}
		}
		return null;
	}

	// A custom map is worked on as RGBA; it is saved with only the channels it really uses.
	public static FloatImage Compact(FloatImage img)
	{
		if (img.Channels != 4)
		{
			return img;
		}
		bool gray = true, opaque = true;
		const float tol = 0.5f / 65535f;
		for (int i = 0; i < img.Data.Length && (gray || opaque); i += 4)
		{
			gray &= Math.Abs(img.Data[i] - img.Data[i + 1]) <= tol && Math.Abs(img.Data[i] - img.Data[i + 2]) <= tol;
			opaque &= img.Data[i + 3] >= 1f - tol;
		}
		if (!opaque)
		{
			return img;
		}
		int ch = gray ? 1 : 3;
		FloatImage o = new FloatImage(img.Width, img.Height, ch) { SourceBitDepth = img.SourceBitDepth };
		for (int i = 0, n = img.Width * img.Height; i < n; i++)
		{
			for (int c = 0; c < ch; c++)
			{
				o.Data[i * ch + c] = img.Data[i * 4 + c];
			}
		}
		return o;
	}

	public static void Reset()
	{
		foreach (Slot s in Slots)
		{
			s.Name = s.Suffix = "";
			s.Color = false;
		}
	}
}
