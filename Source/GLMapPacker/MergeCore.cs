using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GLMapPacker;

// Merges several of a model's materials into one texture set by reading the UVs: each material's faces are
// rasterized to a mask, and every output texel takes the value of whichever selected material covers it.
// Because the UVs are unchanged, a source map is just resized to the output resolution and copied through
// its mask. See MergeExport.cs for writing the merged model back out.
public static class MergeCore
{
	public sealed class Options
	{
		// Selected material ids, in priority order: the first one wins where masks overlap.
		public List<int> Materials = new List<int>();
		public int Resolution = 2048;
		public int Bleed = 8;
	}

	public sealed class Result
	{
		public readonly Dictionary<Settings.MapKind, FloatImage> Maps = new Dictionary<Settings.MapKind, FloatImage>();
		public int Resolution;
		public ModelMesh.Overlap Overlap;
	}

	public static readonly Settings.MapKind[] OutputMaps =
	{
		Settings.MapKind.Albedo, Settings.MapKind.Normal, Settings.MapKind.Roughness, Settings.MapKind.Metallic, Settings.MapKind.AO, Settings.MapKind.Height
	};

	public static int Channels(Settings.MapKind m) => m switch
	{
		Settings.MapKind.Albedo => 4,
		Settings.MapKind.Normal => 3,
		_ => 1,
	};

	public static float[] Neutral(Settings.MapKind m) => m switch
	{
		Settings.MapKind.Albedo => new[] { 0.5f, 0.5f, 0.5f, 1f },
		Settings.MapKind.Normal => new[] { 0.5f, 0.5f, 1f },
		Settings.MapKind.Metallic => new[] { 0f },
		Settings.MapKind.AO => new[] { 1f },
		Settings.MapKind.Height => new[] { 0.5f },
		_ => new[] { 0.5f },
	};

	// Largest source side across the selected materials, clamped to a sane range, rounded to a power of two.
	public static int AutoResolution(ModelMesh model, IList<int> mats)
	{
		int best = 0;
		foreach (int id in mats)
		{
			foreach (string path in model.Materials[id].Maps.Values)
			{
				if (TryProbeSize(path, out int w, out int h))
				{
					best = Math.Max(best, Math.Max(w, h));
				}
			}
		}
		if (best <= 0)
		{
			best = 2048;
		}
		int pow = 1;
		while (pow < best)
		{
			pow <<= 1;
		}
		return Math.Max(256, Math.Min(8192, pow));
	}

	public static Result Combine(ModelMesh model, Options opt, IProgress<int> progress = null)
	{
		int res = opt.Resolution;
		List<int> mats = opt.Materials;
		Result result = new Result { Resolution = res };

		// Owner material per texel (priority: earlier in the list wins), plus the overlap report.
		int[] owner = new int[res * res];
		for (int i = 0; i < owner.Length; i++)
		{
			owner[i] = -1;
		}
		ModelMesh.Overlap overlap = new ModelMesh.Overlap { W = res, H = res, Conflict = new bool[res * res] };
		foreach (int m in mats)
		{
			bool[] mask = model.RasterizeMask(m, res, res);
			for (int i = 0; i < mask.Length; i++)
			{
				if (!mask[i])
				{
					continue;
				}
				if (owner[i] >= 0 && owner[i] != m)
				{
					if (!overlap.Conflict[i])
					{
						overlap.Conflict[i] = true;
						overlap.ConflictTexels++;
						if (overlap.MatA < 0)
						{
							overlap.MatA = owner[i];
							overlap.MatB = m;
						}
					}
					continue; // keep the higher-priority owner
				}
				owner[i] = m;
			}
		}
		result.Overlap = overlap;

		// Which maps to produce: any map type at least one selected material provides.
		List<Settings.MapKind> outputs = OutputMaps.Where(mt => mats.Any(id => model.Materials[id].Maps.ContainsKey(mt))).ToList();

		int step = 0;
		foreach (Settings.MapKind mt in outputs)
		{
			int ch = Channels(mt);
			FloatImage outImg = new FloatImage(res, res, ch) { SourceBitDepth = 8 };
			float[] neutral = Neutral(mt);

			// Per selected material: resize its source to output res and copy into its owned texels.
			foreach (int id in mats)
			{
				FloatImage src = LoadForMap(model.Materials[id], mt, res, ch, out int srcBits);
				if (src.SourceBitDepth > outImg.SourceBitDepth)
				{
					outImg.SourceBitDepth = src.SourceBitDepth;
				}
				for (int i = 0; i < owner.Length; i++)
				{
					if (owner[i] != id)
					{
						continue;
					}
					for (int c = 0; c < ch; c++)
					{
						outImg.Data[i * ch + c] = src.Data[i * ch + c];
					}
				}
			}

			// Fill any texel owned by no material with the neutral, then bleed owned colours outward so
			// bilinear filtering and mipmaps stay clean at the island edges.
			bool[] filled = new bool[res * res];
			for (int i = 0; i < owner.Length; i++)
			{
				filled[i] = owner[i] >= 0;
				if (!filled[i])
				{
					for (int c = 0; c < ch; c++)
					{
						outImg.Data[i * ch + c] = neutral[c];
					}
				}
			}
			Bleed(outImg, filled, opt.Bleed);

			result.Maps[mt] = outImg;
			progress?.Report(++step * 100 / Math.Max(1, outputs.Count));
		}
		return result;
	}

