using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GLMapPacker;

// The studio file: one JSON file a tech artist shares so everyone works to the same rules. It supplies
// settings, channel packing presets, Validator ranges, Batch stacks and Injector targets, and says which of
// them are locked or hidden. Read once at startup (Settings.Load). See docs/STUDIO.md.
public static class Studio
{
	public const string FileName = "glmap-studio.json";

	public sealed class Stack
	{
		public string Name;
		public string Text;
	}

	// Things besides settings that can be locked.
	private static readonly string[] ExtraLocks = { "validator.albedoMin", "validator.albedoMax", "validator.metalMin", "validator.roughMin", "validator.roughMax", "batch.stack", "pack.preset" };

	public static readonly string[] Tabs = { "Pack", "Unpack", "Convert", "Atlas", "Mesh", "Validator", "Utility", "Renamer", "Batch", "Injector" };

	public static readonly string[] Sections = { "Appearance", "Textures", "Naming", "Files", "Injector", "Studio", "Automation", "About" };

	private static readonly string[] ExtraHides = { "mesh.merge", "mesh.transfer", "mesh.optimize", "injector.maya", "injector.blender" };

	private static readonly string[] Keys = { "studio", "settings", "customMaps", "packPresets", "validator", "stacks", "injectors", "lock", "hide" };

	// How long an unreachable network path may hold up the start.
	private const int ReadTimeoutMs = 5000;

	public static bool Active { get; private set; }

	public static string Name { get; private set; } = "your studio";

	// The file in use, and its folder: relative paths inside it start there.
	public static string SourcePath { get; private set; }

	public static string Folder { get; private set; }

	// The last good copy is in use because the file couldn't be read.
	public static bool FromCache { get; private set; }

	// Why the file isn't in use as written; null when all is well.
	public static string Problem { get; private set; }

	// Entries that were skipped or look mistyped.
	public static readonly List<string> Notes = new List<string>();

	public static readonly Dictionary<string, string> SettingValues = new Dictionary<string, string>();

	public static readonly List<PackPreset> PackPresets = new List<PackPreset>();

	public static readonly List<Stack> Stacks = new List<Stack>();

	public static readonly List<InjectorTarget> Injectors = new List<InjectorTarget>();

	private static readonly List<string> locks = new List<string>();

	private static readonly List<string> hides = new List<string>();

	private static readonly Dictionary<string, double> validator = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

	private static string CachePath => Path.Combine(Settings.FolderPath, "studio-cache.json");

	public static bool IsLocked(string key) => Active && Matches(locks, key);

	public static bool IsHidden(string key) => Active && Matches(hides, key);

	public static bool LocksAnyOf(string prefix) => Active && KnownLocks().Any(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && IsLocked(k));

	private static bool Matches(List<string> patterns, string key)
	{
		return patterns.Any(p => p == "*" || string.Equals(p, key, StringComparison.OrdinalIgnoreCase)
			|| (p.EndsWith(".*") && key.StartsWith(p.Substring(0, p.Length - 1), StringComparison.OrdinalIgnoreCase)));
	}

	private static IEnumerable<string> KnownLocks() => Settings.TextValues().Keys.Concat(ExtraLocks);

	// The Validator's settings with the studio's ranges.
	public static PbrCore.Settings NewValidatorSettings()
	{
		PbrCore.Settings s = new PbrCore.Settings();
		float V(string key, float now) => validator.TryGetValue(key, out double v) ? (float)v : now;
		s.AlbedoMin = V("albedoMin", s.AlbedoMin);
		s.AlbedoMax = V("albedoMax", s.AlbedoMax);
		s.MetalMinPercent = V("metalMin", s.MetalMinPercent);
		s.RoughMin = V("roughMin", s.RoughMin);
		s.RoughMax = V("roughMax", s.RoughMax);
		return s;
	}

