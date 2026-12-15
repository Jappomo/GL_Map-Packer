// GL Map Packer DeepBump plug-in. Copyright (C) 2026 Giacomo Liberio. GPL-3.0-or-later, see LICENSE.txt.

using System;
using System.IO;
using System.Text;

namespace GLMapPacker.DeepBumpPlugin;

// Interleaved float image, values 0..1.
public sealed class FloatImage
{
	public readonly int Width;

	public readonly int Height;

	public readonly int Channels;

	public readonly float[] Data;

	public FloatImage(int width, int height, int channels)
	{
		Width = width;
		Height = height;
		Channels = channels;
		Data = new float[(long)width * height * channels];
	}

	// The exchange file the app and the plug-in pass each other (".glf"): the ASCII magic "GLF1",
	// then width, height and channels as little-endian int32, then width*height*channels float32
	// values, row by row, channels interleaved.
	private const string Magic = "GLF1";

	public static FloatImage Read(string path)
	{
		using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
		using BinaryReader r = new BinaryReader(fs);
		if (Encoding.ASCII.GetString(r.ReadBytes(4)) != Magic)
		{
			throw new InvalidDataException(Path.GetFileName(path) + " is not a GLF image.");
		}
		int w = r.ReadInt32();
		int h = r.ReadInt32();
		int c = r.ReadInt32();
		if (w <= 0 || h <= 0 || c < 1 || c > 4)
		{
			throw new InvalidDataException("Bad GLF header.");
		}
		FloatImage img = new FloatImage(w, h, c);
		byte[] buf = new byte[1 << 22];
		long total = img.Data.LongLength * 4;
		long done = 0;
		while (done < total)
		{
			int n = (int)Math.Min(buf.Length, total - done);
			int got = 0;
			while (got < n)
			{
				int k = fs.Read(buf, got, n - got);
				if (k <= 0)
				{
					throw new EndOfStreamException("The GLF image is truncated.");
				}
				got += k;
			}
			Buffer.BlockCopy(buf, 0, img.Data, (int)done, n);
			done += n;
		}
		return img;
	}

	public void Write(string path)
	{
		using FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
		using BinaryWriter wr = new BinaryWriter(fs);
		wr.Write(Encoding.ASCII.GetBytes(Magic));
		wr.Write(Width);
		wr.Write(Height);
		wr.Write(Channels);
		wr.Flush();
		byte[] buf = new byte[1 << 22];
		long total = Data.LongLength * 4;
		long done = 0;
		while (done < total)
		{
			int n = (int)Math.Min(buf.Length, total - done);
			Buffer.BlockCopy(Data, (int)done, buf, 0, n);
			fs.Write(buf, 0, n);
			done += n;
		}
	}
}