	// Loads a material's source for one map type, resized to res and adapted to the right channel count.
	// Returns a neutral fill where the material has no such map.
	private static FloatImage LoadForMap(ModelMesh.Material mat, Settings.MapKind mt, int res, int ch, out int bits)
	{
		bits = 8;
		if (!mat.Maps.TryGetValue(mt, out string path) || !File.Exists(path))
		{
			FloatImage flat = new FloatImage(res, res, ch);
			float[] n = Neutral(mt);
			for (int i = 0; i < res * res; i++)
			{
				for (int c = 0; c < ch; c++)
				{
					flat.Data[i * ch + c] = n[c];
				}
			}
			return flat;
		}
		FloatImage img = FloatImage.Load(path);
		bits = img.SourceBitDepth;
		img = Adapt(img, ch);
		if (img.Width != res || img.Height != res)
		{
			img = img.Resize(res, res);
		}
		return img;
	}

	// Adapts an image to a target channel count (RGBA albedo, RGB normal, or single-channel gray).
	private static FloatImage Adapt(FloatImage img, int ch)
	{
		if (img.Channels == ch)
		{
			return img;
		}
		FloatImage dst = new FloatImage(img.Width, img.Height, ch) { SourceBitDepth = img.SourceBitDepth };
		int n = img.Width * img.Height;
		for (int i = 0; i < n; i++)
		{
			float r = img.Data[i * img.Channels];
			float g = img.Channels > 1 ? img.Data[i * img.Channels + 1] : r;
			float b = img.Channels > 2 ? img.Data[i * img.Channels + 2] : r;
			float a = img.Channels > 3 ? img.Data[i * img.Channels + 3] : 1f;
			if (ch == 1)
			{
				dst.Data[i] = img.Channels == 1 ? r : 0.2126f * r + 0.7152f * g + 0.0722f * b;
			}
			else if (ch == 3)
			{
				dst.Data[i * 3] = r; dst.Data[i * 3 + 1] = g; dst.Data[i * 3 + 2] = b;
			}
			else
			{
				dst.Data[i * 4] = r; dst.Data[i * 4 + 1] = g; dst.Data[i * 4 + 2] = b; dst.Data[i * 4 + 3] = a;
			}
		}
		return dst;
	}

	// Dilates filled texels into empty ones, `passes` pixels outward (4-neighbour).
	private static void Bleed(FloatImage img, bool[] filled, int passes)
	{
		int w = img.Width, h = img.Height, ch = img.Channels;
		for (int pass = 0; pass < passes; pass++)
		{
			List<int> grown = null;
			for (int y = 0; y < h; y++)
			{
				for (int x = 0; x < w; x++)
				{
					int i = y * w + x;
					if (filled[i])
					{
						continue;
					}
					int src = -1;
					if (x > 0 && filled[i - 1]) src = i - 1;
					else if (x + 1 < w && filled[i + 1]) src = i + 1;
					else if (y > 0 && filled[i - w]) src = i - w;
					else if (y + 1 < h && filled[i + w]) src = i + w;
					if (src >= 0)
					{
						for (int c = 0; c < ch; c++)
						{
							img.Data[i * ch + c] = img.Data[src * ch + c];
						}
						(grown ??= new List<int>()).Add(i);
					}
				}
			}
			if (grown == null)
			{
				break;
			}
			foreach (int i in grown)
			{
				filled[i] = true;
			}
		}
	}

	private static bool TryProbeSize(string path, out int w, out int h)
	{
		w = h = 0;
		try
		{
			if (string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase))
			{
				using FileStream fs = File.OpenRead(path);
				byte[] b = new byte[24];
				if (fs.Read(b, 0, 24) == 24)
				{
					w = (b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19];
					h = (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23];
					return w > 0 && h > 0;
				}
			}
			using System.Drawing.Image img = System.Drawing.Image.FromFile(path);
			w = img.Width; h = img.Height;
			return true;
		}
		catch
		{
			return false;
		}
	}
}
