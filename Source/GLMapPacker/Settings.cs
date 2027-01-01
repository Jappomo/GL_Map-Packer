using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace GLMapPacker;

// User preferences, saved as a flat JSON object in %APPDATA%/GLMapPacker/settings.json.
public static class Settings
{
	public enum ThemeMode
	{
		Light,
		Dark,
		System
	}

	// Map kinds that have a suffix list in the naming dictionary.
	public enum MapKind
	{
		Albedo,
		Normal,
		Roughness,
		Metallic,
		AO,
		ORM,
		Height,
		Emission,
		Opacity,
		// The studio's own maps; see CustomMaps.
		User0, User1, User2, User3, User4, User5, User6, User7
	}

	// The built-in ones.
	public static readonly MapKind[] MapKinds = ((MapKind[])Enum.GetValues(typeof(MapKind))).Where(k => k < MapKind.User0).ToArray();

	public static readonly int[] ScaleOptions = new int[7] { 0, 75, 100, 125, 150, 175, 200 };

	public static readonly int[] ResolutionOptions = new int[5] { 0, 512, 1024, 2048, 4096 };

	// Appearance
	public static ThemeMode Mode = ThemeMode.Dark;

	public static string LightTheme = "Original Light";

	public static string DarkTheme = "Original Dark";

	public static int UiScale;

	public static bool ReduceMotion;

	// Textures
	public static bool DirectX;

	public static ImageCore.OutputFormat Format = ImageCore.OutputFormat.Png;

	public static bool Png16 = true;

	public static int ConvertResolution;

	// Naming
	public static string TexturePrefix = "T_";

	public static string MaterialPrefix = "M_";

	public static readonly Dictionary<MapKind, string> Suffixes = DefaultSuffixes();

	// Files
	public static string RawFolder = "RAW";

	public static bool DeletePermanently;

	public static bool ConfirmOverwrite = true;

	public static bool OpenFolderAfterSave;

	public static bool RememberBatch = true;

	// Injector
	public static bool BlenderDefault;

	public static string BridgeFolder = "";

	// assign_to_selection in the run commands copied from Settings > Injector.
	public static bool AssignToSelection = true;

	// Injector: pack AO, Roughness and Metallic into one ORM texture on export.
	public static bool InjectorOrm;

	// Where Install puts Injector.py / Injector_Blender.py; empty uses the default folder.
	public static string MayaFolder = "";

	public static string BlenderFolder = "";

	// Path of the studio file (Settings > Studio); empty looks next to the exe.
	public static string StudioFile = "";

