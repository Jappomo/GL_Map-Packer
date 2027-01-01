using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;

namespace GLMapPacker;

// Headless command line for GL Map Packer. The same exe runs the GUI with no arguments and the CLI when a
// command is given (see Program.Main), so AI agents and scripts can call the operations directly. Every
// command prints a small JSON result to stdout and uses exit code 0 (ok), 1 (error) or 2 (usage).
public static class Cli
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public static readonly string[] Commands =
	{
		"version", "convert", "merge", "transfer", "optimize", "batch", "inject", "studio", "validate", "pack", "unpack",
		"resize", "upscale", "tile", "fill-alpha", "adjust", "atlas"
	};

	public static bool IsCommand(string s) => s != null && Array.IndexOf(Commands, s) >= 0;

	public static int Run(string[] args, string config = null)
	{
		if (args.Length == 0 || args[0] == "help" || args[0] == "--help" || args[0] == "-h")
		{
			Console.WriteLine(Usage());
			return 2;
		}
		string cmd = args[0];
		// A studio file asked for by name has to be usable: silently running with other rules is worse.
		if (config != null && cmd != "studio" && (!Studio.Active || Studio.FromCache))
		{
			return Fail(Studio.Problem ?? "--config needs the path of a studio file.", 1);
		}
		Args a = new Args(args.Skip(1));
		try
		{
			return cmd switch
			{
				"version" => Ok(new Dictionary<string, object> { ["name"] = "GL Map Packer", ["version"] = MainForm.VersionString }),
				"convert" => Convert(a),
				"merge" => Merge(a),
				"transfer" => Transfer(a),
				"optimize" => Optimize(a),
				"batch" => Batch(a),
				"inject" => Inject(a),
				"studio" => StudioStatus(),
				"validate" => Validate(a),
				"pack" => Pack(a),
				"unpack" => Unpack(a),
				"resize" => Resize(a),
				"upscale" => Upscale(a),
				"tile" => Tile(a),
				"fill-alpha" => FillAlpha(a),
				"adjust" => Adjust(a),
				"atlas" => Atlas(a),
				_ => Fail("Unknown command '" + cmd + "'. Run 'GLMapPacker.exe help'.", 2),
			};
		}
		catch (UsageError u)
		{
			return Fail(u.Message, 2);
		}
		catch (Exception ex)
		{
			return Fail(ex.Message, 1);
		}
	}

	// ---- commands -------------------------------------------------------------

	private static int Convert(Args a)
	{
		string inPath = a.Req("in");
		string outPath = a.Req("out");
		ConvertCore.Mode mode = a.Req("mode") switch
		{
			"normal-to-height" => ConvertCore.Mode.NormalToHeight,
			"height-to-normal" => ConvertCore.Mode.HeightToNormal,
			"height-to-ao" => ConvertCore.Mode.HeightToAO,
			"color-to-luminance" => ConvertCore.Mode.ColorToLuminance,
			"color-to-normal" => ConvertCore.Mode.ColorToNormal,
			"normal-to-ao" => ConvertCore.Mode.NormalToAO,
			_ => throw new UsageError("--mode must be one of: normal-to-height, height-to-normal, height-to-ao, color-to-luminance, color-to-normal, normal-to-ao"),
		};
		FloatImage src = FloatImage.Load(inPath);
		int side = a.Int("resolution", 0);
		Size outSize = FloatImage.FitSize(src.Width, src.Height, side);
		FloatImage input = src.Resize(outSize.Width, outSize.Height);

		ConvertCore.Settings s = new ConvertCore.Settings { Mode = mode };
		s.DirectX = a.Str("format", "opengl").Equals("directx", StringComparison.OrdinalIgnoreCase);
		s.InvertHeight = a.Flag("invert");
		float strength = a.Float("strength", float.NaN);
		switch (mode)
		{
			case ConvertCore.Mode.ColorToNormal:
				s.ColorDetail = a.Str("detail", "balanced").ToLowerInvariant() switch
				{
					"fine" => ConvertCore.Detail.Fine,
					"broad" => ConvertCore.Detail.Broad,
					_ => ConvertCore.Detail.Balanced,
				};
				if (!float.IsNaN(strength)) s.AiStrength = strength;
				break;
			case ConvertCore.Mode.HeightToNormal:
				if (!float.IsNaN(strength)) s.NormalStrength = strength;
				break;
			case ConvertCore.Mode.NormalToHeight:
				if (!float.IsNaN(strength)) s.HeightIntensity = strength;
				break;
			case ConvertCore.Mode.HeightToAO:
			case ConvertCore.Mode.NormalToAO:
				s.AoRadius = a.Float("ao-radius", s.AoRadius);
				if (!float.IsNaN(strength)) s.AoIntensity = strength;
				break;
		}

		FloatImage result = ConvertCore.Run(input, s, 1.0, null);
		int bits = SaveImage(outPath, result, a);
		return Ok(new Dictionary<string, object>
		{
			["command"] = "convert", ["mode"] = a.Str("mode", ""), ["output"] = Full(outPath),
			["width"] = result.Width, ["height"] = result.Height, ["bits"] = bits,
		});
	}

	private static int Merge(Args a)
	{
		string model = a.Req("model");
		string outDir = a.Req("out");
		ModelMesh mesh = ModelMesh.Load(model);

		List<int> mats;
		string sel = a.Str("materials", null);
		if (sel != null)
		{
			mats = new List<int>();
			foreach (string tok in sel.Split(','))
			{
				int id = mesh.MaterialIndex(tok.Trim());
				if (id < 0 && int.TryParse(tok.Trim(), out int n)) id = n;
				if (id < 0 || id >= mesh.Materials.Count)
				{
					throw new UsageError("No material '" + tok.Trim() + "'. The model has: " + string.Join(", ", mesh.Materials.Select(m => m.Name)) + ".");
				}
				if (!mats.Contains(id)) mats.Add(id);
			}
		}
		else
		{
			mats = Enumerable.Range(0, mesh.Materials.Count).ToList();
		}
		if (mats.Count == 0)
		{
			return Fail("No materials selected or found in the model.", 1);
		}

		int res = a.Str("resolution", "auto").Equals("auto", StringComparison.OrdinalIgnoreCase)
			? MergeCore.AutoResolution(mesh, mats)
			: a.Int("resolution", 2048);
		if (res < 1 || res > EditSize.MaxSide) throw new UsageError("--resolution must be auto or 1 to " + EditSize.MaxSide + ".");
		MergeCore.Options opt = new MergeCore.Options
		{
			Materials = mats,
			Resolution = res,
			Bleed = a.Int("bleed", 8),
			Name = a.Str("name", null),
			Padding = a.Str("padding", "normal").Equals("infinite", StringComparison.OrdinalIgnoreCase)
				? MergeCore.PaddingMode.Infinite : MergeCore.PaddingMode.Normal,
		};
		MergeCore.Result result = MergeCore.Combine(mesh, opt, null);

		bool wantTex = !a.Flag("no-textures");
		bool wantModel = !a.Flag("no-model");
		bool sixteen = a.Int("bits", 8) >= 16;
		string baseName = Path.GetFileNameWithoutExtension(model) + "_Merged";
		List<object> outputs = new List<object>();
		Dictionary<Settings.MapKind, string> tex = null;
		// A GLB embeds its textures; an OBJ needs the files.
		if (wantTex || (wantModel && !mesh.IsGltf))
		{
			tex = MergeExport.WriteTextures(result, outDir, baseName, sixteen);
			foreach (string f in tex.Values) outputs.Add(Full(Path.Combine(outDir, f)));
		}
		if (wantModel)
		{
			string m = mesh.IsGltf ? ModelLoaders.WriteGlb(mesh, outDir, baseName, result)
				: MergeExport.WriteObj(mesh, outDir, baseName, new[] { result }, new[] { tex });
			outputs.Add(Full(m));
		}
		return Ok(new Dictionary<string, object>
		{
			["command"] = "merge", ["materials"] = mats.Count, ["material"] = result.Name, ["resolution"] = res,
			["overlap_texels"] = result.Overlap?.ConflictTexels ?? 0,
			["outputs"] = outputs, ["dir"] = Full(outDir),
		});
	}

	private static int Transfer(Args a)
	{
		string sourcePath = a.Req("source");
		string destPath = a.Req("dest");
		string outDir = a.Req("out");
		ModelMesh source = ModelMesh.Load(sourcePath);
		ModelMesh dest = ModelMesh.Load(destPath);
		// Textures given by hand go to every source material, or only the one named with --material.
		string only = a.Str("material", null);
		if (only != null && source.MaterialIndex(only) < 0)
		{
			throw new UsageError("No material '" + only + "'. The source has: " + string.Join(", ", source.Materials.Select(m => m.Name)) + ".");
		}
		foreach (Settings.MapKind k in MergeCore.OutputMaps.Where(k => !CustomMaps.Is(k)))
		{
			string path = a.Str(k.ToString().ToLowerInvariant(), null);
			if (path == null) continue;
			if (!File.Exists(path)) return Fail("Texture not found: " + path, 1);
			foreach (ModelMesh.Material m in source.Materials.Where(m => only == null || m.Name == only))
			{
				m.Maps[k] = path;
			}
		}
		foreach (KeyValuePair<Settings.MapKind, string> c in CustomFiles(a))
		{
			foreach (ModelMesh.Material m in source.Materials.Where(m => only == null || m.Name == only))
			{
				m.Maps[c.Key] = c.Value;
			}
		}
		if (TransferCore.Kinds(source).Count == 0)
		{
			throw new UsageError("The source has no textures. Pass --albedo, --normal, --roughness, --metallic, --ao or --height.");
		}
		TransferCore.Options opt = new TransferCore.Options
		{
			Resolution = a.Str("resolution", "auto").Equals("auto", StringComparison.OrdinalIgnoreCase)
				? MergeCore.AutoResolution(source, Enumerable.Range(0, source.Materials.Count).ToList())
				: a.Int("resolution", 2048),
			Distance = a.Float("distance", 5f) / 100f,
			Fit = a.Flag("fit"),
			DirectX = a.Str("format", "opengl").Equals("directx", StringComparison.OrdinalIgnoreCase),
			Samples = a.Int("samples", 2),
			Bleed = a.Int("bleed", 8),
			Padding = a.Str("padding", "infinite").Equals("normal", StringComparison.OrdinalIgnoreCase)
				? MergeCore.PaddingMode.Normal : MergeCore.PaddingMode.Infinite,
		};
		if (opt.Resolution < 1 || opt.Resolution > EditSize.MaxSide) throw new UsageError("--resolution must be auto or 1 to " + EditSize.MaxSide + ".");
		if (!(opt.Distance > 0f)) throw new UsageError("--distance is a percentage of the model's size, above 0.");
		TransferCore.Result result = TransferCore.Run(source, dest, opt);
		string baseName = Path.GetFileNameWithoutExtension(destPath) + "_Transfer";
		List<string> files = MergeExport.WriteTransfer(dest, result, outDir, baseName, !a.Flag("no-textures"), !a.Flag("no-model"), a.Int("bits", 8) >= 16);
		return Ok(new Dictionary<string, object>
		{
			["command"] = "transfer", ["resolution"] = result.Resolution, ["texture_sets"] = result.Sets.Count,
			["coverage_pct"] = Round(result.Coverage * 100), ["warnings"] = result.Warnings,
			["outputs"] = files.Select(Full).ToList(),
		});
	}

	private static int Optimize(Args a)
	{
		string input = a.Req("in");
		string output = a.Str("out", null) ?? OptimizeCore.DefaultOutput(input);
		if (!output.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)) throw new UsageError("--out must be a .glb file.");
		string format = a.Str("format", "jpeg").ToLowerInvariant();
		if (format != "jpeg" && format != "keep") throw new UsageError("--format must be jpeg or keep.");
		OptimizeCore.Options opt = new OptimizeCore.Options
		{
			MaxSize = a.Int("max-size", 2048), Jpeg = format == "jpeg", Quality = a.Int("quality", 85), DataQuality = a.Int("data-quality", 88)
		};
		if (opt.MaxSize < 0) throw new UsageError("--max-size is in pixels; 0 keeps the size.");
		if (opt.Quality < 1 || opt.Quality > 100 || opt.DataQuality < 1 || opt.DataQuality > 100) throw new UsageError("--quality and --data-quality go from 1 to 100.");
		OptimizeCore.Model model = OptimizeCore.Load(input);
		foreach (OptimizeCore.Texture t in model.Textures) OptimizeCore.Process(t, opt);
		OptimizeCore.Save(model, output);
		return Ok(new Dictionary<string, object>
		{
			["command"] = "optimize", ["bytes_before"] = model.FileSize, ["bytes_after"] = new FileInfo(output).Length,
			["video_memory_before"] = model.Textures.Sum(t => t.OldVideoMemory), ["video_memory_after"] = model.Textures.Sum(t => t.VideoMemory),
			["textures"] = model.Textures.Select(t => (object)new Dictionary<string, object>
			{
				["name"] = t.Name, ["use"] = t.Role.ToString().ToLowerInvariant(), ["changed"] = t.Changes,
				["bytes_before"] = t.Data.Length, ["bytes_after"] = t.Bytes, ["width"] = t.Changes ? t.NewWidth : t.Width, ["height"] = t.Changes ? t.NewHeight : t.Height,
				["note"] = t.Kept ?? t.Note,
			}).ToList(),
			["outputs"] = new List<object> { Full(output) },
		});
	}

	private static int Batch(Args a)
	{
		string stack = a.Req("stack");
		string dir = Full(a.Req("dir"));
		if (!Directory.Exists(dir)) return Fail("Folder not found: " + dir, 1);
		// A file, or the name of a stack in the studio file.
		Studio.Stack shared = Studio.Stacks.FirstOrDefault(s => string.Equals(s.Name, stack, StringComparison.OrdinalIgnoreCase));
		string text = File.Exists(stack) ? File.ReadAllText(stack) : shared?.Text;
		if (text == null)
		{
			return Fail("No stack '" + stack + "'." + (Studio.Stacks.Count > 0 ? " The studio file has: " + string.Join(", ", Studio.Stacks.Select(s => s.Name)) + "." : " Pass a .glbatch file."), 1);
		}
		BatchCore.Export ex = new BatchCore.Export();
		List<BatchCore.Op> ops = BatchCore.Deserialize(text, ex);
		if (ops.Count == 0) return Fail("'" + stack + "' holds no Batch steps.", 1);
		List<object> notes = new List<object>();
		if (ex.Sources != BatchCore.SourceAction.Keep && !a.Flag("allow-source-changes"))
		{
			notes.Add("The stack " + (ex.Sources == BatchCore.SourceAction.Delete ? "deletes" : "moves") + " its source files. They were kept: pass --allow-source-changes to let it.");
			ex.Sources = BatchCore.SourceAction.Keep;
		}
		string outDir = a.Str("out", null);
		if (outDir != null)
		{
			ex.Place = BatchCore.OutputPlace.Folder;
			ex.FolderPath = Full(outDir);
		}
		BatchCore.Plan plan = BatchCore.MakePlan(BatchCore.Scan(dir, a.Flag("recurse"), ex), ops, ex);
		notes.AddRange(plan.Notes);
		bool dry = a.Flag("dry-run");
		Dictionary<string, object> result = new Dictionary<string, object>
		{
			["command"] = "batch", ["dry_run"] = dry, ["files_found"] = plan.FileCount,
			["outputs"] = plan.Outputs.Select(o => (object)new Dictionary<string, object>
			{
				["file"] = o.Target, ["steps"] = o.Steps, ["from"] = o.Sources, ["replaces"] = o.Overwrites,
			}).ToList(),
			["sources"] = ex.Sources == BatchCore.SourceAction.Keep ? "keep" : ex.Sources == BatchCore.SourceAction.Delete ? "delete" : "move",
			["notes"] = notes,
		};
		if (!dry && plan.Outputs.Count > 0)
		{
			BatchCore.Result r = BatchCore.Run(plan, ex, null, System.Threading.CancellationToken.None);
			result["written"] = r.Written;
			if (r.Moved > 0) result["moved"] = r.Moved;
			if (r.Deleted > 0) result["deleted"] = r.Deleted;
			if (r.Errors.Count > 0)
			{
				return Fail("Wrote " + r.Written + " files with " + r.Errors.Count + (r.Errors.Count == 1 ? " error: " : " errors: ") + string.Join("; ", r.Errors), 1);
			}
		}
		else if (!dry)
		{
			result["written"] = 0;
		}
		return Ok(result);
	}

	private static int Inject(Args a)
	{
		List<InjectorTarget> targets = InjectorTarget.All();
		string wanted = a.Req("target");
		InjectorTarget target = targets.FirstOrDefault(t => string.Equals(t.Name, wanted, StringComparison.OrdinalIgnoreCase))
			?? throw new UsageError("No target '" + wanted + "'. There are: " + string.Join(", ", targets.Select(t => t.Name)) + ".");
		string shaderName = a.Str("shader", null);
		KeyValuePair<string, string> shader = shaderName == null ? target.Shaders[0] : target.Shaders.FirstOrDefault(s => string.Equals(s.Key, shaderName, StringComparison.OrdinalIgnoreCase) || string.Equals(s.Value, shaderName, StringComparison.OrdinalIgnoreCase));
		if (shader.Key == null)
		{
			throw new UsageError("No shader '" + shaderName + "'. " + target.Name + " has: " + string.Join(", ", target.Shaders.Select(s => s.Key)) + ".");
		}
		Dictionary<MapType, string> maps = new Dictionary<MapType, string>();
		foreach (KeyValuePair<Settings.MapKind, string> c in CustomFiles(a))
		{
			maps[MapType.User0 + (c.Key - Settings.MapKind.User0)] = Full(c.Value);
		}
		foreach (MapType m in MaterialPreset.Slots.Where(m => !MaterialPreset.IsCustom(m)))
		{
			string path = a.Str(MaterialPreset.Key(m), null);
			if (path == null) continue;
			if (!File.Exists(path)) return Fail("Texture not found: " + path, 1);
			maps[m] = Full(path);
		}
		if (maps.Count == 0)
		{
			throw new UsageError("Pass at least one map: " + string.Join(", ", MaterialPreset.Slots.Where(m => !MaterialPreset.IsCustom(m)).Select(m => "--" + MaterialPreset.Key(m))) + ", --custom.");
		}
		string material = a.Str("material", null) ?? MaterialPreset.DeriveMaterialName(maps);
		string orm = null;
		if (maps.ContainsKey(MapType.ORM))
		{
			maps = MaterialPreset.WithoutOrmInputs(maps);
		}
		else if ((a.Flag("pack-orm") || (Settings.InjectorOrm && Studio.IsLocked("injector.orm"))) && MaterialPreset.HasOrmInputs(maps))
		{
			orm = MaterialPreset.OrmPath(maps, material);
			MaterialPreset.PackOrm(maps, orm);
			maps = MaterialPreset.WithoutOrmInputs(maps);
		}
		string preset = target.Write(material + " exported " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", Inv), material, shader.Value, maps, orm);
		Dictionary<string, object> result = new Dictionary<string, object> { ["command"] = "inject", ["target"] = target.Name, ["material"] = material, ["preset"] = Full(preset) };
		if (orm != null) result["orm"] = orm;
		// Asking for --run is the consent the app otherwise asks for.
		if (a.Flag("run"))
		{
			if (!target.HasCommand) return Fail(target.Name + " has no command to run. The preset was written to " + preset + ".", 1);
			int code = target.RunCommand(material, Full(preset), out string output);
			if (code != 0) return Fail(target.Name + "'s command failed (code " + code + "): " + output, 1);
			result["output"] = output;
		}
		return Ok(result);
	}

	// What the studio file does, for checking it after an edit.
	private static int StudioStatus()
	{
		Dictionary<string, object> result = new Dictionary<string, object>
		{
			["command"] = "studio", ["active"] = Studio.Active, ["name"] = Studio.Active ? Studio.Name : null, ["file"] = Studio.SourcePath,
			["problem"] = Studio.Problem, ["notes"] = Studio.Notes.Cast<object>().ToList(),
			["settings"] = Studio.SettingValues.Keys.Where(k => !k.StartsWith("naming.user")).Cast<object>().ToList(),
			["custom_maps"] = CustomMaps.Active.Select(k => (object)(CustomMaps.Name(k) + ": " + string.Join(", ", CustomMaps.Suffixes(k)))).ToList(),
			["pack_presets"] = Studio.PackPresets.Select(p => (object)p.Name).ToList(),
			["stacks"] = Studio.Stacks.Select(s => (object)s.Name).ToList(),
			["injectors"] = Studio.Injectors.Select(i => (object)i.Name).ToList(),
		};
		result["ok"] = Studio.Problem == null && Studio.Notes.Count == 0;
		Console.WriteLine(Json.Write(result));
		return (bool)result["ok"] ? 0 : 1;
	}

	private static int Validate(Args a)
	{
		Dictionary<PbrCore.Slot, FloatImage> maps = new Dictionary<PbrCore.Slot, FloatImage>();
		void Add(PbrCore.Slot slot, string key) { string p = a.Str(key, null); if (p != null) maps[slot] = FloatImage.Load(p); }
		Add(PbrCore.Slot.Albedo, "albedo");
		Add(PbrCore.Slot.Normal, "normal");
		Add(PbrCore.Slot.Roughness, "roughness");
		Add(PbrCore.Slot.Metallic, "metallic");
		Add(PbrCore.Slot.AO, "ao");
		if (maps.Count == 0)
		{
			throw new UsageError("Pass at least one map: --albedo, --normal, --roughness, --metallic, --ao.");
		}
		if (!PbrCore.ReferenceSize(maps, out int w, out int h))
		{
			return Fail("Could not determine a map size.", 1);
		}
		PbrCore.Working work = PbrCore.Build(maps, w, h);
		PbrCore.Settings s = Studio.NewValidatorSettings();
		PbrCore.Issue[] issues = PbrCore.Validate(work, s, out PbrCore.Stats stats);
		int flagged = issues.Count(i => i != PbrCore.Issue.None);

		Dictionary<string, object> result = new Dictionary<string, object>
		{
			["command"] = "validate", ["width"] = w, ["height"] = h,
			["pass"] = !stats.Any,
			["too_dark_pct"] = Round(stats.TooDark * 100),
			["too_bright_pct"] = Round(stats.TooBright * 100),
			["metal_low_pct"] = Round(stats.MetalLow * 100),
			["roughness_out_pct"] = Round(stats.RoughOut * 100),
			["flagged_texels"] = flagged,
		};
		if (a.Flag("fix"))
		{
			string outDir = a.Str("out-dir", Path.GetDirectoryName(Full(a.Str("albedo", a.Str("normal", "."))))) ?? ".";
			Directory.CreateDirectory(outDir);
			bool sixteen = a.Int("bits", 8) >= 16;
			List<object> written = new List<object>();
			result["changes"] = PbrCore.AutoCorrect(work, s);
			foreach (PbrCore.Slot slot in maps.Keys.ToList())
			{
				FloatImage fixedMap = PbrCore.FixedMap(maps, slot, s);
				string name = slot + "_fixed.png";
				PngIO.Write(Path.Combine(outDir, name), fixedMap, sixteen);
				written.Add(Full(Path.Combine(outDir, name)));
			}
			result["fixed"] = written;
			PbrCore.Validate(PbrCore.Fix(work, s), s, out PbrCore.Stats after);
			result["pass_after_fix"] = !after.Any;
		}
		return Ok(result);
	}

	private static int Pack(Args a)
	{
		(Bitmap bmp, ImageCore.ChannelPick pick) Ch(string key, ImageCore.ChannelPick dflt)
		{
			string spec = a.Str(key, null);
			if (spec == null) return (null, dflt);
			// Only a trailing :R, :G, :B or :A is a channel, so C:\\maps\\ao.png stays a path.
			int colon = spec.LastIndexOf(':');
			bool hasPick = colon > 0 && colon == spec.Length - 2 && "RGBA".IndexOf(char.ToUpperInvariant(spec[colon + 1])) >= 0;
			return hasPick ? (ImageCore.Load(spec.Substring(0, colon)), ParsePick(spec.Substring(colon + 1))) : (ImageCore.Load(spec), ImageCore.ChannelPick.R);
		}
		var (rB, rP) = Ch("r", ImageCore.ChannelPick.Black);
		var (gB, gP) = Ch("g", ImageCore.ChannelPick.Black);
		var (bB, bP) = Ch("b", ImageCore.ChannelPick.Black);
		var (aB, aP) = Ch("a", ImageCore.ChannelPick.White);
		string outPath = a.Req("out");
		using Bitmap packed = ImageCore.Pack(rB, rP, gB, gP, bB, bP, aB, aP, null);
		MakeFolder(outPath);
		ImageCore.Save(packed, outPath, FormatFor(outPath));
		rB?.Dispose(); gB?.Dispose(); bB?.Dispose(); aB?.Dispose();
		return Ok(new Dictionary<string, object> { ["command"] = "pack", ["output"] = Full(outPath), ["width"] = packed.Width, ["height"] = packed.Height });
	}

	private static int Unpack(Args a)
	{
		string inPath = a.Req("in");
		string outDir = a.Str("out-dir", Path.GetDirectoryName(Full(inPath)));
		Directory.CreateDirectory(outDir);
		using Bitmap src = ImageCore.Load(inPath);
		ImageCore.Split(src, false, out Bitmap r, out Bitmap g, out Bitmap b, out Bitmap alpha, null);
		string stem = Path.GetFileNameWithoutExtension(inPath);
		List<object> outputs = new List<object>();
		foreach (var (bmp, suffix) in new[] { (r, "_R"), (g, "_G"), (b, "_B"), (alpha, "_A") })
		{
			string p = Path.Combine(outDir, stem + suffix + ".png");
			ImageCore.Save(bmp, p, ImageCore.OutputFormat.Png);
			outputs.Add(Full(p));
			bmp.Dispose();
		}
		return Ok(new Dictionary<string, object> { ["command"] = "unpack", ["outputs"] = outputs });
	}

	private static int Resize(Args a)
	{
		FloatImage src = FloatImage.Load(a.Req("in"));
		int w = a.Int("width", 0), h = a.Int("height", 0);
		if (w < 1 || h < 1) throw new UsageError("--width and --height are required (1 to " + EditSize.MaxSide + ").");
		FloatImage dst = EditSize.Resize(src, w, h, ParseFilter(a.Str("filter", "smooth")));
		return WriteAndReport("resize", dst, a.Req("out"), a);
	}

	private static int Upscale(Args a)
	{
		FloatImage src = FloatImage.Load(a.Req("in"));
		int factor = a.Int("factor", 2) >= 4 ? 4 : 2;
		EditSize.Filter filter = a.Str("filter", "sharp").Equals("smooth", StringComparison.OrdinalIgnoreCase) ? EditSize.Filter.Smooth : EditSize.Filter.Sharp;
		FloatImage dst = EditSize.Resize(src, src.Width * factor, src.Height * factor, filter);
		return WriteAndReport("upscale", dst, a.Req("out"), a);
	}

	private static int Tile(Args a)
	{
		FloatImage src = FloatImage.Load(a.Req("in"));
		FloatImage dst = EditSize.Tile(src, a.Int("across", 2), a.Int("down", 2), a.Flag("keep-size"), a.Flag("offset-half"));
		return WriteAndReport("tile", dst, a.Req("out"), a);
	}

	private static int FillAlpha(Args a)
	{
		FloatImage src = FloatImage.Load(a.Req("in"));
		FloatImage dst = EditSize.FillAlpha(src, a.Float("alpha", 1f));
		return WriteAndReport("fill-alpha", dst, a.Req("out"), a);
	}

	private static int Adjust(Args a)
	{
		FloatImage src = FloatImage.Load(a.Req("in"));
		BatchCore.PixelAction op = a.Req("op") switch
		{
			"flip-green" => BatchCore.PixelAction.FlipGreen,
			"flip-v" => BatchCore.PixelAction.FlipVertical,
			"flip-h" => BatchCore.PixelAction.FlipHorizontal,
			"invert" => BatchCore.PixelAction.InvertRgb,
			_ => throw new UsageError("--op must be one of: flip-green, flip-v, flip-h, invert"),
		};
		FloatImage dst = BatchCore.PixelOp.Run(src, op);
		return WriteAndReport("adjust", dst, a.Req("out"), a);
	}

	private static int Atlas(Args a)
	{
		string dir = a.Req("dir");
		string outDir = a.Req("out");
		int size = a.Int("size", 2048);
		int padding = a.Int("padding", 8);
		int newSize = a.Int("material-size", 1024);
		if (size < 1 || size > EditSize.MaxSide) throw new UsageError("--size must be 1 to " + EditSize.MaxSide + ".");
		List<AtlasCore.Entry> entries = new List<AtlasCore.Entry>();
		string[] images = { ".png", ".tga", ".tif", ".tiff", ".jpg", ".jpeg", ".bmp" };
		AtlasCore.AddFiles(entries, Directory.GetFiles(dir).Where(f => images.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f, StringComparer.OrdinalIgnoreCase), newSize);
		if (entries.Count == 0) return Fail("No texture sets found in " + dir + ".", 1);
		if (AtlasCore.Pack(entries, size, size, padding, AtlasCore.Order.LargestFirst) > 0)
		{
			return Fail("These don't fit: " + string.Join(", ", entries.Where(e => !e.Placed).Select(e => e.Name)) + ". Raise --size or lower --material-size.", 1);
		}
		Directory.CreateDirectory(outDir);
		string baseName = a.Str("name", "Atlas");
		bool sixteen = a.Int("bits", 8) >= 16;
		List<object> outputs = new List<object>();
		foreach (AtlasCore.Map map in AtlasCore.OutputMaps(entries, AtlasCore.MaskOutput.Packed))
		{
			AtlasCore.Canvas canvas = AtlasCore.Render(entries, map, size, size, padding, 1.0, FloatImage.Load, null);
			string p = Path.Combine(outDir, baseName + "_" + AtlasCore.Suffix(map) + ".png");
			PngIO.Write(p, canvas.ToFloatImage(), sixteen);
			outputs.Add(Full(p));
		}
		return Ok(new Dictionary<string, object> { ["command"] = "atlas", ["materials"] = entries.Count, ["outputs"] = outputs });
	}

	// --custom "Wetness=wet.png;Layers=layers.png": files for the studio's own map types.
	private static List<KeyValuePair<Settings.MapKind, string>> CustomFiles(Args a)
	{
		List<KeyValuePair<Settings.MapKind, string>> list = new List<KeyValuePair<Settings.MapKind, string>>();
		foreach (string part in a.Str("custom", "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
		{
			int eq = part.IndexOf('=');
			string name = eq > 0 ? part.Substring(0, eq).Trim() : part.Trim();
			Settings.MapKind? k = CustomMaps.Find(name);
			if (eq <= 0 || k == null || !CustomMaps.InUse(k.Value))
			{
				throw new UsageError("--custom takes \"Name=file;Name=file\". " + (CustomMaps.Active.Any() ? "The custom maps are: " + string.Join(", ", CustomMaps.Active.Select(CustomMaps.Name)) + "." : "No custom maps are set up (Settings > Naming, or customMaps in the studio file)."));
			}
			string file = part.Substring(eq + 1).Trim();
			if (!File.Exists(file)) throw new UsageError("Texture not found: " + file);
			list.Add(new KeyValuePair<Settings.MapKind, string>(k.Value, file));
		}
		return list;
	}

	// ---- helpers --------------------------------------------------------------

	private static int WriteAndReport(string cmd, FloatImage dst, string outPath, Args a)
	{
		int bits = SaveImage(outPath, dst, a);
		return Ok(new Dictionary<string, object> { ["command"] = cmd, ["output"] = Full(outPath), ["width"] = dst.Width, ["height"] = dst.Height, ["bits"] = bits });
	}

	// Writes an image in the format its extension names (PNG takes --bits) and returns the bit depth used.
	private static int SaveImage(string path, FloatImage img, Args a)
	{
		MakeFolder(path);
		ImageCore.OutputFormat format = FormatFor(path);
		if (format == ImageCore.OutputFormat.Png)
		{
			bool sixteen = a.Int("bits", 8) >= 16;
			PngIO.Write(path, img, sixteen);
			return sixteen ? 16 : 8;
		}
		using Bitmap bmp = img.ToBitmap();
		ImageCore.Save(bmp, path, format);
		return 8;
	}

	private static void MakeFolder(string file) => Directory.CreateDirectory(Path.GetDirectoryName(Full(file)));

	private static ImageCore.ChannelPick ParsePick(string s) => s.ToUpperInvariant() switch
	{
		"R" => ImageCore.ChannelPick.R, "G" => ImageCore.ChannelPick.G, "B" => ImageCore.ChannelPick.B,
		"A" => ImageCore.ChannelPick.A, "WHITE" => ImageCore.ChannelPick.White, "BLACK" => ImageCore.ChannelPick.Black,
		_ => ImageCore.ChannelPick.R,
	};

	private static EditSize.Filter ParseFilter(string s) => s.ToLowerInvariant() switch
	{
		"sharp" or "lanczos" => EditSize.Filter.Sharp,
		"nearest" => EditSize.Filter.Nearest,
		_ => EditSize.Filter.Smooth,
	};

	private static ImageCore.OutputFormat FormatFor(string path) => Path.GetExtension(path).ToLowerInvariant() switch
	{
		".jpg" or ".jpeg" => ImageCore.OutputFormat.Jpeg,
		".bmp" => ImageCore.OutputFormat.Bmp,
		".tif" or ".tiff" => ImageCore.OutputFormat.Tiff,
		".tga" => ImageCore.OutputFormat.Tga,
		_ => ImageCore.OutputFormat.Png,
	};

	private static string Full(string p) => Path.GetFullPath(p);
	private static double Round(double v) => Math.Round(v, 2);

	private static int Ok(Dictionary<string, object> result)
	{
		result["ok"] = true;
		if (Studio.Problem != null)
		{
			result["studio_warning"] = Studio.Problem;
		}
		Console.WriteLine(Json.Write(result));
		return 0;
	}

	private static int Fail(string message, int code)
	{
		Console.Error.WriteLine(Json.Write(new Dictionary<string, object> { ["ok"] = false, ["error"] = message }));
		return code;
	}

	public static string FullReference() => Usage();

	private static string Usage()
	{
		return "GL Map Packer " + MainForm.VersionString + " - command line\n\n"
			+ "Usage: GLMapPacker.exe <command> [options]   (run with no command to open the app)\n\n"
			+ "Commands:\n"
			+ "  version\n"
			+ "  convert   --mode <m> --in <f> --out <f> [--resolution N] [--strength S] [--detail fine|balanced|broad] [--format opengl|directx] [--invert] [--bits 8|16]\n"
			+ "            modes: normal-to-height, height-to-normal, height-to-ao, color-to-luminance, color-to-normal, normal-to-ao\n"
			+ "  merge     --model <f> --out <dir> [--resolution auto|N] [--padding normal|infinite] [--bleed N] [--materials a,b] [--name M_Name] [--no-textures] [--no-model] [--bits 8|16]\n"
			+ "  optimize  --in <glb | gltf> [--out <glb>] [--max-size 2048] [--format jpeg|keep] [--quality 85] [--data-quality 88]\n"
			+ "  transfer  --source <f> --dest <f> --out <dir> [--albedo f] [--normal f] [--roughness f] [--metallic f] [--ao f] [--height f] [--custom \"Name=f;Name=f\"] [--material name]\n"
			+ "            [--resolution auto|N] [--distance percent] [--fit] [--format opengl|directx] [--samples 1|2] [--padding infinite|normal] [--bleed N] [--no-textures] [--no-model] [--bits 8|16]\n"
			+ "  batch     --stack <file or studio stack> --dir <folder> [--out <dir>] [--recurse] [--dry-run] [--allow-source-changes]\n"
			+ "  inject    --target <Maya|Blender|studio target> [--albedo f] [--roughness f] [--metallic f] [--normal f] [--ao f] [--opacity f] [--emission f] [--orm f] [--custom \"Name=f\"] [--shader name] [--material name] [--pack-orm] [--run]\n"
			+ "  studio    (checks the studio file: what it sets, and any mistakes)\n"
			+ "  validate  [--albedo f] [--normal f] [--roughness f] [--metallic f] [--ao f] [--fix --out-dir d] [--bits 8|16]\n"
			+ "  pack      --r file[:R|G|B|A] --g ... --b ... [--a ...] --out <f>\n"
			+ "  unpack    --in <f> [--out-dir d]\n"
			+ "  resize    --in <f> --out <f> --width N --height N [--filter smooth|sharp|nearest]\n"
			+ "  upscale   --in <f> --out <f> --factor 2|4 [--filter sharp|smooth]\n"
			+ "  tile      --in <f> --out <f> --across N --down N [--keep-size] [--offset-half]\n"
			+ "  fill-alpha --in <f> --out <f> --alpha 0..1\n"
			+ "  adjust    --in <f> --out <f> --op flip-green|flip-v|flip-h|invert\n"
			+ "  atlas     --dir <d> --out <dir> [--size N] [--material-size N] [--padding N] [--name Atlas] [--bits 8|16]\n\n"
			+ "Every command takes --config <studio file>. Every command prints a JSON result to stdout. Exit codes: 0 ok, 1 error, 2 usage.";
	}

	// Minimal --key value / --flag argument reader.
	private sealed class Args
	{
		private readonly Dictionary<string, string> opts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		private readonly HashSet<string> flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		public Args(IEnumerable<string> raw)
		{
			List<string> list = raw.ToList();
			for (int i = 0; i < list.Count; i++)
			{
				if (!list[i].StartsWith("--")) continue;
				string key = list[i].Substring(2);
				if (i + 1 < list.Count && !list[i + 1].StartsWith("--"))
				{
					opts[key] = list[++i];
				}
				else
				{
					flags.Add(key);
				}
			}
		}

		public string Str(string key, string dflt) => opts.TryGetValue(key, out string v) ? v : dflt;
		public string Req(string key) => opts.TryGetValue(key, out string v) ? v : throw new UsageError("Missing required --" + key + ".");
		public bool Flag(string key) => flags.Contains(key);
		public int Int(string key, int dflt)
		{
			if (!opts.TryGetValue(key, out string v)) return dflt;
			return int.TryParse(v, NumberStyles.Integer, Inv, out int n) ? n : throw new UsageError("--" + key + " needs a whole number, not '" + v + "'.");
		}

		public float Float(string key, float dflt)
		{
			if (!opts.TryGetValue(key, out string v)) return dflt;
			return float.TryParse(v, NumberStyles.Float, Inv, out float n) ? n : throw new UsageError("--" + key + " needs a number, not '" + v + "'.");
		}
	}

	private sealed class UsageError : Exception
	{
		public UsageError(string message) : base(message) { }
	}
}
