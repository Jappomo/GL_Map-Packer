// GL Map Packer DeepBump plug-in
// Copyright (C) 2026 Giacomo Liberio
//
// This program is free software: you can redistribute it and/or modify it under the terms of the GNU
// General Public License as published by the Free Software Foundation, either version 3 of the License,
// or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.txt.
//
// The tiling, blending and seam handling below port DeepBump by Hugo Tini
// (https://github.com/HugoTini/DeepBump, GPL-3.0).

using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Threading;

namespace GLMapPacker.DeepBumpPlugin;

// DeepBump (Hugo Tini, https://github.com/HugoTini/DeepBump, GPL-3.0): neural networks that predict a
// normal map from a color image and upscale textures 4x. The models aren't bundled: they're downloaded
// once, on request, from the DeepBump repository into the models folder the app passes in, and checked
// against a fixed SHA-256. The tiling and blending below port DeepBump's own inference code.
public static class DeepBump
{
	public enum Model
	{
		Normals,
		Upscale
	}

	public enum Overlap
	{
		Small,
		Medium,
		Large
	}

	private const string Commit = "fad19ba87daed12b1d0410a57e74f3d79e82f78d";

	private const int Tile = 256;

	// Where the models live; set from --models.
	public static string Folder { get; set; } = AppDomain.CurrentDomain.BaseDirectory;

	public static string FileName(Model m) => m == Model.Normals ? "deepbump256.onnx" : "upscale256.onnx";

	public static string PathOf(Model m) => Path.Combine(Folder, FileName(m));

	public static bool IsInstalled(Model m) => File.Exists(PathOf(m));

	public static string SizeText(Model m) => m == Model.Normals ? "27 MB" : "17 MB";

	private static string Sha256(Model m) => m == Model.Normals ? "3a2ababc5fa652b19040a0f3d639b71826368e52ad805cf70ffb0e7c96a54d67" : "cf89d0ac5f7a73c8c172b8d92bd0e1fc3d5385bddef2fab15146f84a61477703";

	private static string Url(Model m) => "https://raw.githubusercontent.com/HugoTini/DeepBump/" + Commit + "/" + FileName(m);

	// Downloads the model into Folder (progress 0..100), verifying its checksum before keeping it.
	public static void Download(Model m, IProgress<int> progress, CancellationToken cancel)
	{
		Directory.CreateDirectory(Folder);
		string target = PathOf(m);
		string part = target + ".part";
		ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
		HttpWebRequest request = (HttpWebRequest)WebRequest.Create(Url(m));
		request.UserAgent = "GLMapPacker";
		try
		{
			using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
			using (Stream body = response.GetResponseStream())
			using (FileStream file = File.Create(part))
			{
				long total = response.ContentLength;
				byte[] buffer = new byte[81920];
				long done = 0;
				int read;
				while ((read = body.Read(buffer, 0, buffer.Length)) > 0)
				{
					cancel.ThrowIfCancellationRequested();
					file.Write(buffer, 0, read);
					done += read;
					if (total > 0)
					{
						progress?.Report((int)(done * 100 / total));
					}
				}
			}
			string hash;
			using (SHA256 sha = SHA256.Create())
			using (FileStream check = File.OpenRead(part))
			{
				hash = BitConverter.ToString(sha.ComputeHash(check)).Replace("-", "").ToLowerInvariant();
			}
			if (hash != Sha256(m))
			{
				throw new InvalidDataException("The downloaded " + FileName(m) + " doesn't match the expected file.");
			}
			if (File.Exists(target))
			{
				File.Delete(target);
			}
			File.Move(part, target);
		}
		finally
		{
			if (File.Exists(part))
			{
				File.Delete(part);
			}
		}
	}

	private static void Require(Model m)
	{
		if (!IsInstalled(m))
		{
			throw new FileNotFoundException("The DeepBump model " + FileName(m) + " isn't installed.");
		}
	}

	private static int Wrap(int i, int n)
	{
		i %= n;
		return i < 0 ? i + n : i;
	}

	// ---------------------------------------------------------------- Color -> Normals

