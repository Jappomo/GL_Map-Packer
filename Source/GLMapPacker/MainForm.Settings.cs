using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GLMapPacker;

// The settings page, opened with the gear in the header: a section list on the left, the section on the right.
public partial class MainForm
{
	private const int SettingsPageIndex = 9;

	private const string TutorialUrl = "https://github.com/Jappomo/GL_Map-Packer/blob/main/docs/TUTORIAL.md";

	private GearButton gear;

	private Panel pageSettings;

	private TitledCard stNavCard;

	private TitledCard stCard;

	private SettingsNav stNav;

	private readonly List<Panel> stSections = new List<Panel>();

	private readonly Dictionary<Panel, List<SettingsRow>> stRows = new Dictionary<Panel, List<SettingsRow>>();

	private Panel stBuilding;

	private bool stSyncing;

	private Timer stSaveTimer;

	private int stStartupScale;

	private int lastPage;

	private int currentPage;

	// Appearance
	private SegmentedToggle stMode;

	private readonly List<ThemeSwatch> stSwatches = new List<ThemeSwatch>();

	private ThemedComboBox stScale;

	private FlatButton stRestart;

	private ThemedCheckBox stReduceMotion;

	// Textures
	private SegmentedToggle stNormal;

	private ThemedComboBox stFormat;

	private SegmentedToggle stDepth;

	private ThemedComboBox stResolution;

	// Naming
	private LabeledField stTexPrefix;

	private LabeledField stMatPrefix;

	private readonly Dictionary<Settings.MapKind, LabeledField> stSuffixFields = new Dictionary<Settings.MapKind, LabeledField>();

	// Files
	private LabeledField stRawFolder;

	private SegmentedToggle stDelete;

	private ThemedCheckBox stConfirm;

	private ThemedCheckBox stOpenFolder;

	private ThemedCheckBox stRemember;

	// Injector
	private SegmentedToggle stSoftware;

	private LabeledField stBridge;

	private static readonly string[] SectionNames = new string[6] { "Appearance", "Textures", "Naming", "Files", "Injector", "About" };

	private sealed class SettingsRow
	{
		public Control[] Cells;

		public float[] Weights;

		public int GapBefore;

		// Hint labels wrap: their height is measured at layout time.
		public bool Wrap;

		// Takes the rest of the section's height (the patch notes).
		public bool Fill;
	}

	// ---------------------------------------------------------------- build

	private void BuildSettingsPage()
	{
		stStartupScale = Settings.UiScale;
		stSaveTimer = new Timer
		{
			Interval = 400
		};
		stSaveTimer.Tick += delegate
		{
			stSaveTimer.Stop();
			Settings.Save();
		};
		pageSettings = new Panel
		{
			Dock = DockStyle.Fill,
			Visible = false
		};
		stNavCard = Card("Settings");
		stNav = new SettingsNav
		{
			Items = SectionNames
		};
		stNav.SelectedIndexChanged += delegate
		{
			ShowSettingsSection(stNav.SelectedIndex);
		};
		stNavCard.Controls.Add(stNav);
		stCard = Card(SectionNames[0]);
		BuildAppearanceSection();
		BuildTexturesSection();
		BuildNamingSection();
		BuildFilesSection();
		BuildInjectorSection();
		BuildAboutSection();
		pageSettings.Controls.Add(stNavCard);
		pageSettings.Controls.Add(stCard);
		pageSettings.Resize += delegate
		{
			LayoutSettingsPage();
		};
		SyncSettingsPage();
		ShowSettingsSection(0);
		// Follow Windows: re-check the app mode when the user changes it.
		SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
	}

	private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
	{
		if (Settings.Mode == Settings.ThemeMode.System && IsHandleCreated)
		{
			BeginInvoke((Action)delegate
			{
				Theme.ApplySettings();
			});
		}
	}

	private Panel BeginSection()
	{
		Panel p = new Panel
		{
			BackColor = Color.Transparent,
			Visible = false
		};
		stSections.Add(p);
		stRows[p] = new List<SettingsRow>();
		stCard.Controls.Add(p);
		stBuilding = p;
		return p;
	}

