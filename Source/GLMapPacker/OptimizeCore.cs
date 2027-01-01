using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;

namespace GLMapPacker;

// Shrinks the textures inside a glTF / GLB. The file is edited, not rebuilt: geometry, rigs, animations, names
// and extensions are carried over byte for byte, and only the images that change are replaced.
public static class OptimizeCore
{
	public enum Role
	{
		Color,
		Normal,
		// Roughness, metallic, occlusion and other maps whose channels are values.
		Data
	}

	public sealed class Options
	{
		// Longest side; 0 keeps the size. Textures are never made larger.
		public int MaxSize = 2048;
		// JPEG, except where a texture needs its alpha. False keeps each texture's format.
		public bool Jpeg = true;
		public int Quality = 85;
		public int DataQuality = 88;

		internal string KeyFor(Texture t) => MaxSize + "|" + (Jpeg || t.Mime == JpegMime ? (Jpeg ? "j" : "k") + (t.Role == Role.Color ? Quality : DataQuality) : "k");
	}

	public sealed class Texture
	{
		public int Index;
		public string Name;
		public string Mime;
		public Role Role;
		public byte[] Data;
		public int Width;
		public int Height;
		// Set when the texture can't be changed.
		public string Kept;
		public bool Use = true;

		// The smaller version; null until it is worked out, or when there is nothing to gain.
		public byte[] NewData;
		public string NewMime;
		public int NewWidth;
		public int NewHeight;
		public string Note = "";
		internal string Key;

		public bool Done => Kept != null || Key != null;
		public bool Changes => Use && NewData != null;
		public int Bytes => Changes ? NewData.Length : Data.Length;
		public long VideoMemory => Changes ? Video(NewWidth, NewHeight) : Video(Width, Height);
		public long OldVideoMemory => Video(Width, Height);

		// Uncompressed RGBA with mipmaps: what a viewer needs once the texture is unpacked.
		private static long Video(int w, int h) => (long)w * h * 4 * 4 / 3;
	}

	private const string JpegMime = "image/jpeg";

	private const string PngMime = "image/png";

	public sealed class Model
	{
		public string Path;
		public long FileSize;
		public readonly List<Texture> Textures = new List<Texture>();
		internal Dictionary<string, object> Root;
		// Every buffer joined into one, 4-byte aligned.
		internal byte[] Blob;

		public long TextureBytes => Textures.Sum(t => (long)t.Data.Length);
	}

	// ---- reading ------------------------------------------------------------------

