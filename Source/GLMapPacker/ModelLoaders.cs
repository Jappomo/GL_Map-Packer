using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace GLMapPacker;

// Model loaders for the Merge tab. OBJ lives here; glTF/GLB in ModelLoaders.Gltf.cs.
public static partial class ModelLoaders
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public static ModelMesh LoadObj(string path)
	{
		ModelMesh m = new ModelMesh
		{
			Name = Path.GetFileName(path),
			SourcePath = path,
			IsGltf = false,
			Obj = new ObjData()
		};
		ObjData o = m.Obj;

		List<int> triUv = new List<int>();
		List<int> triMat = new List<int>();
		Dictionary<string, int> matIndex = new Dictionary<string, int>();
		string mtlLib = null;
		int curMat = -1;
		int faceNoUv = 0;

		int EnsureMaterial(string name)
		{
			if (string.IsNullOrEmpty(name))
			{
				name = "default";
			}
			if (!matIndex.TryGetValue(name, out int id))
			{
				id = m.Materials.Count;
				matIndex[name] = id;
				m.Materials.Add(new ModelMesh.Material { Name = name });
			}
			return id;
		}

		foreach (string rawLine in File.ReadLines(path))
		{
			string line = rawLine.Trim();
			if (line.Length == 0 || line[0] == '#')
			{
				continue;
			}
			string[] p = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
			switch (p[0])
			{
			case "v":
				o.V.Add(F(p, 1)); o.V.Add(F(p, 2)); o.V.Add(F(p, 3));
				break;
			case "vt":
				o.Vt.Add(F(p, 1)); o.Vt.Add(p.Length > 2 ? F(p, 2) : 0f);
				break;
			case "vn":
				o.Vn.Add(F(p, 1)); o.Vn.Add(F(p, 2)); o.Vn.Add(F(p, 3));
				break;
			case "mtllib":
				mtlLib = line.Substring(line.IndexOf(' ') + 1).Trim();
				break;
			case "usemtl":
				curMat = EnsureMaterial(line.Length > 7 ? line.Substring(7).Trim() : "default");
				break;
			case "f":
			{
				int n = p.Length - 1;
				if (n < 3)
				{
					break;
				}
				if (curMat < 0)
				{
					curMat = EnsureMaterial("default");
				}
				int[] vp = new int[n];
				int[] vt = new int[n];
				int[] vn = new int[n];
				bool hasUv = true;
				for (int i = 0; i < n; i++)
				{
					string[] idx = p[i + 1].Split('/');
					vp[i] = Resolve(idx[0], o.V.Count / 3);
					vt[i] = idx.Length > 1 && idx[1].Length > 0 ? Resolve(idx[1], o.Vt.Count / 2) : -1;
					vn[i] = idx.Length > 2 && idx[2].Length > 0 ? Resolve(idx[2], o.Vn.Count / 3) : -1;
					if (vt[i] < 0)
					{
						hasUv = false;
					}
				}
				// Keep the raw face for re-export.
				for (int i = 0; i < n; i++)
				{
					o.CornV.Add(vp[i]); o.CornT.Add(vt[i]); o.CornN.Add(vn[i]);
				}
				o.FaceStart.Add(o.CornV.Count);
				o.FaceMat.Add(curMat);
				// Fan-triangulate for the UV masks (skip faces without UVs).
				if (!hasUv)
				{
					faceNoUv++;
					break;
				}
				for (int i = 1; i + 1 < n; i++)
				{
					triUv.Add(vt[0]); triUv.Add(vt[i]); triUv.Add(vt[i + 1]);
					triMat.Add(curMat);
				}
				break;
			}
			}
		}

		if (o.V.Count == 0)
		{
			throw new InvalidDataException("No geometry found in the OBJ file.");
		}
		if (m.Materials.Count == 0)
		{
			EnsureMaterial("default");
		}

		m.VertexCount = o.V.Count / 3;
		m.HasUv = triUv.Count > 0;
		m.Tu = new float[o.Vt.Count / 2];
		m.Tv = new float[o.Vt.Count / 2];
		for (int i = 0; i < m.Tu.Length; i++)
		{
			m.Tu[i] = o.Vt[i * 2];
			m.Tv[i] = o.Vt[i * 2 + 1];
		}
		m.TriUv = triUv.ToArray();
		m.TriMat = triMat.ToArray();
		m.TriCount = triMat.Count;

		if (!m.HasUv)
		{
			throw new InvalidDataException(faceNoUv > 0
				? "The model has no UVs. Export the OBJ with texture coordinates."
				: "The model has no faces with UVs.");
		}

		AutoDetectTextures(m, path, mtlLib);
		return m;
	}

	// Fills each material's texture slots from the MTL file, then from sibling files named after the material.
	private static void AutoDetectTextures(ModelMesh m, string objPath, string mtlLib)
	{
		string dir = Path.GetDirectoryName(Path.GetFullPath(objPath));
		if (!string.IsNullOrEmpty(mtlLib))
		{
			string mtlPath = Path.Combine(dir, mtlLib);
			if (File.Exists(mtlPath))
			{
				ParseMtl(m, mtlPath, dir);
			}
		}
		// Fallback: look for "<material><suffix>" files next to the model for any still-empty slot.
		foreach (ModelMesh.Material mat in m.Materials)
		{
			FillFromSiblings(mat, dir);
		}
	}

	private static void ParseMtl(ModelMesh m, string mtlPath, string dir)
	{
		ModelMesh.Material cur = null;
		foreach (string rawLine in File.ReadLines(mtlPath))
		{
			string line = rawLine.Trim();
			if (line.Length == 0 || line[0] == '#')
			{
				continue;
			}
			int sp = line.IndexOf(' ');
			string key = (sp < 0 ? line : line.Substring(0, sp)).ToLowerInvariant();
			string val = sp < 0 ? "" : line.Substring(sp + 1).Trim();
			if (key == "newmtl")
			{
				int id = m.MaterialIndex(val);
				cur = id >= 0 ? m.Materials[id] : null;
				continue;
			}
			if (cur == null || val.Length == 0)
			{
				continue;
			}
			Settings.MapKind? slot = key switch
			{
				"map_kd" => Settings.MapKind.Albedo,
				"norm" => Settings.MapKind.Normal,
				"map_bump" => Settings.MapKind.Normal,
				"bump" => Settings.MapKind.Normal,
				"map_pr" => Settings.MapKind.Roughness,
				"map_ns" => Settings.MapKind.Roughness,
				"map_pm" => Settings.MapKind.Metallic,
				"map_ka" => Settings.MapKind.AO,
				"map_ao" => Settings.MapKind.AO,
				"disp" => Settings.MapKind.Height,
				"map_disp" => Settings.MapKind.Height,
				_ => (Settings.MapKind?)null,
			};
			if (slot == null)
			{
				continue;
			}
			string file = File.Exists(Path.Combine(dir, val)) ? val : MtlTexturePath(val);
			string full = Path.IsPathRooted(file) ? file : Path.Combine(dir, file);
			if (File.Exists(full) && !cur.Maps.ContainsKey(slot.Value))
			{
				cur.Maps[slot.Value] = full;
			}
		}
	}

	// map_* lines may carry options (e.g. "-bm 1.0 rock_Normal.png"); then the file is the last token.
	private static string MtlTexturePath(string val)
	{
		string[] toks = val.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
		return toks.Length == 0 ? val : toks[toks.Length - 1];
	}

	private static readonly Settings.MapKind[] AllMaps =
	{
		Settings.MapKind.Albedo, Settings.MapKind.Normal, Settings.MapKind.Roughness, Settings.MapKind.Metallic, Settings.MapKind.AO, Settings.MapKind.Height
	};

	private static void FillFromSiblings(ModelMesh.Material mat, string dir)
	{
		if (!Directory.Exists(dir))
		{
			return;
		}
		foreach (Settings.MapKind mt in AllMaps)
		{
			if (mat.Maps.ContainsKey(mt))
			{
				continue;
			}
			foreach (string suffix in SuffixesFor(mt))
			{
				string hit = FindSibling(dir, mat.Name, suffix);
				if (hit != null)
				{
					mat.Maps[mt] = hit;
					break;
				}
			}
		}
	}

	private static string FindSibling(string dir, string matName, string suffix)
	{
		foreach (string ext in new[] { ".png", ".tga", ".tif", ".tiff", ".jpg", ".jpeg", ".bmp" })
		{
			foreach (string f in Directory.EnumerateFiles(dir, "*" + ext))
			{
				string name = Path.GetFileNameWithoutExtension(f);
				if (name.IndexOf(matName, StringComparison.OrdinalIgnoreCase) >= 0
					&& name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
				{
					return f;
				}
			}
		}
		return null;
	}

	private static string[] SuffixesFor(Settings.MapKind mt)
	{
		return mt switch
		{
			Settings.MapKind.Albedo => new[] { "_BaseColor", "_Albedo", "_Diffuse", "_Color", "_Col" },
			Settings.MapKind.Normal => new[] { "_Normal", "_Nor", "_N", "_nor_gl" },
			Settings.MapKind.Roughness => new[] { "_Roughness", "_Rough", "_Rgh" },
			Settings.MapKind.Metallic => new[] { "_Metallic", "_Metal", "_Met" },
			Settings.MapKind.AO => new[] { "_AO", "_Occlusion", "_ao" },
			Settings.MapKind.Height => new[] { "_Height", "_Displacement", "_Disp", "_Heightmap" },
			_ => Array.Empty<string>(),
		};
	}

	private static float F(string[] p, int i) => float.Parse(p[i], Inv);

	private static int Resolve(string s, int count)
	{
		int i = int.Parse(s, Inv);
		return i < 0 ? count + i : i - 1;
	}
}
