using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace GLMapPacker;

// Moves textures from one mesh to another with different UVs or topology. Every texel of the destination
// knows where it sits on the surface; the closest point on the source says which source texel to copy. All
// maps share that one lookup. Normal maps are turned into 3D directions with the source's tangent frame and
// back with the destination's, because their colours only make sense relative to each mesh's own UVs.
public static class TransferCore
{
	public sealed class Options
	{
		public int Resolution = 2048;
		// Furthest a surface may be, as a fraction of the source's size (its bounding box diagonal).
		public float Distance = 0.05f;
		// Scale and centre the destination on the source, for files in different units or places.
		public bool Fit;
		// Normal maps have green pointing down, in and out.
		public bool DirectX;
		// Lookups per texel along each side: 2 averages four, which keeps edges and fine detail smooth.
		public int Samples = 2;
		public int Bleed = 8;
		public MergeCore.PaddingMode Padding = MergeCore.PaddingMode.Infinite;
	}

	public sealed class Result
	{
		// One texture set, or one per destination material when their UVs share the same space.
		public readonly List<MergeCore.Result> Sets = new List<MergeCore.Result>();
		public int Resolution;
		// Share of the destination's texels that found a source surface, 0..1.
		public double Coverage;
		public readonly List<string> Warnings = new List<string>();
	}

	// Largest side at which texels are still sampled more than once (memory).
	private const int MaxSampledSide = 8192;

	public static Result Run(ModelMesh source, ModelMesh dest, Options opt, IProgress<int> progress = null)
	{
		if (opt.Resolution < 1 || opt.Resolution > EditSize.MaxSide)
		{
			throw new ArgumentException("The resolution goes from 1 to " + EditSize.MaxSide + " px.");
		}
		List<Settings.MapKind> kinds = Kinds(source);
		if (kinds.Count == 0)
		{
			throw new InvalidOperationException("The source has no textures. Assign at least one map to it.");
		}
		Result result = new Result { Resolution = opt.Resolution };
		Geo src = Geo.From(source);
		Geo dst = Geo.From(dest);
		CheckPlacement(src, dst, opt, result.Warnings);
		// Both meshes move into a space where the source is centred and one unit long.
		src.Normalize(src.Centre, src.Size);
		if (opt.Fit)
		{
			dst.Normalize(dst.Centre, dst.Size);
		}
		else
		{
			dst.Normalize(src.Centre, src.Size);
		}

		Bvh bvh = new Bvh(src);
		SourceMaps maps = SourceMaps.Load(source, src, kinds);
		progress?.Report(10);

		List<List<int>> groups = Groups(dest);
		long covered = 0, missed = 0, overlap = 0;
		for (int g = 0; g < groups.Count; g++)
		{
			int from = 10 + 90 * g / groups.Count;
			int to = 10 + 90 * (g + 1) / groups.Count;
			MergeCore.Result set = TransferSet(src, dst, bvh, maps, groups[g], kinds, opt, v => progress?.Report(from + (to - from) * v / 100), out Counts c);
			set.Name = groups.Count == 1 && groups[g].Count > 1 ? Path.GetFileNameWithoutExtension(dest.SourcePath) : dest.Materials[groups[g][0]].Name;
			result.Sets.Add(set);
			covered += c.Covered;
			missed += c.Missed;
			overlap += c.Overlap;
		}
		result.Coverage = covered == 0 ? 0 : 1.0 - (double)missed / covered;
		if (covered == 0)
		{
			throw new InvalidOperationException("The destination's UVs cover nothing at this resolution.");
		}
		if (missed == covered)
		{
			throw new InvalidOperationException("No part of the destination is close enough to the source. " + (result.Warnings.Count > 0 ? result.Warnings[0] : "Raise the search distance."));
		}
		if (result.Coverage < 0.995)
		{
			result.Warnings.Add("Some areas found no source surface nearby and were filled from around them (red in the app's preview). Raise the search distance if they should match.");
		}
		if (overlap > covered / 1000)
		{
			result.Warnings.Add("The destination's UVs overlap (mirrored or stacked parts). Those parts share one result.");
		}
		if (dst.SplitTiles)
		{
			result.Warnings.Add("Some destination faces run across the edge of the UV square, so part of them is cut off.");
		}
		return result;
	}

	// Maps the source provides: any texture, or a plain base colour from a glTF material.
	public static List<Settings.MapKind> Kinds(ModelMesh source)
	{
		return MergeCore.OutputMaps.Where(k => source.Materials.Any(m => m.Maps.ContainsKey(k)
			|| (k == Settings.MapKind.Albedo && m.Factors.ContainsKey(k)))).ToList();
	}

	// Destination materials that can share one texture set. Materials laid out side by side in one UV
	// square stay together; materials that each use the whole square get a set each.
	private static List<List<int>> Groups(ModelMesh dest)
	{
		List<int> used = dest.TriMat.Distinct().OrderBy(x => x).ToList();
		if (used.Count > 1)
		{
			const int side = 512;
			ModelMesh.Overlap o = dest.CheckOverlap(used, side, side);
			// Neighbouring islands may touch along a line of texels; real sharing is much more.
			if (o.ConflictTexels > side * side / 200)
			{
				return used.Select(m => new List<int> { m }).ToList();
			}
		}
		return new List<List<int>> { used };
	}