	private void StRow(int gapBefore, params Control[] cells)
	{
		StRow(gapBefore, Enumerable.Repeat(1f, cells.Length).ToArray(), cells);
	}

	private void StRow(int gapBefore, float[] weights, params Control[] cells)
	{
		foreach (Control c in cells.Where(c => c != null))
		{
			stBuilding.Controls.Add(c);
		}
		stRows[stBuilding].Add(new SettingsRow
		{
			Cells = cells,
			Weights = weights,
			GapBefore = Ui.S(gapBefore)
		});
	}

	private void StHint(string text, int gapBefore = 4)
	{
		Label l = new Label
		{
			Name = "capStHint",
			AutoSize = false,
			Text = text,
			Font = Ui.Small
		};
		stBuilding.Controls.Add(l);
		stRows[stBuilding].Add(new SettingsRow
		{
			Cells = new Control[1] { l },
			Weights = new float[1] { 1f },
			GapBefore = Ui.S(gapBefore),
			Wrap = true
		});
	}

	// A group heading in the section (normal text colour, semibold).
	private void StHeading(string text, int gapBefore = 18)
	{
		Label l = new Label
		{
			Name = "stHeading",
			AutoSize = false,
			Text = text,
			Font = Ui.Strong,
			Height = Ui.S(22)
		};
		StRow(gapBefore, l);
	}

	// One line of normal (not muted) text.
	private static Label StText(string text, Font font)
	{
		return new Label
		{
			Name = "stText",
			AutoSize = false,
			Text = text,
			Font = font,
			Height = Ui.S(22),
			AutoEllipsis = true
		};
	}

	private void StCaption(string text, int gapBefore = 10)
	{
		Label l = Caption(text);
		l.AutoSize = false;
		l.Height = Ui.S(18);
		StRow(gapBefore, l);
	}

	private ThemedCheckBox StCheck(string text, Action<bool> set)
	{
		ThemedCheckBox c = new ThemedCheckBox
		{
			Text = text
		};
		c.CheckedChanged += delegate
		{
			if (!stSyncing)
			{
				set(c.Checked);
				SettingsChanged();
			}
		};
		return c;
	}

	private SegmentedToggle StToggle(string[] options, Action<int> set)
	{
		SegmentedToggle t = new SegmentedToggle
		{
			Options = options
		};
		t.SelectedIndexChanged += delegate
		{
			if (!stSyncing)
			{
				set(t.SelectedIndex);
				SettingsChanged();
			}
		};
		return t;
	}

	private ThemedComboBox StCombo(object[] items, Action<int> set)
	{
		ThemedComboBox c = new ThemedComboBox();
		c.Items.AddRange(items);
		c.SelectedIndex = 0;
		c.SelectedIndexChanged += delegate
		{
			if (!stSyncing)
			{
				set(c.SelectedIndex);
				SettingsChanged();
			}
		};
		return c;
	}

	private LabeledField StField(string label, Action<string> set)
	{
		LabeledField f = new LabeledField(label);
		f.ValueChanged += delegate
		{
			if (!stSyncing)
			{
				set(f.Value);
				SettingsChanged();
			}
		};
		return f;
	}

	private static FlatButton StButton(string text, bool accent = false)
	{
		return new FlatButton
		{
			Text = text,
			Role = accent ? FlatButton.ButtonRole.Accent : FlatButton.ButtonRole.Secondary
		};
	}

