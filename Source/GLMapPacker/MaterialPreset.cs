using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace GLMapPacker;

public static class MaterialPreset
{
	public const string ShaderOpenPBR = "openPBRSurface";

	public const string ShaderUSD = "usdPreviewSurface";

	public const string ShaderPrincipled = "principledBSDF";

	public enum Software
	{
		Maya,
		Blender
	}

	public static string SoftwareKey(Software software)
	{
		return (software == Software.Blender) ? "blender" : "maya";
	}

	public static string BridgeFolder(Software software)
	{
		return (software == Software.Blender) ? "blender_bridge" : "maya_bridge";
	}

	public static string DisplayPath(Software software)
	{
		string root = string.IsNullOrWhiteSpace(Settings.BridgeFolder) ? "%TEMP%" : ForwardSlashes(Settings.BridgeFolder.Trim().TrimEnd('/', '\\'));
		return root + "/" + BridgeFolder(software) + "/material_preset.json";
	}

	// Suffixes stripped from file names to get the material name (Settings > Naming).
	public static bool IsCustom(MapType t) => t >= MapType.User0;

	// Every slot in use: the built-in ones and the studio's own.
	public static MapType[] Slots => ((MapType[])Enum.GetValues(typeof(MapType))).Where(t => !IsCustom(t) || CustomMaps.InUse(KindOf(t))).ToArray();

	internal static Settings.MapKind KindOf(MapType t)
	{
		if (IsCustom(t))
		{
			return Settings.MapKind.User0 + (t - MapType.User0);
		}
		return t switch
		{
			MapType.Albedo => Settings.MapKind.Albedo,
			MapType.Roughness => Settings.MapKind.Roughness,
			MapType.Metallic => Settings.MapKind.Metallic,
			MapType.Normal => Settings.MapKind.Normal,
			MapType.AO => Settings.MapKind.AO,
			MapType.Opacity => Settings.MapKind.Opacity,
			MapType.ORM => Settings.MapKind.ORM,
			_ => Settings.MapKind.Emission,
		};
	}

	public static string Key(MapType t)
	{
		if (IsCustom(t))
		{
			return CustomMaps.Key(KindOf(t));
		}
		return t switch
		{
			MapType.Albedo => "albedo", 
			MapType.Roughness => "roughness", 
			MapType.Metallic => "metallic", 
			MapType.Normal => "normal", 
			MapType.AO => "ao", 
			MapType.Opacity => "opacity", 
			MapType.Emission => "emission", 
			MapType.ORM => "orm", 
			_ => t.ToString().ToLowerInvariant(), 
		};
	}

	public static string Label(MapType t)
	{
		if (IsCustom(t))
		{
			return CustomMaps.Name(KindOf(t));
		}
		if (t == MapType.AO)
		{
			return "Ambient Occlusion";
		}
		return t.ToString();
	}

	// The slots a packed ORM texture replaces.
	public static bool IsOrmInput(MapType t)
	{
		return t == MapType.AO || t == MapType.Roughness || t == MapType.Metallic;
	}

	public static bool IsCore(MapType t)
	{
		return t == MapType.Albedo || t == MapType.Roughness || t == MapType.Metallic || t == MapType.Normal;
	}

	public static string DeriveMaterialName(IDictionary<MapType, string> maps)
	{
		MapType chosenType;
		string text = PickSourceForName(maps, out chosenType);
		if (string.IsNullOrEmpty(text))
		{
			return Settings.MaterialPrefix + "material";
		}
		string stem = FileStemCrossPlatform(text);
		string name = StripKnownSuffix(stem, chosenType);
		name = StripTexturePrefix(name);
		if (string.IsNullOrEmpty(name))
		{
			name = "material";
		}
		return Settings.MaterialPrefix + name;
	}