	private static void CheckPlacement(Geo src, Geo dst, Options opt, List<string> warnings)
	{
		if (src.Size <= 0 || dst.Size <= 0)
		{
			throw new InvalidDataException("One of the models has no size.");
		}
		if (opt.Fit)
		{
			double worst = 0;
			for (int a = 0; a < 3; a++)
			{
				worst = Math.Max(worst, Math.Abs((src.Max[a] - src.Min[a]) / src.Size - (dst.Max[a] - dst.Min[a]) / dst.Size));
			}
			if (worst > 0.1)
			{
				warnings.Add("The two models have different proportions even after fitting. Check that they face the same way.");
			}
			return;
		}
		double dx = src.Centre[0] - dst.Centre[0], dy = src.Centre[1] - dst.Centre[1], dz = src.Centre[2] - dst.Centre[2];
		double ratio = dst.Size / src.Size;
		if (ratio < 0.67 || ratio > 1.5)
		{
			warnings.Add("The destination is " + (ratio > 1 ? ratio : 1 / ratio).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " times " + (ratio > 1 ? "larger" : "smaller") + " than the source. Use Fit to source if the units differ.");
		}
		else if (Math.Sqrt(dx * dx + dy * dy + dz * dz) > 0.1 * src.Size)
		{
			warnings.Add("The two models aren't in the same place. Use Fit to source, or line them up before exporting.");
		}
	}

	private struct Counts
	{
		public long Covered;
		public long Missed;
		public long Overlap;
	}

	private static MergeCore.Result TransferSet(Geo src, Geo dst, Bvh bvh, SourceMaps maps, List<int> mats, List<Settings.MapKind> kinds, Options opt, Action<int> report, out Counts counts)
	{
		int res = opt.Resolution;
		int ss = Math.Max(1, Math.Min(4, opt.Samples));
		while (ss > 1 && res * ss > MaxSampledSide)
		{
			ss--;
		}
		int side = res * ss;
		int[] ids = Rasterize(dst, mats, side, out long overlap);

		int nk = kinds.Count;
		int normalAt = kinds.IndexOf(Settings.MapKind.Normal);
		FloatImage[] output = new FloatImage[nk];
		int[] offset = new int[nk + 1];
		for (int k = 0; k < nk; k++)
		{
			int ch = MergeCore.Channels(kinds[k]);
			output[k] = MergeCore.Blank(kinds[k], res);
			output[k].SourceBitDepth = maps.Bits[k];
			offset[k + 1] = offset[k] + ch;
		}
		bool[] filled = new bool[res * res];
		bool[] missedAt = new bool[res * res];
		long covered = 0, missed = 0;
		int rows = 0;

		Parallel.For(0, res, () => new Scratch(offset[nk]), (y, state, s) =>
		{
			float[] acc = s.Acc;
			for (int x = 0; x < res; x++)
			{
				int hits = 0, inside = 0;
				Array.Clear(acc, 0, acc.Length);
				for (int sy = 0; sy < ss; sy++)
				{
					for (int sx = 0; sx < ss; sx++)
					{
						int px = x * ss + sx, py = y * ss + sy;
						int t = ids[py * side + px];
						if (t < 0)
						{
							continue;
						}
						inside++;
						dst.BaryAt(t, (px + 0.5f) / side, 1f - (py + 0.5f) / side, out float b0, out float b1, out float b2);
						dst.Point(t, b0, b1, b2, out float qx, out float qy, out float qz);
						int f = t * 3;
						if (!bvh.Closest(qx, qy, qz, dst.F[f], dst.F[f + 1], dst.F[f + 2], opt.Distance, s, out int hit, out float h0, out float h1, out float h2))
						{
							continue;
						}
						hits++;
						src.UvAt(hit, h0, h1, h2, out float u, out float v);
						int mat = src.Mat[hit];
						for (int k = 0; k < nk; k++)
						{
							maps.Sample(k, mat, u, v, s.Texel);
							if (k == normalAt)
							{
								ConvertNormal(src, hit, h0, h1, h2, dst, t, b0, b1, b2, opt.DirectX, s.Texel);
							}
							for (int c = offset[k]; c < offset[k + 1]; c++)
							{
								acc[c] += s.Texel[c - offset[k]];
							}
						}
					}
				}
				if (inside == 0)
				{
					continue;
				}
				s.Covered++;
				int i = y * res + x;
				if (hits == 0)
				{
					s.Missed++;
					missedAt[i] = true;
					continue;
				}
				filled[i] = true;
				for (int k = 0; k < nk; k++)
				{
					int ch = offset[k + 1] - offset[k];
					float scale = 1f / hits;
					if (k == normalAt)
					{
						// The averaged direction is made unit length again, then stored as a colour.
						int o = offset[k];
						float len = (float)Math.Sqrt(acc[o] * acc[o] + acc[o + 1] * acc[o + 1] + acc[o + 2] * acc[o + 2]);
						for (int c = 0; c < 3; c++)
						{
							output[k].Data[i * 3 + c] = len > 1e-8f ? acc[o + c] / len * 0.5f + 0.5f : (c == 2 ? 1f : 0.5f);
						}
						continue;
					}
					for (int c = 0; c < ch; c++)
					{
						output[k].Data[i * ch + c] = acc[offset[k] + c] * scale;
					}
				}
			}
			int done = Interlocked.Increment(ref rows);
			if (done % 32 == 0)
			{
				report(done * 95 / res);
			}
			return s;
		}, s =>
		{
			Interlocked.Add(ref covered, s.Covered);
			Interlocked.Add(ref missed, s.Missed);
		});

		MergeCore.Result set = new MergeCore.Result { Resolution = res, Materials = new List<int>(mats), Missed = missedAt };
		int maxDist = opt.Padding == MergeCore.PaddingMode.Infinite ? int.MaxValue : opt.Bleed;
		for (int k = 0; k < nk; k++)
		{
			MergeCore.Bleed(output[k], (bool[])filled.Clone(), maxDist);
			set.Maps[kinds[k]] = output[k];
		}
		report(100);
		counts = new Counts { Covered = covered, Missed = missed, Overlap = overlap / (ss * ss) };
		return set;
	}

