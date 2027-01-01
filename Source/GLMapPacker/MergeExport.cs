using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace GLMapPacker;

// Writes a merge result to disk: the combined texture set and, optionally, the model re-exported with one
// material. OBJ output lives here; GLB output in ModelLoaders.Gltf.cs (WriteGlb).
public static class MergeExport
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public static string SuffixFor(Settings.MapKind mt)
	{
		string s = Settings.Primary(mt).TrimStart('_', '-', '.', ' ');
		return s.Length > 0 ? s : mt.ToString();
	}

	// Writes each merged map as a PNG. Returns the file name (not full path) written per map type.
	public static Dictionary<Settings.MapKind, string> WriteTextures(MergeCore.Result result, string dir, string baseName, bool sixteenBit)
	{
		Directory.CreateDirectory(dir);
		Dictionary<Settings.MapKind, string> written = new Dictionary<Settings.MapKind, string>();
		foreach (KeyValuePair<Settings.MapKind, FloatImage> kv in result.Maps)
		{
			string file = baseName + "_" + SuffixFor(kv.Key) + ".png";
			PngIO.Write(Path.Combine(dir, file), CustomMaps.Is(kv.Key) ? CustomMaps.Compact(kv.Value) : kv.Value, sixteenBit);
			written[kv.Key] = file;
		}
		return written;
	}

	// File name stem of one transferred texture set. With several sets each carries its material's name.
	public static string SetName(TransferCore.Result result, int index, string baseName)
	{
		if (result.Sets.Count == 1)
		{
			return baseName;
		}
		string name = result.Sets[index].Name;
		foreach (char c in Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?* "))
		{
			name = name.Replace(c, '_');
		}
		// Two materials can end up with the same name once cleaned.
		return baseName + "_" + name + (result.Sets.Take(index).Any(s => string.Equals(s.Name, result.Sets[index].Name, StringComparison.OrdinalIgnoreCase)) ? "_" + index : "");
	}

	// Writes a transfer: every set's textures, and the destination model wearing them. Returns full paths.
	public static List<string> WriteTransfer(ModelMesh dest, TransferCore.Result result, string dir, string baseName, bool textures, bool model, bool sixteenBit)
	{
		List<string> written = new List<string>();
		List<Dictionary<Settings.MapKind, string>> files = new List<Dictionary<Settings.MapKind, string>>();
		// A GLB embeds its textures; an OBJ needs the files.
		if (textures || (model && !dest.IsGltf))
		{
			for (int i = 0; i < result.Sets.Count; i++)
			{
				files.Add(WriteTextures(result.Sets[i], dir, SetName(result, i, baseName), sixteenBit));
				written.AddRange(files[i].Values.Select(f => Path.Combine(dir, f)));
			}
		}
		if (model)
		{
			written.Add(dest.IsGltf ? ModelLoaders.WriteGlb(dest, dir, baseName, result.Sets.ToArray()) : WriteObj(dest, dir, baseName, result.Sets, files));
		}
		return written;
	}

	// The files WriteTransfer would write, for the replace warning.
	public static List<string> TransferTargets(ModelMesh dest, TransferCore.Result result, string dir, string baseName, bool textures, bool model)
	{
		List<string> list = new List<string>();
		for (int i = 0; i < result.Sets.Count && (textures || (model && !dest.IsGltf)); i++)
		{
			list.AddRange(result.Sets[i].Maps.Keys.Select(k => Path.Combine(dir, SetName(result, i, baseName) + "_" + SuffixFor(k) + ".png")));
		}
		if (model)
		{
			list.Add(Path.Combine(dir, baseName + (dest.IsGltf ? ".glb" : ".obj")));
		}
		return list;
	}

	// Re-exports an OBJ model: each texture set becomes one material that references its files; any
	// material in no set keeps its own (by full path).
	public static string WriteObj(ModelMesh model, string dir, string baseName, IList<MergeCore.Result> sets, IList<Dictionary<Settings.MapKind, string>> texFiles)
	{
		Directory.CreateDirectory(dir);
		string objPath = Path.Combine(dir, baseName + ".obj");
		string mtlName = baseName + ".mtl";
		ObjData o = model.Obj;
		string[] names = model.Materials.Select(m => m.Name).ToArray();
		HashSet<int> inSet = new HashSet<int>();
		foreach (MergeCore.Result set in sets)
		{
			foreach (int id in set.Materials)
			{
				names[id] = set.Name;
				inSet.Add(id);
			}
		}

		using (StreamWriter w = new StreamWriter(objPath, false, new UTF8Encoding(false)))
		{
			w.NewLine = "\n";
			w.WriteLine("# GL Map Packer");
			w.WriteLine("mtllib " + mtlName);
			for (int i = 0; i < o.V.Count; i += 3)
			{
				w.WriteLine("v " + Num(o.V[i]) + " " + Num(o.V[i + 1]) + " " + Num(o.V[i + 2]));
			}
			for (int i = 0; i < o.Vt.Count; i += 2)
			{
				w.WriteLine("vt " + Num(o.Vt[i]) + " " + Num(o.Vt[i + 1]));
			}
			for (int i = 0; i < o.Vn.Count; i += 3)
			{
				w.WriteLine("vn " + Num(o.Vn[i]) + " " + Num(o.Vn[i + 1]) + " " + Num(o.Vn[i + 2]));
			}
			string current = null;
			int faces = o.FaceStart.Count - 1;
			StringBuilder sb = new StringBuilder();
			for (int fi = 0; fi < faces; fi++)
			{
				string name = names[o.FaceMat[fi]];
				if (name != current)
				{
					w.WriteLine("usemtl " + name);
					current = name;
				}
				sb.Clear();
				sb.Append('f');
				for (int ci = o.FaceStart[fi]; ci < o.FaceStart[fi + 1]; ci++)
				{
					sb.Append(' ').Append(o.CornV[ci] + 1);
					int vt = o.CornT[ci];
					int vn = o.CornN[ci];
					if (vt >= 0 || vn >= 0)
					{
						sb.Append('/');
						if (vt >= 0)
						{
							sb.Append(vt + 1);
						}
						if (vn >= 0)
						{
							sb.Append('/').Append(vn + 1);
						}
					}
				}
				w.WriteLine(sb.ToString());
			}
		}

		using (StreamWriter w = new StreamWriter(Path.Combine(dir, mtlName), false, new UTF8Encoding(false)))
		{
			w.NewLine = "\n";
			w.WriteLine("# GL Map Packer");
			for (int i = 0; i < sets.Count; i++)
			{
				WriteMtl(w, sets[i].Name, texFiles[i]);
			}
			for (int i = 0; i < model.Materials.Count; i++)
			{
				if (!inSet.Contains(i))
				{
					WriteMtl(w, model.Materials[i].Name, model.Materials[i].Maps.ToDictionary(kv => kv.Key, kv => Path.GetFullPath(kv.Value).Replace('\\', '/')));
				}
			}
		}
		return objPath;
	}

	private static void WriteMtl(StreamWriter w, string matName, Dictionary<Settings.MapKind, string> texFiles)
	{
		w.WriteLine("newmtl " + matName);
		w.WriteLine("Kd 1.000 1.000 1.000");
		if (texFiles.TryGetValue(Settings.MapKind.Albedo, out string alb)) w.WriteLine("map_Kd " + alb);
		if (texFiles.TryGetValue(Settings.MapKind.Normal, out string nrm)) { w.WriteLine("norm " + nrm); w.WriteLine("map_Bump " + nrm); }
		if (texFiles.TryGetValue(Settings.MapKind.Roughness, out string rgh)) w.WriteLine("map_Pr " + rgh);
		if (texFiles.TryGetValue(Settings.MapKind.Metallic, out string met)) w.WriteLine("map_Pm " + met);
		if (texFiles.TryGetValue(Settings.MapKind.AO, out string ao)) w.WriteLine("map_Ka " + ao);
		if (texFiles.TryGetValue(Settings.MapKind.Height, out string hgt)) w.WriteLine("disp " + hgt);
	}

	private static string Num(float v) => v.ToString("0.######", Inv);
}