	private void BuildAppearanceSection()
	{
		BeginSection();
		StCaption("Theme", 0);
		stMode = StToggle(new string[3] { "Light", "Dark", "Follow Windows" }, delegate(int i)
		{
			Settings.Mode = (Settings.ThemeMode)i;
		});
		StRow(0, stMode);
		StHint("Follow Windows switches between your light and dark theme with the Windows app mode.");
		StHeading("Light themes");
		StRow(8, Theme.LightThemes.Select(MakeSwatch).ToArray());
		StHeading("Dark themes");
		StRow(8, Theme.DarkThemes.Select(MakeSwatch).ToArray());
		StCaption("Interface size", 22);
		stScale = StCombo(Settings.ScaleOptions.Select(s => (object)(s == 0 ? "Auto (match Windows)" : s + "%")).ToArray(), delegate(int i)
		{
			Settings.UiScale = Settings.ScaleOptions[i];
		});
		stRestart = StButton("Restart now");
		stRestart.Click += delegate
		{
			RestartApp();
		};
		StRow(0, new float[2] { 1f, 1f }, stScale, stRestart);
		StHint("A new size applies after a restart.");
		stReduceMotion = StCheck("Reduce motion (no sliding tabs, toasts or animated warning stripes)", delegate(bool v)
		{
			Settings.ReduceMotion = v;
			pvAnimate.Checked = !v;
		});
		StRow(14, stReduceMotion);
	}

	private ThemeSwatch MakeSwatch(Palette palette)
	{
		ThemeSwatch s = new ThemeSwatch(palette);
		s.Click += delegate
		{
			if (palette.IsDark)
			{
				Settings.DarkTheme = palette.Name;
				if (Settings.Mode == Settings.ThemeMode.Light)
				{
					Settings.Mode = Settings.ThemeMode.Dark;
				}
			}
			else
			{
				Settings.LightTheme = palette.Name;
				if (Settings.Mode == Settings.ThemeMode.Dark)
				{
					Settings.Mode = Settings.ThemeMode.Light;
				}
			}
			SettingsChanged();
		};
		stSwatches.Add(s);
		return s;
	}

	private void BuildTexturesSection()
	{
		BeginSection();
		StCaption("Normal map convention", 0);
		stNormal = StToggle(new string[2] { "OpenGL (Y+)", "DirectX (Y−)" }, delegate(int i)
		{
			Settings.DirectX = i == 1;
			cvN2HFormatCombo.SelectedIndex = i;
			cvH2NFormatCombo.SelectedIndex = i;
		});
		StRow(0, stNormal);
		StHint("The starting choice in Convert and in new Batch steps. OpenGL for Blender, Maya, Substance and Unity; DirectX for Unreal and 3ds Max.");
		StCaption("Default output format", 18);
		stFormat = StCombo(OutputFormats, delegate(int i)
		{
			Settings.Format = SelectedFormatAt(i);
			ApplyFormatDefaults();
		});
		stDepth = StToggle(new string[2] { "8-bit", "16-bit" }, delegate(int i)
		{
			Settings.Png16 = i == 1;
			ApplyFormatDefaults();
		});
		StRow(0, stFormat, stDepth);
		StHint("Format for Pack, Utility and Atlas (PNG or TGA). Convert and Atlas start at this PNG bit depth and then follow the loaded file. Batch keeps its own export settings.");
		StCaption("Convert output resolution", 18);
		stResolution = StCombo(Settings.ResolutionOptions.Select(r => (object)(r == 0 ? "Source size" : r + " px")).ToArray(), delegate(int i)
		{
			Settings.ConvertResolution = Settings.ResolutionOptions[i];
			cvResolutionCombo.SelectedIndex = i;
		});
		StRow(0, new float[2] { 1f, 1f }, stResolution, null);
	}

	private void BuildNamingSection()
	{
		BeginSection();
		stTexPrefix = StField("Texture prefix", delegate(string v)
		{
			Settings.TexturePrefix = v.Trim();
			OnInjectorChanged();
		});
		stMatPrefix = StField("Material prefix", delegate(string v)
		{
			Settings.MaterialPrefix = v.Trim();
			OnInjectorChanged();
		});
		StRow(0, stTexPrefix, stMatPrefix, null);
		StHint("Both are removed from file names to find the material name; the material prefix starts Injector material names (T_Rock_Albedo.png gives M_Rock).");
		StHeading("Map suffixes");
		StHint("Comma separated. Used to recognize maps in Batch, Atlas, Convert and the Injector. The first one names new files.", 2);
		List<Control> row = new List<Control>();
		int n = 0;
		foreach (Settings.MapKind k in Settings.MapKinds)
		{
			Settings.MapKind kind = k;
			LabeledField f = StField(Settings.KindLabel(k), delegate(string v)
			{
				Settings.Suffixes[kind] = v;
				OnInjectorChanged();
			});
			stSuffixFields[k] = f;
			row.Add(f);
			if (row.Count == 3)
			{
				StRow(n++ == 0 ? 8 : 4, row.ToArray());
				row.Clear();
			}
		}
		FlatButton reset = StButton("Reset suffixes");
		reset.Click += delegate
		{
			Settings.ResetSuffixes();
			SyncSettingsPage();
			SettingsChanged();
		};
		StRow(12, reset, null, null);
	}