	private sealed class Scratch
	{
		public readonly float[] Acc;
		public readonly float[] Texel = new float[4];
		public readonly int[] Stack = new int[128];
		// The last triangle found: neighbouring texels usually land on it or close by.
		public int Last = -1;
		public long Covered;
		public long Missed;

		public Scratch(int channels)
		{
			Acc = new float[channels];
		}
	}

	// Triangle covering each sample of the destination's UV square, or -1. Where faces share a texel the
	// first one keeps it.
	private static int[] Rasterize(Geo g, List<int> mats, int side, out long overlap)
	{
		int[] ids = new int[side * side];
		for (int i = 0; i < ids.Length; i++)
		{
			ids[i] = -1;
		}
		HashSet<int> wanted = new HashSet<int>(mats);
		overlap = 0;
		for (int t = 0; t < g.Count; t++)
		{
			if (!wanted.Contains(g.Mat[t]))
			{
				continue;
			}
			int a = t * 6;
			float x0 = g.Uv[a] * side - 0.5f, y0 = (1f - g.Uv[a + 1]) * side - 0.5f;
			float x1 = g.Uv[a + 2] * side - 0.5f, y1 = (1f - g.Uv[a + 3]) * side - 0.5f;
			float x2 = g.Uv[a + 4] * side - 0.5f, y2 = (1f - g.Uv[a + 5]) * side - 0.5f;
			double area = (double)(x1 - x0) * (y2 - y0) - (double)(x2 - x0) * (y1 - y0);
			if (Math.Abs(area) < 1e-9)
			{
				continue;
			}
			int minX = Math.Max(0, (int)Math.Floor(Math.Min(x0, Math.Min(x1, x2))));
			int maxX = Math.Min(side - 1, (int)Math.Ceiling(Math.Max(x0, Math.Max(x1, x2))));
			int minY = Math.Max(0, (int)Math.Floor(Math.Min(y0, Math.Min(y1, y2))));
			int maxY = Math.Min(side - 1, (int)Math.Ceiling(Math.Max(y0, Math.Max(y1, y2))));
			double inv = 1.0 / area;
			for (int y = minY; y <= maxY; y++)
			{
				for (int x = minX; x <= maxX; x++)
				{
					double w0 = ((double)(x1 - x) * (y2 - y) - (double)(x2 - x) * (y1 - y)) * inv;
					double w1 = ((double)(x2 - x) * (y0 - y) - (double)(x0 - x) * (y2 - y)) * inv;
					double w2 = 1.0 - w0 - w1;
					if (w0 < -1e-5 || w1 < -1e-5 || w2 < -1e-5)
					{
						continue;
					}
					int i = y * side + x;
					if (ids[i] < 0)
					{
						ids[i] = t;
					}
					else if (w0 > 0.01 && w1 > 0.01 && w2 > 0.01)
					{
						// Well inside both faces, so not just a shared edge.
						g.BaryAt(ids[i], (x + 0.5f) / side, 1f - (y + 0.5f) / side, out float p0, out float p1, out float p2);
						if (p0 > 0.01f && p1 > 0.01f && p2 > 0.01f)
						{
							overlap++;
						}
					}
				}
			}
		}
		return ids;
	}

	// Source tangent-space colour in, destination tangent-space vector out. The frames follow MikkTSpace
	// (interpolated, not normalized), the convention engines and DCC tools use.
	private static void ConvertNormal(Geo src, int st, float s0, float s1, float s2, Geo dst, int dt, float d0, float d1, float d2, bool directX, float[] n)
	{
		float x = n[0] * 2f - 1f, y = n[1] * 2f - 1f, z = n[2] * 2f - 1f;
		if (directX)
		{
			y = -y;
		}
		src.Frame(st, s0, s1, s2, out V3 t, out V3 b, out V3 m);
		V3 w = (t * x + b * y + m * z).Unit();

		dst.Frame(dt, d0, d1, d2, out t, out b, out m);
		// Inverse of the frame: the cross products are its cofactors.
		V3 bm = V3.Cross(b, m), mt = V3.Cross(m, t), tb = V3.Cross(t, b);
		float det = V3.Dot(t, bm);
		if (Math.Abs(det) < 1e-12f)
		{
			n[0] = 0f; n[1] = 0f; n[2] = 1f;
			return;
		}
		V3 r = (new V3(V3.Dot(w, bm), V3.Dot(w, mt), V3.Dot(w, tb)) * (1f / det)).Unit();
		n[0] = r.X;
		n[1] = directX ? -r.Y : r.Y;
		// A texture can't hold directions pointing into the surface.
		n[2] = Math.Max(0f, r.Z);
	}

	private struct V3
	{
		public float X, Y, Z;

		public V3(float x, float y, float z)
		{
			X = x; Y = y; Z = z;
		}