	// Finds and reads the studio file: the --config path, else the one chosen in Settings, else one next to
	// the exe. An unreadable file falls back to the last good copy of the same file.
	public static void Load(string commandLinePath, string settingsPath)
	{
		Clear();
		string path = First(commandLinePath, settingsPath)?.Trim('"');
		if (path == null)
		{
			path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName);
			if (!File.Exists(path))
			{
				return;
			}
		}
		path = Full(path);
		SourcePath = path;
		Folder = Path.GetDirectoryName(path);
		string text = null;
		try
		{
			text = Timed(() => File.ReadAllText(path));
			Read(text, null);
			Active = true;
			SaveCache(path, text);
			return;
		}
		catch (Exception ex)
		{
			Problem = text == null ? "The studio file can't be reached: " + path + "." : "The studio file has a mistake: " + ex.Message;
		}
		string problem = Problem;
		try
		{
			Dictionary<string, object> cache = Json.Obj(Json.Parse(File.ReadAllText(CachePath)));
			if (string.Equals(Json.Str(cache, "source"), path, StringComparison.OrdinalIgnoreCase))
			{
				Clear();
				SourcePath = path;
				Folder = Path.GetDirectoryName(path);
				Read(Json.Str(cache, "text"), Json.Arr(Json.Get(cache, "stacks")));
				Active = true;
				FromCache = true;
				Problem = problem + " The last good copy is in use.";
				return;
			}
		}
		catch (Exception)
		{
		}
		Clear();
		SourcePath = path;
		Problem = problem + " Its rules aren't applied.";
	}

	private static string First(params string[] options) => options.FirstOrDefault(o => !string.IsNullOrWhiteSpace(o))?.Trim();

	private static string Full(string path)
	{
		path = Environment.ExpandEnvironmentVariables(path);
		return Path.GetFullPath(Directory.Exists(path) ? Path.Combine(path, FileName) : path);
	}

	private static T Timed<T>(Func<T> read)
	{
		Task<T> task = Task.Run(read);
		try
		{
			if (!task.Wait(ReadTimeoutMs))
			{
				throw new TimeoutException("No answer.");
			}
		}
		catch (AggregateException ex)
		{
			throw ex.InnerException;
		}
		return task.Result;
	}

	private static void Clear()
	{
		Active = false;
		FromCache = false;
		Name = "your studio";
		SourcePath = Folder = Problem = null;
		Notes.Clear();
		SettingValues.Clear();
		PackPresets.Clear();
		Stacks.Clear();
		Injectors.Clear();
		locks.Clear();
		hides.Clear();
		validator.Clear();
	}

	private static void Read(string text, List<object> cachedStacks)
	{
		Dictionary<string, object> root = Json.Obj(Json.Parse(text)) ?? throw new FormatException("It should start with { and hold named entries.");
		foreach (string k in root.Keys.Where(k => !k.StartsWith("_") && !Keys.Contains(k)))
		{
			Notes.Add("\"" + k + "\" isn't an entry this version knows.");
		}
		Name = First(Json.Str(root, "studio")) ?? Name;
		ReadSettings(Section(root, "settings"));
		List<string> ownSlots = ReadCustomMaps(List(root, "customMaps"));
		// Presets and injectors below can name these maps. Settings.Load applies the same values again.
		Settings.Apply(SettingValues);
		ReadPresets(List(root, "packPresets"));
		ReadValidator(Section(root, "validator"));
		if (cachedStacks != null)
		{
			Stacks.AddRange(cachedStacks.Select(s => new Stack { Name = Json.Str(s, "name"), Text = Json.Str(s, "text") }));
		}
		else
		{
			ReadStacks(List(root, "stacks"));
		}
		foreach (object o in List(root, "injectors"))
		{
			try
			{
				Injectors.Add(InjectorTarget.Parse(Json.Obj(o), Folder, Notes));
			}
			catch (FormatException ex)
			{
				Notes.Add("Injector skipped: " + ex.Message);
			}
		}
		ReadPatterns(List(root, "lock"), locks, KnownLocks().ToList(), "lock");
		// The maps the studio defines are its own; the remaining slots stay free.
		locks.AddRange(ownSlots);
		List<string> hideable = Tabs.Select(t => "tab." + t).Concat(Sections.Select(s => "settings." + s)).Concat(ExtraHides).Concat(Injectors.Select(i => "injector." + i.Name)).ToList();
		ReadPatterns(List(root, "hide"), hides, hideable, "hide");
		if (Tabs.All(t => Matches(hides, "tab." + t)))
		{
			hides.RemoveAll(h => h == "*" || h.StartsWith("tab.", StringComparison.OrdinalIgnoreCase));
			Notes.Add("Every tab was hidden, so none are.");
		}
	}

	private static Dictionary<string, object> Section(Dictionary<string, object> root, string key)
	{
		object v = Json.Get(root, key);
		if (v != null && Json.Obj(v) == null)
		{
			Notes.Add("\"" + key + "\" should be a { } group.");
		}
		return Json.Obj(v) ?? new Dictionary<string, object>();
	}

	private static List<object> List(Dictionary<string, object> root, string key)
	{
		object v = Json.Get(root, key);
		if (v != null && Json.Arr(v) == null)
		{
			Notes.Add("\"" + key + "\" should be a [ ] list.");
		}
		return Json.Arr(v) ?? new List<object>();
	}

	private static void ReadSettings(Dictionary<string, object> values)
	{
		Dictionary<string, string> known = Settings.TextValues();
		foreach (KeyValuePair<string, object> kv in values.Where(kv => !kv.Key.StartsWith("_")))
		{
			string text = kv.Value switch
			{
				bool b => b ? "true" : "false",
				double d => d.ToString("R", CultureInfo.InvariantCulture),
				string s => s,
				_ => null,
			};
			if (!known.ContainsKey(kv.Key) || kv.Key == Settings.StudioFileKey)
			{
				Notes.Add("There is no setting called \"" + kv.Key + "\".");
			}
			else if (text == null || !Settings.Accepts(kv.Key, text))
			{
				Notes.Add("\"" + kv.Key + "\" can't be " + (text == null ? "empty" : "\"" + text + "\"") + ".");
			}
			else
			{
				SettingValues[kv.Key] = text;
			}
		}
	}

	// [{ "name": "Wetness", "suffix": "_Wet", "color": false }] fills User 0, User 1 and so on.
	private static List<string> ReadCustomMaps(List<object> list)
	{
		List<string> used = new List<string>();
		foreach (object o in list)
		{
			string name = (Json.Str(o, "name") ?? "").Trim();
			if (name.Length == 0)
			{
				Notes.Add("A custom map has no \"name\" and was skipped.");
				continue;
			}
			if (used.Count == CustomMaps.Count)
			{
				Notes.Add("Only " + CustomMaps.Count + " custom maps fit; \"" + name + "\" was skipped.");
				continue;
			}
			string slot = "naming.user" + used.Count;
			SettingValues[slot + ".name"] = name;
			SettingValues[slot + ".suffix"] = Json.Str(o, "suffix") ?? "";
			SettingValues[slot + ".color"] = Json.Get(o, "color") is true ? "true" : "false";
			used.Add(slot + ".*");
		}
		return used;
	}

	private static void ReadPresets(List<object> list)
	{
		foreach (object o in list)
		{
			PackPreset p = new PackPreset { Name = Json.Str(o, "name"), Suffix = Json.Str(o, "suffix") ?? "" };
			if (string.IsNullOrWhiteSpace(p.Name))
			{
				Notes.Add("A packing preset has no \"name\" and was skipped.");
				continue;
			}
			for (int c = 0; c < 4; c++)
			{
				p.Channels[c] = (Json.Str(o, "rgba"[c].ToString()) ?? "").Trim();
				if (!PackPreset.IsKnown(p.Channels[c]))
				{
					Notes.Add("Preset \"" + p.Name + "\": \"" + p.Channels[c] + "\" isn't a map type, so that channel only gets a label.");
				}
			}
			PackPresets.Add(p);
		}
	}

	private static void ReadValidator(Dictionary<string, object> values)
	{
		Dictionary<string, double[]> ranges = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase)
		{
			["albedoMin"] = new[] { 0.0, 100.0 }, ["albedoMax"] = new[] { 200.0, 255.0 }, ["metalMin"] = new[] { 60.0, 70.0 },
			["roughMin"] = new[] { 0.0, 0.5 }, ["roughMax"] = new[] { 0.5, 1.0 },
		};
		foreach (KeyValuePair<string, object> kv in values.Where(kv => !kv.Key.StartsWith("_")))
		{
			if (!ranges.TryGetValue(kv.Key, out double[] r))
			{
				Notes.Add("The Validator has no \"" + kv.Key + "\".");
			}
			else if (!(kv.Value is double v) || v < r[0] || v > r[1] || (r[0] == 60 && v != 60 && v != 70))
			{
				Notes.Add("Validator \"" + kv.Key + "\" should be " + (r[0] == 60 ? "60 or 70." : "from " + r[0].ToString(CultureInfo.InvariantCulture) + " to " + r[1].ToString(CultureInfo.InvariantCulture) + "."));
			}
			else
			{
				validator[kv.Key] = v;
			}
		}
	}

	// Each entry is a .glbatch file or a folder of them.
	private static void ReadStacks(List<object> list)
	{
		foreach (object o in list)
		{
			string path = o as string;
			if (string.IsNullOrWhiteSpace(path))
			{
				continue;
			}
			path = Path.Combine(Folder, Environment.ExpandEnvironmentVariables(path));
			try
			{
				string[] files = Timed(() => Directory.Exists(path) ? Directory.GetFiles(path, "*.glbatch").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray() : new[] { path });
				foreach (string f in files)
				{
					string text = Timed(() => File.ReadAllText(f));
					if (BatchCore.Deserialize(text, new BatchCore.Export()).Count == 0)
					{
						Notes.Add(Path.GetFileName(f) + " holds no Batch steps.");
						continue;
					}
					Stacks.Add(new Stack { Name = Path.GetFileNameWithoutExtension(f), Text = text });
				}
			}
			catch (Exception)
			{
				Notes.Add("Batch stack not found: " + path);
			}
		}
	}

	private static void ReadPatterns(List<object> list, List<string> into, List<string> known, string what)
	{
		foreach (string p in list.OfType<string>().Select(s => s.Trim()).Where(s => s.Length > 0))
		{
			if (known.Any(k => Matches(new List<string> { p }, k)))
			{
				into.Add(p);
			}
			else
			{
				Notes.Add("Nothing called \"" + p + "\" to " + what + ".");
			}
		}
	}

	private static void SaveCache(string path, string text)
	{
		try
		{
			Directory.CreateDirectory(Settings.FolderPath);
			File.WriteAllText(CachePath, Json.Write(new Dictionary<string, object>
			{
				["source"] = path,
				["text"] = text,
				["stacks"] = Stacks.Select(s => (object)new Dictionary<string, object> { ["name"] = s.Name, ["text"] = s.Text }).ToList(),
			}));
		}
		catch (Exception)
		{
			// Only the offline fallback is lost.
		}
	}

	// A studio file holding the current setup, for a tech artist to edit. Personal choices (theme, interface
	// size, install folders) stay out.
	public static string Template(string name, PbrCore.Settings v)
	{
		string N(double d) => d.ToString("0.###", CultureInfo.InvariantCulture);
		StringBuilder sb = new StringBuilder("{\n");
		sb.Append("  \"studio\": ").Append(Json.Write(name)).Append(",\n  \"settings\": {\n");
		string[] shared = { "textures.", "naming.", "files.rawFolder", "files.deletePermanently", "injector.orm" };
		sb.Append(string.Join(",\n", Settings.Values().Where(kv => shared.Any(s => kv.Key.StartsWith(s)) && !kv.Key.StartsWith("naming.user")).Select(kv => "    " + Json.Write(kv.Key) + ": " + Json.Write(kv.Value))));
		sb.Append("\n  },\n  \"customMaps\": [");
		sb.Append(string.Join(",", CustomMaps.Active.Select(k => "\n    { \"name\": " + Json.Write(CustomMaps.Name(k)) + ", \"suffix\": " + Json.Write(string.Join(", ", CustomMaps.Suffixes(k))) + ", \"color\": " + Json.Write(CustomMaps.Of(k).Color) + " }")));
		sb.Append(CustomMaps.Active.Any() ? "\n  ],\n" : "],\n");
		sb.Append("  \"packPresets\": [");
		sb.Append(string.Join(",", PackPresets.Select(p => "\n    { \"name\": " + Json.Write(p.Name) + ", \"r\": " + Json.Write(p.Channels[0]) + ", \"g\": " + Json.Write(p.Channels[1]) + ", \"b\": " + Json.Write(p.Channels[2]) + ", \"a\": " + Json.Write(p.Channels[3]) + ", \"suffix\": " + Json.Write(p.Suffix) + " }")));
		sb.Append(PackPresets.Count > 0 ? "\n  ],\n" : "],\n");
		sb.Append("  \"validator\": { \"albedoMin\": " + N(v.AlbedoMin) + ", \"albedoMax\": " + N(v.AlbedoMax) + ", \"metalMin\": " + N(v.MetalMinPercent) + ", \"roughMin\": " + N(v.RoughMin) + ", \"roughMax\": " + N(v.RoughMax) + " },\n");
		sb.Append("  \"stacks\": [],\n  \"injectors\": [],\n  \"lock\": [],\n  \"hide\": []\n}\n");
		return sb.ToString();
	}
}
