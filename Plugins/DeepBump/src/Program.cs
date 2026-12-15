// GL Map Packer DeepBump plug-in
// Copyright (C) 2026 Giacomo Liberio
//
// This program is free software: you can redistribute it and/or modify it under the terms of the GNU
// General Public License as published by the Free Software Foundation, either version 3 of the License,
// or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see LICENSE.txt.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace GLMapPacker.DeepBumpPlugin;

// A separate command-line program that GL Map Packer runs for its AI features. It talks to the app only
// through its arguments, the .glf image files it reads and writes, and these lines on standard output:
//   progress <0-100>
//   ok
// Errors go to standard error, with exit code 1 (2 for bad arguments).
//
// Commands:
//   GLMapPacker.DeepBump.exe version
//   GLMapPacker.DeepBump.exe status   --models <dir>
//   GLMapPacker.DeepBump.exe download normals|upscale --models <dir>
//   GLMapPacker.DeepBump.exe normals  --models <dir> --in <a.glf> --out <b.glf> [--overlap small|medium|large]
//   GLMapPacker.DeepBump.exe upscale  --models <dir> --in <a.glf> --out <b.glf> [--factor 2|4]
internal static class Program
{
	public const string Version = "1.0.0";

	private static int Main(string[] args)
	{
		CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
		Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
		if (args.Length == 0)
		{
			return Usage();
		}
		string cmd = args[0].ToLowerInvariant();
		Dictionary<string, string> opt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		List<string> positional = new List<string>();
		for (int i = 1; i < args.Length; i++)
		{
			if (args[i].StartsWith("--", StringComparison.Ordinal) && i + 1 < args.Length)
			{
				opt[args[i].Substring(2)] = args[++i];
			}
			else
			{
				positional.Add(args[i]);
			}
		}
		if (opt.TryGetValue("models", out string models))
		{
			DeepBump.Folder = models;
		}
		IProgress<int> progress = new LineProgress();
		try
		{
			switch (cmd)
			{
			case "version":
				Console.WriteLine("GLMapPacker.DeepBump " + Version);
				return 0;
			case "status":
				Console.WriteLine("runtime " + (OnnxRuntime.IsAvailable ? "ok" : "missing"));
				Console.WriteLine("normals " + (DeepBump.IsInstalled(DeepBump.Model.Normals) ? "installed" : "missing"));
				Console.WriteLine("upscale " + (DeepBump.IsInstalled(DeepBump.Model.Upscale) ? "installed" : "missing"));
				return 0;
			case "download":
				if (positional.Count != 1 || !TryModel(positional[0], out DeepBump.Model m))
				{
					return Usage();
				}
				DeepBump.Download(m, progress, CancellationToken.None);
				break;
			case "normals":
			{
				if (!opt.TryGetValue("in", out string input) || !opt.TryGetValue("out", out string output))
				{
					return Usage();
				}
				DeepBump.Overlap ov = (opt.TryGetValue("overlap", out string o) ? o.ToLowerInvariant() : "medium") switch
				{
					"small" => DeepBump.Overlap.Small,
					"large" => DeepBump.Overlap.Large,
					_ => DeepBump.Overlap.Medium,
				};
				DeepBump.ColorToNormals(FloatImage.Read(input), ov, progress).Write(output);
				break;
			}
			case "upscale":
			{
				if (!opt.TryGetValue("in", out string input) || !opt.TryGetValue("out", out string output))
				{
					return Usage();
				}
				int factor = opt.TryGetValue("factor", out string f) && f == "2" ? 2 : 4;
				DeepBump.Upscale(FloatImage.Read(input), factor, progress).Write(output);
				break;
			}
			default:
				return Usage();
			}
			Console.WriteLine("ok");
			return 0;
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine(ex.Message);
			return 1;
		}
	}

	private static bool TryModel(string s, out DeepBump.Model m)
	{
		m = s.ToLowerInvariant() == "upscale" ? DeepBump.Model.Upscale : DeepBump.Model.Normals;
		return s.Equals("normals", StringComparison.OrdinalIgnoreCase) || s.Equals("upscale", StringComparison.OrdinalIgnoreCase);
	}

	private static int Usage()
	{
		Console.Error.WriteLine("GL Map Packer DeepBump plug-in " + Version + " (GPL-3.0)\n" +
			"Usage:\n" +
			"  GLMapPacker.DeepBump.exe version\n" +
			"  GLMapPacker.DeepBump.exe status   --models <dir>\n" +
			"  GLMapPacker.DeepBump.exe download normals|upscale --models <dir>\n" +
			"  GLMapPacker.DeepBump.exe normals  --models <dir> --in <a.glf> --out <b.glf> [--overlap small|medium|large]\n" +
			"  GLMapPacker.DeepBump.exe upscale  --models <dir> --in <a.glf> --out <b.glf> [--factor 2|4]");
		return 2;
	}

	// Writes "progress N" lines as they change, synchronously (Progress<T> would post them out of order).
	private sealed class LineProgress : IProgress<int>
	{
		private int last = -1;

		public void Report(int value)
		{
			if (value != last)
			{
				last = value;
				Console.Out.WriteLine("progress " + value);
				Console.Out.Flush();
			}
		}
	}
}