	public static string DefaultMayaFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "maya", "scripts");

	// The add-ons folder of the newest Blender found in %APPDATA%, else Documents\Blender\addons.
	public static string DefaultBlenderFolder
	{
		get
		{
			try
			{
				string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Blender Foundation", "Blender");
				if (Directory.Exists(root))
				{
					string newest = Directory.GetDirectories(root)
						.Select(d => new KeyValuePair<string, Version>(d, Version.TryParse(Path.GetFileName(d), out var v) ? v : null))
						.Where(p => p.Value != null)
						.OrderByDescending(p => p.Value)
						.Select(p => p.Key)
						.FirstOrDefault();
					if (newest != null)
					{
						return Path.Combine(newest, "scripts", "addons");
					}
				}
			}
			catch (Exception)
			{
			}
			return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Blender", "addons");
		}
	}

	public static string MayaInstallFolder => string.IsNullOrWhiteSpace(MayaFolder) ? DefaultMayaFolder : MayaFolder.Trim();

	public static string BlenderInstallFolder => string.IsNullOrWhiteSpace(BlenderFolder) ? DefaultBlenderFolder : BlenderFolder.Trim();

	public static string FolderPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GLMapPacker");

	public static string FilePath => Path.Combine(FolderPath, "settings.json");

	public static Dictionary<MapKind, string> DefaultSuffixes()
	{
		return new Dictionary<MapKind, string>
		{
			{ MapKind.Albedo, "_BaseColor, _Albedo, _Diffuse, _Diff, _Color, _Col, _BC, _A, _D" },
			{ MapKind.Normal, "_Normal, _NormalGL, _NormalDX, _Nrm, _Nor, _Norm, _N" },
			{ MapKind.Roughness, "_Roughness, _Rough, _Rgh" },
			{ MapKind.Metallic, "_Metallic, _Metalness, _Metal, _Mtl" },
			{ MapKind.AO, "_AO, _AmbientOcclusion, _Occlusion, _Occ" },
			{ MapKind.ORM, "_ORM, _ARM" },
			{ MapKind.Height, "_Height, _Displacement, _Disp, _Bump" },
			{ MapKind.Emission, "_Emissive, _Emission, _Emit, _Glow" },
			{ MapKind.Opacity, "_Opacity, _Alpha, _Transparency" }
		};
	}

	public static string KindLabel(MapKind k)
	{
		if (CustomMaps.Is(k))
		{
			return CustomMaps.Name(k);
		}
		return k switch
		{
			MapKind.AO => "Ambient Occlusion",
			MapKind.ORM => "ORM (packed)",
			_ => k.ToString(),
		};
	}

	// "_BaseColor, _Albedo" -> ["_BaseColor", "_Albedo"], in the order typed.
	public static string[] SuffixList(MapKind k)
	{
		if (CustomMaps.Is(k))
		{
			return CustomMaps.Suffixes(k);
		}
		Suffixes.TryGetValue(k, out var text);
		string[] list = (text ?? "").Split(new char[2] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
		return list.Length > 0 ? list : DefaultSuffixes()[k].Split(',').Select(s => s.Trim()).ToArray();
	}

	// The suffix used when naming new files (the first in the list), e.g. "_AO".
	public static string Primary(MapKind k)
	{
		return SuffixList(k)[0];
	}

	public static string SuffixText(MapKind k)
	{
		return string.Join(", ", SuffixList(k));
	}

	// Bridge root: the chosen folder, or the system temp folder.
	public static string BridgeRoot => string.IsNullOrWhiteSpace(BridgeFolder) ? Path.GetTempPath() : BridgeFolder.Trim();

	public static string SafeRawFolder
	{
		get
		{
			string name = (RawFolder ?? "").Trim();
			// Windows' rules everywhere, so a name typed here always works on Windows.
			foreach (char c in Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*"))
			{
				name = name.Replace(c.ToString(), "");
			}
			return name.Trim('.', ' ').Length == 0 ? "RAW" : name;
		}
	}

	public static void ResetAll()
	{
		Mode = ThemeMode.Dark;
		LightTheme = "Original Light";
		DarkTheme = "Original Dark";
		UiScale = 0;
		ReduceMotion = false;
		DirectX = false;
		Format = ImageCore.OutputFormat.Png;
		Png16 = true;
		ConvertResolution = 0;
		TexturePrefix = "T_";
		MaterialPrefix = "M_";
		ResetSuffixValues();
		CustomMaps.Reset();
		RawFolder = "RAW";
		DeletePermanently = false;
		ConfirmOverwrite = true;
		OpenFolderAfterSave = false;
		RememberBatch = true;
		BlenderDefault = false;
		BridgeFolder = "";
		AssignToSelection = true;
		InjectorOrm = false;
		MayaFolder = "";
		BlenderFolder = "";
		StudioFile = "";
	}

	// Back to the studio's values, or the built-in ones without a studio file.
	public static void ResetToBaseline()
	{
		string studio = StudioFile;
		ResetAll();
		Apply(Studio.SettingValues);
		StudioFile = studio;
	}

	public static void ResetSuffixes()
	{
		ResetSuffixValues();
		Apply(Studio.SettingValues.Where(kv => kv.Key.StartsWith("naming.suffix.")).ToDictionary(kv => kv.Key, kv => kv.Value));
	}

	private static void ResetSuffixValues()
	{
		Suffixes.Clear();
		foreach (KeyValuePair<MapKind, string> p in DefaultSuffixes())
		{
			Suffixes[p.Key] = p.Value;
		}
	}

	// ---------------------------------------------------------------- persistence

	public const string StudioFileKey = "studio.file";

	// Marks a file that only holds what the user changed. Older files list every setting.
	private const string FormatKey = "format";

	// The studio's values over the built-in ones: what a setting is until the user changes it.
	private static Dictionary<string, string> baseline = new Dictionary<string, string>();

	// The user's file as read, so choices hidden behind a lock come back if the lock goes.
	private static Dictionary<string, string> userValues = new Dictionary<string, string>();

	// Built-in values, then the studio file, then the user's own changes, except where the studio locks them.
	public static void Load(string studioPath = null)
	{
		ResetAll();
		Dictionary<string, string> builtIn = TextValues();
		userValues = new Dictionary<string, string>();
		try
		{
			if (File.Exists(FilePath))
			{
				userValues = ParseFlatJson(File.ReadAllText(FilePath, Encoding.UTF8));
			}
		}
		catch (Exception)
		{
		}
		if (!userValues.ContainsKey(FormatKey))
		{
			foreach (string k in userValues.Keys.Where(k => builtIn.TryGetValue(k, out string v) && v == userValues[k]).ToArray())
			{
				userValues.Remove(k);
			}
		}
		StudioFile = Str(userValues, StudioFileKey, "");
		Studio.Load(studioPath, StudioFile);
		Apply(Studio.SettingValues);
		baseline = TextValues();
		Apply(userValues.Where(kv => !Studio.IsLocked(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value));
	}

	// True when the text is a value this setting can hold.
	internal static bool Accepts(string key, string text)
	{
		Dictionary<string, string> before = TextValues();
		Apply(new Dictionary<string, string> { [key] = text });
		bool ok = TextValues()[key] == text;
		Apply(before);
		return ok;
	}

	internal static void Apply(Dictionary<string, string> d)
	{
		Mode = EnumOf(d, "theme.mode", Mode);
		LightTheme = Str(d, "theme.light", LightTheme);
		DarkTheme = Str(d, "theme.dark", DarkTheme);
		UiScale = Int(d, "ui.scale", UiScale);
		if (Array.IndexOf(ScaleOptions, UiScale) < 0)
		{
			UiScale = 0;
		}
		ReduceMotion = Bool(d, "ui.reduceMotion", ReduceMotion);
		DirectX = Bool(d, "textures.directX", DirectX);
		Format = EnumOf(d, "textures.format", Format);
		Png16 = Bool(d, "textures.png16", Png16);
		ConvertResolution = Int(d, "textures.convertResolution", ConvertResolution);
		if (Array.IndexOf(ResolutionOptions, ConvertResolution) < 0)
		{
			ConvertResolution = 0;
		}
		TexturePrefix = Str(d, "naming.texturePrefix", TexturePrefix);
		MaterialPrefix = Str(d, "naming.materialPrefix", MaterialPrefix);
		foreach (MapKind k in MapKinds)
		{
			Suffixes[k] = Str(d, "naming.suffix." + k, Suffixes[k]);
		}
		for (int i = 0; i < CustomMaps.Count; i++)
		{
			CustomMaps.Slot c = CustomMaps.Slots[i];
			c.Name = Str(d, "naming.user" + i + ".name", c.Name);
			c.Suffix = Str(d, "naming.user" + i + ".suffix", c.Suffix);
			c.Color = Bool(d, "naming.user" + i + ".color", c.Color);
		}
		RawFolder = Str(d, "files.rawFolder", RawFolder);
		DeletePermanently = Bool(d, "files.deletePermanently", DeletePermanently);
		ConfirmOverwrite = Bool(d, "files.confirmOverwrite", ConfirmOverwrite);
		OpenFolderAfterSave = Bool(d, "files.openFolderAfterSave", OpenFolderAfterSave);
		RememberBatch = Bool(d, "files.rememberBatch", RememberBatch);
		BlenderDefault = Bool(d, "injector.blenderDefault", BlenderDefault);
		BridgeFolder = Str(d, "injector.bridgeFolder", BridgeFolder);
		AssignToSelection = Bool(d, "injector.assignToSelection", AssignToSelection);
		InjectorOrm = Bool(d, "injector.orm", Bool(d, "injector.blenderOrm", InjectorOrm));
		MayaFolder = Str(d, "injector.mayaFolder", MayaFolder);
		BlenderFolder = Str(d, "injector.blenderFolder", BlenderFolder);
	}

	// Every setting under its name in the file.
	public static List<KeyValuePair<string, object>> Values()
	{
		List<KeyValuePair<string, object>> v = new List<KeyValuePair<string, object>>
		{
			P("theme.mode", Mode.ToString()),
			P("theme.light", LightTheme),
			P("theme.dark", DarkTheme),
			P("ui.scale", UiScale),
			P("ui.reduceMotion", ReduceMotion),
			P("textures.directX", DirectX),
			P("textures.format", Format.ToString()),
			P("textures.png16", Png16),
			P("textures.convertResolution", ConvertResolution),
			P("naming.texturePrefix", TexturePrefix),
			P("naming.materialPrefix", MaterialPrefix)
		};
		foreach (MapKind k in MapKinds)
		{
			v.Add(P("naming.suffix." + k, Suffixes[k]));
		}
		for (int i = 0; i < CustomMaps.Count; i++)
		{
			v.Add(P("naming.user" + i + ".name", CustomMaps.Slots[i].Name));
			v.Add(P("naming.user" + i + ".suffix", CustomMaps.Slots[i].Suffix));
			v.Add(P("naming.user" + i + ".color", CustomMaps.Slots[i].Color));
		}
		v.Add(P("files.rawFolder", RawFolder));
		v.Add(P("files.deletePermanently", DeletePermanently));
		v.Add(P("files.confirmOverwrite", ConfirmOverwrite));
		v.Add(P("files.openFolderAfterSave", OpenFolderAfterSave));
		v.Add(P("files.rememberBatch", RememberBatch));
		v.Add(P("injector.blenderDefault", BlenderDefault));
		v.Add(P("injector.bridgeFolder", BridgeFolder));
		v.Add(P("injector.assignToSelection", AssignToSelection));
		v.Add(P("injector.orm", InjectorOrm));
		v.Add(P("injector.mayaFolder", MayaFolder));
		v.Add(P("injector.blenderFolder", BlenderFolder));
		v.Add(P(StudioFileKey, StudioFile));
		return v;
	}

	internal static Dictionary<string, string> TextValues()
	{
		return Values().ToDictionary(kv => kv.Key, kv => Text(kv.Value));
	}

	private static string Text(object v)
	{
		return v is bool b ? (b ? "true" : "false") : v is int n ? n.ToString(CultureInfo.InvariantCulture) : (string)v ?? "";
	}

	// Saves only what differs from the baseline, so a later change in the studio file reaches everyone.
	public static void Save()
	{
		List<string> lines = new List<string> { "  " + Quote(FormatKey) + ": 2" };
		foreach (KeyValuePair<string, object> kv in Values())
		{
			string text = Text(kv.Value);
			if (Studio.IsLocked(kv.Key))
			{
				if (userValues.TryGetValue(kv.Key, out string own) && own != null)
				{
					lines.Add("  " + Quote(kv.Key) + ": " + (kv.Value is string ? Quote(own) : own));
				}
			}
			else if (!baseline.TryGetValue(kv.Key, out string usual) || usual != text)
			{
				lines.Add("  " + Quote(kv.Key) + ": " + (kv.Value is string ? Quote(text) : text));
			}
		}
		StringBuilder sb = new StringBuilder("{\n").Append(string.Join(",\n", lines)).Append('\n');
		sb.Append("}\n");
		try
		{
			Directory.CreateDirectory(FolderPath);
			string tmp = FilePath + ".tmp";
			File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			if (File.Exists(FilePath))
			{
				File.Delete(FilePath);
			}
			File.Move(tmp, FilePath);
		}
		catch (Exception)
		{
		}
	}

	private static KeyValuePair<string, object> P(string k, object v)
	{
		return new KeyValuePair<string, object>(k, v);
	}

	private static string Str(Dictionary<string, string> d, string k, string def)
	{
		return d.TryGetValue(k, out var v) && v != null ? v : def;
	}

	private static bool Bool(Dictionary<string, string> d, string k, bool def)
	{
		return d.TryGetValue(k, out var v) ? v == "true" : def;
	}

	private static int Int(Dictionary<string, string> d, string k, int def)
	{
		return d.TryGetValue(k, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : def;
	}

	private static T EnumOf<T>(Dictionary<string, string> d, string k, T def) where T : struct
	{
		return d.TryGetValue(k, out var v) && System.Enum.TryParse<T>(v, out var r) && System.Enum.IsDefined(typeof(T), r) ? r : def;
	}

	private static string Quote(string s)
	{
		StringBuilder sb = new StringBuilder("\"");
		foreach (char c in s)
		{
			switch (c)
			{
			case '"':
				sb.Append("\\\"");
				break;
			case '\\':
				sb.Append("\\\\");
				break;
			case '\n':
				sb.Append("\\n");
				break;
			case '\r':
				sb.Append("\\r");
				break;
			case '\t':
				sb.Append("\\t");
				break;
			default:
				if (c < ' ')
				{
					sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
				}
				else
				{
					sb.Append(c);
				}
				break;
			}
		}
		return sb.Append('"').ToString();
	}

	// Reads {"key": "text" | number | true | false | null, ...}; values come back as their raw text.
	internal static Dictionary<string, string> ParseFlatJson(string json)
	{
		Dictionary<string, string> d = new Dictionary<string, string>();
		int i = 0;
		Skip(json, ref i);
		Expect(json, ref i, '{');
		Skip(json, ref i);
		if (i < json.Length && json[i] == '}')
		{
			return d;
		}
		while (true)
		{
			Skip(json, ref i);
			string key = ReadString(json, ref i);
			Skip(json, ref i);
			Expect(json, ref i, ':');
			Skip(json, ref i);
			string value;
			if (json[i] == '"')
			{
				value = ReadString(json, ref i);
			}
			else
			{
				int start = i;
				while (i < json.Length && ",}".IndexOf(json[i]) < 0 && !char.IsWhiteSpace(json[i]))
				{
					i++;
				}
				value = json.Substring(start, i - start);
				if (value == "null")
				{
					value = null;
				}
			}
			d[key] = value;
			Skip(json, ref i);
			if (json[i] == ',')
			{
				i++;
				continue;
			}
			Expect(json, ref i, '}');
			return d;
		}
	}

	private static void Skip(string s, ref int i)
	{
		while (i < s.Length && char.IsWhiteSpace(s[i]))
		{
			i++;
		}
	}

	private static void Expect(string s, ref int i, char c)
	{
		if (i >= s.Length || s[i] != c)
		{
			throw new FormatException("Expected '" + c + "'");
		}
		i++;
	}

	private static string ReadString(string s, ref int i)
	{
		Expect(s, ref i, '"');
		StringBuilder sb = new StringBuilder();
		while (true)
		{
			char c = s[i++];
			if (c == '"')
			{
				return sb.ToString();
			}
			if (c != '\\')
			{
				sb.Append(c);
				continue;
			}
			char e = s[i++];
			switch (e)
			{
			case 'n':
				sb.Append('\n');
				break;
			case 'r':
				sb.Append('\r');
				break;
			case 't':
				sb.Append('\t');
				break;
			case 'b':
				sb.Append('\b');
				break;
			case 'f':
				sb.Append('\f');
				break;
			case 'u':
				sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
				i += 4;
				break;
			default:
				sb.Append(e);
				break;
			}
		}
	}
}