		public static V3 operator +(V3 a, V3 b) => new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
		public static V3 operator -(V3 a, V3 b) => new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
		public static V3 operator *(V3 a, float s) => new V3(a.X * s, a.Y * s, a.Z * s);
		public static float Dot(V3 a, V3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
		public static V3 Cross(V3 a, V3 b) => new V3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

		public V3 Unit()
		{
			double len = Math.Sqrt((double)X * X + (double)Y * Y + (double)Z * Z);
			return len > 1e-20 ? new V3((float)(X / len), (float)(Y / len), (float)(Z / len)) : new V3(0, 0, 0);
		}
	}

	// ---- geometry ---------------------------------------------------------------

	// Triangles with everything per corner, V pointing up.
	private sealed class Geo
	{
		public int Count;
		public float[] P;      // 9 per triangle
		public float[] N;      // 9 per triangle
		public float[] T;      // 9 per triangle: tangents
		public float[] Uv;     // 6 per triangle
		public float[] F;      // 3 per triangle: face normal, on the side the shading normals are
		public float[] Sign;   // 1 per triangle: -1 where the UVs are mirrored
		public int[] Mat;
		public double[] Min = { double.MaxValue, double.MaxValue, double.MaxValue };
		public double[] Max = { double.MinValue, double.MinValue, double.MinValue };
		public bool SplitTiles;

		public double[] Centre => new[] { (Min[0] + Max[0]) / 2, (Min[1] + Max[1]) / 2, (Min[2] + Max[2]) / 2 };
		public double Size => Math.Sqrt((Max[0] - Min[0]) * (Max[0] - Min[0]) + (Max[1] - Min[1]) * (Max[1] - Min[1]) + (Max[2] - Min[2]) * (Max[2] - Min[2]));

		public static Geo From(ModelMesh m)
		{
			List<float> p = new List<float>(), n = new List<float>(), uv = new List<float>();
			List<int> mat = new List<int>();
			if (m.IsGltf)
			{
				foreach (GltfData.Prim prim in m.Gltf.Prims)
				{
					if (prim.Uv == null)
					{
						continue;
					}
					for (int i = 0; i + 2 < prim.Indices.Length; i += 3)
					{
						V3 face = new V3(0, 0, 0);
						if (prim.Nrm == null)
						{
							// glTF: no normals means flat shading.
							face = V3.Cross(At(prim.Pos, prim.Indices[i + 1]) - At(prim.Pos, prim.Indices[i]), At(prim.Pos, prim.Indices[i + 2]) - At(prim.Pos, prim.Indices[i])).Unit();
						}
						for (int c = 0; c < 3; c++)
						{
							int v = prim.Indices[i + c];
							Push(p, At(prim.Pos, v));
							Push(n, prim.Nrm == null ? face : At(prim.Nrm, v));
							uv.Add(prim.Uv[v * 2]);
							uv.Add(1f - prim.Uv[v * 2 + 1]);
						}
						mat.Add(prim.Material);
					}
				}
			}
			else
			{
				ObjData o = m.Obj;
				float[] pos = o.V.ToArray();
				float[] nrm = o.Vn.ToArray();
				float[] smooth = o.CornN.Contains(-1) ? SmoothNormals(o, pos) : null;
				for (int f = 0; f + 1 < o.FaceStart.Count; f++)
				{
					int a = o.FaceStart[f], end = o.FaceStart[f + 1];
					bool ok = true;
					for (int c = a; c < end; c++)
					{
						ok &= o.CornT[c] >= 0;
					}
					for (int c = a + 1; ok && c + 1 < end; c++)
					{
						foreach (int k in new[] { a, c, c + 1 })
						{
							Push(p, At(pos, o.CornV[k]));
							Push(n, o.CornN[k] >= 0 ? At(nrm, o.CornN[k]) : At(smooth, o.CornV[k]));
							uv.Add(o.Vt[o.CornT[k] * 2]);
							uv.Add(o.Vt[o.CornT[k] * 2 + 1]);
						}
						mat.Add(o.FaceMat[f]);
					}
				}
			}
			Geo g = new Geo { Count = mat.Count, P = p.ToArray(), N = n.ToArray(), Uv = uv.ToArray(), Mat = mat.ToArray() };
			if (g.Count == 0)
			{
				throw new InvalidDataException((m.Name ?? "The model") + " has no faces with UVs.");
			}
			for (int i = 0; i < g.P.Length; i++)
			{
				g.Min[i % 3] = Math.Min(g.Min[i % 3], g.P[i]);
				g.Max[i % 3] = Math.Max(g.Max[i % 3], g.P[i]);
			}
			g.BuildFrames();
			return g;
		}

		private static V3 At(float[] a, int i) => new V3(a[i * 3], a[i * 3 + 1], a[i * 3 + 2]);

		private static void Push(List<float> l, V3 v)
		{
			l.Add(v.X); l.Add(v.Y); l.Add(v.Z);
		}

		private static float[] SmoothNormals(ObjData o, float[] pos)
		{
			float[] n = new float[pos.Length];
			for (int f = 0; f + 1 < o.FaceStart.Count; f++)
			{
				for (int c = o.FaceStart[f] + 1; c + 1 < o.FaceStart[f + 1]; c++)
				{
					int i0 = o.CornV[o.FaceStart[f]], i1 = o.CornV[c], i2 = o.CornV[c + 1];
					V3 v = V3.Cross(At(pos, i1) - At(pos, i0), At(pos, i2) - At(pos, i0));
					foreach (int i in new[] { i0, i1, i2 })
					{
						n[i * 3] += v.X; n[i * 3 + 1] += v.Y; n[i * 3 + 2] += v.Z;
					}
				}
			}
			return n;
		}

