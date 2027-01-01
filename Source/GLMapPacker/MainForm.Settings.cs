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
	private const int SettingsPageIndex = 10;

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

	private SegmentedToggle stAssign;

	private FlatButton stMayaCode;

	private FlatButton stBlenderCode;

	private readonly ToolTip stTips = new ToolTip();

	private GearButton helpButton;

	private static readonly string[] SectionNames = Studio.Sections;

	private sealed class SettingsRow
	{
		public Control[] Cells;

		public float[] Weights;

		public int GapBefore;

		// Hint labels wrap: their height is measured at layout time.
		public bool Wrap;

		// Null always shows the row.
		public Func<bool> Shown;

		// Takes the rest of the section's height.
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
		// The section name is already in the list on the left.
		stCard = Card("");
		BuildAppearanceSection();
		BuildTexturesSection();
		BuildNamingSection();
		BuildFilesSection();
		BuildInjectorSection();
		BuildStudioSection();
		BuildAutomationSection();
		BuildAboutSection();
		pageSettings.Controls.Add(stNavCard);
		pageSettings.Controls.Add(stCard);
		pageSettings.Resize += delegate
		{
			LayoutSettingsPage();
		};
		SyncSettingsPage();
		ShowSettingsSection(0);
		stNav.SelectedIndex = 0;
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
		Panel p = new Redraw.BufferedPanel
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

	// A numbered step: normal text colour, wraps.
	private void StStep(string text, int gapBefore)
	{
		Label l = new Label
		{
			Name = "stStep",
			AutoSize = false,
			Text = text,
			Font = Ui.Body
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
		stNamingPage = new SegmentedToggle { Options = new[] { "Standard maps", "Custom maps" } };
		stNamingPage.SelectedIndexChanged += delegate { Redraw.Once(stCard, LayoutSettingsPage); };
		StRow(0, new[] { 1f, 1f }, stNamingPage, null);
		int firstRow = stRows[stBuilding].Count;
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
		StRow(14, stTexPrefix, stMatPrefix, null);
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
		reset.Enabled = !Studio.LocksAnyOf("naming.suffix.");
		reset.Click += delegate
		{
			Settings.ResetSuffixes();
			SyncSettingsPage();
			SettingsChanged();
		};
		StRow(12, reset, null, null);
		foreach (SettingsRow r in stRows[stBuilding].Skip(firstRow))
		{
			r.Shown = () => stNamingPage.SelectedIndex == 0;
		}
		firstRow = stRows[stBuilding].Count;
		BuildCustomMapRows();
		foreach (SettingsRow r in stRows[stBuilding].Skip(firstRow))
		{
			r.Shown = () => stNamingPage.SelectedIndex == 1;
		}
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
		Panel section = BeginSection();
		Label capSoftware = Caption("Default software");
		capSoftware.AutoSize = false;
		capSoftware.Height = Ui.S(18);
		Label capAssign = Caption("Assign to selection");
		capAssign.AutoSize = false;
		capAssign.Height = Ui.S(18);
		StRow(0, capSoftware, capAssign);
		stSoftware = StToggle(new string[2] { "Maya", "Blender" }, delegate(int i)
		{
			Settings.BlenderDefault = i == 1;
			SelectTarget(i == 1 ? InjectorTarget.TargetKind.Blender : InjectorTarget.TargetKind.Maya);
		});
		stAssign = StToggle(new string[2] { "True", "False" }, delegate(int i)
		{
			Settings.AssignToSelection = i == 0;
			UpdateRunCommands();
		});
		StRow(0, stSoftware, stAssign);
		StHint("Applies to the copied run commands. True also assigns the new material to the selected objects.");
		stBridge = StField("Bridge folder", delegate(string v)
		{
			Settings.BridgeFolder = v.Trim();
			injectorStatus.Text = InjectorHint();
			UpdateRunCommands();
		});
		stBridge.Placeholder = "%TEMP%";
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
		StRow(16, new float[3] { 2.4f, 1f, 1f }, stBridge, browse, temp);
		StHint("Where presets are written. Empty uses %TEMP%; with another folder, the run commands pass the preset path.");
		SettingsBlock maya = BuildImporterBlock(blender: false);
		SettingsBlock blender = BuildImporterBlock(blender: true);
		stBuilding = section;
		StRow(20, maya, blender);
		UpdateRunCommands();
	}

	// Maya or Blender: 1. install the script into a folder, 2. copy the command that runs it.
	private SettingsBlock BuildImporterBlock(bool blender)
	{
		SettingsBlock block = new SettingsBlock();
		stRows[block] = new List<SettingsRow>();
		stBuilding = block;
		Label title = new Label
		{
			Name = "stHeading",
			AutoSize = false,
			Text = blender ? "Blender" : "Maya",
			Font = Ui.Title,
			Height = Ui.S(24)
		};
		StRow(0, title);
		StStep(blender ? "1. Install Injector_Blender.py" : "1. Install Injector.py", 10);
		LabeledField folder = StField("Install folder", delegate(string v)
		{
			if (blender)
			{
				Settings.BlenderFolder = v.Trim();
			}
			else
			{
				Settings.MayaFolder = v.Trim();
			}
			UpdateRunCommands();
		});
		folder.Placeholder = blender ? Settings.DefaultBlenderFolder : Settings.DefaultMayaFolder;
		FlatButton browse = StButton("Browse");
		browse.Click += delegate
		{
			using FolderBrowserDialog d = new FolderBrowserDialog();
			d.SelectedPath = blender ? Settings.BlenderInstallFolder : Settings.MayaInstallFolder;
			if (d.ShowDialog(this) == DialogResult.OK)
			{
				folder.Value = d.SelectedPath;
			}
		};
		StRow(4, new float[2] { 2.6f, 1f }, folder, browse);
		StHint(blender ? "Empty uses your newest Blender add-ons folder. Enable the add-on in Preferences > Add-ons." : "Empty uses Documents\\maya\\scripts.");
		FlatButton install = StButton(blender ? "Install for Blender" : "Install for Maya", accent: true);
		install.Click += delegate
		{
			InstallImporter(blender);
		};
		StRow(8, install);
		StStep(blender ? "2. Copy the run command, paste it in the Python Console." : "2. Copy the run command, run it in the Script Editor.", 18);
		FlatButton copy = StButton("Copy run command");
		copy.Click += delegate
		{
			CopyRunCommand(blender);
		};
		StRow(6, copy);
		if (blender)
		{
			stBlenderCode = copy;
		}
		else
		{
			stMayaCode = copy;
		}
		return block;
	}

	// The Python line that imports the installed script and runs the import.
	private static string RunCommand(bool blender)
	{
		string folder = (blender ? Settings.BlenderInstallFolder : Settings.MayaInstallFolder).Replace('\\', '/').TrimEnd('/');
		string preset = string.IsNullOrWhiteSpace(Settings.BridgeFolder) ? "" : "r\"" + MaterialPreset.TargetPath(blender ? MaterialPreset.Software.Blender : MaterialPreset.Software.Maya).Replace('\\', '/') + "\", ";
		string assign = "assign_to_selection=" + (Settings.AssignToSelection ? "True" : "False");
		bool customMaya = !blender && !string.IsNullOrWhiteSpace(Settings.MayaFolder);
		string path = blender || customMaya ? "import sys; sys.path.insert(0, r\"" + folder + "\"); " : "";
		return blender ? path + "import Injector_Blender as inj; inj.import_preset(" + preset + assign + ")" : path + "import Injector; Injector.import_preset(" + preset + assign + ")";
	}

	private void UpdateRunCommands()
	{
		if (stMayaCode == null || stBlenderCode == null)
		{
			return;
		}
		// The command isn't shown on the page; hovering Copy shows what goes on the clipboard.
		stTips.SetToolTip(stMayaCode, RunCommand(blender: false));
		stTips.SetToolTip(stBlenderCode, RunCommand(blender: true));
	}

	private void CopyRunCommand(bool blender)
	{
		string cmd = RunCommand(blender);
		try
		{
			Clipboard.SetText(cmd);
			Notifier.Success("Copied the " + (blender ? "Blender" : "Maya") + " run command. Paste it in " + (blender ? "Blender's Python Console." : "Maya's Script Editor (Python tab)."));
		}
		catch (Exception ex)
		{
			Notifier.Error("Couldn't copy to the clipboard: " + ex.Message);
		}
	}

	private void BuildAutomationSection()
	{
		BeginSection();
		StHeading("Command line", 2);
		StHint("The same " + Path.GetFileName(ExePath) + " runs headless when you pass a command, so scripts and AI agents can call the operations directly. Each command prints a small JSON result.", 6);
		StHint("Program path:", 12);
		StHint(ExePath, 2);
		StHint("Examples:", 14);
		StHint("GLMapPacker.exe convert --mode color-to-normal --in albedo.png --out normal.png", 2);
		StHint("GLMapPacker.exe merge --model dino.obj --out merged/ --padding infinite", 2);
		StHint("GLMapPacker.exe transfer --source old.glb --dest new.glb --out textures/", 2);
		StHint("GLMapPacker.exe batch --stack export.glbatch --dir textures/", 2);
		StHint("GLMapPacker.exe validate --albedo a.png --roughness r.png --metallic m.png", 2);
		StHint("GLMapPacker.exe help   lists every command.", 6);
		FlatButton copyExamples = StButton("Copy examples");
		copyExamples.Click += delegate { CopyToClipboard(CliExamples(), "Example commands copied."); };
		FlatButton copyHelp = StButton("Copy full reference");
		copyHelp.Click += delegate { CopyToClipboard(Cli.FullReference(), "CLI reference copied."); };
		StRow(14, copyExamples, copyHelp, null);

		StHeading("AI agents (MCP)", 22);
		StHint("For Claude Code, Claude Desktop or Cursor, add an MCP server so the agent calls the tools directly. The server (mcp/glmap-mcp.js) ships next to the app and needs Node.js.", 6);
		FlatButton copyMcp = StButton("Copy MCP config");
		copyMcp.Click += delegate { CopyToClipboard(McpConfig(), "MCP config copied. Paste it into your agent's MCP settings."); };
		StRow(14, copyMcp, null);
	}

	private static string ExePath => Application.ExecutablePath;

	private void CopyToClipboard(string text, string notice)
	{
		try
		{
			Clipboard.SetText(text);
			Notifier.Success(notice);
		}
		catch
		{
			Notifier.Error("Couldn't access the clipboard.");
		}
	}

	private static string CliExamples()
	{
		return "GLMapPacker.exe convert --mode color-to-normal --in albedo.png --out normal.png --detail balanced\n"
			+ "GLMapPacker.exe convert --mode height-to-ao --in height.png --out ao.png\n"
			+ "GLMapPacker.exe merge --model dino.obj --out merged/ --padding infinite\n"
			+ "GLMapPacker.exe transfer --source old.glb --dest new.glb --out textures/\n"
			+ "GLMapPacker.exe batch --stack export.glbatch --dir textures/ --dry-run\n"
			+ "GLMapPacker.exe validate --albedo a.png --roughness r.png --metallic m.png --ao o.png\n"
			+ "GLMapPacker.exe pack --r ao.png --g rough.png --b metal.png --out orm.png\n"
			+ "GLMapPacker.exe upscale --in tex.png --out tex2x.png --factor 2\n";
	}

	private static string McpConfig()
	{
		string exe = ExePath.Replace("\\", "\\\\");
		string js = Path.Combine(Path.GetDirectoryName(ExePath), "mcp", "glmap-mcp.js").Replace("\\", "\\\\");
		return "{\n  \"mcpServers\": {\n    \"glmap\": {\n      \"command\": \"node\",\n      \"args\": [\"" + js + "\"],\n      \"env\": { \"GLMAP_EXE\": \"" + exe + "\" }\n    }\n  }\n}";
	}

	private void BuildAboutSection()
	{
		BeginSection();
		StRow(4, new LogoView());
		Label name = new Label
		{
			Name = "stHeading",
			AutoSize = false,
			Text = "GL Map Packer " + AppVersion,
			Font = Ui.Font(12f, semibold: true),
			Height = Ui.S(28)
		};
		StRow(14, name);
		StRow(10, StText("Tool developed and maintained by Giacomo Liberio", Ui.Strong));
		StRow(4, StText("The tool is free to use for commercial and non-commercial products.", Ui.Body));
		StHint("Base Color to Normal estimates relief from the image detail, fully offline. No AI model or download is needed.", 8);
		StHint("Settings are saved in " + Settings.FilePath + ".", 16);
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
				Settings.ResetToBaseline();
				SyncSettingsPage();
				ApplyFormatDefaults();
				SettingsChanged();
				Notifier.Info("Settings reset to their defaults.");
			}
		};
		StRow(18, folder, reset, null);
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
			SyncCustomMaps();
			stRawFolder.Value = Settings.RawFolder;
			stDelete.SelectedIndex = Settings.DeletePermanently ? 1 : 0;
			stConfirm.Checked = Settings.ConfirmOverwrite;
			stOpenFolder.Checked = Settings.OpenFolderAfterSave;
			stRemember.Checked = Settings.RememberBatch;
			stSoftware.SelectedIndex = Settings.BlenderDefault ? 1 : 0;
			stBridge.Value = Settings.BridgeFolder;
			stStudioPath.Value = Settings.StudioFile;
			stAssign.SelectedIndex = Settings.AssignToSelection ? 0 : 1;
			foreach (SettingsBlock b in stRows.Keys.OfType<SettingsBlock>())
			{
				LabeledField f = b.Controls.OfType<LabeledField>().First();
				f.Value = b == stBlenderCode?.Parent ? Settings.BlenderFolder : Settings.MayaFolder;
			}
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
		stStudioRestart.Enabled = Settings.StudioFile != stStartupStudio;
		stStudioRestart.Invalidate();
		stDepth.Enabled = Settings.Format == ImageCore.OutputFormat.Png;
		stDepth.Invalidate();
	}

	private string StatusRightText()
	{
		string fmt = Settings.Format.ToString().ToUpperInvariant();
		return "GL Map Packer " + AppVersion + "  •  Float32 processing  •  " + (Settings.Format == ImageCore.OutputFormat.Png ? (Settings.Png16 ? "16-bit PNG" : "8-bit PNG") : fmt) + (Studio.Active ? "  •  " + Studio.Name : "");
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
		Redraw.Once(stCard, delegate
		{
			for (int i = 0; i < stSections.Count; i++)
			{
				stSections[i].Visible = i == index;
			}
			stCard.Invalidate();
			LayoutSettingsPage();
		});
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
				LayoutSection(section, inner, 0, 0, section.Height);
			}
		}
	}

	// Places a section's rows top to bottom and returns the height used. Blocks (Maya, Blender) in a row
	// are laid out the same way inside their border and share the row's height.
	private int LayoutSection(Panel section, int width, int ox = 0, int oy = 0, int fillTo = 0)
	{
		int y = oy;
		int gap = Ui.S(10);
		// Shown only once they are in place.
		List<Control> appearing = new List<Control>();
		foreach (SettingsRow row in stRows[section])
		{
			if (row.Shown != null)
			{
				if (!row.Shown())
				{
					foreach (Control c in row.Cells.Where(c => c != null))
					{
						c.Visible = false;
					}
					continue;
				}
				appearing.AddRange(row.Cells.Where(c => c != null));
			}
			y += row.GapBefore;
			float total = row.Weights.Sum();
			int avail = width - gap * (row.Cells.Length - 1);
			if (row.Fill)
			{
				row.Cells[0].Bounds = new Rectangle(ox, y, width, Math.Max(Ui.S(120), fillTo - y));
				continue;
			}
			if (row.Wrap)
			{
				Label l = (Label)row.Cells[0];
				int h = TextRenderer.MeasureText(l.Text, l.Font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak).Height + Ui.S(2);
				l.Bounds = new Rectangle(ox, y, width, h);
				y += h;
				continue;
			}
			int[] widths = row.Weights.Select(w => (int)(avail * w / total)).ToArray();
			// Blocks first: their height comes from their content.
			for (int i = 0; i < row.Cells.Length; i++)
			{
				if (row.Cells[i] is SettingsBlock b)
				{
					int inset = SettingsBlock.Inset;
					b.Width = widths[i];
					b.Height = LayoutSection(b, widths[i] - inset * 2, inset, inset) + inset;
				}
			}
			int rowH = row.Cells.Where(c => c != null).Select(c => c.Height).DefaultIfEmpty(0).Max();
			int x = ox;
			for (int i = 0; i < row.Cells.Length; i++)
			{
				Control c = row.Cells[i];
				if (c is SettingsBlock)
				{
					c.Bounds = new Rectangle(x, y, widths[i], rowH);
				}
				else if (c != null)
				{
					// Bottom-aligned, so a button lines up with the text box of a labelled field.
					c.Location = new Point(x, y + rowH - c.Height);
					c.Width = widths[i];
				}
				x += widths[i] + gap;
			}
			y += rowH;
		}
		foreach (Control c in appearing)
		{
			c.Visible = true;
		}
		return y;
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

	private void InstallImporter(bool blender)
	{
		string name = blender ? "Injector_Blender.py" : "Injector.py";
		try
		{
			string dir = blender ? Settings.BlenderInstallFolder : Settings.MayaInstallFolder;
			string target = Path.Combine(dir, name);
			if (!ConfirmReplace(new string[1] { target }))
			{
				return;
			}
			string text = ReadResource(name);
			Directory.CreateDirectory(dir);
			File.WriteAllText(target, text);
			Notifier.Success("Installed " + name + " to " + dir + ". Next: copy the run command.");
			OpenOutputFolder(target);
		}
		catch (Exception ex)
		{
			Notifier.Error("Couldn't install " + name + ": " + ex.Message);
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