	private void BuildFilesSection()
	{
		BeginSection();
		stRawFolder = StField("Sources folder name", delegate(string v)
		{
			Settings.RawFolder = v;
			ExportChanged();
		});
		StRow(0, stRawFolder, null);
		StHint("When Batch is set to Move, processed sources go into this folder next to them.");
		StCaption("Delete sources", 18);
		stDelete = StToggle(new string[2] { "To the Recycle Bin", "Permanently" }, delegate(int i)
		{
			Settings.DeletePermanently = i == 1;
			ExportChanged();
		});
		StRow(0, stDelete, null);
		StHint("When Batch is set to Delete. The Recycle Bin lets you restore them.");
		stConfirm = StCheck("Ask before replacing existing files", delegate(bool v)
		{
			Settings.ConfirmOverwrite = v;
		});
		StRow(18, stConfirm);
		stOpenFolder = StCheck("Open the output folder after saving", delegate(bool v)
		{
			Settings.OpenFolderAfterSave = v;
		});
		StRow(6, stOpenFolder);
		stRemember = StCheck("Remember the Batch folder and stack between sessions", delegate(bool v)
		{
			Settings.RememberBatch = v;
			if (!v)
			{
				ForgetBatchSession();
			}
		});
		StRow(6, stRemember);
	}

	private void BuildInjectorSection()
	{
		BeginSection();
		StCaption("Default software", 0);
		stSoftware = StToggle(new string[2] { "Maya", "Blender" }, delegate(int i)
		{
			Settings.BlenderDefault = i == 1;
			softwareCombo.SelectedIndex = i;
		});
		StRow(0, stSoftware, null);
		stBridge = StField("Bridge folder", delegate(string v)
		{
			Settings.BridgeFolder = v.Trim();
			injectorStatus.Text = InjectorHint();
		});
		FlatButton browse = StButton("Browse");
		browse.Click += delegate
		{
			using FolderBrowserDialog d = new FolderBrowserDialog();
			if (d.ShowDialog(this) == DialogResult.OK)
			{
				stBridge.Value = d.SelectedPath;
			}
		};
		FlatButton temp = StButton("Use %TEMP%");
		temp.Click += delegate
		{
			stBridge.Value = "";
		};
		StRow(18, new float[3] { 2.4f, 1f, 1f }, stBridge, browse, temp);
		StHint("Empty uses %TEMP%. Injector.py and the Blender add-on read %TEMP%; with another folder, give them the preset path.");
		StHeading("Install the importers");
		FlatButton maya = StButton("Install Injector.py for Maya");
		maya.Click += delegate
		{
			InstallMayaScript();
		};
		FlatButton blender = StButton("Save Blender add-on…");
		blender.Click += delegate
		{
			SaveBlenderAddon();
		};
		StRow(8, maya, blender);
		StHint("Maya: copies Injector.py to Documents\\maya\\scripts. Then run \"import Injector; Injector.import_preset(assign_to_selection=True)\" in the Script Editor.");
		StHint("Blender: save Injector_Blender.py, then Edit > Preferences > Add-ons > Install… and enable \"GL Map Packer Injector\".");
	}