	// Predicts a tangent-space normal map (OpenGL, Y+) from a color image. Returns RGB, unit-length
	// normals encoded as 0..1.
	public static FloatImage ColorToNormals(FloatImage src, Overlap overlap, IProgress<int> progress, int from = 0, int to = 100)
	{
		Require(Model.Normals);
		int w = src.Width;
		int h = src.Height;
		int ov = overlap switch
		{
			Overlap.Small => Tile / 6,
			Overlap.Large => Tile / 2,
			_ => Tile / 4,
		};
		int stride = Tile - ov;
		// Padding, as DeepBump computes it: fit whole strides, then one extra stride on each side so the
		// blending ramps never reach the real image.
		int padH = Mod(h - Tile, stride) == 0 ? 0 : stride - Mod(h - Tile, stride);
		int padW = Mod(w - Tile, stride) == 0 ? 0 : stride - Mod(w - Tile, stride);
		if (Tile > h)
		{
			padH = Tile - h;
		}
		if (Tile > w)
		{
			padW = Tile - w;
		}
		int padLeft = padW / 2 + stride;
		int padRight = padW % 2 == 0 ? padLeft : padLeft + 1;
		int padTop = padH / 2 + stride;
		int padBottom = padH % 2 == 0 ? padTop : padTop + 1;
		int pw = w + padLeft + padRight;
		int ph = h + padTop + padBottom;
		// Gray (mean of RGB), padded by wrapping around.
		int c = src.Channels;
		float[] gray = new float[pw * ph];
		for (int y = 0; y < ph; y++)
		{
			int sy = Wrap(y - padTop, h);
			for (int x = 0; x < pw; x++)
			{
				int s = (sy * w + Wrap(x - padLeft, w)) * c;
				gray[y * pw + x] = c >= 3 ? (src.Data[s] + src.Data[s + 1] + src.Data[s + 2]) / 3f : src.Data[s];
			}
		}
		int rows = (ph - Tile) / stride + 1;
		int cols = (pw - Tile) / stride + 1;
		float[] mask = BlendMask(Tile, stride);
		float[] merged = new float[3 * pw * ph];
		float[] input = new float[Tile * Tile];
		float[] output = new float[3 * Tile * Tile];
		long[] shape = new long[4] { 1, 1, Tile, Tile };
		string model = PathOf(Model.Normals);
		int total = rows * cols;
		for (int ty = 0; ty < rows; ty++)
		{
			for (int tx = 0; tx < cols; tx++)
			{
				int oy = ty * stride;
				int ox = tx * stride;
				for (int y = 0; y < Tile; y++)
				{
					Array.Copy(gray, (oy + y) * pw + ox, input, y * Tile, Tile);
				}
				OnnxRuntime.Run(model, "input", input, shape, "output", output);
				for (int ch = 0; ch < 3; ch++)
				{
					int plane = ch * pw * ph;
					int tplane = ch * Tile * Tile;
					for (int y = 0; y < Tile; y++)
					{
						int row = plane + (oy + y) * pw + ox;
						int trow = tplane + y * Tile;
						for (int x = 0; x < Tile; x++)
						{
							merged[row + x] += output[trow + x] * mask[y * Tile + x];
						}
					}
				}
				int done = ty * cols + tx + 1;
				progress?.Report(from + (to - from) * done / total);
			}
		}
		FloatImage dst = new FloatImage(w, h, 3);
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				int p = (y + padTop) * pw + x + padLeft;
				float nx = merged[p] - 0.5f;
				float ny = merged[pw * ph + p] - 0.5f;
				float nz = merged[2 * pw * ph + p] - 0.5f;
				float len = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
				float inv = len > 1e-8f ? 0.5f / len : 0f;
				int o = (y * w + x) * 3;
				dst.Data[o] = nx * inv + 0.5f;
				dst.Data[o + 1] = ny * inv + 0.5f;
				dst.Data[o + 2] = nz * inv + 0.5f;
			}
		}
		return dst;
	}

	// Python's modulo (never negative).
	private static int Mod(int a, int n)
	{
		int r = a % n;
		return r < 0 ? r + n : r;
	}

	// DeepBump's pyramid-like weights for blending overlapping tiles: 1 in the middle, linear ramps on the
	// sides and shaped corners, so overlapping weights sum to 1.
	private static float[] BlendMask(int tile, int stride)
	{
		int ramp = tile - stride;
		double[,] m = new double[tile, tile];
		for (int y = 0; y < tile; y++)
		{
			for (int x = 0; x < tile; x++)
			{
				m[y, x] = 1.0;
			}
		}
		for (int y = ramp; y < tile - ramp; y++)
		{
			for (int k = 0; k < ramp; k++)
			{
				double v = (double)k / (ramp - 1);
				m[y, k] = v;
				m[y, tile - ramp + k] = 1.0 - v;
			}
		}
		for (int k = 0; k < ramp; k++)
		{
			double v = (double)k / (ramp - 1);
			for (int x = ramp; x < tile - ramp; x++)
			{
				m[k, x] = v;
				m[tile - ramp + k, x] = 1.0 - v;
			}
		}
		double[,] corner = CornerMask(ramp);
		int r = ramp;
		for (int i = 0; i < r; i++)
		{
			for (int j = 0; j < r; j++)
			{
				// Top left is the corner rotated 180 degrees; the others mirror it.
				double tl = corner[r - 1 - i, r - 1 - j];
				m[i, j] = tl;
				m[i, tile - r + j] = corner[r - 1 - i, j];
				m[tile - r + i, tile - r + j] = corner[i, j];
				m[tile - r + i, j] = corner[i, r - 1 - j];
			}
		}
		float[] flat = new float[tile * tile];
		for (int y = 0; y < tile; y++)
		{
			for (int x = 0; x < tile; x++)
			{
				flat[y * tile + x] = (float)m[y, x];
			}
		}
		return flat;
	}

	private static double[,] CornerMask(int n)
	{
		double[,] corner = new double[n, n];
		double[,] scaling = ScalingMask(n);
		for (int h = 0; h < n; h++)
		{
			for (int w = 0; w < n; w++)
			{
				double v = 0.0;
				if (h >= w)
				{
					v = 1.0 - (double)h / (n - 1);
				}
				if (h <= w)
				{
					v = 1.0 - (double)w / (n - 1);
				}
				corner[h, w] = v - 0.25 * scaling[h, w];
			}
		}
		return corner;
	}

	private static double[,] ScalingMask(int n)
	{
		double[,] s = new double[n, n];
		for (int h = 0; h < n; h++)
		{
			for (int w = 0; w < n; w++)
			{
				double sh = (double)h / (n - 1);
				double sw = (double)w / (n - 1);
				double v = 0.0;
				if (h >= w && h <= n - w)
				{
					v = sw;
				}
				if (h <= w && h <= n - w)
				{
					v = sh;
				}
				if (h >= w && h >= n - w)
				{
					v = 1.0 - sh;
				}
				if (h <= w && h >= n - w)
				{
					v = 1.0 - sw;
				}
				s[h, w] = 2.0 * v;
			}
		}
		return s;
	}

	// ---------------------------------------------------------------- Upscale

	// Largest input side the 4x upscaler accepts (output up to 8192 px).
	public const int MaxUpscaleInput = 2048;

	// Upscales RGB 4x (or 2x by averaging the 4x result down). Returns RGB; the app handles any alpha.
	public static FloatImage Upscale(FloatImage src, int factor, IProgress<int> progress, int from = 0, int to = 100)
	{
		Require(Model.Upscale);
		int w = src.Width;
		int h = src.Height;
		if (Math.Max(w * 4, h * 4) > MaxUpscaleInput * 4)
		{
			throw new InvalidOperationException("AI upscaling takes images up to " + MaxUpscaleInput + " px.");
		}
		int padH = Mod(Tile - h % Tile, Tile);
		int padW = Mod(Tile - w % Tile, Tile);
		int padLeft = padW / 2;
		int padTop = padH / 2;
		int pw = w + padW;
		int ph = h + padH;
		int c = src.Channels;
		int rows = ph / Tile;
		int cols = pw / Tile;
		int big = Tile * 4;
		int W = pw * 4;
		int H = ph * 4;
		float[] merged = new float[3 * W * H];
		float[] input = new float[3 * Tile * Tile];
		float[] output = new float[3 * big * big];
		long[] shape = new long[4] { 1, 3, Tile, Tile };
		string model = PathOf(Model.Upscale);
		for (int ty = 0; ty < rows; ty++)
		{
			for (int tx = 0; tx < cols; tx++)
			{
				for (int y = 0; y < Tile; y++)
				{
					int sy = Wrap(ty * Tile + y - padTop, h);
					for (int x = 0; x < Tile; x++)
					{
						int s = (sy * w + Wrap(tx * Tile + x - padLeft, w)) * c;
						for (int ch = 0; ch < 3; ch++)
						{
							input[ch * Tile * Tile + y * Tile + x] = src.Data[s + (c >= 3 ? ch : 0)];
						}
					}
				}
				OnnxRuntime.Run(model, "input", input, shape, "output", output);
				for (int ch = 0; ch < 3; ch++)
				{
					for (int y = 0; y < big; y++)
					{
						Array.Copy(output, ch * big * big + y * big, merged, ch * W * H + (ty * big + y) * W + tx * big, big);
					}
				}
				progress?.Report(from + (to - from) * (ty * cols + tx + 1) / rows / cols * 9 / 10);
			}
		}
		SmoothSeams(merged, W, H, big);
		int ow = w * 4;
		int oh = h * 4;
		int scale = factor >= 4 ? 1 : 2;
		int fw = ow / scale;
		int fh = oh / scale;
		FloatImage dst = new FloatImage(fw, fh, 3);
		int dc = dst.Channels;
		float norm = 1f / (scale * scale);
		for (int y = 0; y < fh; y++)
		{
			for (int x = 0; x < fw; x++)
			{
				for (int ch = 0; ch < 3; ch++)
				{
					float sum = 0f;
					for (int dy = 0; dy < scale; dy++)
					{
						for (int dx = 0; dx < scale; dx++)
						{
							sum += merged[ch * W * H + (padTop * 4 + y * scale + dy) * W + padLeft * 4 + x * scale + dx];
						}
					}
					float v = sum * norm;
					dst.Data[(y * fw + x) * dc + ch] = v < 0f ? 0f : (v > 1f ? 1f : v);
				}
			}
		}
		progress?.Report(to);
		return dst;
	}

	// Tiles are upscaled on their own, so their edges can show. As DeepBump does, average the two pixel
	// columns (then rows) at each tile edge with their neighbours and swap about half of them at random.
	private static void SmoothSeams(float[] img, int W, int H, int big)
	{
		Random rng = new Random(1);
		for (int col = big; col < W; col += big)
		{
			for (int y = 0; y < H; y++)
			{
				bool swap = rng.NextDouble() < 0.5;
				for (int ch = 0; ch < 3; ch++)
				{
					int row = ch * W * H + y * W;
					float a = (img[row + col - 2] + img[row + col - 1] + img[row + col]) / 3f;
					float b = (img[row + col - 1] + img[row + col] + img[row + Math.Min(W - 1, col + 1)]) / 3f;
					img[row + col - 1] = swap ? b : a;
					img[row + col] = swap ? a : b;
				}
			}
		}
		for (int line = big; line < H; line += big)
		{
			for (int x = 0; x < W; x++)
			{
				bool swap = rng.NextDouble() < 0.5;
				for (int ch = 0; ch < 3; ch++)
				{
					int p = ch * W * H + x;
					float a = (img[p + (line - 2) * W] + img[p + (line - 1) * W] + img[p + line * W]) / 3f;
					float b = (img[p + (line - 1) * W] + img[p + line * W] + img[p + Math.Min(H - 1, line + 1) * W]) / 3f;
					img[p + (line - 1) * W] = swap ? b : a;
					img[p + line * W] = swap ? a : b;
				}
			}
		}
	}
}