		public void Normalize(double[] centre, double size)
		{
			for (int i = 0; i < P.Length; i++)
			{
				P[i] = (float)((P[i] - centre[i % 3]) / size);
			}
		}

		private struct Corner : IEquatable<Corner>
		{
			public float A, B, C, D, E, F, U, V;
			public bool Mirrored;

			public bool Equals(Corner o) => A == o.A && B == o.B && C == o.C && D == o.D && E == o.E && F == o.F && U == o.U && V == o.V && Mirrored == o.Mirrored;
			public override bool Equals(object obj) => obj is Corner c && Equals(c);

			public override int GetHashCode()
			{
				unchecked
				{
					int h = A.GetHashCode();
					h = h * 397 ^ B.GetHashCode();
					h = h * 397 ^ C.GetHashCode();
					h = h * 397 ^ D.GetHashCode();
					h = h * 397 ^ E.GetHashCode();
					h = h * 397 ^ F.GetHashCode();
					h = h * 397 ^ U.GetHashCode();
					h = h * 397 ^ V.GetHashCode();
					return Mirrored ? ~h : h;
				}
			}
		}

		// Face normals and tangents. Tangents follow MikkTSpace: corners that share position, normal and UV
		// average their faces' tangents, weighted by the corner angle, separately for mirrored UVs.
		private void BuildFrames()
		{
			F = new float[Count * 3];
			T = new float[Count * 9];
			Sign = new float[Count];
			int[] group = new int[Count * 3];
			Dictionary<Corner, int> index = new Dictionary<Corner, int>(Count * 2);
			List<V3> sums = new List<V3>();
			for (int t = 0; t < Count; t++)
			{
				V3 p0 = At(P, t * 3), p1 = At(P, t * 3 + 1), p2 = At(P, t * 3 + 2);
				V3 e1 = p1 - p0, e2 = p2 - p0;
				V3 face = V3.Cross(e1, e2).Unit();
				for (int c = 0; c < 3; c++)
				{
					V3 u = At(N, t * 3 + c).Unit();
					if (V3.Dot(u, u) < 0.5f)
					{
						u = face;
					}
					N[t * 9 + c * 3] = u.X; N[t * 9 + c * 3 + 1] = u.Y; N[t * 9 + c * 3 + 2] = u.Z;
				}
				V3 avg = At(N, t * 3) + At(N, t * 3 + 1) + At(N, t * 3 + 2);
				if (V3.Dot(avg, face) < 0f)
				{
					face *= -1f;
				}
				F[t * 3] = face.X; F[t * 3 + 1] = face.Y; F[t * 3 + 2] = face.Z;

				int a = t * 6;
				float du1 = Uv[a + 2] - Uv[a], dv1 = Uv[a + 3] - Uv[a + 1], du2 = Uv[a + 4] - Uv[a], dv2 = Uv[a + 5] - Uv[a + 1];
				float area = du1 * dv2 - dv1 * du2;
				Sign[t] = area < 0f ? -1f : 1f;
				V3 tangent = (e1 * dv2 - e2 * dv1) * Sign[t];
				for (int c = 0; c < 3; c++)
				{
					V3 n = At(N, t * 3 + c);
					V3 here = At(P, t * 3 + c), next = At(P, t * 3 + (c + 1) % 3), prev = At(P, t * 3 + (c + 2) % 3);
					V3 d1 = OnPlane(next - here, n), d2 = OnPlane(prev - here, n);
					float angle = (float)Math.Acos(Math.Max(-1f, Math.Min(1f, V3.Dot(d1, d2))));
					Corner key = new Corner { A = here.X, B = here.Y, C = here.Z, D = n.X, E = n.Y, F = n.Z, U = Uv[a + c * 2], V = Uv[a + c * 2 + 1], Mirrored = area < 0f };
					if (!index.TryGetValue(key, out int id))
					{
						id = sums.Count;
						index[key] = id;
						sums.Add(new V3(0, 0, 0));
					}
					sums[id] += OnPlane(tangent, n) * angle;
					group[t * 3 + c] = id;
				}
			}
			for (int i = 0; i < group.Length; i++)
			{
				V3 v = sums[group[i]].Unit();
				if (V3.Dot(v, v) < 0.5f)
				{
					// No usable UV direction here: any vector across the normal will do.
					V3 n = At(N, i);
					v = OnPlane(Math.Abs(n.X) < 0.9f ? new V3(1, 0, 0) : new V3(0, 1, 0), n);
				}
				T[i * 3] = v.X; T[i * 3 + 1] = v.Y; T[i * 3 + 2] = v.Z;
			}
			// UVs parked in another tile (UDIM-style offsets) are moved back into the square. Sampling the
			// source wraps, so this changes nothing for it.
			for (int t = 0; t < Count; t++)
			{
				for (int c = 0; c < 2; c++)
				{
					float a = Uv[t * 6 + c], b = Uv[t * 6 + 2 + c], d = Uv[t * 6 + 4 + c];
					float shift = (float)Math.Floor((a + b + d) / 3f);
					if (shift != 0f)
					{
						Uv[t * 6 + c] -= shift; Uv[t * 6 + 2 + c] -= shift; Uv[t * 6 + 4 + c] -= shift;
					}
					float lo = Math.Min(a, Math.Min(b, d)) - shift, hi = Math.Max(a, Math.Max(b, d)) - shift;
					SplitTiles |= lo < -0.002f || hi > 1.002f;
				}
			}
		}

