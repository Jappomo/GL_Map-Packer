using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GLMapPacker;

// Minimal JSON reader/writer for the glTF loader (.NET Framework 4.8 has no System.Text.Json).
// Values are: Dictionary<string, object>, List<object>, string, double, bool, or null.
public static class Json
{
	public static object Parse(string s)
	{
		int i = 0;
		object v = ParseValue(s, ref i);
		return v;
	}

	private static void Skip(string s, ref int i)
	{
		while (i < s.Length && char.IsWhiteSpace(s[i]))
		{
			i++;
		}
	}

	private static object ParseValue(string s, ref int i)
	{
		Skip(s, ref i);
		char c = s[i];
		switch (c)
		{
		case '{':
			return ParseObject(s, ref i);
		case '[':
			return ParseArray(s, ref i);
		case '"':
			return ParseString(s, ref i);
		case 't':
			i += 4; return true;
		case 'f':
			i += 5; return false;
		case 'n':
			i += 4; return null;
		default:
			return ParseNumber(s, ref i);
		}
	}

	private static Dictionary<string, object> ParseObject(string s, ref int i)
	{
		Dictionary<string, object> o = new Dictionary<string, object>();
		i++; // {
		Skip(s, ref i);
		if (s[i] == '}') { i++; return o; }
		while (true)
		{
			Skip(s, ref i);
			string key = ParseString(s, ref i);
			Skip(s, ref i);
			i++; // :
			o[key] = ParseValue(s, ref i);
			Skip(s, ref i);
			if (s[i] == ',') { i++; continue; }
			i++; // }
			break;
		}
		return o;
	}

	private static List<object> ParseArray(string s, ref int i)
	{
		List<object> a = new List<object>();
		i++; // [
		Skip(s, ref i);
		if (s[i] == ']') { i++; return a; }
		while (true)
		{
			a.Add(ParseValue(s, ref i));
			Skip(s, ref i);
			if (s[i] == ',') { i++; continue; }
			i++; // ]
			break;
		}
		return a;
	}

	private static string ParseString(string s, ref int i)
	{
		StringBuilder sb = new StringBuilder();
		i++; // opening quote
		while (s[i] != '"')
		{
			char c = s[i++];
			if (c == '\\')
			{
				char e = s[i++];
				switch (e)
				{
				case '"': sb.Append('"'); break;
				case '\\': sb.Append('\\'); break;
				case '/': sb.Append('/'); break;
				case 'b': sb.Append('\b'); break;
				case 'f': sb.Append('\f'); break;
				case 'n': sb.Append('\n'); break;
				case 'r': sb.Append('\r'); break;
				case 't': sb.Append('\t'); break;
				case 'u':
					sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber));
					i += 4;
					break;
				}
			}
			else
			{
				sb.Append(c);
			}
		}
		i++; // closing quote
		return sb.ToString();
	}

	private static object ParseNumber(string s, ref int i)
	{
		int start = i;
		while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0)
		{
			i++;
		}
		return double.Parse(s.Substring(start, i - start), CultureInfo.InvariantCulture);
	}

	// ---- helpers for reading parsed trees ----

	public static Dictionary<string, object> Obj(object o) => o as Dictionary<string, object>;
	public static List<object> Arr(object o) => o as List<object>;

	public static bool Has(object o, string key) => o is Dictionary<string, object> d && d.ContainsKey(key);

	public static object Get(object o, string key)
	{
		return o is Dictionary<string, object> d && d.TryGetValue(key, out object v) ? v : null;
	}

	public static int Int(object o, string key, int fallback = 0)
	{
		object v = Get(o, key);
		return v is double d ? (int)d : fallback;
	}

	public static string Str(object o, string key, string fallback = null)
	{
		return Get(o, key) as string ?? fallback;
	}

	// ---- writer ----

	public static string Write(object v)
	{
		StringBuilder sb = new StringBuilder();
		WriteValue(sb, v);
		return sb.ToString();
	}

	private static void WriteValue(StringBuilder sb, object v)
	{
		switch (v)
		{
		case null:
			sb.Append("null");
			break;
		case bool b:
			sb.Append(b ? "true" : "false");
			break;
		case string s:
			WriteString(sb, s);
			break;
		case int i:
			sb.Append(i.ToString(CultureInfo.InvariantCulture));
			break;
		case long l:
			sb.Append(l.ToString(CultureInfo.InvariantCulture));
			break;
		case float f:
			sb.Append(f.ToString("R", CultureInfo.InvariantCulture));
			break;
		case double d:
			sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
			break;
		case Dictionary<string, object> o:
			sb.Append('{');
			bool first = true;
			foreach (KeyValuePair<string, object> kv in o)
			{
				if (!first) sb.Append(',');
				first = false;
				WriteString(sb, kv.Key);
				sb.Append(':');
				WriteValue(sb, kv.Value);
			}
			sb.Append('}');
			break;
		case System.Collections.IEnumerable e:
			sb.Append('[');
			bool f2 = true;
			foreach (object item in e)
			{
				if (!f2) sb.Append(',');
				f2 = false;
				WriteValue(sb, item);
			}
			sb.Append(']');
			break;
		default:
			sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture));
			break;
		}
	}

	private static void WriteString(StringBuilder sb, string s)
	{
		sb.Append('"');
		foreach (char c in s)
		{
			switch (c)
			{
			case '"': sb.Append("\\\""); break;
			case '\\': sb.Append("\\\\"); break;
			case '\n': sb.Append("\\n"); break;
			case '\r': sb.Append("\\r"); break;
			case '\t': sb.Append("\\t"); break;
			default:
				// ASCII-only output: survives any console code page and is valid JSON for control characters.
				if (c < ' ' || c > '~') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
				else sb.Append(c);
				break;
			}
		}
		sb.Append('"');
	}
}
