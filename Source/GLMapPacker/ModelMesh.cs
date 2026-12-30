using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace GLMapPacker;

// A loaded 3D model for the Merge tab: its materials (with auto-detected texture paths), a unified list of
// UV triangles tagged by material (for masks and overlap tests), and enough geometry to re-export it with a
// single merged material. Loaders live in ModelLoaders.cs (OBJ, glTF/GLB).
public sealed class ModelMesh
{
	public sealed class Material
	{
		public string Name;
		// Auto-detected source textures by map type (may be empty; the user can fill the rest).
		public readonly Dictionary<Settings.MapKind, string> Maps = new Dictionary<Settings.MapKind, string>();
		// Plain values a glTF material uses where it has no texture.
		public readonly Dictionary<Settings.MapKind, float[]> Factors = new Dictionary<Settings.MapKind, float[]>();
	}

	public sealed class Overlap
	{
		// Texels claimed by more than one of the tested materials.
		public int ConflictTexels;
		// A pair (material a, material b) that overlap, for the message; -1 if none.
		public int MatA = -1;
		public int MatB = -1;
		// Coverage per material id over the tested set, for the preview overlay.
		public bool[] Conflict;
		public int W;
		public int H;
		public bool Clean => ConflictTexels == 0;
	}

	public string Name;
	public string SourcePath;
	public bool IsGltf;

	public readonly List<Material> Materials = new List<Material>();

	// Unified UV triangles: 3 indices per triangle into Tu/Tv, plus the material id of each triangle.
	public float[] Tu;
	public float[] Tv;
	public int[] TriUv;
	public int[] TriMat;
	public int TriCount;

	public int VertexCount;
	public bool HasUv;

	// Re-export payload: exactly one of these is set, matching the source format.
	public ObjData Obj;
	public GltfData Gltf;

	public static ModelMesh Load(string path)
	{
		string ext = Path.GetExtension(path).ToLowerInvariant();
		try
		{
			return ext switch
			{
				".obj" => ModelLoaders.LoadObj(path),
				".gltf" => ModelLoaders.LoadGltf(path),
				".glb" => ModelLoaders.LoadGltf(path),
				_ => throw new InvalidDataException("Merge reads OBJ and glTF/GLB models. '" + ext + "' isn't supported."),
			};
		}
		catch (Exception ex) when (ex is IndexOutOfRangeException || ex is ArgumentException || ex is FormatException || ex is NullReferenceException || ex is InvalidCastException)
		{
			throw new InvalidDataException(Path.GetFileName(path) + " is damaged or isn't a valid " + ext.TrimStart('.').ToUpperInvariant() + " file.", ex);
		}
	}

	// Rasterizes every triangle of one material into a coverage mask (true = covered), top-left origin.
	// UVs outside 0..1 wrap, so tiling layouts still mask correctly.
	public bool[] RasterizeMask(int matId, int w, int h)
	{
		bool[] cover = new bool[w * h];
		for (int t = 0; t < TriCount; t++)
		{
			if (TriMat[t] != matId)
			{
				continue;
			}
			RasterTriangle(t, w, h, cover);
		}
		return cover;
	}

	private void RasterTriangle(int t, int w, int h, bool[] cover)
	{
		int a = TriUv[t * 3];
		int b = TriUv[t * 3 + 1];
		int c = TriUv[t * 3 + 2];
		// UVs are used as-is (one UV sheet in 0..1). Anything just outside is clipped to the texture bounds.
		float x0 = Tu[a] * w - 0.5f;
		float y0 = (1f - Tv[a]) * h - 0.5f;
		float x1 = Tu[b] * w - 0.5f;
		float y1 = (1f - Tv[b]) * h - 0.5f;
		float x2 = Tu[c] * w - 0.5f;
		float y2 = (1f - Tv[c]) * h - 0.5f;
		int minX = Math.Max(0, (int)Math.Floor(Math.Min(x0, Math.Min(x1, x2))));
		int maxX = Math.Min(w - 1, (int)Math.Ceiling(Math.Max(x0, Math.Max(x1, x2))));
		int minY = Math.Max(0, (int)Math.Floor(Math.Min(y0, Math.Min(y1, y2))));
		int maxY = Math.Min(h - 1, (int)Math.Ceiling(Math.Max(y0, Math.Max(y1, y2))));
		float area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
		if (Math.Abs(area) < 1e-9f)
		{
			return;
		}
		float inv = 1f / area;
		const float eps = -1e-4f;
		for (int y = minY; y <= maxY; y++)
		{
			for (int x = minX; x <= maxX; x++)
			{
				float w0 = ((x1 - x) * (y2 - y) - (x2 - x) * (y1 - y)) * inv;
				float w1 = ((x2 - x) * (y0 - y) - (x0 - x) * (y2 - y)) * inv;
				float w2 = 1f - w0 - w1;
				if (w0 < eps || w1 < eps || w2 < eps)
				{
					continue;
				}
				cover[y * w + x] = true;
			}
		}
	}

	// Checks whether any two of the given materials cover the same texel.
	public Overlap CheckOverlap(IList<int> mats, int w, int h)
	{
		Overlap o = new Overlap { W = w, H = h, Conflict = new bool[w * h] };
		int[] owner = new int[w * h];
		for (int i = 0; i < owner.Length; i++)
		{
			owner[i] = -1;
		}
		foreach (int m in mats)
		{
			bool[] mask = RasterizeMask(m, w, h);
			for (int i = 0; i < mask.Length; i++)
			{
				if (!mask[i])
				{
					continue;
				}
				if (owner[i] >= 0 && owner[i] != m)
				{
					o.Conflict[i] = true;
					o.ConflictTexels++;
					if (o.MatA < 0)
					{
						o.MatA = owner[i];
						o.MatB = m;
					}
				}
				else
				{
					owner[i] = m;
				}
			}
		}
		return o;
	}

	public int MaterialIndex(string name)
	{
		for (int i = 0; i < Materials.Count; i++)
		{
			if (Materials[i].Name == name)
			{
				return i;
			}
		}
		return -1;
	}
}

// ---- re-export payloads ----------------------------------------------------

// Raw OBJ data, enough to write the model back out with one material.
public sealed class ObjData
{
	public readonly List<float> V = new List<float>();   // x,y,z per position
	public readonly List<float> Vt = new List<float>();  // u,v per uv
	public readonly List<float> Vn = new List<float>();  // x,y,z per normal
	// Faces as flat corner lists; FaceStart marks where each face begins in the corner arrays.
	public readonly List<int> CornV = new List<int>();   // 0-based position index per corner
	public readonly List<int> CornT = new List<int>();   // 0-based uv index, or -1
	public readonly List<int> CornN = new List<int>();   // 0-based normal index, or -1
	public readonly List<int> FaceStart = new List<int> { 0 };
	public readonly List<int> FaceMat = new List<int>(); // material id per face
}

// Parsed glTF geometry (one entry per primitive), enough to write a single-material GLB back out.
public sealed class GltfData
{
	public sealed class Prim
	{
		public float[] Pos;      // x,y,z * n
		public float[] Uv;       // u,v * n (may be null)
		public float[] Nrm;      // x,y,z * n (may be null)
		public int[] Indices;    // triangle list
		public int Material;     // source material id (-1 none)
	}

	public readonly List<Prim> Prims = new List<Prim>();
}