	public static Model Load(string path)
	{
		string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
		if (ext != ".glb" && ext != ".gltf")
		{
			throw new InvalidDataException("Optimize works on GLB and glTF files. An OBJ has no textures inside; use Batch to resize or convert those.");
		}
		byte[] bin = null;
		string json;
		if (ext == ".glb") ModelLoaders.ReadGlb(path, out json, out bin);
		else json = File.ReadAllText(path);
		Dictionary<string, object> root = Json.Obj(Json.Parse(json)) ?? throw new InvalidDataException("The file isn't a glTF model.");
		string dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path));
		Model m = new Model { Path = path, FileSize = new FileInfo(path).Length, Root = root };

		List<object> images = List(root, "images");
		byte[][] external = images.Select(i => Json.Str(i, "uri") is string uri ? ReadUri(uri, dir) : null).ToArray();
		if (ext == ".gltf") m.FileSize += List(root, "buffers").Concat(images).Select(o => Json.Str(o, "uri")).Where(u => u != null && !u.StartsWith("data:")).Distinct().Sum(u => new FileInfo(Local(u, dir)).Length);
		JoinBuffers(m, bin, dir);

		string[] uses = new string[images.Count];
		Role?[] roles = Roles(root, uses);
		List<object> views = List(root, "bufferViews");
		for (int i = 0; i < images.Count; i++)
		{
			byte[] data = external[i];
			if (data == null)
			{
				int v = Json.Int(images[i], "bufferView", -1);
				if (v < 0 || v >= views.Count) throw new InvalidDataException("Image " + (i + 1) + " in the model has no data.");
				data = new byte[Json.Int(views[v], "byteLength")];
				Array.Copy(m.Blob, Json.Int(views[v], "byteOffset"), data, 0, data.Length);
			}
			Texture t = new Texture { Index = i, Data = data, Role = roles[i] ?? Role.Data, Mime = MimeOf(data) };
			string uri = Json.Str(images[i], "uri");
			t.Name = Json.Str(images[i], "name");
			if (string.IsNullOrEmpty(t.Name)) t.Name = uri != null && !uri.StartsWith("data:") ? System.IO.Path.GetFileName(Uri.UnescapeDataString(uri)) : uses[i] ?? "Texture " + (i + 1);
			if (t.Mime == null)
			{
				t.Kept = "a format this app can't read, kept as it is";
			}
			else
			{
				try
				{
					using MemoryStream ms = new MemoryStream(data);
					using Image probe = Image.FromStream(ms, false, false);
					t.Width = probe.Width;
					t.Height = probe.Height;
				}
				catch (ArgumentException)
				{
					t.Kept = "damaged, kept as it is";
				}
			}
			m.Textures.Add(t);
		}
		return m;
	}

	private static List<object> List(object o, string key) => Json.Arr(Json.Get(o, key)) ?? new List<object>();

	private static string MimeOf(byte[] d)
	{
		if (d.Length > 8 && d[0] == 0x89 && d[1] == 'P' && d[2] == 'N' && d[3] == 'G') return PngMime;
		return d.Length > 3 && d[0] == 0xFF && d[1] == 0xD8 ? JpegMime : null;
	}

	private static string Local(string uri, string dir) => System.IO.Path.Combine(dir, Uri.UnescapeDataString(uri));

	private static byte[] ReadUri(string uri, string dir)
	{
		if (uri.StartsWith("data:")) return Convert.FromBase64String(uri.Substring(uri.IndexOf(',') + 1));
		string file = Local(uri, dir);
		if (!File.Exists(file)) throw new FileNotFoundException("The model needs " + Uri.UnescapeDataString(uri) + ", which isn't next to it.");
		return File.ReadAllBytes(file);
	}

	private static void JoinBuffers(Model m, byte[] bin, string dir)
	{
		List<object> buffers = List(m.Root, "buffers"), kept = new List<object> { null };
		int[] index = new int[buffers.Count], start = new int[buffers.Count];
		MemoryStream all = new MemoryStream();
		for (int i = 0; i < buffers.Count; i++)
		{
			string uri = Json.Str(buffers[i], "uri");
			byte[] data = uri != null ? ReadUri(uri, dir) : i == 0 ? bin : null;
			if (data == null)
			{
				// A placeholder without data (meshopt's fallback buffer) stays a buffer of its own.
				index[i] = kept.Count;
				kept.Add(buffers[i]);
				continue;
			}
			while (all.Length % 4 != 0) all.WriteByte(0);
			start[i] = (int)all.Length;
			all.Write(data, 0, Math.Min(data.Length, Json.Int(buffers[i], "byteLength", data.Length)));
		}
		m.Blob = all.ToArray();
		kept[0] = buffers.Count > 0 && index[0] == 0 ? buffers[0] : new Dictionary<string, object>();
		Json.Obj(kept[0]).Remove("uri");
		m.Root["buffers"] = kept;
		foreach (Dictionary<string, object> r in Ranges(List(m.Root, "bufferViews")))
		{
			int b = Json.Int(r, "buffer");
			r["buffer"] = (double)index[b];
			Move(r, start[b]);
		}
	}

	private static void Move(Dictionary<string, object> range, int by)
	{
		if (by != 0) range["byteOffset"] = (double)(Json.Int(range, "byteOffset") + by);
	}

	// Everything that points into a buffer: the views, and the compressed source some of them carry.
	private static IEnumerable<Dictionary<string, object>> Ranges(List<object> views)
	{
		foreach (object v in views)
		{
			yield return Json.Obj(v);
			foreach (object e in (Json.Obj(Json.Get(v, "extensions")) ?? new Dictionary<string, object>()).Values)
			{
				if (Json.Has(e, "buffer")) yield return Json.Obj(e);
			}
		}
	}

	// What each image is used for, and in uses a name made of its material and slot. One used as a normal map anywhere is treated as one everywhere.
	private static Role?[] Roles(Dictionary<string, object> root, string[] uses)
	{
		int count = uses.Length;
		string material = "";
		Role?[] roles = new Role?[count];
		List<object> textures = List(root, "textures");
		void Visit(object o)
		{
			if (o is List<object> list)
			{
				list.ForEach(Visit);
			}
			else if (o is Dictionary<string, object> d)
			{
				foreach (KeyValuePair<string, object> kv in d)
				{
					if (kv.Key.EndsWith("Texture", StringComparison.Ordinal) && Json.Has(kv.Value, "index"))
					{
						int t = Json.Int(kv.Value, "index", -1);
						if (t >= 0 && t < textures.Count) Mark(textures[t], RoleOf(kv.Key), kv.Key);
					}
					Visit(kv.Value);
				}
			}
		}
		void Mark(object texture, Role role, string slot)
		{
			IEnumerable<object> holders = new[] { texture }.Concat((Json.Obj(Json.Get(texture, "extensions")) ?? new Dictionary<string, object>()).Values);
			foreach (object h in holders)
			{
				int i = Json.Int(h, "source", -1);
				if (i < 0 || i >= count) continue;
				uses[i] ??= (material + " " + char.ToUpperInvariant(slot[0]) + slot.Substring(1, slot.Length - 8)).Trim();
				if (roles[i] == null || role == Role.Normal || (role == Role.Data && roles[i] == Role.Color)) roles[i] = role;
			}
		}
		foreach (object m in List(root, "materials"))
		{
			material = Json.Str(m, "name") ?? "";
			Visit(m);
		}
		return roles;
	}

	private static Role RoleOf(string slot)
	{
		if (slot.IndexOf("normal", StringComparison.OrdinalIgnoreCase) >= 0) return Role.Normal;
		return slot.IndexOf("color", StringComparison.OrdinalIgnoreCase) >= 0 || slot == "emissiveTexture" || slot == "diffuseTexture" || slot == "specularGlossinessTexture" ? Role.Color : Role.Data;
	}

	// ---- optimizing ---------------------------------------------------------------

	// Works out a texture's smaller version. Does nothing when these options were already applied to it.
	public static void Process(Texture t, Options opt)
	{
		string key = opt.KeyFor(t);
		if (t.Kept != null || t.Key == key) return;
		FloatImage img = Decode(t.Data, t.Mime);
		bool deep = img.SourceBitDepth > 8;
		Size size = Math.Max(t.Width, t.Height) > opt.MaxSize && opt.MaxSize > 0 ? FloatImage.FitSize(t.Width, t.Height, opt.MaxSize) : new Size(t.Width, t.Height);
		bool smaller = size.Width != t.Width || size.Height != t.Height;
		if (smaller)
		{
			img = img.Resize(size.Width, size.Height);
			if (t.Role == Role.Normal) Renormalize(img);
		}
		img = CustomMaps.Compact(img);
		bool alpha = img.Channels == 4;
		string mime = alpha ? PngMime : opt.Jpeg ? JpegMime : t.Mime;
		byte[] data;
		if (mime == JpegMime)
		{
			data = JpegWriter.Encode(img, t.Role == Role.Color ? opt.Quality : opt.DataQuality, t.Role != Role.Color);
		}
		else
		{
			using MemoryStream ms = new MemoryStream();
			PngIO.Write(ms, img, false);
			data = ms.ToArray();
		}
		t.Key = key;
		// Compressing a JPEG again at the same size costs quality, so it has to be worth it.
		bool worth = smaller || data.Length < t.Data.Length * (t.Mime == JpegMime ? 0.8 : 1.0);
		t.NewData = worth ? data : null;
		t.NewMime = mime;
		t.NewWidth = size.Width;
		t.NewHeight = size.Height;
		t.Note = alpha && opt.Jpeg ? "PNG for its transparency" : !worth ? "already small" : deep ? "from 16-bit" : "";
	}

	public static FloatImage Decode(byte[] data, string mime)
	{
		FloatImage png = mime == PngMime ? PngIO.Read(data) : null;
		if (png != null) return png;
		using MemoryStream ms = new MemoryStream(data);
		using Bitmap raw = new Bitmap(ms);
		using Bitmap bmp = ImageCore.CloneArgb32(raw);
		FloatImage img = FloatImage.FromBitmap(bmp);
		img.SourceBitDepth = 8;
		return img;
	}

	// Averaging shortens normals; this makes them unit length again.
	private static void Renormalize(FloatImage img)
	{
		for (int i = 0; i + 2 < img.Data.Length; i += img.Channels)
		{
			float x = img.Data[i] * 2 - 1, y = img.Data[i + 1] * 2 - 1, z = img.Data[i + 2] * 2 - 1;
			float len = (float)Math.Sqrt(x * x + y * y + z * z);
			if (len < 0.01f) continue;
			img.Data[i] = (x / len + 1) / 2;
			img.Data[i + 1] = (y / len + 1) / 2;
			img.Data[i + 2] = (z / len + 1) / 2;
		}
	}

	// ---- writing ------------------------------------------------------------------

	public static string DefaultOutput(string path)
	{
		return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)), System.IO.Path.GetFileNameWithoutExtension(path) + "_Optimized.glb");
	}

	// The whole model as a GLB, with the ticked textures replaced. The loaded model isn't changed.
	public static byte[] Build(Model m)
	{
		Dictionary<string, object> root = Json.Obj(Json.Parse(Json.Write(m.Root)));
		List<object> images = List(root, "images"), views = List(root, "bufferViews");
		if (images.Count > 0) root["bufferViews"] = views;

		// Cut the replaced images out. Cuts are multiples of 4 bytes, so what follows stays aligned.
		List<KeyValuePair<int, int>> cuts = new List<KeyValuePair<int, int>>();
		Dictionary<int, Dictionary<string, object>> own = new Dictionary<int, Dictionary<string, object>>();
		List<Dictionary<string, object>> ranges = Ranges(views).ToList();
		foreach (Texture t in m.Textures.Where(t => t.Changes))
		{
			int v = Json.Int(images[t.Index], "bufferView", -1);
			if (v < 0) continue;
			Dictionary<string, object> view = Json.Obj(views[v]);
			int at = Json.Int(view, "byteOffset"), length = Json.Int(view, "byteLength");
			bool shared = images.Where((o, i) => i != t.Index).Any(o => Json.Int(o, "bufferView", -1) == v)
				|| ranges.Any(r => r != view && Json.Int(r, "buffer") == 0 && Json.Int(r, "byteOffset") < at + length && Json.Int(r, "byteOffset") + Json.Int(r, "byteLength") > at);
			if (shared) continue;
			own[t.Index] = view;
			if (length >= 4) cuts.Add(new KeyValuePair<int, int>(at, length / 4 * 4));
		}
		cuts.Sort((a, b) => a.Key.CompareTo(b.Key));
		MemoryStream blob = new MemoryStream();
		int from = 0;
		foreach (KeyValuePair<int, int> c in cuts)
		{
			blob.Write(m.Blob, from, c.Key - from);
			from = c.Key + c.Value;
		}
		blob.Write(m.Blob, from, m.Blob.Length - from);
		foreach (Dictionary<string, object> r in ranges.Where(r => Json.Int(r, "buffer") == 0 && !own.ContainsValue(r)))
		{
			int at = Json.Int(r, "byteOffset");
			Move(r, -cuts.Where(c => c.Key < at).Sum(c => c.Value));
		}

		foreach (Texture t in m.Textures)
		{
			Dictionary<string, object> image = Json.Obj(images[t.Index]);
			bool outside = image.ContainsKey("uri");
			if (!t.Changes && !outside) continue;
			byte[] data = t.Changes ? t.NewData : t.Data;
			while (blob.Length % 4 != 0) blob.WriteByte(0);
			if (!own.TryGetValue(t.Index, out Dictionary<string, object> view))
			{
				view = new Dictionary<string, object>();
				image["bufferView"] = views.Count;
				views.Add(view);
			}
			view["buffer"] = 0;
			view["byteOffset"] = (int)blob.Length;
			view["byteLength"] = data.Length;
			blob.Write(data, 0, data.Length);
			if (outside)
			{
				if (!image.ContainsKey("name")) image["name"] = System.IO.Path.GetFileNameWithoutExtension(t.Name);
				image.Remove("uri");
			}
			string mime = t.Changes ? t.NewMime : t.Mime ?? Json.Str(image, "mimeType") ?? GuessMime(t.Data);
			image["mimeType"] = mime;
		}
		while (blob.Length % 4 != 0) blob.WriteByte(0);
		Json.Obj(List(root, "buffers")[0])["byteLength"] = (int)blob.Length;
		if (blob.Length == 0) root.Remove("buffers");

		byte[] text = Encoding.UTF8.GetBytes(Json.Write(root));
		int textLength = (text.Length + 3) / 4 * 4;
		MemoryStream o = new MemoryStream();
		BinaryWriter w = new BinaryWriter(o);
		w.Write(0x46546C67);
		w.Write(2);
		w.Write(12 + 8 + textLength + (blob.Length > 0 ? 8 + (int)blob.Length : 0));
		w.Write(textLength);
		w.Write(0x4E4F534A);
		w.Write(text);
		for (int i = text.Length; i < textLength; i++) w.Write((byte)' ');
		if (blob.Length > 0)
		{
			w.Write((int)blob.Length);
			w.Write(0x004E4942);
			w.Write(blob.GetBuffer(), 0, (int)blob.Length);
		}
		w.Flush();
		return o.ToArray();
	}

	private static string GuessMime(byte[] d) => d.Length > 12 && d[0] == 'R' && d[8] == 'W' ? "image/webp" : "image/ktx2";

	public static void Save(Model m, string path)
	{
		if (string.Equals(System.IO.Path.GetFullPath(path), System.IO.Path.GetFullPath(m.Path), StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException("That would replace the original model. Pick another name.");
		}
		Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)));
		File.WriteAllBytes(path, Build(m));
	}

	public static string Bytes(long b) => b >= 1048576 ? (b / 1048576.0).ToString("0.0") + " MB" : Math.Max(b > 0 ? 1 : 0, b / 1024) + " KB";

	public static string FormatName(string mime) => mime == JpegMime ? "JPEG" : mime == PngMime ? "PNG" : "";
}
