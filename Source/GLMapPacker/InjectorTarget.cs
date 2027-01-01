using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace GLMapPacker;

// A program the Injector can write a material for: Maya, Blender, or one a studio defines in its file with
// its own key names, output path and a command to run afterwards.
public sealed class InjectorTarget
{
	public enum TargetKind
	{
		Maya,
		Blender,
		Custom
	}

	public TargetKind Kind;

	public string Name;

	// Shown name and the value written.
	public List<KeyValuePair<string, string>> Shaders = new List<KeyValuePair<string, string>>();

	public bool IsDefault;

	// Custom only, from here down.

	// Where the JSON goes: a full path, {temp}, {studio} and {material} allowed.
	public string Output;

	// Names used in the JSON where they differ from the usual ones; a map set to null is left out.
	public Dictionary<MapType, string> MapKeys = new Dictionary<MapType, string>();

	public string NameKey = "materialName";

	public string ShaderKey = "shaderType";

	public string MapsKey = "maps";

	// Fixed values added to the JSON.
	public Dictionary<string, object> Extra = new Dictionary<string, object>();

	// Program and arguments to start after the export; {preset}, {material} and {studio} are filled in.
	public string[] Run = new string[0];

	public string Folder;

	public static List<InjectorTarget> All()
	{
		List<InjectorTarget> list = new List<InjectorTarget>();
		if (!Studio.IsHidden("injector.maya"))
		{
			list.Add(new InjectorTarget { Kind = TargetKind.Maya, Name = "Maya", Shaders = Pairs("OpenPBR", MaterialPreset.ShaderOpenPBR, "USD", MaterialPreset.ShaderUSD) });
		}
		if (!Studio.IsHidden("injector.blender"))
		{
			list.Add(new InjectorTarget { Kind = TargetKind.Blender, Name = "Blender", Shaders = Pairs("Principled BSDF", MaterialPreset.ShaderPrincipled) });
		}
		list.AddRange(Studio.Injectors.Where(i => !Studio.IsHidden("injector." + i.Name)));
		if (list.Count == 0)
		{
			list.Add(new InjectorTarget { Kind = TargetKind.Maya, Name = "Maya", Shaders = Pairs("OpenPBR", MaterialPreset.ShaderOpenPBR, "USD", MaterialPreset.ShaderUSD) });
		}
		return list;
	}

	private static List<KeyValuePair<string, string>> Pairs(params string[] s)
	{
		return Enumerable.Range(0, s.Length / 2).Select(i => new KeyValuePair<string, string>(s[i * 2], s[i * 2 + 1])).ToList();
	}

	public static InjectorTarget Parse(Dictionary<string, object> o, string folder, List<string> notes)
	{
		InjectorTarget t = new InjectorTarget { Kind = TargetKind.Custom, Name = (Json.Str(o, "name") ?? "").Trim(), Folder = folder };
		if (t.Name.Length == 0)
		{
			throw new FormatException("it has no \"name\".");
		}
		string[] known = { "name", "default", "shaders", "output", "maps", "keys", "extra", "run" };
		foreach (string k in o.Keys.Where(k => !k.StartsWith("_") && !known.Contains(k)))
		{
			notes.Add("Injector \"" + t.Name + "\": \"" + k + "\" isn't an entry this version knows.");
		}
		t.IsDefault = Json.Get(o, "default") is true;
		t.Output = Json.Str(o, "output") ?? "{temp}/" + Safe(t.Name) + "_bridge/material_preset.json";
		if (Json.Obj(Json.Get(o, "shaders")) is Dictionary<string, object> named)
		{
			t.Shaders.AddRange(named.Select(kv => new KeyValuePair<string, string>(kv.Key, kv.Value as string ?? kv.Key)));
		}
		else
		{
			t.Shaders.AddRange((Json.Arr(Json.Get(o, "shaders")) ?? new List<object>()).OfType<string>().Select(s => new KeyValuePair<string, string>(s, s)));
		}
		if (t.Shaders.Count == 0)
		{
			t.Shaders.Add(new KeyValuePair<string, string>("Default", "default"));
		}
		foreach (KeyValuePair<string, object> kv in Json.Obj(Json.Get(o, "maps")) ?? new Dictionary<string, object>())
		{
			MapType[] match = MaterialPreset.Slots.Where(m => string.Equals(MaterialPreset.Key(m), kv.Key, StringComparison.OrdinalIgnoreCase) || string.Equals(MaterialPreset.Label(m), kv.Key, StringComparison.OrdinalIgnoreCase)).ToArray();
			if (match.Length == 0)
			{
				notes.Add("Injector \"" + t.Name + "\": no map is called \"" + kv.Key + "\".");
				continue;
			}
			t.MapKeys[match[0]] = kv.Value as string;
		}
		object keys = Json.Get(o, "keys");
		t.NameKey = Json.Str(keys, "materialName", t.NameKey);
		t.ShaderKey = Json.Str(keys, "shaderType", t.ShaderKey);
		t.MapsKey = Json.Str(keys, "maps", t.MapsKey);
		t.Extra = Json.Obj(Json.Get(o, "extra")) ?? t.Extra;
		object run = Json.Get(o, "run");
		if (run is string)
		{
			throw new FormatException("\"run\" in \"" + t.Name + "\" should be a list: [\"program\", \"argument\", ...].");
		}
		t.Run = (Json.Arr(run) ?? new List<object>()).OfType<string>().ToArray();
		return t;
	}

