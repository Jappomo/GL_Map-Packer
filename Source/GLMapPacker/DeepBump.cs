using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace GLMapPacker;

// Client for the DeepBump plug-in (DeepBump\GLMapPacker.DeepBump.exe next to the app). The plug-in is a
// separate GPL-3.0 program: none of its code is part of GL Map Packer. The app runs it as a command-line
// process and exchanges images with it as temporary .glf files (see Plugins/DeepBump/README.md).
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

	// Largest input side the 4x upscaler accepts (output up to 8192 px).
	public const int MaxUpscaleInput = 2048;

	public const string PluginUrl = "https://github.com/HugoTini/DeepBump";

	// Where the plug-in keeps its models.
	public static string Folder => Path.Combine(Settings.FolderPath, "DeepBump");

	public static string PluginPath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DeepBump", "GLMapPacker.DeepBump.exe");

	public static bool PluginAvailable => File.Exists(PluginPath);

	public static string FileName(Model m) => m == Model.Normals ? "deepbump256.onnx" : "upscale256.onnx";

	public static bool IsInstalled(Model m) => File.Exists(Path.Combine(Folder, FileName(m)));

	public static string SizeText(Model m) => m == Model.Normals ? "27 MB" : "17 MB";

	private static string Key(Model m) => m == Model.Normals ? "normals" : "upscale";

	// Asks the plug-in to download a model (progress 0..100).
	public static void Download(Model m, IProgress<int> progress, CancellationToken cancel)
	{
		Directory.CreateDirectory(Folder);
		Run("download " + Key(m) + " --models " + Quote(Folder), progress, 0, 100, cancel);
	}

	// Tangent-space normals (OpenGL, Y+) predicted from a color image; RGB, 0..1.
	public static FloatImage ColorToNormals(FloatImage src, Overlap overlap, IProgress<int> progress, int from = 0, int to = 100)
	{
		string ov = overlap == Overlap.Small ? "small" : (overlap == Overlap.Large ? "large" : "medium");
		return Process(src, "normals", "--overlap " + ov, progress, from, to);
	}

	// Upscales 4x (or 2x). The plug-in upscales RGB; any alpha is resized here.
	public static FloatImage Upscale(FloatImage src, int factor, IProgress<int> progress, int from = 0, int to = 100)
	{
		if (Math.Max(src.Width, src.Height) > MaxUpscaleInput)
		{
			throw new InvalidOperationException("AI upscaling takes images up to " + MaxUpscaleInput + " px.");
		}
		FloatImage rgb = Process(src, "upscale", "--factor " + (factor >= 4 ? 4 : 2), progress, from, to);
		if (src.Channels < 4)
		{
			return rgb;
		}
		FloatImage alpha = new FloatImage(src.Width, src.Height, 1);
		for (int i = 0; i < src.Width * src.Height; i++)
		{
			alpha.Data[i] = src.Data[i * 4 + 3];
		}
		FloatImage a = alpha.Resize(rgb.Width, rgb.Height);
		FloatImage dst = new FloatImage(rgb.Width, rgb.Height, 4);
		for (int i = 0; i < rgb.Width * rgb.Height; i++)
		{
			dst.Data[i * 4] = rgb.Data[i * 3];
			dst.Data[i * 4 + 1] = rgb.Data[i * 3 + 1];
			dst.Data[i * 4 + 2] = rgb.Data[i * 3 + 2];
			dst.Data[i * 4 + 3] = a.Data[i];
		}
		return dst;
	}

	private static FloatImage Process(FloatImage src, string command, string options, IProgress<int> progress, int from, int to)
	{
		string dir = Path.Combine(Path.GetTempPath(), "GLMapPacker", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(dir);
		string input = Path.Combine(dir, "in.glf");
		string output = Path.Combine(dir, "out.glf");
		try
		{
			WriteGlf(src, input);
			Run(command + " --models " + Quote(Folder) + " --in " + Quote(input) + " --out " + Quote(output) + " " + options, progress, from, to, CancellationToken.None);
			return ReadGlf(output);
		}
		finally
		{
			try
			{
				Directory.Delete(dir, recursive: true);
			}
			catch
			{
			}
		}
	}

	// Runs the plug-in, maps its "progress N" lines onto from..to and throws with its error message.
	private static void Run(string arguments, IProgress<int> progress, int from, int to, CancellationToken cancel)
	{
		if (!PluginAvailable)
		{
			throw new FileNotFoundException("The DeepBump plug-in isn't installed. It goes in the DeepBump folder next to GLMapPacker.exe.");
		}
		bool windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
		ProcessStartInfo psi = new ProcessStartInfo
		{
			FileName = windows ? PluginPath : "mono",
			Arguments = windows ? arguments : Quote(PluginPath) + " " + arguments,
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			StandardOutputEncoding = Encoding.UTF8,
			WorkingDirectory = Path.GetDirectoryName(PluginPath)
		};
		StringBuilder errors = new StringBuilder();
		using Process p = new Process { StartInfo = psi };
		p.ErrorDataReceived += (s, e) =>
		{
			if (e.Data != null)
			{
				lock (errors)
				{
					errors.AppendLine(e.Data);
				}
			}
		};
		p.Start();
		p.BeginErrorReadLine();
		using (cancel.Register(() =>
		{
			try
			{
				p.Kill();
			}
			catch
			{
			}
		}))
		{
			string line;
			while ((line = p.StandardOutput.ReadLine()) != null)
			{
				if (line.StartsWith("progress ", StringComparison.Ordinal) && int.TryParse(line.Substring(9), out int v))
				{
					progress?.Report(from + (to - from) * Math.Max(0, Math.Min(100, v)) / 100);
				}
			}
			p.WaitForExit();
		}
		cancel.ThrowIfCancellationRequested();
		if (p.ExitCode != 0)
		{
			string msg;
			lock (errors)
			{
				msg = errors.ToString().Trim();
			}
			throw new InvalidOperationException(msg.Length > 0 ? msg : "The DeepBump plug-in failed (exit code " + p.ExitCode + ").");
		}
		progress?.Report(to);
	}

	private static string Quote(string s) => "\"" + s.TrimEnd('\\') + "\"";

	// .glf: "GLF1", width, height, channels (int32 LE), then float32 values, channels interleaved.
	private static void WriteGlf(FloatImage img, string path)
	{
		using FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
		using BinaryWriter w = new BinaryWriter(fs);
		w.Write(Encoding.ASCII.GetBytes("GLF1"));
		w.Write(img.Width);
		w.Write(img.Height);
		w.Write(img.Channels);
		w.Flush();
		byte[] buf = new byte[1 << 22];
		long total = img.Data.LongLength * 4;
		for (long done = 0; done < total;)
		{
			int n = (int)Math.Min(buf.Length, total - done);
			Buffer.BlockCopy(img.Data, (int)done, buf, 0, n);
			fs.Write(buf, 0, n);
			done += n;
		}
	}

	private static FloatImage ReadGlf(string path)
	{
		using FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
		using BinaryReader r = new BinaryReader(fs);
		if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "GLF1")
		{
			throw new InvalidDataException("The DeepBump plug-in returned an unreadable image.");
		}
		FloatImage img = new FloatImage(r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
		byte[] buf = new byte[1 << 22];
		long total = img.Data.LongLength * 4;
		for (long done = 0; done < total;)
		{
			int n = (int)Math.Min(buf.Length, total - done);
			int got = 0;
			while (got < n)
			{
				int k = fs.Read(buf, got, n - got);
				if (k <= 0)
				{
					throw new EndOfStreamException("The DeepBump plug-in returned a truncated image.");
				}
				got += k;
			}
			Buffer.BlockCopy(buf, 0, img.Data, (int)done, n);
			done += n;
		}
		return img;
	}
}