	private void BuildAboutSection()
	{
		BeginSection();
		Label name = new Label
		{
			Name = "stHeading",
			AutoSize = false,
			Text = "GL Map Packer " + AppVersion,
			Font = Ui.Font(14f, semibold: true),
			Height = Ui.S(32)
		};
		StRow(0, name);
		StHint("Texture toolkit for game art: pack, unpack, convert, atlas, validate, batch, rename and send materials to Maya or Blender.", 2);
		StRow(16, StText("Tool developed and maintained by Giacomo Liberio", Ui.Strong));
		StRow(4, StText("The tool is free to use for commercial and non-commercial products.", Ui.Body));
		StHint("Settings are saved in " + Settings.FilePath + ".", 16);
		FlatButton tutorial = StButton("Open the tutorial", accent: true);
		tutorial.Click += delegate
		{
			OpenExternal(TutorialUrl);
		};
		FlatButton folder = StButton("Open settings folder");
		folder.Click += delegate
		{
			Directory.CreateDirectory(Settings.FolderPath);
			OpenExternal(Settings.FolderPath);
		};
		FlatButton reset = StButton("Reset all settings");
		reset.Click += delegate
		{
			if (MessageBox.Show(this, "Reset every setting to its default?", "Reset settings", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
			{
				Settings.ResetAll();
				SyncSettingsPage();
				ApplyFormatDefaults();
				SettingsChanged();
				Notifier.Info("Settings reset to their defaults.");
			}
		};
		StRow(18, tutorial, folder, reset);
		StHeading("Patch notes", 22);
		PatchNotesView notes = new PatchNotesView();
		stBuilding.Controls.Add(notes);
		stRows[stBuilding].Add(new SettingsRow
		{
			Cells = new Control[1] { notes },
			Weights = new float[1] { 1f },
			GapBefore = Ui.S(8),
			Fill = true
		});
	}

	// ---------------------------------------------------------------- state

	// Puts the current Settings values into the page's controls.
	private void SyncSettingsPage()
	{
		stSyncing = true;
		try
		{
			stMode.SelectedIndex = (int)Settings.Mode;
			stScale.SelectedIndex = Math.Max(0, Array.IndexOf(Settings.ScaleOptions, Settings.UiScale));
			stReduceMotion.Checked = Settings.ReduceMotion;
			stNormal.SelectedIndex = Settings.DirectX ? 1 : 0;
			stFormat.SelectedIndex = FormatIndex(Settings.Format);
			stDepth.SelectedIndex = Settings.Png16 ? 1 : 0;
			stResolution.SelectedIndex = Math.Max(0, Array.IndexOf(Settings.ResolutionOptions, Settings.ConvertResolution));
			stTexPrefix.Value = Settings.TexturePrefix;
			stMatPrefix.Value = Settings.MaterialPrefix;
			foreach (KeyValuePair<Settings.MapKind, LabeledField> f in stSuffixFields)
			{
				f.Value.Value = Settings.SuffixText(f.Key);
			}
			stRawFolder.Value = Settings.RawFolder;
			stDelete.SelectedIndex = Settings.DeletePermanently ? 1 : 0;
			stConfirm.Checked = Settings.ConfirmOverwrite;
			stOpenFolder.Checked = Settings.OpenFolderAfterSave;
			stRemember.Checked = Settings.RememberBatch;
			stSoftware.SelectedIndex = Settings.BlenderDefault ? 1 : 0;
			stBridge.Value = Settings.BridgeFolder;
		}
		finally
		{
			stSyncing = false;
		}
		UpdateSettingsState();
	}

	// After any change: apply what shows at once, then save shortly after.
	private void SettingsChanged()
	{
		Theme.ApplySettings();
		stSyncing = true;
		stMode.SelectedIndex = (int)Settings.Mode;
		stSyncing = false;
		UpdateSettingsState();
		statusBar.RightText = StatusRightText();
		statusBar.Invalidate();
		stSaveTimer.Stop();
		stSaveTimer.Start();
	}

	private void UpdateSettingsState()
	{
		foreach (ThemeSwatch s in stSwatches)
		{
			s.Selected = s.Palette.Name == (s.Palette.IsDark ? Settings.DarkTheme : Settings.LightTheme);
		}
		stRestart.Enabled = Settings.UiScale != stStartupScale;
		stRestart.Invalidate();
		stDepth.Enabled = Settings.Format == ImageCore.OutputFormat.Png;
		stDepth.Invalidate();
	}

	private string StatusRightText()
	{
		string fmt = Settings.Format.ToString().ToUpperInvariant();
		return "GL Map Packer " + AppVersion + "  •  Float32 processing  •  " + (Settings.Format == ImageCore.OutputFormat.Png ? (Settings.Png16 ? "16-bit PNG" : "8-bit PNG") : fmt);
	}

	// Pushes the default format and bit depth into the tabs.
	private void ApplyFormatDefaults()
	{
		formatCombo.SelectedIndex = FormatIndex(Settings.Format);
		utilFormatCombo.SelectedIndex = FormatIndex(Settings.Format);
		atFormatCombo.SelectedIndex = Settings.Format == ImageCore.OutputFormat.Tga ? 1 : 0;
		atBitToggle.SelectedIndex = Settings.Png16 ? 1 : 0;
		cvBitToggle.SelectedIndex = Settings.Png16 ? 1 : 0;
	}

	private static int FormatIndex(ImageCore.OutputFormat f)
	{
		return f switch
		{
			ImageCore.OutputFormat.Tga => 1,
			ImageCore.OutputFormat.Tiff => 2,
			ImageCore.OutputFormat.Bmp => 3,
			ImageCore.OutputFormat.Jpeg => 4,
			_ => 0,
		};
	}

	private static ImageCore.OutputFormat SelectedFormatAt(int index)
	{
		return index switch
		{
			1 => ImageCore.OutputFormat.Tga,
			2 => ImageCore.OutputFormat.Tiff,
			3 => ImageCore.OutputFormat.Bmp,
			4 => ImageCore.OutputFormat.Jpeg,
			_ => ImageCore.OutputFormat.Png,
		};
	}

	// ---------------------------------------------------------------- layout

	private void ShowSettingsSection(int index)
	{
		for (int i = 0; i < stSections.Count; i++)
		{
			stSections[i].Visible = i == index;
		}
		stCard.Title = SectionNames[Math.Max(0, index)];
		stCard.Invalidate();
		LayoutSettingsPage();
	}

	private void LayoutSettingsPage()
	{
		if (pageSettings == null || stNav == null)
		{
			return;
		}
		int width = pageSettings.Width;
		int height = pageSettings.Height;
		int navW = Ui.S(220);
		stNavCard.Location = new Point(0, 0);
		stNavCard.Size = new Size(navW, height);
		stNav.Location = new Point(Pad - Ui.S(6), stNavCard.ContentTop);
		stNav.Width = navW - (Pad - Ui.S(6)) * 2;
		stCard.Location = new Point(navW + Gap, 0);
		stCard.Size = new Size(Math.Max(Ui.S(300), width - navW - Gap), height);
		int inner = Math.Min(stCard.Width - Pad * 2, Ui.S(760));
		foreach (Panel section in stSections)
		{
			section.Location = new Point(Pad, stCard.ContentTop);
			section.Size = new Size(inner, stCard.Height - stCard.ContentTop - Pad);
			if (section.Visible)
			{
				LayoutSection(section, inner);
			}
		}
	}

	private void LayoutSection(Panel section, int width)
	{
		int y = 0;
		int gap = Ui.S(10);
		foreach (SettingsRow row in stRows[section])
		{
			y += row.GapBefore;
			float total = row.Weights.Sum();
			int avail = width - gap * (row.Cells.Length - 1);
			int rowH = 0;
			if (row.Fill)
			{
				row.Cells[0].Bounds = new Rectangle(0, y, width, Math.Max(Ui.S(120), section.Height - y));
				continue;
			}
			if (row.Wrap)
			{
				Label l = (Label)row.Cells[0];
				rowH = TextRenderer.MeasureText(l.Text, l.Font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak).Height + Ui.S(2);
				l.Bounds = new Rectangle(0, y, width, rowH);
				y += rowH;
				continue;
			}
			foreach (Control c in row.Cells.Where(c => c != null))
			{
				rowH = Math.Max(rowH, c.Height);
			}
			int x = 0;
			for (int i = 0; i < row.Cells.Length; i++)
			{
				int w = (int)(avail * row.Weights[i] / total);
				Control c = row.Cells[i];
				if (c != null)
				{
					// Bottom-aligned, so a button lines up with the text box of a labelled field.
					c.Location = new Point(x, y + rowH - c.Height);
					c.Width = w;
				}
				x += w + gap;
			}
			y += rowH;
		}
	}

	// ---------------------------------------------------------------- actions

	private void ToggleSettings()
	{
		ShowPage(currentPage == SettingsPageIndex ? lastPage : SettingsPageIndex);
	}

	private void RestartApp()
	{
		stSaveTimer.Stop();
		Settings.Save();
		try
		{
			Application.Restart();
		}
		catch (Exception ex)
		{
			Notifier.Error("Couldn't restart: " + ex.Message);
		}
	}

	private void ForgetBatchSession()
	{
		try
		{
			File.Delete(Path.Combine(BatchSessionFolder, "batch.glbatch"));
			File.Delete(Path.Combine(BatchSessionFolder, "batch.folder"));
		}
		catch (Exception)
		{
		}
	}

	private static string ReadResource(string name)
	{
		using Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("GLMapPacker." + name);
		if (s == null)
		{
			throw new FileNotFoundException(name + " is not included in this build.");
		}
		using StreamReader r = new StreamReader(s);
		return r.ReadToEnd();
	}

	private void InstallMayaScript()
	{
		try
		{
			string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "maya", "scripts");
			string target = Path.Combine(dir, "Injector.py");
			if (!ConfirmReplace(new string[1] { target }))
			{
				return;
			}
			string text = ReadResource("Injector.py");
			Directory.CreateDirectory(dir);
			File.WriteAllText(target, text);
			Notifier.Success("Installed Injector.py to " + dir);
			OpenOutputFolder(target);
		}
		catch (Exception ex)
		{
			Notifier.Error("Couldn't install Injector.py: " + ex.Message);
		}
	}

	private void SaveBlenderAddon()
	{
		try
		{
			string text = ReadResource("Injector_Blender.py");
			using SaveFileDialog d = new SaveFileDialog
			{
				Filter = "Python|*.py",
				FileName = "Injector_Blender.py",
				OverwritePrompt = Settings.ConfirmOverwrite
			};
			if (d.ShowDialog(this) != DialogResult.OK)
			{
				return;
			}
			File.WriteAllText(d.FileName, text);
			Notifier.Success("Saved " + Path.GetFileName(d.FileName) + ". Install it in Blender from Edit > Preferences > Add-ons.");
			OpenOutputFolder(d.FileName);
		}
		catch (Exception ex)
		{
			Notifier.Error("Couldn't save the add-on: " + ex.Message);
		}
	}

	private static void OpenExternal(string target)
	{
		try
		{
			Process.Start(new ProcessStartInfo(target)
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex)
		{
			Notifier.Error("Couldn't open " + target + ": " + ex.Message);
		}
	}

	// Settings > Files: show a saved file in Explorer.
	internal static void OpenOutputFolder(string file)
	{
		if (!Settings.OpenFolderAfterSave || string.IsNullOrEmpty(file) || !File.Exists(file))
		{
			return;
		}
		try
		{
			Process.Start("explorer.exe", "/select,\"" + Path.GetFullPath(file) + "\"");
		}
		catch (Exception)
		{
		}
	}

	// Settings > Files: one confirmation for every file a save would replace; true to go ahead.
	private bool ConfirmReplace(IEnumerable<string> targets)
	{
		if (!Settings.ConfirmOverwrite)
		{
			return true;
		}
		List<string> existing = targets.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		if (existing.Count == 0)
		{
			return true;
		}
		string list = string.Join("\n", existing.Take(6).Select(Path.GetFileName)) + (existing.Count > 6 ? "\n… and " + (existing.Count - 6) + " more" : "");
		string head = existing.Count == 1 ? "This file already exists and will be replaced:" : existing.Count + " files already exist and will be replaced:";
		return MessageBox.Show(this, head + "\n\n" + list + "\n\nReplace?", "Replace files", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
	}
}
