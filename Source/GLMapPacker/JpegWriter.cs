using System;
using System.IO;
using System.Threading.Tasks;

namespace GLMapPacker;

// Baseline JPEG encoder. Windows' own always halves the colour resolution, which mixes the channels of normal
// and packed maps; this one keeps full resolution for those, and fits its Huffman tables to the image.
public static class JpegWriter
{
	private static readonly int[] ZigZag =
	{
		0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5, 12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
		35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51, 58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63
	};

	// The JPEG standard's example tables, in row order.
	private static readonly int[] Luma =
	{
		16, 11, 10, 16, 24, 40, 51, 61, 12, 12, 14, 19, 26, 58, 60, 55, 14, 13, 16, 24, 40, 57, 69, 56, 14, 17, 22, 29, 51, 87, 80, 62,
		18, 22, 37, 56, 68, 109, 103, 77, 24, 35, 55, 64, 81, 104, 113, 92, 49, 64, 78, 87, 103, 121, 120, 101, 72, 92, 95, 98, 112, 100, 103, 99
	};

	private static readonly int[] Chroma =
	{
		17, 18, 24, 47, 99, 99, 99, 99, 18, 21, 26, 66, 99, 99, 99, 99, 24, 26, 56, 99, 99, 99, 99, 99, 47, 66, 99, 99, 99, 99, 99, 99,
		99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99
	};

	private static readonly float[] Dct = BuildDct();

	private static float[] BuildDct()
	{
		float[] m = new float[64];
		for (int u = 0; u < 8; u++)
		{
			for (int x = 0; x < 8; x++)
			{
				m[u * 8 + x] = (float)((u == 0 ? Math.Sqrt(0.125) : 0.5) * Math.Cos((2 * x + 1) * u * Math.PI / 16));
			}
		}
		return m;
	}

	private sealed class Component
	{
		public int Sampling;
		public int Table;
		public int BlocksWide;
		public int BlocksHigh;
		public short[] Coefficients;
	}