		private static V3 OnPlane(V3 v, V3 n) => (v - n * V3.Dot(n, v)).Unit();

		public void BaryAt(int t, float u, float v, out float b0, out float b1, out float b2)
		{
			int a = t * 6;
			double x0 = Uv[a] - u, y0 = Uv[a + 1] - v, x1 = Uv[a + 2] - u, y1 = Uv[a + 3] - v, x2 = Uv[a + 4] - u, y2 = Uv[a + 5] - v;
			double c0 = x1 * y2 - x2 * y1, c1 = x2 * y0 - x0 * y2, c2 = x0 * y1 - x1 * y0;
			double sum = c0 + c1 + c2;
			b0 = (float)(c0 / sum); b1 = (float)(c1 / sum); b2 = 1f - b0 - b1;
		}

		public void Point(int t, float b0, float b1, float b2, out float x, out float y, out float z)
		{
			int a = t * 9;
			x = P[a] * b0 + P[a + 3] * b1 + P[a + 6] * b2;
			y = P[a + 1] * b0 + P[a + 4] * b1 + P[a + 7] * b2;
			z = P[a + 2] * b0 + P[a + 5] * b1 + P[a + 8] * b2;
		}

		public void UvAt(int t, float b0, float b1, float b2, out float u, out float v)
		{
			int a = t * 6;
			u = Uv[a] * b0 + Uv[a + 2] * b1 + Uv[a + 4] * b2;
			v = Uv[a + 1] * b0 + Uv[a + 3] * b1 + Uv[a + 5] * b2;
		}

		public void Frame(int t, float b0, float b1, float b2, out V3 tangent, out V3 bitangent, out V3 normal)
		{
			int i = t * 3;
			tangent = At(T, i) * b0 + At(T, i + 1) * b1 + At(T, i + 2) * b2;
			normal = At(N, i) * b0 + At(N, i + 1) * b1 + At(N, i + 2) * b2;
			bitangent = V3.Cross(normal, tangent) * Sign[t];
		}
	}

	// ---- closest point ----------------------------------------------------------

	// Bounding volume tree over the source triangles.
	private sealed class Bvh
	{
		private const int LeafSize = 4;

		private readonly Geo g;
		private readonly int[] order;
		private readonly List<float> box = new List<float>();   // min xyz, max xyz per node
		private readonly List<int> first = new List<int>();     // leaf: first triangle; inner: left child
		private readonly List<int> count = new List<int>();     // leaf: triangles; inner: 0 (right child = left + 1)
		private readonly float[] boxes;
		private readonly int[] firsts;
		private readonly int[] counts;

		public Bvh(Geo geo)
		{
			g = geo;
			order = new int[g.Count];
			float[] centre = new float[g.Count * 3];
			for (int t = 0; t < g.Count; t++)
			{
				order[t] = t;
				for (int a = 0; a < 3; a++)
				{
					centre[t * 3 + a] = (g.P[t * 9 + a] + g.P[t * 9 + 3 + a] + g.P[t * 9 + 6 + a]) / 3f;
				}
			}
			AddNode();
			Stack<int[]> todo = new Stack<int[]>();
			todo.Push(new[] { 0, 0, g.Count });
			while (todo.Count > 0)
			{
				int[] job = todo.Pop();
				Split(job[0], job[1], job[2], centre, todo);
			}
			boxes = box.ToArray();
			firsts = first.ToArray();
			counts = count.ToArray();
		}

		private int AddNode()
		{
			for (int i = 0; i < 6; i++)
			{
				box.Add(0f);
			}
			first.Add(0);
			count.Add(0);
			return first.Count - 1;
		}

		private void Split(int node, int from, int n, float[] centre, Stack<int[]> todo)
		{
			float[] lo = { float.MaxValue, float.MaxValue, float.MaxValue }, hi = { float.MinValue, float.MinValue, float.MinValue };
			float[] cl = { float.MaxValue, float.MaxValue, float.MaxValue }, ch = { float.MinValue, float.MinValue, float.MinValue };
			for (int i = from; i < from + n; i++)
			{
				int t = order[i];
				for (int a = 0; a < 3; a++)
				{
					for (int c = 0; c < 9; c += 3)
					{
						lo[a] = Math.Min(lo[a], g.P[t * 9 + c + a]);
						hi[a] = Math.Max(hi[a], g.P[t * 9 + c + a]);
					}
					cl[a] = Math.Min(cl[a], centre[t * 3 + a]);
					ch[a] = Math.Max(ch[a], centre[t * 3 + a]);
				}
			}
			for (int a = 0; a < 3; a++)
			{
				box[node * 6 + a] = lo[a];
				box[node * 6 + 3 + a] = hi[a];
			}
			if (n <= LeafSize)
			{
				first[node] = from;
				count[node] = n;
				return;
			}
			int axis = ch[0] - cl[0] >= ch[1] - cl[1] ? (ch[0] - cl[0] >= ch[2] - cl[2] ? 0 : 2) : (ch[1] - cl[1] >= ch[2] - cl[2] ? 1 : 2);
			int half = n / 2;
			SelectMiddle(from, from + n - 1, from + half, centre, axis);
			int left = AddNode();
			AddNode();
			first[node] = left;
			todo.Push(new[] { left, from, half });
			todo.Push(new[] { left + 1, from + half, n - half });
		}

