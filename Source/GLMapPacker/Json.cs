using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GLMapPacker;

// Minimal JSON reader/writer for the glTF loader (.NET Framework 4.8 has no System.Text.Json).
// Values are: Dictionary<string, object>, List<object>, string, double, bool, or null.
public static class Json
{
	// Throws a FormatException naming the line when the text isn't valid JSON (studio files are typed by hand).
	public static object Parse(string s)
	{
		int i = 0;
		if (s.Length > 0 && s[0] == '\uFEFF')
		{
			i++;
		}
		object v = ParseValue(s, ref i);
		Skip(s, ref i);
		if (i < s.Length)
		{
			throw Bad(s, i, "there is extra text after the end");
		}
		return v;
	}

	private static FormatException Bad(string s, int i, string what)
	{
		int line = 1;
		for (int k = 0; k < Math.Min(i, s.Length); k++)
		{
			if (s[k] == '\n') line++;
		}
		return new FormatException("line " + line + ": " + what + ".");
	}

	private static char At(string s, int i) => i < s.Length ? s[i] : '\0';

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
		switch (At(s, i))
		{
		case '{':
			return ParseObject(s, ref i);
		case '[':
			return ParseArray(s, ref i);
		case '"':
			return ParseString(s, ref i);
		case 't':
			Word(s, ref i, "true"); return true;
		case 'f':
			Word(s, ref i, "false"); return false;
		case 'n':
			Word(s, ref i, "null"); return null;
		default:
			if ("-0123456789".IndexOf(At(s, i)) < 0)
			{
				throw Bad(s, i, "a value is missing or isn't in quotes");
			}
			return ParseNumber(s, ref i);
		}
	}

	private static void Word(string s, ref int i, string word)
	{
		if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0)
		{
			throw Bad(s, i, "a value isn't in quotes");
		}
		i += word.Length;
	}

	private static Dictionary<string, object> ParseObject(string s, ref int i)
	{
		Dictionary<string, object> o = new Dictionary<string, object>();
		i++; // {
		Skip(s, ref i);
		if (At(s, i) == '}') { i++; return o; }
		while (true)
		{
			Skip(s, ref i);
			if (At(s, i) != '"')
			{
				throw Bad(s, i, At(s, i) == '}' ? "there is a comma after the last entry" : "a name in quotes is expected");
			}
			string key = ParseString(s, ref i);
			Skip(s, ref i);
			if (At(s, i) != ':')
			{
				throw Bad(s, i, "a : is missing after \"" + key + "\"");
			}
			i++;
			o[key] = ParseValue(s, ref i);
			Skip(s, ref i);
			if (At(s, i) == ',') { i++; continue; }
			if (At(s, i) != '}')
			{
				throw Bad(s, i, "a comma or } is missing after \"" + key + "\"");
			}
			i++;
			return o;
		}
	}

	private static List<object> ParseArray(string s, ref int i)
	{
		List<object> a = new List<object>();
		i++; // [
		Skip(s, ref i);
		if (At(s, i) == ']') { i++; return a; }
		while (true)
		{
			Skip(s, ref i);
			if (At(s, i) == ']')
			{
				throw Bad(s, i, "there is a comma after the last item");
			}
			a.Add(ParseValue(s, ref i));
			Skip(s, ref i);
			if (At(s, i) == ',') { i++; continue; }
			if (At(s, i) != ']')
			{
				throw Bad(s, i, "a comma or ] is missing in a list");
			}
			i++;
			return a;
		}
	}

	private static string ParseString(string s, ref int i)
	{
		StringBuilder sb = new StringBuilder();
		int start = i;
		i++; // opening quote
		while (true)
		{
			if (i >= s.Length)
			{
				throw Bad(s, start, "a closing quote is missing");
			}
			char c = s[i++];
			if (c == '"')
			{
				return sb.ToString();
			}
			if (c != '\\')
			{
				sb.Append(c);
				continue;
			}
			char e = At(s, i++);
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
				if (i + 4 > s.Length || !int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
				{
					throw Bad(s, i, "\\u needs four hex digits");
				}
				sb.Append((char)code);
				i += 4;
				break;
			default:
				throw Bad(s, i - 1, "a single \\ isn't allowed; write paths with / or \\\\");
			}
		}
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

	public static string Write(object v, bool indented = false)
	{
		StringBuilder sb = new StringBuilder();
		WriteValue(sb, v, indented ? 0 : -1);
		return indented ? sb.Append('\n').ToString() : sb.ToString();
	}

	private static void Break(StringBuilder sb, int depth)
	{
		if (depth >= 0) sb.Append('\n').Append(' ', depth * 2);
	}

	// depth: nesting level when indenting, -1 for compact text.
	private static void WriteValue(StringBuilder sb, object v, int depth)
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
				Break(sb, depth < 0 ? -1 : depth + 1);
				WriteString(sb, kv.Key);
				sb.Append(depth < 0 ? ":" : ": ");
				WriteValue(sb, kv.Value, depth < 0 ? -1 : depth + 1);
			}
			if (!first) Break(sb, depth);
			sb.Append('}');
			break;
		case System.Collections.IEnumerable e:
			sb.Append('[');
			bool f2 = true;
			foreach (object item in e)
			{
				if (!f2) sb.Append(',');
				f2 = false;
				Break(sb, depth < 0 ? -1 : depth + 1);
				WriteValue(sb, item, depth < 0 ? -1 : depth + 1);
			}
			if (!f2) Break(sb, depth);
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
