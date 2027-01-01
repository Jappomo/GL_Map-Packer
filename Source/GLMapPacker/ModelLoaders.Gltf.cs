using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GLMapPacker;

public static partial class ModelLoaders
{
	// ---- glTF / GLB reading --------------------------------------------------

	public static ModelMesh LoadGltf(string path)
	{
		byte[] bin = null;
		string json;
		if (string.Equals(Path.GetExtension(path), ".glb", StringComparison.OrdinalIgnoreCase))
		{
			ReadGlb(path, out json, out bin);
		}
		else
		{
			json = File.ReadAllText(path);
		}
		Dictionary<string, object> root = Json.Obj(Json.Parse(json));
		string dir = Path.GetDirectoryName(Path.GetFullPath(path));

		// Buffers: either the GLB blob, a data URI, or an external file.
		List<byte[]> buffers = new List<byte[]>();
		foreach (object b in Json.Arr(Json.Get(root, "buffers")) ?? new List<object>())
		{
			string uri = Json.Str(b, "uri");
			if (uri == null)
			{
				buffers.Add(bin);
			}
			else if (uri.StartsWith("data:"))
			{
				buffers.Add(Convert.FromBase64String(uri.Substring(uri.IndexOf(",") + 1)));
			}
			else
			{
				buffers.Add(File.ReadAllBytes(Path.Combine(dir, Uri.UnescapeDataString(uri))));
			}
		}

		List<object> views = Json.Arr(Json.Get(root, "bufferViews")) ?? new List<object>();
		List<object> accessors = Json.Arr(Json.Get(root, "accessors")) ?? new List<object>();

		ModelMesh m = new ModelMesh { Name = Path.GetFileName(path), SourcePath = path, IsGltf = true, Gltf = new GltfData() };

		// Materials (preserve order; a primitive with no material uses an appended "default").
		List<object> mats = Json.Arr(Json.Get(root, "materials")) ?? new List<object>();
		foreach (object mat in mats)
		{
			m.Materials.Add(new ModelMesh.Material { Name = Json.Str(mat, "name") ?? ("material_" + m.Materials.Count) });
		}
		int defaultMat = -1;

		List<float> tu = new List<float>();
		List<float> tv = new List<float>();
		List<int> triUv = new List<int>();
		List<int> triMat = new List<int>();

		foreach (KeyValuePair<object, double[]> instance in MeshInstances(root))
		{
			object meshObj = instance.Key;
			double[] world = instance.Value;
			foreach (object prim in Json.Arr(Json.Get(meshObj, "primitives")) ?? new List<object>())
			{
				object attrs = Json.Get(prim, "attributes");
				int mode = Json.Int(prim, "mode", 4);
				if (Json.Has(Json.Get(prim, "extensions"), "KHR_draco_mesh_compression"))
				{
					throw new InvalidDataException("The model uses Draco compression, which isn't supported. Export it without mesh compression.");
				}
				if (!Json.Has(attrs, "POSITION") || mode < 4)
				{
					continue;
				}
				float[] pos = ReadFloats(buffers, views, accessors, Json.Int(attrs, "POSITION", -1));
				float[] uv = Json.Has(attrs, "TEXCOORD_0") ? ReadFloats(buffers, views, accessors, Json.Int(attrs, "TEXCOORD_0", -1)) : null;
				float[] nrm = Json.Has(attrs, "NORMAL") ? ReadFloats(buffers, views, accessors, Json.Int(attrs, "NORMAL", -1)) : null;
				int[] indices = Json.Has(prim, "indices")
					? ReadIndices(buffers, views, accessors, Json.Int(prim, "indices", -1))
					: Sequential(pos.Length / 3);
				indices = ToTriangleList(indices, mode);
				Transform(world, pos, nrm, indices);

				int matId = Json.Has(prim, "material") ? Json.Int(prim, "material", -1) : -1;
				if (matId < 0)
				{
					if (defaultMat < 0)
					{
						defaultMat = m.Materials.Count;
						m.Materials.Add(new ModelMesh.Material { Name = "default" });
					}
					matId = defaultMat;
				}

				m.Gltf.Prims.Add(new GltfData.Prim { Pos = pos, Uv = uv, Nrm = nrm, Indices = indices, Material = matId });

				// Unified UV triangles for masks.
				if (uv != null)
				{
					int baseUv = tu.Count;
					for (int i = 0; i < uv.Length / 2; i++)
					{
						tu.Add(uv[i * 2]);
						// glTF puts v = 0 at the top of the image; Tv is bottom-up like OBJ.
						tv.Add(1f - uv[i * 2 + 1]);
					}
					for (int i = 0; i + 2 < indices.Length; i += 3)
					{
						triUv.Add(baseUv + indices[i]);
						triUv.Add(baseUv + indices[i + 1]);
						triUv.Add(baseUv + indices[i + 2]);
						triMat.Add(matId);
					}
					m.HasUv = true;
				}
				m.VertexCount += pos.Length / 3;
			}
		}

		m.Tu = tu.ToArray();
		m.Tv = tv.ToArray();
		m.TriUv = triUv.ToArray();
		m.TriMat = triMat.ToArray();
		m.TriCount = triMat.Count;

		if (!m.HasUv)
		{
			throw new InvalidDataException("The model has no UVs (TEXCOORD_0). Export it with texture coordinates.");
		}

		ExtractGltfTextures(m, root, buffers, views, dir);
		// glTF has no place for custom maps, so those come from files next to the model.
		foreach (ModelMesh.Material mat in m.Materials)
		{
			FillFromSiblings(mat, dir, CustomMaps.Active);
		}
		return m;
	}