		// Quickselect: everything before k ends up no larger than what follows it.
		private void SelectMiddle(int l, int r, int k, float[] centre, int axis)
		{
			while (l < r)
			{
				float pivot = centre[order[(l + r) / 2] * 3 + axis];
				int i = l, j = r;
				while (i <= j)
				{
					while (centre[order[i] * 3 + axis] < pivot) i++;
					while (centre[order[j] * 3 + axis] > pivot) j--;
					if (i <= j)
					{
						(order[i], order[j]) = (order[j], order[i]);
						i++;
						j--;
					}
				}
				if (k <= j) r = j;
				else if (k >= i) l = i;
				else return;
			}
		}

		// The closest source point facing the same way as (nx, ny, nz) within maxDist. Facing keeps thin
		// parts from picking up their other side; only where nothing faces the right way does any side count.
		public bool Closest(float x, float y, float z, float nx, float ny, float nz, float maxDist, Scratch s, out int tri, out float b0, out float b1, out float b2)
		{
			if (Search(x, y, z, nx, ny, nz, maxDist, true, s, out tri, out b0, out b1, out b2) || Search(x, y, z, nx, ny, nz, maxDist, false, s, out tri, out b0, out b1, out b2))
			{
				s.Last = tri;
				return true;
			}
			return false;
		}

		private bool Search(float x, float y, float z, float nx, float ny, float nz, float maxDist, bool facing, Scratch s, out int tri, out float b0, out float b1, out float b2)
		{
			float best = maxDist * maxDist;
			tri = -1;
			b0 = b1 = b2 = 0f;
			if (s.Last >= 0)
			{
				Test(s.Last, x, y, z, nx, ny, nz, facing, ref best, ref tri, ref b0, ref b1, ref b2);
			}
			int[] stack = s.Stack;
			int top = 0;
			stack[top++] = 0;
			while (top > 0)
			{
				int node = stack[--top];
				if (BoxDistance(node, x, y, z) > best)
				{
					continue;
				}
				int n = counts[node];
				if (n > 0)
				{
					for (int i = firsts[node]; i < firsts[node] + n; i++)
					{
						Test(order[i], x, y, z, nx, ny, nz, facing, ref best, ref tri, ref b0, ref b1, ref b2);
					}
					continue;
				}
				int left = firsts[node];
				float dl = BoxDistance(left, x, y, z), dr = BoxDistance(left + 1, x, y, z);
				// Nearer child last, so it is visited first.
				if (dl <= dr)
				{
					if (dr <= best) stack[top++] = left + 1;
					if (dl <= best) stack[top++] = left;
				}
				else
				{
					if (dl <= best) stack[top++] = left;
					if (dr <= best) stack[top++] = left + 1;
				}
			}
			return tri >= 0;
		}

		private float BoxDistance(int node, float x, float y, float z)
		{
			int i = node * 6;
			float dx = Math.Max(0f, Math.Max(boxes[i] - x, x - boxes[i + 3]));
			float dy = Math.Max(0f, Math.Max(boxes[i + 1] - y, y - boxes[i + 4]));
			float dz = Math.Max(0f, Math.Max(boxes[i + 2] - z, z - boxes[i + 5]));
			return dx * dx + dy * dy + dz * dz;
		}

		private void Test(int t, float x, float y, float z, float nx, float ny, float nz, bool facing, ref float best, ref int tri, ref float b0, ref float b1, ref float b2)
		{
			float dot = g.F[t * 3] * nx + g.F[t * 3 + 1] * ny + g.F[t * 3 + 2] * nz;
			if (facing && dot <= 0f)
			{
				return;
			}
			ClosestOnTriangle(t, x, y, z, out float w0, out float w1, out float w2);
			g.Point(t, w0, w1, w2, out float px, out float py, out float pz);
			float d = (px - x) * (px - x) + (py - y) * (py - y) + (pz - z) * (pz - z);
			// On a shared edge both faces are equally close: a hair's preference for the better aligned one.
			d += 1e-10f * (1f - dot);
			if (d < best)
			{
				best = d;
				tri = t;
				b0 = w0; b1 = w1; b2 = w2;
			}
		}

		// Barycentric weights of the point on triangle t closest to (x, y, z).
		private void ClosestOnTriangle(int t, float x, float y, float z, out float w0, out float w1, out float w2)
		{
			float[] p = g.P;
			int i = t * 9;
			V3 a = new V3(p[i], p[i + 1], p[i + 2]), b = new V3(p[i + 3], p[i + 4], p[i + 5]), c = new V3(p[i + 6], p[i + 7], p[i + 8]), q = new V3(x, y, z);
			V3 ab = b - a, ac = c - a, ap = q - a;
			float d1 = V3.Dot(ab, ap), d2 = V3.Dot(ac, ap);
			if (d1 <= 0f && d2 <= 0f) { w0 = 1f; w1 = w2 = 0f; return; }
			V3 bp = q - b;
			float d3 = V3.Dot(ab, bp), d4 = V3.Dot(ac, bp);
			if (d3 >= 0f && d4 <= d3) { w1 = 1f; w0 = w2 = 0f; return; }
			float vc = d1 * d4 - d3 * d2;
			if (vc <= 0f && d1 >= 0f && d3 <= 0f) { w1 = d1 / (d1 - d3); w0 = 1f - w1; w2 = 0f; return; }
			V3 cp = q - c;
			float d5 = V3.Dot(ab, cp), d6 = V3.Dot(ac, cp);
			if (d6 >= 0f && d5 <= d6) { w2 = 1f; w0 = w1 = 0f; return; }
			float vb = d5 * d2 - d1 * d6;
			if (vb <= 0f && d2 >= 0f && d6 <= 0f) { w2 = d2 / (d2 - d6); w0 = 1f - w2; w1 = 0f; return; }
			float va = d3 * d6 - d5 * d4;
			if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) { w2 = (d4 - d3) / (d4 - d3 + (d5 - d6)); w1 = 1f - w2; w0 = 0f; return; }
			float sum = va + vb + vc;
			if (!(sum > 0f)) { w0 = 1f; w1 = w2 = 0f; return; }
			w1 = vb / sum; w2 = vc / sum; w0 = 1f - w1 - w2;
		}
	}