	private static string Safe(string name)
	{
		foreach (char c in Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*"))
		{
			name = name.Replace(c, '_');
		}
		return name;
	}

	private string Fill(string text, string material, string preset)
	{
		return Environment.ExpandEnvironmentVariables(text).Replace("{temp}", Settings.BridgeRoot.TrimEnd('/', '\\')).Replace("{studio}", Folder ?? "").Replace("{material}", material).Replace("{preset}", preset ?? "");
	}

	public string OutputPath(string material)
	{
		switch (Kind)
		{
		case TargetKind.Maya:
			return MaterialPreset.TargetPath(MaterialPreset.Software.Maya);
		case TargetKind.Blender:
			return MaterialPreset.TargetPath(MaterialPreset.Software.Blender);
		default:
			string path = Fill(Output, Safe(material), null);
			return Path.IsPathRooted(path) ? path : Path.Combine(Settings.BridgeRoot, path);
		}
	}

	// Writes the JSON and returns its path.
	public string Write(string message, string material, string shader, IDictionary<MapType, string> maps, string ormPath)
	{
		if (Kind != TargetKind.Custom)
		{
			MaterialPreset.Software software = Kind == TargetKind.Blender ? MaterialPreset.Software.Blender : MaterialPreset.Software.Maya;
			return MaterialPreset.WriteAtomic(MaterialPreset.BuildJson(message, material, shader, maps, software, ormPath), software);
		}
		Dictionary<string, object> files = new Dictionary<string, object>();
		foreach (MapType m in MaterialPreset.Slots)
		{
			string path = m == MapType.ORM && ormPath != null ? ormPath : maps.TryGetValue(m, out string p) ? p : null;
			string key = MapKeys.TryGetValue(m, out string own) ? own : MaterialPreset.Key(m);
			if (!string.IsNullOrEmpty(path) && key != null)
			{
				files[key] = MaterialPreset.ForwardSlashes(path);
			}
		}
		Dictionary<string, object> root = new Dictionary<string, object>(Extra) { ["message"] = message, [NameKey] = material, [ShaderKey] = shader, [MapsKey] = files };
		return MaterialPreset.WriteAtomic(Json.Write(root, true), OutputPath(material));
	}

	// ---- command after export -----------------------------------------------------

	public bool HasCommand => Kind == TargetKind.Custom && Run.Length > 0;

	public string CommandText => string.Join(" ", Run.Select(Quote));

	// The command, plus the contents of any script it names, so an edited script asks again.
	private string CommandKey()
	{
		using SHA256 sha = SHA256.Create();
		using MemoryStream all = new MemoryStream();
		foreach (string part in Run)
		{
			byte[] bytes = Encoding.UTF8.GetBytes(part + "\n");
			all.Write(bytes, 0, bytes.Length);
			try
			{
				string file = Path.Combine(Folder ?? "", Fill(part, "", ""));
				if (part.IndexOf("{preset}", StringComparison.Ordinal) < 0 && File.Exists(file))
				{
					byte[] hash = sha.ComputeHash(File.ReadAllBytes(file));
					all.Write(hash, 0, hash.Length);
				}
			}
			catch (Exception)
			{
			}
		}
		return BitConverter.ToString(sha.ComputeHash(all.ToArray())).Replace("-", "");
	}

	private static string TrustedPath => Path.Combine(Settings.FolderPath, "trusted-commands.txt");

	public bool IsTrusted => File.Exists(TrustedPath) && File.ReadAllLines(TrustedPath).Contains(CommandKey());

	public void Trust()
	{
		Directory.CreateDirectory(Settings.FolderPath);
		File.AppendAllText(TrustedPath, CommandKey() + Environment.NewLine);
	}

	// Runs the command and waits. Returns its exit code; output holds what it printed.
	public int RunCommand(string material, string preset, out string output)
	{
		string program = Fill(Run[0], material, preset);
		string local = Path.Combine(Folder ?? "", program);
		if (File.Exists(local))
		{
			program = local;
		}
		string ext = Path.GetExtension(program).ToLowerInvariant();
		string[] args = Run.Skip(1).Select(a => Fill(a, material, preset)).ToArray();
		// Batch files read these characters as commands, and names come from file names.
		if ((ext == ".bat" || ext == ".cmd") && args.Any(a => a.IndexOfAny("&|<>^%\"!".ToCharArray()) >= 0))
		{
			throw new InvalidOperationException("The material name or path has characters a batch file can't take safely (& | < > ^ % !).");
		}
		ProcessStartInfo info = new ProcessStartInfo(program, string.Join(" ", args.Select(Quote)))
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true
		};
		if (Directory.Exists(Folder))
		{
			info.WorkingDirectory = Folder;
		}
		StringBuilder text = new StringBuilder();
		using Process p = new Process { StartInfo = info };
		DataReceivedEventHandler add = delegate(object s, DataReceivedEventArgs e)
		{
			if (e.Data != null)
			{
				lock (text)
				{
					text.AppendLine(e.Data);
				}
			}
		};
		p.OutputDataReceived += add;
		p.ErrorDataReceived += add;
		p.Start();
		p.BeginOutputReadLine();
		p.BeginErrorReadLine();
		p.WaitForExit();
		lock (text)
		{
			output = text.ToString().Trim();
		}
		return p.ExitCode;
	}

	// Windows' argument quoting: backslashes only count before a quote.
	private static string Quote(string a)
	{
		if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0)
		{
			return a;
		}
		StringBuilder sb = new StringBuilder("\"");
		int slashes = 0;
		foreach (char c in a)
		{
			if (c == '\\')
			{
				slashes++;
				continue;
			}
			sb.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
			slashes = 0;
		}
		return sb.Append('\\', slashes * 2).Append('"').ToString();
	}
}