	// Every mesh placed by the scene's node tree, with its world matrix (column-major). Files without a
	// scene list each mesh once, untransformed.
	private static List<KeyValuePair<object, double[]>> MeshInstances(Dictionary<string, object> root)
	{
		List<object> meshes = Json.Arr(Json.Get(root, "meshes")) ?? new List<object>();
		List<object> nodes = Json.Arr(Json.Get(root, "nodes")) ?? new List<object>();
		List<object> scenes = Json.Arr(Json.Get(root, "scenes")) ?? new List<object>();
		List<KeyValuePair<object, double[]>> found = new List<KeyValuePair<object, double[]>>();
		double[] identity = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };

		void Visit(int index, double[] parent, int depth)
		{
			if (index < 0 || index >= nodes.Count || depth > 256)
			{
				return;
			}
			object node = nodes[index];
			double[] world = Multiply(parent, LocalMatrix(node));
			int mesh = Json.Int(node, "mesh", -1);
			if (mesh >= 0 && mesh < meshes.Count)
			{
				// A skinned mesh is placed by its joints, not by its node.
				found.Add(new KeyValuePair<object, double[]>(meshes[mesh], Json.Has(node, "skin") ? identity : world));
			}
			foreach (object child in Json.Arr(Json.Get(node, "children")) ?? new List<object>())
			{
				Visit(Convert.ToInt32(child), world, depth + 1);
			}
		}