	// ---- source textures ----------------------------------------------------------

	// Every source material's maps, held at their own size and bit depth.
	private sealed class SourceMaps
	{
		private sealed class Tex
		{
			public int W, H, Ch;
			public byte[] B;
			public ushort[] S;
			public float[] Flat;
		}

		public int[] Bits;
		private Tex[][] tex;   // [kind][material]

		public static SourceMaps Load(ModelMesh model, Geo geo, List<Settings.MapKind> kinds)
		{
			SourceMaps m = new SourceMaps { Bits = new int[kinds.Count], tex = new Tex[kinds.Count][] };
			HashSet<int> used = new HashSet<int>(geo.Mat);
			for (int k = 0; k < kinds.Count; k++)
			{
				m.Bits[k] = 8;
				m.tex[k] = new Tex[model.Materials.Count];
				foreach (int id in used)
				{
					ModelMesh.Material mat = model.Materials[id];
					Tex t = new Tex { Ch = MergeCore.Channels(kinds[k]) };
					if (mat.Maps.TryGetValue(kinds[k], out string path))
					{
						if (!File.Exists(path))
						{
							throw new FileNotFoundException("Texture not found: " + path);
						}
						FloatImage img = MergeCore.Adapt(FloatImage.Load(path), t.Ch);
						m.Bits[k] = Math.Max(m.Bits[k], img.SourceBitDepth);
						PadIslands(img, model, id);
						t.W = img.Width;
						t.H = img.Height;
						if (img.SourceBitDepth > 8)
						{
							t.S = Array.ConvertAll(img.Data, v => (ushort)(Math.Max(0f, Math.Min(1f, v)) * 65535f + 0.5f));
						}
						else
						{
							t.B = Array.ConvertAll(img.Data, v => (byte)(Math.Max(0f, Math.Min(1f, v)) * 255f + 0.5f));
						}
					}
					else
					{
						t.Flat = mat.Factors.TryGetValue(kinds[k], out float[] f) ? f : MergeCore.Neutral(kinds[k]);
					}
					m.tex[k][id] = t;
				}
			}
			return m;
		}

		// Blending between texels at an island's edge reaches just outside it, so the colours are extended
		// there in case the texture has no padding. Tiling UVs use the whole image and are left alone.
		private static void PadIslands(FloatImage img, ModelMesh model, int mat)
		{
			for (int t = 0; t < model.TriCount; t++)
			{
				for (int c = 0; c < 3 && model.TriMat[t] == mat; c++)
				{
					int i = model.TriUv[t * 3 + c];
					if (model.Tu[i] < -0.001f || model.Tu[i] > 1.001f || model.Tv[i] < -0.001f || model.Tv[i] > 1.001f)
					{
						return;
					}
				}
			}
			MergeCore.Bleed(img, model.RasterizeMask(mat, img.Width, img.Height), 4);
		}

		// Bilinear, wrapping, V up.
		public void Sample(int kind, int mat, float u, float v, float[] result)
		{
			Tex t = tex[kind][mat];
			if (t.Flat != null)
			{
				for (int c = 0; c < t.Ch; c++)
				{
					result[c] = t.Flat[c];
				}
				return;
			}
			float x = (u - (float)Math.Floor(u)) * t.W - 0.5f, y = (1f - (v - (float)Math.Floor(v))) * t.H - 0.5f;
			int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
			float fx = x - x0, fy = y - y0;
			int xa = Wrap(x0, t.W), xb = Wrap(x0 + 1, t.W), ya = Wrap(y0, t.H), yb = Wrap(y0 + 1, t.H);
			int i00 = (ya * t.W + xa) * t.Ch, i10 = (ya * t.W + xb) * t.Ch, i01 = (yb * t.W + xa) * t.Ch, i11 = (yb * t.W + xb) * t.Ch;
			float w00 = (1f - fx) * (1f - fy), w10 = fx * (1f - fy), w01 = (1f - fx) * fy, w11 = fx * fy;
			if (t.B != null)
			{
				for (int c = 0; c < t.Ch; c++)
				{
					result[c] = (t.B[i00 + c] * w00 + t.B[i10 + c] * w10 + t.B[i01 + c] * w01 + t.B[i11 + c] * w11) * (1f / 255f);
				}
			}
			else
			{
				for (int c = 0; c < t.Ch; c++)
				{
					result[c] = (t.S[i00 + c] * w00 + t.S[i10 + c] * w10 + t.S[i01 + c] * w01 + t.S[i11 + c] * w11) * (1f / 65535f);
				}
			}
		}

		private static int Wrap(int i, int n)
		{
			i %= n;
			return i < 0 ? i + n : i;
		}
	}
}
