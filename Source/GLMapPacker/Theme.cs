using System;
using System.Drawing;

namespace GLMapPacker;

public static class Theme
{
	// One blue accent in both themes; dark mode uses a slightly brighter blue to keep contrast.
	public static readonly Palette Light = new Palette
	{
		Name = "Original Light",
		IsDark = false,
		AppBackground = FromHex("#F3F5F8"),
		Surface = FromHex("#FFFFFF"),
		SurfaceAlt = FromHex("#EEF1F5"),
		Border = FromHex("#DCE1E8"),
		Text = FromHex("#18202B"),
		TextMuted = FromHex("#5E6B7A"),
		Accent = FromHex("#2F6BFF"),
		AccentHover = FromHex("#4A7FFF"),
		AccentText = FromHex("#FFFFFF"),
		TrackBackground = FromHex("#E1E6ED"),
		Success = FromHex("#1F9D61"),
		Warning = FromHex("#C98A0C"),
		Danger = FromHex("#D9443F")
	};

	public static readonly Palette Dark = new Palette
	{
		Name = "Original Dark",
		IsDark = true,
		AppBackground = FromHex("#15171C"),
		Surface = FromHex("#1E2128"),
		SurfaceAlt = FromHex("#272B33"),
		Border = FromHex("#323845"),
		Text = FromHex("#ECEFF4"),
		TextMuted = FromHex("#98A2AF"),
		Accent = FromHex("#3D73FF"),
		AccentHover = FromHex("#5686FF"),
		AccentText = FromHex("#FFFFFF"),
		TrackBackground = FromHex("#2C313A"),
		Success = FromHex("#3CC285"),
		Warning = FromHex("#E8B33D"),
		Danger = FromHex("#F06560")
	};

	// Warm paper white with a terracotta accent.
	public static readonly Palette Paper = new Palette
	{
		Name = "Paper",
		IsDark = false,
		AppBackground = FromHex("#F6F2EC"),
		Surface = FromHex("#FFFDF9"),
		SurfaceAlt = FromHex("#F0EAE1"),
		Border = FromHex("#E2D9CC"),
		Text = FromHex("#2A2420"),
		TextMuted = FromHex("#7A6E62"),
		Accent = FromHex("#CF5D27"),
		AccentHover = FromHex("#DE713C"),
		AccentText = FromHex("#FFFFFF"),
		TrackBackground = FromHex("#E8E0D4"),
		Success = FromHex("#3F8F4F"),
		Warning = FromHex("#B7801A"),
		Danger = FromHex("#C8433A")
	};

	// Cool green-grey with a teal accent.
	public static readonly Palette Mint = new Palette
	{
		Name = "Mint",
		IsDark = false,
		AppBackground = FromHex("#EEF5F3"),
		Surface = FromHex("#FFFFFF"),
		SurfaceAlt = FromHex("#E5F0EC"),
		Border = FromHex("#D1E1DC"),
		Text = FromHex("#14231F"),
		TextMuted = FromHex("#577069"),
		Accent = FromHex("#0E9384"),
		AccentHover = FromHex("#17A898"),
		AccentText = FromHex("#FFFFFF"),
		TrackBackground = FromHex("#D9E7E2"),
		Success = FromHex("#1F9D61"),
		Warning = FromHex("#BD8912"),
		Danger = FromHex("#D24A43")
	};

	// Deep navy with a violet accent.
	public static readonly Palette Midnight = new Palette
	{
		Name = "Midnight",
		IsDark = true,
		AppBackground = FromHex("#0E1220"),
		Surface = FromHex("#161B2E"),
		SurfaceAlt = FromHex("#1F2641"),
		Border = FromHex("#2B3456"),
		Text = FromHex("#E8EBF7"),
		TextMuted = FromHex("#959DC1"),
		Accent = FromHex("#7C5CFF"),
		AccentHover = FromHex("#9277FF"),
		AccentText = FromHex("#FFFFFF"),
		TrackBackground = FromHex("#242C4B"),
		Success = FromHex("#3CC28F"),
		Warning = FromHex("#EDBB4A"),
		Danger = FromHex("#F2677A")
	};

	// Neutral grey, like most 3D tools, with an amber accent.
	public static readonly Palette Graphite = new Palette
	{
		Name = "Graphite",
		IsDark = true,
		AppBackground = FromHex("#141414"),
		Surface = FromHex("#1F1F1F"),
		SurfaceAlt = FromHex("#292929"),
		Border = FromHex("#373737"),
		Text = FromHex("#EDEDED"),
		TextMuted = FromHex("#A0A0A0"),
		Accent = FromHex("#F0A030"),
		AccentHover = FromHex("#F6B555"),
		AccentText = FromHex("#1C1406"),
		TrackBackground = FromHex("#2F2F2F"),
		Success = FromHex("#6CC36C"),
		Warning = FromHex("#E6D04A"),
		Danger = FromHex("#EF5F5F")
	};

	public static readonly Palette[] LightThemes = new Palette[3] { Light, Paper, Mint };

	public static readonly Palette[] DarkThemes = new Palette[3] { Dark, Midnight, Graphite };

	public static Palette Find(string name, bool dark)
	{
		foreach (Palette p in dark ? DarkThemes : LightThemes)
		{
			if (p.Name == name)
			{
				return p;
			}
		}
		return dark ? Dark : Light;
	}

	// Windows' app mode (Settings > Personalization > Colors); dark when it can't be read.
	public static bool SystemPrefersDark()
	{
		try
		{
			using Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize");
			object v = key?.GetValue("AppsUseLightTheme");
			if (v is int n)
			{
				return n == 0;
			}
		}
		catch (Exception)
		{
		}
		return true;
	}

	// The palette the settings ask for: the chosen light or dark theme, by mode or by Windows.
	public static Palette FromSettings()
	{
		bool dark = Settings.Mode == Settings.ThemeMode.System ? SystemPrefersDark() : Settings.Mode == Settings.ThemeMode.Dark;
		return dark ? Find(Settings.DarkTheme, true) : Find(Settings.LightTheme, false);
	}

	public static void ApplySettings()
	{
		Apply(FromSettings());
	}

	public static void Apply(Palette palette)
	{
		if (palette != null && palette != current)
		{
			current = palette;
			ThemeChanged?.Invoke(null, EventArgs.Empty);
		}
	}

	private static Palette current = Dark;

	public static Palette Current => current;

	public static bool IsDark => current.IsDark;

	public static event EventHandler ThemeChanged;

	public static void Set(bool dark)
	{
		Apply(dark ? Dark : Light);
	}

	public static Color FromHex(string hex)
	{
		hex = hex.TrimStart('#');
		int red = Convert.ToInt32(hex.Substring(0, 2), 16);
		int green = Convert.ToInt32(hex.Substring(2, 2), 16);
		int blue = Convert.ToInt32(hex.Substring(4, 2), 16);
		return Color.FromArgb(red, green, blue);
	}

	public static Color Mix(Color a, Color b, double t)
	{
		int red = (int)((double)(int)a.R + (double)(b.R - a.R) * t);
		int green = (int)((double)(int)a.G + (double)(b.G - a.G) * t);
		int blue = (int)((double)(int)a.B + (double)(b.B - a.B) * t);
		return Color.FromArgb(red, green, blue);
	}
}