		int scene = Json.Int(root, "scene", 0);
		if (scene >= 0 && scene < scenes.Count)
		{
			foreach (object n in Json.Arr(Json.Get(scenes[scene], "nodes")) ?? new List<object>())
			{
				Visit(Convert.ToInt32(n), identity, 0);
			}
		}
		if (found.Count == 0)
		{
			foreach (object mesh in meshes)
			{
				found.Add(new KeyValuePair<object, double[]>(mesh, identity));
			}
		}
		return found;
	}

	private static double[] Doubles(object node, string key, params double[] fallback)
	{
		List<object> list = Json.Arr(Json.Get(node, key));
		if (list == null || list.Count != fallback.Length)
		{
			return fallback;
		}
		double[] a = new double[list.Count];
		for (int i = 0; i < a.Length; i++)
		{
			a[i] = Convert.ToDouble(list[i]);
		}
		return a;
	}

	// A node's matrix, or its translation * rotation * scale.
	private static double[] LocalMatrix(object node)
	{
		if (Json.Has(node, "matrix"))
		{
			return Doubles(node, "matrix", 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
		}
		double[] t = Doubles(node, "translation", 0, 0, 0);
		double[] r = Doubles(node, "rotation", 0, 0, 0, 1);
		double[] s = Doubles(node, "scale", 1, 1, 1);
		double x = r[0], y = r[1], z = r[2], w = r[3];
		return new[]
		{
			(1 - 2 * (y * y + z * z)) * s[0], 2 * (x * y + z * w) * s[0], 2 * (x * z - y * w) * s[0], 0,
			2 * (x * y - z * w) * s[1], (1 - 2 * (x * x + z * z)) * s[1], 2 * (y * z + x * w) * s[1], 0,
			2 * (x * z + y * w) * s[2], 2 * (y * z - x * w) * s[2], (1 - 2 * (x * x + y * y)) * s[2], 0,
			t[0], t[1], t[2], 1,
		};
	}

	private static double[] Multiply(double[] a, double[] b)
	{
		double[] m = new double[16];
		for (int c = 0; c < 4; c++)
		{
			for (int r = 0; r < 4; r++)
			{
				for (int k = 0; k < 4; k++)
				{
					m[c * 4 + r] += a[k * 4 + r] * b[c * 4 + k];
				}
			}
		}
		return m;
	}

	// Moves a primitive into world space, in place. A mirroring matrix also flips the winding.
	private static void Transform(double[] m, float[] pos, float[] nrm, int[] indices)
	{
		for (int i = 0; i + 2 < pos.Length; i += 3)
		{
			double x = pos[i], y = pos[i + 1], z = pos[i + 2];
			pos[i] = (float)(m[0] * x + m[4] * y + m[8] * z + m[12]);
			pos[i + 1] = (float)(m[1] * x + m[5] * y + m[9] * z + m[13]);
			pos[i + 2] = (float)(m[2] * x + m[6] * y + m[10] * z + m[14]);
		}
		// Cofactors: the inverse transpose times the determinant, so normals survive uneven scaling.
		double c00 = m[5] * m[10] - m[9] * m[6], c01 = m[8] * m[6] - m[4] * m[10], c02 = m[4] * m[9] - m[8] * m[5];
		double c10 = m[9] * m[2] - m[1] * m[10], c11 = m[0] * m[10] - m[8] * m[2], c12 = m[8] * m[1] - m[0] * m[9];
		double c20 = m[1] * m[6] - m[5] * m[2], c21 = m[4] * m[2] - m[0] * m[6], c22 = m[0] * m[5] - m[4] * m[1];
		double det = m[0] * c00 + m[4] * c10 + m[8] * c20;
		double sign = det < 0 ? -1 : 1;
		if (nrm != null)
		{
			for (int i = 0; i + 2 < nrm.Length; i += 3)
			{
				double x = nrm[i], y = nrm[i + 1], z = nrm[i + 2];
				double nx = (c00 * x + c01 * y + c02 * z) * sign;
				double ny = (c10 * x + c11 * y + c12 * z) * sign;
				double nz = (c20 * x + c21 * y + c22 * z) * sign;
				double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
				if (len > 0)
				{
					nrm[i] = (float)(nx / len);
					nrm[i + 1] = (float)(ny / len);
					nrm[i + 2] = (float)(nz / len);
				}
			}
		}
		if (det < 0)
		{
			for (int i = 0; i + 2 < indices.Length; i += 3)
			{
				(indices[i + 1], indices[i + 2]) = (indices[i + 2], indices[i + 1]);
			}
		}
	}

	// Mode 4 is already a triangle list; 5 is a strip and 6 a fan.
	private static int[] ToTriangleList(int[] idx, int mode)
	{
		if (mode == 4)
		{
			return idx;
		}
		List<int> list = new List<int>();
		for (int i = 0; i + 2 < idx.Length; i++)
		{
			if (mode == 6)
			{
				list.Add(idx[0]); list.Add(idx[i + 1]); list.Add(idx[i + 2]);
			}
			else
			{
				bool odd = (i & 1) == 1;
				list.Add(idx[i]); list.Add(idx[odd ? i + 2 : i + 1]); list.Add(idx[odd ? i + 1 : i + 2]);
			}
		}
		return list.ToArray();
	}

	internal static void ReadGlb(string path, out string json, out byte[] bin)
	{
		byte[] data = File.ReadAllBytes(path);
		if (BitConverter.ToUInt32(data, 0) != 0x46546C67u)
		{
			throw new InvalidDataException("Not a GLB file (bad magic).");
		}
		json = null;
		bin = null;
		int p = 12; // magic + version + length
		while (p + 8 <= data.Length)
		{
			int len = BitConverter.ToInt32(data, p);
			uint type = BitConverter.ToUInt32(data, p + 4);
			int start = p + 8;
			if (type == 0x4E4F534Au) // JSON
			{
				json = Encoding.UTF8.GetString(data, start, len);
			}
			else if (type == 0x004E4942u) // BIN
			{
				bin = new byte[len];
				Array.Copy(data, start, bin, 0, len);
			}
			p = start + len;
			while ((p & 3) != 0) p++;
		}
		if (json == null)
		{
			throw new InvalidDataException("GLB has no JSON chunk.");
		}
	}

	private static int ComponentSize(int type) => type switch
	{
		5120 => 1, 5121 => 1, 5122 => 2, 5123 => 2, 5125 => 4, 5126 => 4, _ => 4,
	};

	private static int ComponentCount(string type) => type switch
	{
		"SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, "MAT4" => 16, _ => 1,
	};

	private static float[] ReadFloats(List<byte[]> buffers, List<object> views, List<object> accessors, int accessorIndex)
	{
		object acc = accessors[accessorIndex];
		int viewIndex = Json.Int(acc, "bufferView", -1);
		if (viewIndex < 0 || Json.Has(acc, "sparse"))
		{
			throw new InvalidDataException("The model uses compressed or sparse geometry, which isn't supported. Export it without compression.");
		}
		object view = views[viewIndex];
		bool normalized = Json.Get(acc, "normalized") is true;
		int compType = Json.Int(acc, "componentType", 5126);
		int count = Json.Int(acc, "count");
		int numComp = ComponentCount(Json.Str(acc, "type", "SCALAR"));
		byte[] buf = buffers[Json.Int(view, "buffer")];
		int viewOffset = Json.Int(view, "byteOffset");
		int accOffset = Json.Int(acc, "byteOffset");
		int compSize = ComponentSize(compType);
		int stride = Json.Int(view, "byteStride", numComp * compSize);
		float[] result = new float[count * numComp];
		for (int i = 0; i < count; i++)
		{
			int baseOff = viewOffset + accOffset + i * stride;
			for (int c = 0; c < numComp; c++)
			{
				float v = ReadComponentFloat(buf, baseOff + c * compSize, compType);
				if (normalized)
				{
					v = compType switch
					{
						5120 => Math.Max(v / 127f, -1f),
						5121 => v / 255f,
						5122 => Math.Max(v / 32767f, -1f),
						5123 => v / 65535f,
						_ => v,
					};
				}
				result[i * numComp + c] = v;
			}
		}
		return result;
	}

	private static float ReadComponentFloat(byte[] buf, int off, int compType) => compType switch
	{
		5126 => BitConverter.ToSingle(buf, off),
		5125 => BitConverter.ToUInt32(buf, off),
		5123 => BitConverter.ToUInt16(buf, off),
		5122 => BitConverter.ToInt16(buf, off),
		5121 => buf[off],
		5120 => (sbyte)buf[off],
		_ => 0f,
	};

	private static int[] ReadIndices(List<byte[]> buffers, List<object> views, List<object> accessors, int accessorIndex)
	{
		object acc = accessors[accessorIndex];
		object view = views[Json.Int(acc, "bufferView", -1)];
		int compType = Json.Int(acc, "componentType", 5125);
		int count = Json.Int(acc, "count");
		byte[] buf = buffers[Json.Int(view, "buffer")];
		int off = Json.Int(view, "byteOffset") + Json.Int(acc, "byteOffset");
		int size = ComponentSize(compType);
		int[] result = new int[count];
		for (int i = 0; i < count; i++)
		{
			int at = off + i * size;
			result[i] = size == 1 ? buf[at] : size == 2 ? BitConverter.ToUInt16(buf, at) : (int)BitConverter.ToUInt32(buf, at);
		}
		return result;
	}

	private static int[] Sequential(int n)
	{
		int[] a = new int[n];
		for (int i = 0; i < n; i++)
		{
			a[i] = i;
		}
		return a;
	}

	// Resolves each material's glTF textures to files on disk (extracting embedded images to a temp folder),
	// splitting the packed metallic-roughness image into separate roughness and metallic maps.
	private static void ExtractGltfTextures(ModelMesh m, Dictionary<string, object> root, List<byte[]> buffers, List<object> views, string dir)
	{
		List<object> textures = Json.Arr(Json.Get(root, "textures")) ?? new List<object>();
		List<object> images = Json.Arr(Json.Get(root, "images")) ?? new List<object>();
		List<object> mats = Json.Arr(Json.Get(root, "materials")) ?? new List<object>();
		string temp = Path.Combine(Path.GetTempPath(), "GLMapPacker", "merge", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(temp);

		string ImagePath(int textureIndex)
		{
			if (textureIndex < 0 || textureIndex >= textures.Count)
			{
				return null;
			}
			int imgIndex = Json.Int(textures[textureIndex], "source", -1);
			if (imgIndex < 0 || imgIndex >= images.Count)
			{
				return null;
			}
			object img = images[imgIndex];
			string uri = Json.Str(img, "uri");
			if (uri != null && !uri.StartsWith("data:"))
			{
				string p = Path.Combine(dir, Uri.UnescapeDataString(uri));
				return File.Exists(p) ? p : null;
			}
			byte[] bytes;
			if (uri != null)
			{
				bytes = Convert.FromBase64String(uri.Substring(uri.IndexOf(",") + 1));
			}
			else
			{
				object view = views[Json.Int(img, "bufferView", -1)];
				int off = Json.Int(view, "byteOffset");
				int len = Json.Int(view, "byteLength");
				bytes = new byte[len];
				Array.Copy(buffers[Json.Int(view, "buffer")], off, bytes, 0, len);
			}
			string ext = (Json.Str(img, "mimeType") ?? "image/png").EndsWith("jpeg") ? ".jpg" : ".png";
			string file = Path.Combine(temp, "img" + imgIndex + ext);
			if (!File.Exists(file))
			{
				File.WriteAllBytes(file, bytes);
			}
			return file;
		}

		for (int mi = 0; mi < mats.Count && mi < m.Materials.Count; mi++)
		{
			object mat = mats[mi];
			ModelMesh.Material dst = m.Materials[mi];
			object pbr = Json.Get(mat, "pbrMetallicRoughness");
			string baseTex = ImagePath(Json.Int(Json.Get(pbr, "baseColorTexture"), "index", -1));
			if (baseTex != null) dst.Maps[Settings.MapKind.Albedo] = baseTex;
			if (Json.Has(pbr, "baseColorFactor"))
			{
				// Factors are linear; the base color texture is sRGB.
				double[] f = Doubles(pbr, "baseColorFactor", 1, 1, 1, 1);
				dst.Factors[Settings.MapKind.Albedo] = new[] { ToSrgb(f[0]), ToSrgb(f[1]), ToSrgb(f[2]), (float)f[3] };
			}
			dst.Factors[Settings.MapKind.Roughness] = new[] { (float)(Json.Get(pbr, "roughnessFactor") is double rf ? rf : 1.0) };
			dst.Factors[Settings.MapKind.Metallic] = new[] { (float)(Json.Get(pbr, "metallicFactor") is double mf ? mf : 1.0) };
			string nrmTex = ImagePath(Json.Int(Json.Get(mat, "normalTexture"), "index", -1));
			if (nrmTex != null) dst.Maps[Settings.MapKind.Normal] = nrmTex;
			string aoTex = ImagePath(Json.Int(Json.Get(mat, "occlusionTexture"), "index", -1));
			if (aoTex != null)
			{
				// Occlusion is the red channel; the image is often a packed ORM.
				FloatImage aoImg = FloatImage.Load(aoTex);
				if (aoImg.Channels > 1)
				{
					aoTex = Path.Combine(temp, "mat" + mi + "_ao.png");
					PngIO.Write(aoTex, ExtractChannel(aoImg, 0), aoImg.SourceBitDepth > 8);
				}
				dst.Maps[Settings.MapKind.AO] = aoTex;
			}

			// metallicRoughness: G = roughness, B = metallic. Split into two single-channel maps.
			string mrTex = ImagePath(Json.Int(Json.Get(pbr, "metallicRoughnessTexture"), "index", -1));
			if (mrTex != null)
			{
				FloatImage mr = FloatImage.Load(mrTex);
				string rp = Path.Combine(temp, "mat" + mi + "_rough.png");
				string mp = Path.Combine(temp, "mat" + mi + "_metal.png");
				PngIO.Write(rp, ExtractChannel(mr, 1), mr.SourceBitDepth > 8);
				PngIO.Write(mp, ExtractChannel(mr, 2), mr.SourceBitDepth > 8);
				dst.Maps[Settings.MapKind.Roughness] = rp;
				dst.Maps[Settings.MapKind.Metallic] = mp;
			}
		}
	}

	private static float ToSrgb(double v)
	{
		v = Math.Max(0, Math.Min(1, v));
		return (float)(v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055);
	}

	private static FloatImage ExtractChannel(FloatImage img, int ch)
	{
		FloatImage dst = new FloatImage(img.Width, img.Height, 1) { SourceBitDepth = img.SourceBitDepth };
		int c = Math.Min(ch, img.Channels - 1);
		int n = img.Width * img.Height;
		for (int i = 0; i < n; i++)
		{
			dst.Data[i] = img.Data[i * img.Channels + c];
		}
		return dst;
	}
}

public static partial class ModelLoaders
{
	// ---- GLB writing ----------------------------------------------------------

	// Writes the model back out as a .glb with the merged maps embedded. Geometry is taken from the parsed
	// glTF primitives. Each texture set becomes one material; any material in no set keeps its own maps.
	public static string WriteGlb(ModelMesh model, string dir, string baseName, params MergeCore.Result[] sets)
	{
		Directory.CreateDirectory(dir);
		string path = Path.Combine(dir, baseName + ".glb");

		List<byte> blob = new List<byte>();
		List<object> bufferViews = new List<object>();
		List<object> accessors = new List<object>();
		List<object> primitivesJson = new List<object>();

		int AddView(byte[] bytes, int target)
		{
			while ((blob.Count & 3) != 0) blob.Add(0);
			int off = blob.Count;
			blob.AddRange(bytes);
			Dictionary<string, object> v = new Dictionary<string, object>
			{
				["buffer"] = 0,
				["byteOffset"] = off,
				["byteLength"] = bytes.Length,
			};
			if (target != 0) v["target"] = target;
			bufferViews.Add(v);
			return bufferViews.Count - 1;
		}

		// Output material index per source material: the sets come first.
		Dictionary<int, int> outMaterial = new Dictionary<int, int>();
		List<int> kept = new List<int>();
		for (int i = 0; i < sets.Length; i++)
		{
			foreach (int id in sets[i].Materials)
			{
				outMaterial[id] = i;
			}
		}

		foreach (GltfData.Prim prim in model.Gltf.Prims)
		{
			if (!outMaterial.TryGetValue(prim.Material, out int outMat))
			{
				kept.Add(prim.Material);
				outMat = outMaterial[prim.Material] = sets.Length + kept.Count - 1;
			}
			Dictionary<string, object> attrs = new Dictionary<string, object>();

			int posView = AddView(FloatBytes(prim.Pos), 34962);
			ComputeMinMax(prim.Pos, 3, out float[] pmin, out float[] pmax);
			accessors.Add(new Dictionary<string, object>
			{
				["bufferView"] = posView, ["componentType"] = 5126, ["count"] = prim.Pos.Length / 3,
				["type"] = "VEC3", ["min"] = ToObjList(pmin), ["max"] = ToObjList(pmax),
			});
			attrs["POSITION"] = accessors.Count - 1;

			if (prim.Nrm != null)
			{
				int nView = AddView(FloatBytes(prim.Nrm), 34962);
				accessors.Add(new Dictionary<string, object>
				{
					["bufferView"] = nView, ["componentType"] = 5126, ["count"] = prim.Nrm.Length / 3, ["type"] = "VEC3",
				});
				attrs["NORMAL"] = accessors.Count - 1;
			}
			if (prim.Uv != null)
			{
				int uvView = AddView(FloatBytes(prim.Uv), 34962);
				accessors.Add(new Dictionary<string, object>
				{
					["bufferView"] = uvView, ["componentType"] = 5126, ["count"] = prim.Uv.Length / 2, ["type"] = "VEC2",
				});
				attrs["TEXCOORD_0"] = accessors.Count - 1;
			}

			byte[] idxBytes = new byte[prim.Indices.Length * 4];
			Buffer.BlockCopy(prim.Indices, 0, idxBytes, 0, idxBytes.Length);
			int idxView = AddView(idxBytes, 34963);
			accessors.Add(new Dictionary<string, object>
			{
				["bufferView"] = idxView, ["componentType"] = 5125, ["count"] = prim.Indices.Length, ["type"] = "SCALAR",
			});
			primitivesJson.Add(new Dictionary<string, object>
			{
				["attributes"] = attrs, ["indices"] = accessors.Count - 1, ["material"] = outMat,
			});
		}

		List<object> images = new List<object>();
		List<object> textures = new List<object>();
		List<object> materials = new List<object>();

		int AddImage(byte[] png)
		{
			int view = AddView(png, 0);
			images.Add(new Dictionary<string, object> { ["bufferView"] = view, ["mimeType"] = "image/png" });
			textures.Add(new Dictionary<string, object> { ["source"] = images.Count - 1, ["sampler"] = 0 });
			return textures.Count - 1;
		}

		void AddMaterial(string name, Dictionary<Settings.MapKind, FloatImage> maps)
		{
			FloatImage mr = BuildMetallicRoughness(maps);
			// Without a metallic/roughness map the factors are the material: plain, non-metal.
			Dictionary<string, object> pbr = new Dictionary<string, object>
			{
				["metallicFactor"] = mr != null ? 1.0 : 0.0, ["roughnessFactor"] = mr != null ? 1.0 : 0.5,
			};
			Dictionary<string, object> material = new Dictionary<string, object> { ["name"] = name, ["pbrMetallicRoughness"] = pbr };
			materials.Add(material);
			if (maps.TryGetValue(Settings.MapKind.Albedo, out FloatImage alb))
			{
				pbr["baseColorTexture"] = new Dictionary<string, object> { ["index"] = AddImage(PngBytes(alb)) };
			}
			if (mr != null)
			{
				pbr["metallicRoughnessTexture"] = new Dictionary<string, object> { ["index"] = AddImage(PngBytes(mr)) };
			}
			if (maps.TryGetValue(Settings.MapKind.Normal, out FloatImage nrm))
			{
				material["normalTexture"] = new Dictionary<string, object> { ["index"] = AddImage(PngBytes(nrm)) };
			}
			if (maps.TryGetValue(Settings.MapKind.AO, out FloatImage ao))
			{
				material["occlusionTexture"] = new Dictionary<string, object> { ["index"] = AddImage(PngBytes(ao)) };
			}
		}

		foreach (MergeCore.Result set in sets)
		{
			AddMaterial(set.Name, set.Maps);
		}
		foreach (int id in kept)
		{
			AddMaterial(model.Materials[id].Name, MergeCore.LoadMaps(model.Materials[id]));
		}

		Dictionary<string, object> root = new Dictionary<string, object>
		{
			["asset"] = new Dictionary<string, object> { ["version"] = "2.0", ["generator"] = "GL Map Packer" },
			["scene"] = 0,
			["scenes"] = new List<object> { new Dictionary<string, object> { ["nodes"] = new List<object> { 0 } } },
			["nodes"] = new List<object> { new Dictionary<string, object> { ["mesh"] = 0 } },
			["meshes"] = new List<object> { new Dictionary<string, object> { ["primitives"] = primitivesJson } },
			["materials"] = materials,
			["samplers"] = new List<object> { new Dictionary<string, object>() },
			["accessors"] = accessors,
			["bufferViews"] = bufferViews,
			["buffers"] = new List<object> { new Dictionary<string, object> { ["byteLength"] = blob.Count } },
		};
		if (images.Count > 0)
		{
			root["images"] = images;
			root["textures"] = textures;
		}

		byte[] jsonBytes = Encoding.UTF8.GetBytes(Json.Write(root));
		WriteGlbContainer(path, jsonBytes, blob.ToArray());
		return path;
	}

	private static FloatImage BuildMetallicRoughness(Dictionary<Settings.MapKind, FloatImage> maps)
	{
		bool hasR = maps.TryGetValue(Settings.MapKind.Roughness, out FloatImage rough);
		bool hasM = maps.TryGetValue(Settings.MapKind.Metallic, out FloatImage metal);
		if (!hasR && !hasM)
		{
			return null;
		}
		int w = (hasR ? rough : metal).Width;
		int h = (hasR ? rough : metal).Height;
		if (hasR && hasM && (metal.Width != w || metal.Height != h))
		{
			metal = metal.Resize(w, h);
		}
		FloatImage mr = new FloatImage(w, h, 3) { SourceBitDepth = 8 };
		for (int i = 0; i < w * h; i++)
		{
			mr.Data[i * 3] = 1f;                                    // R unused
			mr.Data[i * 3 + 1] = hasR ? rough.Data[i] : 1f;         // G roughness
			mr.Data[i * 3 + 2] = hasM ? metal.Data[i] : 0f;         // B metallic
		}
		return mr;
	}

	private static byte[] FloatBytes(float[] a)
	{
		byte[] b = new byte[a.Length * 4];
		Buffer.BlockCopy(a, 0, b, 0, b.Length);
		return b;
	}

	private static List<object> ToObjList(float[] a)
	{
		List<object> l = new List<object>();
		foreach (float f in a)
		{
			l.Add((double)f);
		}
		return l;
	}

	private static void ComputeMinMax(float[] data, int comp, out float[] min, out float[] max)
	{
		min = new float[comp];
		max = new float[comp];
		for (int c = 0; c < comp; c++)
		{
			min[c] = float.MaxValue;
			max[c] = float.MinValue;
		}
		for (int i = 0; i < data.Length; i += comp)
		{
			for (int c = 0; c < comp; c++)
			{
				min[c] = Math.Min(min[c], data[i + c]);
				max[c] = Math.Max(max[c], data[i + c]);
			}
		}
	}

	private static byte[] PngBytes(FloatImage img)
	{
		string tmp = Path.Combine(Path.GetTempPath(), "glmp_" + Guid.NewGuid().ToString("N") + ".png");
		try
		{
			PngIO.Write(tmp, img, false);
			return File.ReadAllBytes(tmp);
		}
		finally
		{
			try { File.Delete(tmp); } catch { }
		}
	}

	private static void WriteGlbContainer(string path, byte[] json, byte[] bin)
	{
		int jsonPad = (4 - (json.Length & 3)) & 3;
		int binPad = (4 - (bin.Length & 3)) & 3;
		int total = 12 + 8 + json.Length + jsonPad + 8 + bin.Length + binPad;
		using FileStream fs = File.Create(path);
		using BinaryWriter w = new BinaryWriter(fs);
		w.Write(0x46546C67u);      // "glTF"
		w.Write(2u);               // version
		w.Write(total);            // total length
		w.Write(json.Length + jsonPad);
		w.Write(0x4E4F534Au);      // "JSON"
		w.Write(json);
		for (int i = 0; i < jsonPad; i++) w.Write((byte)0x20);
		w.Write(bin.Length + binPad);
		w.Write(0x004E4942u);      // "BIN\0"
		w.Write(bin);
		for (int i = 0; i < binPad; i++) w.Write((byte)0x00);
	}
}