	// img: 1, 3 or 4 channels (alpha is dropped). dataMap: the channels are separate values, not one colour.
	public static byte[] Encode(FloatImage img, int quality, bool dataMap)
	{
		if (img.Width > 65535 || img.Height > 65535)
		{
			throw new InvalidDataException("The texture is too large for JPEG.");
		}
		quality = Math.Max(1, Math.Min(100, quality));
		int scale = quality < 50 ? 5000 / quality : 200 - quality * 2;
		int[][] quant = { Scaled(Luma, scale), Scaled(dataMap ? Luma : Chroma, scale) };
		bool gray = img.Channels < 3;
		int max = gray || dataMap ? 1 : 2;
		int mcu = 8 * max;
		int mcusX = (img.Width + mcu - 1) / mcu, mcusY = (img.Height + mcu - 1) / mcu;
		Component[] comps = new Component[gray ? 1 : 3];
		for (int c = 0; c < comps.Length; c++)
		{
			int s = c == 0 ? max : 1;
			comps[c] = new Component { Sampling = s, Table = c == 0 ? 0 : 1, BlocksWide = mcusX * s, BlocksHigh = mcusY * s };
			Transform(img, c, max / s, comps[c], quant[comps[c].Table]);
		}

		// The same walk twice: first to count the symbols, then to write them.
		int tables = gray ? 1 : 2;
		Huffman[] dc = new Huffman[tables], ac = new Huffman[tables];
		for (int i = 0; i < tables; i++)
		{
			dc[i] = new Huffman();
			ac[i] = new Huffman();
		}
		Scan(comps, mcusX, mcusY, dc, ac, null);
		for (int i = 0; i < tables; i++)
		{
			dc[i].Build();
			ac[i].Build();
		}

		MemoryStream o = new MemoryStream();
		Put(o, 0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 'J', 'F', 'I', 'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0);
		for (int t = 0; t < tables; t++)
		{
			Put(o, 0xFF, 0xDB, 0, 67, t);
			for (int i = 0; i < 64; i++) o.WriteByte((byte)quant[t][ZigZag[i]]);
		}
		Put(o, 0xFF, 0xC0, 0, 8 + comps.Length * 3, 8, img.Height >> 8, img.Height, img.Width >> 8, img.Width, comps.Length);
		for (int c = 0; c < comps.Length; c++) Put(o, c + 1, comps[c].Sampling << 4 | comps[c].Sampling, comps[c].Table);
		for (int t = 0; t < tables; t++)
		{
			dc[t].WriteTable(o, t);
			ac[t].WriteTable(o, 0x10 | t);
		}
		Put(o, 0xFF, 0xDA, 0, 6 + comps.Length * 2, comps.Length);
		for (int c = 0; c < comps.Length; c++) Put(o, c + 1, comps[c].Table << 4 | comps[c].Table);
		Put(o, 0, 63, 0);
		BitWriter bits = new BitWriter(o);
		Scan(comps, mcusX, mcusY, dc, ac, bits);
		bits.Flush();
		Put(o, 0xFF, 0xD9);
		return o.ToArray();
	}

	private static void Put(Stream s, params int[] bytes)
	{
		foreach (int b in bytes) s.WriteByte((byte)b);
	}

	private static int[] Scaled(int[] table, int scale)
	{
		int[] q = new int[64];
		for (int i = 0; i < 64; i++) q[i] = Math.Max(1, Math.Min(255, (table[i] * scale + 50) / 100));
		return q;
	}

	// One component's blocks, transformed and quantised. step: source pixels per sample (2 halves the size).
	private static void Transform(FloatImage img, int c, int step, Component comp, int[] quant)
	{
		comp.Coefficients = new short[(long)comp.BlocksWide * comp.BlocksHigh * 64];
		int w = img.Width, h = img.Height, ch = img.Channels;
		float[] src = img.Data;
		float kr = c == 0 ? 0.299f : c == 1 ? -0.168736f : 0.5f;
		float kg = c == 0 ? 0.587f : c == 1 ? -0.331264f : -0.418688f;
		float kb = c == 0 ? 0.114f : c == 1 ? 0.5f : -0.081312f;
		float offset = c == 0 ? -128f : 0f;
		Parallel.For(0, comp.BlocksHigh, by =>
		{
			float[] block = new float[64], tmp = new float[64];
			for (int bx = 0; bx < comp.BlocksWide; bx++)
			{
				for (int y = 0; y < 8; y++)
				{
					for (int x = 0; x < 8; x++)
					{
						float sum = 0f;
						for (int dy = 0; dy < step; dy++)
						{
							int py = Math.Min(h - 1, (by * 8 + y) * step + dy);
							for (int dx = 0; dx < step; dx++)
							{
								int p = (py * w + Math.Min(w - 1, (bx * 8 + x) * step + dx)) * ch;
								sum += ch < 3 ? Level(src[p]) : kr * Level(src[p]) + kg * Level(src[p + 1]) + kb * Level(src[p + 2]);
							}
						}
						block[y * 8 + x] = sum / (step * step) + offset;
					}
				}
				for (int y = 0; y < 8; y++)
				{
					for (int u = 0; u < 8; u++)
					{
						float s = 0f;
						for (int x = 0; x < 8; x++) s += Dct[u * 8 + x] * block[y * 8 + x];
						tmp[y * 8 + u] = s;
					}
				}
				int at = (by * comp.BlocksWide + bx) * 64;
				for (int i = 0; i < 64; i++)
				{
					int n = ZigZag[i], v = n >> 3, u = n & 7;
					float s = 0f;
					for (int y = 0; y < 8; y++) s += Dct[v * 8 + y] * tmp[y * 8 + u];
					comp.Coefficients[at + i] = (short)Math.Round(s / quant[n]);
				}
			}
		});
	}

	private static float Level(float v) => v <= 0f ? 0f : v >= 1f ? 255f : v * 255f;

	private static void Scan(Component[] comps, int mcusX, int mcusY, Huffman[] dc, Huffman[] ac, BitWriter bits)
	{
		int[] last = new int[comps.Length];
		for (int my = 0; my < mcusY; my++)
		{
			for (int mx = 0; mx < mcusX; mx++)
			{
				for (int c = 0; c < comps.Length; c++)
				{
					Component k = comps[c];
					for (int y = 0; y < k.Sampling; y++)
					{
						for (int x = 0; x < k.Sampling; x++)
						{
							int at = ((my * k.Sampling + y) * k.BlocksWide + mx * k.Sampling + x) * 64;
							Block(k.Coefficients, at, ref last[c], dc[k.Table], ac[k.Table], bits);
						}
					}
				}
			}
		}
	}

	private static void Block(short[] q, int at, ref int last, Huffman dc, Huffman ac, BitWriter bits)
	{
		int diff = q[at] - last;
		last = q[at];
		Symbol(dc, 0, diff, bits);
		int run = 0;
		for (int i = 1; i < 64; i++)
		{
			int v = q[at + i];
			if (v == 0)
			{
				run++;
				continue;
			}
			for (; run > 15; run -= 16) Code(ac, 0xF0, bits);
			Symbol(ac, run, v, bits);
			run = 0;
		}
		if (run > 0) Code(ac, 0, bits);
	}

	private static void Symbol(Huffman t, int run, int v, BitWriter bits)
	{
		int size = 0;
		for (int a = Math.Abs(v); a > 0; a >>= 1) size++;
		Code(t, run << 4 | size, bits);
		if (bits != null && size > 0) bits.Write(v < 0 ? v + (1 << size) - 1 : v, size);
	}

	private static void Code(Huffman t, int symbol, BitWriter bits)
	{
		if (bits == null) t.Count[symbol]++;
		else bits.Write(t.Codes[symbol], t.Sizes[symbol]);
	}

	// An optimal table for the counted symbols, limited to 16-bit codes (JPEG standard, annex K.2).
	private sealed class Huffman
	{
		public readonly long[] Count = new long[257];
		public readonly int[] Codes = new int[256];
		public readonly int[] Sizes = new int[256];
		private readonly int[] lengths = new int[17];
		private byte[] symbols;

		public void Build()
		{
			long[] freq = (long[])Count.Clone();
			// A reserved extra symbol keeps the all-ones code unused, as the format requires.
			freq[256] = 1;
			int[] size = new int[257], next = new int[257];
			for (int i = 0; i < 257; i++) next[i] = -1;
			while (true)
			{
				int a = -1, b = -1;
				for (int i = 0; i < 257; i++)
				{
					if (freq[i] == 0) continue;
					if (a < 0 || freq[i] <= freq[a]) { b = a; a = i; }
					else if (b < 0 || freq[i] <= freq[b]) b = i;
				}
				if (b < 0) break;
				freq[a] += freq[b];
				freq[b] = 0;
				for (size[a]++; next[a] >= 0; size[a]++) a = next[a];
				next[a] = b;
				for (size[b]++; next[b] >= 0; size[b]++) b = next[b];
			}
			int[] bits = new int[258];
			for (int i = 0; i < 257; i++) if (size[i] > 0) bits[size[i]]++;
			for (int i = 257; i > 16; i--)
			{
				while (bits[i] > 0)
				{
					int j = i - 2;
					while (bits[j] == 0) j--;
					bits[i] -= 2;
					bits[i - 1]++;
					bits[j + 1] += 2;
					bits[j]--;
				}
			}
			int longest = 16;
			while (longest > 0 && bits[longest] == 0) longest--;
			bits[longest]--;
			Array.Copy(bits, lengths, 17);
			MemoryStream order = new MemoryStream();
			for (int s = 1; s < 258; s++)
			{
				for (int i = 0; i < 256; i++) if (size[i] == s) order.WriteByte((byte)i);
			}
			symbols = order.ToArray();
			int code = 0, k = 0;
			for (int len = 1; len <= 16; len++, code <<= 1)
			{
				for (int i = 0; i < lengths[len]; i++, k++)
				{
					Codes[symbols[k]] = code++;
					Sizes[symbols[k]] = len;
				}
			}
		}

		public void WriteTable(Stream o, int id)
		{
			int length = 19 + symbols.Length;
			Put(o, 0xFF, 0xC4, length >> 8, length, id);
			for (int i = 1; i <= 16; i++) o.WriteByte((byte)lengths[i]);
			o.Write(symbols, 0, symbols.Length);
		}
	}

	private sealed class BitWriter
	{
		private readonly Stream stream;
		private ulong buffer;
		private int held;

		public BitWriter(Stream s)
		{
			stream = s;
		}

		public void Write(int value, int count)
		{
			buffer = buffer << count | (uint)value;
			held += count;
			while (held >= 8)
			{
				held -= 8;
				byte b = (byte)(buffer >> held);
				stream.WriteByte(b);
				if (b == 0xFF) stream.WriteByte(0);
			}
		}

		public void Flush()
		{
			if (held > 0) Write((1 << (8 - held)) - 1, 8 - held);
		}
	}
}
