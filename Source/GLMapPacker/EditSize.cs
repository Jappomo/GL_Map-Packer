using System;
using System.Threading.Tasks;

namespace GLMapPacker;

// Utility > Edit size: tiling, resizing with a choice of filter, and filling the alpha channel.
public static class EditSize
{
	public enum Filter
	{
		// Tent filter, widened when shrinking (the app's usual resampler).
		Smooth,
		// Lanczos (3 lobes): keeps edges crisp when enlarging.
		Sharp,
		// Nearest pixel: for pixel art and ID maps.
		Nearest
	}

	// Largest side the size tools produce.
	public const int MaxSide = 8192;

	// Repeats the image across x down; keepSize scales the result back to the original size (a preview of
	// the tiling). offsetHalf then shifts it by half its size, so the texture's edges meet in the middle.
	public static FloatImage Tile(FloatImage src, int across, int down, bool keepSize, bool offsetHalf)
	{
		across = Math.Max(1, across);
		down = Math.Max(1, down);
		int w = src.Width;
		int h = src.Height;
		int c = src.Channels;
		if (!keepSize && Math.Max(w * across, h * down) > MaxSide)
		{
			throw new InvalidOperationException("The tiled image would be larger than " + MaxSide + " px. Use fewer tiles or Keep original size.");
		}
		FloatImage tiled = new FloatImage(w * across, h * down, c);
		int tw = tiled.Width;
		Parallel.For(0, tiled.Height, y =>
		{
			int sy = y % h;
			for (int t = 0; t < across; t++)
			{
				Array.Copy(src.Data, sy * w * c, tiled.Data, (y * tw + t * w) * c, w * c);
			}
		});
		FloatImage result = keepSize && (across > 1 || down > 1) ? tiled.Resize(w, h) : tiled;
		if (offsetHalf)
		{
			result = Offset(result, result.Width / 2, result.Height / 2);
		}
		result.SourceBitDepth = src.SourceBitDepth;
		return result;
	}

	// Wraps the image around by (dx, dy) pixels.
	public static FloatImage Offset(FloatImage src, int dx, int dy)
	{
		int w = src.Width;
		int h = src.Height;
		int c = src.Channels;
		FloatImage dst = new FloatImage(w, h, c);
		Parallel.For(0, h, y =>
		{
			int ty = (y + dy) % h;
			for (int x = 0; x < w; x++)
			{
				int tx = (x + dx) % w;
				Array.Copy(src.Data, (y * w + x) * c, dst.Data, (ty * w + tx) * c, c);
			}
		});
		dst.SourceBitDepth = src.SourceBitDepth;
		return dst;
	}

	public static FloatImage Resize(FloatImage src, int width, int height, Filter filter)
	{
		if (width < 1 || height < 1 || Math.Max(width, height) > MaxSide)
		{
			throw new ArgumentOutOfRangeException(nameof(width), "Sizes go from 1 to " + MaxSide + " px.");
		}
		FloatImage dst = filter switch
		{
			Filter.Sharp => Lanczos(src, width, height),
			Filter.Nearest => Nearest(src, width, height),
			_ => src.Resize(width, height),
		};
		dst.SourceBitDepth = src.SourceBitDepth;
		return dst;
	}

	private static FloatImage Nearest(FloatImage src, int width, int height)
	{
		int c = src.Channels;
		FloatImage dst = new FloatImage(width, height, c);
		Parallel.For(0, height, y =>
		{
			int sy = Math.Min(src.Height - 1, (int)((y + 0.5) * src.Height / height));
			for (int x = 0; x < width; x++)
			{
				int sx = Math.Min(src.Width - 1, (int)((x + 0.5) * src.Width / width));
				Array.Copy(src.Data, (sy * src.Width + sx) * c, dst.Data, (y * width + x) * c, c);
			}
		});
		return dst;
	}

	private static FloatImage Lanczos(FloatImage src, int width, int height)
	{
		int c = src.Channels;
		FloatImage tmp = new FloatImage(width, src.Height, c);
		LanczosAxis(src.Data, src.Width, src.Height, c, width, horizontal: true, tmp.Data);
		FloatImage dst = new FloatImage(width, height, c);
		LanczosAxis(tmp.Data, width, src.Height, c, height, horizontal: false, dst.Data);
		// Lanczos rings slightly past the input range; keep values valid.
		for (int i = 0; i < dst.Data.Length; i++)
		{
			float v = dst.Data[i];
			dst.Data[i] = v < 0f ? 0f : (v > 1f ? 1f : v);
		}
		return dst;
	}

	private static void LanczosAxis(float[] src, int srcW, int srcH, int c, int newLen, bool horizontal, float[] dst)
	{
		const int lobes = 3;
		int oldLen = horizontal ? srcW : srcH;
		double scale = (double)oldLen / newLen;
		// Widen the kernel when shrinking so it averages instead of aliasing.
		double support = Math.Max(1.0, scale);
		double radius = lobes * support;
		int[] start = new int[newLen];
		float[][] weights = new float[newLen][];
		for (int i = 0; i < newLen; i++)
		{
			double center = (i + 0.5) * scale - 0.5;
			int lo = (int)Math.Floor(center - radius) + 1;
			int hi = (int)Math.Ceiling(center + radius) - 1;
			float[] w = new float[Math.Max(1, hi - lo + 1)];
			double sum = 0.0;
			for (int j = lo; j <= hi; j++)
			{
				double wt = Sinc((j - center) / support) * Sinc((j - center) / support / lobes);
				w[j - lo] = (float)wt;
				sum += wt;
			}
			for (int j = 0; j < w.Length; j++)
			{
				w[j] = sum != 0.0 ? (float)(w[j] / sum) : 0f;
			}
			start[i] = lo;
			weights[i] = w;
		}
		int lines = horizontal ? srcH : srcW;
		int outW = horizontal ? newLen : srcW;
		Parallel.For(0, lines, line =>
		{
			float[] acc = new float[c];
			for (int i = 0; i < newLen; i++)
			{
				Array.Clear(acc, 0, c);
				float[] w = weights[i];
				for (int k = 0; k < w.Length; k++)
				{
					int j = Math.Min(oldLen - 1, Math.Max(0, start[i] + k));
					int s = horizontal ? (line * srcW + j) * c : (j * srcW + line) * c;
					for (int ch = 0; ch < c; ch++)
					{
						acc[ch] += src[s + ch] * w[k];
					}
				}
				int d = horizontal ? (line * outW + i) * c : (i * outW + line) * c;
				Array.Copy(acc, 0, dst, d, c);
			}
		});
	}

	private static double Sinc(double x)
	{
		if (Math.Abs(x) < 1e-8)
		{
			return 1.0;
		}
		double px = Math.PI * x;
		return Math.Sin(px) / px;
	}

	// Sets every pixel's alpha to value (0 = transparent, 1 = opaque), adding an alpha channel if needed.
	public static FloatImage FillAlpha(FloatImage src, float value)
	{
		int w = src.Width;
		int h = src.Height;
		int c = src.Channels;
		FloatImage dst = new FloatImage(w, h, 4);
		for (int i = 0; i < w * h; i++)
		{
			int s = i * c;
			int d = i * 4;
			dst.Data[d] = src.Data[s];
			dst.Data[d + 1] = c >= 3 ? src.Data[s + 1] : src.Data[s];
			dst.Data[d + 2] = c >= 3 ? src.Data[s + 2] : src.Data[s];
			dst.Data[d + 3] = value;
		}
		dst.SourceBitDepth = src.SourceBitDepth;
		return dst;
	}
}