	private static string StripTexturePrefix(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return name;
		}
		bool flag = true;
		while (flag)
		{
			flag = false;
			string[] array = new string[2] { Settings.TexturePrefix, Settings.MaterialPrefix };
			foreach (string text in array)
			{
				if (!string.IsNullOrEmpty(text) && name.Length >= text.Length && name.Substring(0, text.Length).Equals(text, StringComparison.OrdinalIgnoreCase))
				{
					name = name.Substring(text.Length);
					flag = true;
				}
			}
		}
		return name.Trim('_');
	}

	private static string FileStemCrossPlatform(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			return "";
		}
		int num = Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\'));
		string text = ((num < 0) ? path : path.Substring(num + 1));
		int num2 = text.LastIndexOf('.');
		if (num2 > 0)
		{
			text = text.Substring(0, num2);
		}
		return text;
	}

	private static string PickSourceForName(IDictionary<MapType, string> maps, out MapType chosenType)
	{
		if (maps.TryGetValue(MapType.Albedo, out var value) && !string.IsNullOrEmpty(value))
		{
			chosenType = MapType.Albedo;
			return value;
		}
		MapType[] array = (MapType[])Enum.GetValues(typeof(MapType));
		foreach (MapType mapType in array)
		{
			if (maps.TryGetValue(mapType, out var value2) && !string.IsNullOrEmpty(value2))
			{
				chosenType = mapType;
				return value2;
			}
		}
		chosenType = MapType.Albedo;
		return null;
	}

	private static string StripKnownSuffix(string stem, MapType type)
	{
		{
			// Longest first, so "_Normal" is stripped before "_N" could match.
			string[] array = Settings.SuffixList(KindOf(type)).OrderByDescending(x => x.Length).ToArray();
			foreach (string text in array)
			{
				if (stem.EndsWith(text, StringComparison.OrdinalIgnoreCase))
				{
					return stem.Substring(0, stem.Length - text.Length);
				}
			}
		}
		return stem;
	}

	public static string BuildJson(string message, string materialName, string shaderType, IDictionary<MapType, string> maps, Software software = Software.Maya, string ormPath = null)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("{\n");
		stringBuilder.Append("  \"message\": ").Append(JsonString(message)).Append(",\n");
		stringBuilder.Append("  \"software\": ").Append(JsonString(SoftwareKey(software))).Append(",\n");
		stringBuilder.Append("  \"materialName\": ").Append(JsonString(materialName)).Append(",\n");
		stringBuilder.Append("  \"shaderType\": ").Append(JsonString(shaderType)).Append(",\n");
		stringBuilder.Append("  \"maps\": {");
		List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();
		MapType[] array = (MapType[])Enum.GetValues(typeof(MapType));
		foreach (MapType mapType in array)
		{
			if (maps.TryGetValue(mapType, out var value) && !string.IsNullOrEmpty(value))
			{
				list.Add(new KeyValuePair<string, string>(Key(mapType), ForwardSlashes(value)));
			}
		}
		// Packed AO / Roughness / Metallic (Import as ORM). A loaded ORM map is already in the list.
		if (!string.IsNullOrEmpty(ormPath) && !list.Any(kv => kv.Key == "orm"))
		{
			list.Add(new KeyValuePair<string, string>("orm", ForwardSlashes(ormPath)));
		}
		if (list.Count == 0)
		{
			stringBuilder.Append("}\n");
		}
		else
		{
			stringBuilder.Append('\n');
			for (int j = 0; j < list.Count; j++)
			{
				stringBuilder.Append("    ").Append(JsonString(list[j].Key)).Append(": ")
					.Append(JsonString(list[j].Value));
				stringBuilder.Append((j >= list.Count - 1) ? "\n" : ",\n");
			}
			stringBuilder.Append("  }");
			// Colour space of the studio's own maps, which the importer can't know from the name.
			MapType[] custom = maps.Keys.Where(t => IsCustom(t) && !string.IsNullOrEmpty(maps[t])).OrderBy(t => t).ToArray();
			if (custom.Length > 0)
			{
				stringBuilder.Append(",\n  \"customMaps\": { ").Append(string.Join(", ", custom.Select(t => JsonString(Key(t)) + ": " + JsonString(CustomMaps.Of(KindOf(t)).Color ? "sRGB" : "Raw")))).Append(" }");
			}
			stringBuilder.Append("\n");
		}
		stringBuilder.Append("}\n");
		return stringBuilder.ToString();
	}

	// ---------------------------------------------------------------- ORM packing

	public static bool HasOrmInputs(IDictionary<MapType, string> maps)
	{
		return new MapType[3] { MapType.AO, MapType.Roughness, MapType.Metallic }.Any(t => maps.TryGetValue(t, out var p) && !string.IsNullOrEmpty(p));
	}

	// Where the packed texture goes: next to the roughness map (else metallic, else AO), named from the
	// material: M_Rock -> T_Rock_ORM.png (prefixes and the ORM suffix come from Settings > Naming).
	public static string OrmPath(IDictionary<MapType, string> maps, string materialName)
	{
		string source = new MapType[3] { MapType.Roughness, MapType.Metallic, MapType.AO }.Select(t => maps.TryGetValue(t, out var p) ? p : null).First(p => !string.IsNullOrEmpty(p));
		string baseName = StripTexturePrefix(materialName);
		if (string.IsNullOrEmpty(baseName))
		{
			baseName = "material";
		}
		return Path.Combine(Path.GetDirectoryName(source), Settings.TexturePrefix + baseName + Settings.Primary(Settings.MapKind.ORM) + ".png");
	}

	// Packs AO (R), Roughness (G) and Metallic (B) into one PNG. Missing maps are filled like the Batch
	// pack step: AO and Roughness white, Metallic black. Maps of different sizes are resampled to the
	// largest; the PNG is 16-bit when any input is.
	public static void PackOrm(IDictionary<MapType, string> maps, string target)
	{
		MapType[] order = new MapType[3] { MapType.AO, MapType.Roughness, MapType.Metallic };
		float[] fill = new float[3] { 1f, 1f, 0f };
		FloatImage[] gray = new FloatImage[3];
		int w = 0;
		int h = 0;
		bool sixteen = false;
		for (int c = 0; c < 3; c++)
		{
			if (maps.TryGetValue(order[c], out var p) && !string.IsNullOrEmpty(p))
			{
				FloatImage img = FloatImage.Load(p);
				sixteen |= img.SourceBitDepth >= 16;
				gray[c] = img.ToGray();
				if (img.Width * img.Height > w * h)
				{
					w = img.Width;
					h = img.Height;
				}
			}
		}
		if (w == 0)
		{
			throw new InvalidOperationException("Assign an AO, Roughness or Metallic map to pack.");
		}
		FloatImage orm = new FloatImage(w, h, 3);
		for (int c = 0; c < 3; c++)
		{
			FloatImage g = gray[c];
			if (g != null && (g.Width != w || g.Height != h))
			{
				g = g.Resize(w, h);
			}
			for (int i = 0; i < w * h; i++)
			{
				orm.Data[i * 3 + c] = g == null ? fill[c] : g.Data[i];
			}
		}
		Directory.CreateDirectory(Path.GetDirectoryName(target));
		PngIO.Write(target, orm, sixteen);
	}

	// The maps the preset sends when an ORM is used: it replaces AO, Roughness and Metallic.
	public static Dictionary<MapType, string> WithoutOrmInputs(IDictionary<MapType, string> maps)
	{
		Dictionary<MapType, string> rest = new Dictionary<MapType, string>();
		foreach (KeyValuePair<MapType, string> kv in maps)
		{
			if (!IsOrmInput(kv.Key))
			{
				rest[kv.Key] = kv.Value;
			}
		}
		return rest;
	}

	public static string ForwardSlashes(string path)
	{
		return path?.Replace('\\', '/');
	}

	private static string JsonString(string s)
	{
		if (s == null)
		{
			return "null";
		}
		StringBuilder stringBuilder = new StringBuilder(s.Length + 2);
		stringBuilder.Append('"');
		foreach (char c in s)
		{
			switch (c)
			{
			case '\b':
				stringBuilder.Append("\\b");
				continue;
			case '\f':
				stringBuilder.Append("\\f");
				continue;
			case '\n':
				stringBuilder.Append("\\n");
				continue;
			case '\r':
				stringBuilder.Append("\\r");
				continue;
			case '\t':
				stringBuilder.Append("\\t");
				continue;
			}
			if (c != '"')
			{
				if (c == '\\')
				{
					stringBuilder.Append("\\\\");
				}
				else if (c < ' ')
				{
					StringBuilder stringBuilder2 = stringBuilder.Append("\\u");
					int num = c;
					stringBuilder2.Append(num.ToString("x4", CultureInfo.InvariantCulture));
				}
				else
				{
					stringBuilder.Append(c);
				}
			}
			else
			{
				stringBuilder.Append("\\\"");
			}
		}
		stringBuilder.Append('"');
		return stringBuilder.ToString();
	}

	public static string TargetPath(Software software = Software.Maya)
	{
		string path = Path.Combine(Settings.BridgeRoot, BridgeFolder(software));
		return Path.Combine(path, "material_preset.json");
	}

	public static string WriteAtomic(string json, Software software = Software.Maya)
	{
		return WriteAtomic(json, TargetPath(software));
	}

	public static string WriteAtomic(string json, string text)
	{
		string directoryName = Path.GetDirectoryName(text);
		Directory.CreateDirectory(directoryName);
		string text2 = text + ".tmp";
		File.WriteAllText(text2, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		if (File.Exists(text))
		{
			File.Replace(text2, text, null);
		}
		else
		{
			File.Move(text2, text);
		}
		return text;
	}
}
