using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace GLMapPacker;

// What the studio file does to the window: locked controls, hidden tabs and sections, the Settings > Studio
// page, channel packing presets and the studio's Batch stacks. The file itself is read by Studio.
public partial class MainForm
{
	private LabeledField stStudioPath;

	private FlatButton stStudioRestart;

	private string stStartupStudio;

	// ---------------------------------------------------------------- locks

	// Keeps a control at the studio's value. Text stays readable; everything else is greyed out, and stays
	// so when other code enables it.
	private static void Lock(Control c, string key)
	{
		if (!Studio.IsLocked(key))
		{
			return;
		}
		if (c is LabeledField field)
		{
			field.Locked = true;
			return;
		}
		if (c is ThemedTextBox box)
		{
			box.Box.ReadOnly = true;
			return;
		}
		c.Enabled = false;
		c.EnabledChanged += delegate
		{
			if (c.Enabled)
			{
				c.Enabled = false;
			}
		};
	}

	private void ApplyStudio()
	{
		if (!Studio.Active)
		{
			return;
		}
		// The working tabs follow the same locks as the Settings page.
		foreach (Control c in new Control[] { stFormat, formatCombo, utilFormatCombo, atFormatCombo })
		{
			Lock(c, "textures.format");
		}
		if (Studio.IsLocked("textures.png16"))
		{
			int depth = Settings.Png16 ? 1 : 0;
			foreach (SegmentedToggle t in new[] { stDepth, cvBitToggle, atBitToggle, pvBitToggle, mgBitToggle, tfBitToggle })
			{
				t.SelectedIndex = depth;
				Lock(t, "textures.png16");
			}
		}
		foreach (Control c in new Control[] { stNormal, cvN2HFormatCombo, cvH2NFormatCombo, tfNormalToggle })
		{
			Lock(c, "textures.directX");
		}
		Lock(stResolution, "textures.convertResolution");
		Lock(cvResolutionCombo, "textures.convertResolution");
		Lock(stTexPrefix, "naming.texturePrefix");
		Lock(stMatPrefix, "naming.materialPrefix");
		foreach (KeyValuePair<Settings.MapKind, LabeledField> f in stSuffixFields)
		{
			Lock(f.Value, "naming.suffix." + f.Key);
		}
		for (int i = 0; i < CustomMaps.Count; i++)
		{
			Lock(stCustomNames[i], "naming.user" + i + ".name");
			Lock(stCustomSuffixes[i], "naming.user" + i + ".suffix");
			Lock(stCustomTypes[i], "naming.user" + i + ".color");
		}
		Lock(stMode, "theme.mode");
		Lock(stScale, "ui.scale");
		Lock(stReduceMotion, "ui.reduceMotion");
		foreach (ThemeSwatch s in stSwatches)
		{
			Lock(s, s.Palette.IsDark ? "theme.dark" : "theme.light");
		}
		Lock(stRawFolder, "files.rawFolder");
		Lock(stDelete, "files.deletePermanently");
		Lock(stConfirm, "files.confirmOverwrite");
		Lock(stOpenFolder, "files.openFolderAfterSave");
		Lock(stRemember, "files.rememberBatch");
		Lock(stSoftware, "injector.blenderDefault");
		Lock(stAssign, "injector.assignToSelection");
		Lock(stBridge, "injector.bridgeFolder");
		Lock(ormChk, "injector.orm");
		Lock(pvAlbedoMin, "validator.albedoMin");
		Lock(pvAlbedoMax, "validator.albedoMax");
		Lock(pvMetalThreshold, "validator.metalMin");
		Lock(pvRoughMin, "validator.roughMin");
		Lock(pvRoughMax, "validator.roughMax");
		if (Studio.IsLocked("batch.stack"))
		{
			// Artists pick a studio stack and a folder; the steps and export settings come with it.
			foreach (Control c in new Control[] { bpAddCombo, bpStack, bpLoadStack, bpFormat, bpDepth, bpPlace, bpPlaceField, bpPlaceBrowse, bpSources })
			{
				Lock(c, "batch.stack");
			}
			if (Studio.Stacks.Count > 0)
			{
				bpStudioCombo.SelectedIndex = 0;
			}
		}
		for (int i = 0; i < Studio.Tabs.Length; i++)
		{
			tabs.SetHidden(i, Studio.IsHidden("tab." + Studio.Tabs[i]));
		}
		for (int i = 0; i < Studio.Sections.Length; i++)
		{
			stNav.SetHidden(i, Studio.IsHidden("settings." + Studio.Sections[i]));
		}
		if (!MeshHasChoice)
		{
			SetMeshOperation(Studio.IsHidden("mesh.merge") ? 1 : 0);
			mgOpCombo.Visible = tfOpCombo.Visible = mgCapOp.Visible = tfCapOp.Visible = false;
		}
		tabs.Width = tabs.PreferredWidth;
	}

	// False when the studio hides Merge or Transfer: the picker then goes too.
	private static bool MeshHasChoice => Studio.IsHidden("mesh.merge") == Studio.IsHidden("mesh.transfer");

	// A mistake in the studio file shouldn't pass unnoticed, but only the first lines fit a message.
	private void ReportStudio()
	{
		if (Studio.Problem != null)
		{
			Notifier.Warning(Studio.Problem);
		}
		else if (Studio.Notes.Count > 0)
		{
			Notifier.Warning("Studio file: " + Studio.Notes[0] + (Studio.Notes.Count > 1 ? " And " + (Studio.Notes.Count - 1) + " more in Settings > Studio." : ""));
		}
	}

	// ---------------------------------------------------------------- Settings > Studio

	private void BuildStudioSection()
	{
		stStartupStudio = Settings.StudioFile;
		BeginSection();
		StHeading(Studio.Active ? "Set up by " + Studio.Name : "No studio file in use", 0);
		StHint(Studio.Active
			? "File: " + Studio.SourcePath
			: "A studio file shares one setup with a whole team: naming, packing presets, Validator ranges, Batch stacks and Injector targets, with the options artists shouldn't change locked or hidden.", 2);
		if (Studio.Problem != null)
		{
			StStep(Studio.Problem, 10);
		}
		if (Studio.Active)
		{
			StHint("In use: " + Count(Studio.SettingValues.Count, "setting") + ", " + Count(Studio.PackPresets.Count, "packing preset") + ", " + Count(Studio.Stacks.Count, "Batch stack") + ", " + Count(Studio.Injectors.Count, "Injector target") + ". Greyed out options are locked.", 6);
		}
		foreach (string note in Studio.Notes.Take(8))
		{
			StHint("•  " + note, note == Studio.Notes[0] ? 10 : 2);
		}
		stStudioPath = StField("Studio file", delegate(string v)
		{
			Settings.StudioFile = v.Trim();
		});
		stStudioPath.Placeholder = Studio.FileName + " next to the app";
		FlatButton browse = StButton("Browse");
		browse.Click += delegate
		{
			using OpenFileDialog d = new OpenFileDialog { Filter = "Studio file|*.json|All files|*.*" };
			if (d.ShowDialog(this) == DialogResult.OK)
			{
				stStudioPath.Value = d.FileName;
			}
		};
		stStudioRestart = StButton("Restart now");
		stStudioRestart.Click += delegate
		{
			RestartApp();
		};
		StRow(20, new float[3] { 2.4f, 1f, 1f }, stStudioPath, browse, stStudioRestart);
		StHint("A file on a shared network folder works. Changes apply after a restart; if the folder can't be reached, the last good copy is used.");
		StHeading("Make one", 22);
		StHint("Saves your current setup as a studio file: texture, naming and file settings, and the Validator's ranges. Open it in a text editor to add presets, stacks, locks and hidden tabs.", 2);
		FlatButton export = StButton("Save as studio file");
		export.Click += delegate
		{
			SaveStudioFile();
		};
		StRow(10, export, null, null);
	}

	private static string Count(int n, string what) => n + " " + what + (n == 1 ? "" : "s");

	private void SaveStudioFile()
	{
		using SaveFileDialog d = new SaveFileDialog { Filter = "Studio file|*.json", FileName = Studio.FileName };
		if (d.ShowDialog(this) != DialogResult.OK)
		{
			return;
		}
		try
		{
			File.WriteAllText(d.FileName, Studio.Template(Studio.Active ? Studio.Name : "My studio", pvSettings));
			Notifier.Success("Saved " + Path.GetFileName(d.FileName) + ". Choose it above to use it.");
		}
		catch (Exception ex)
		{
			Notifier.Error("Couldn't save the studio file: " + ex.Message);
		}
	}

	// ---------------------------------------------------------------- Pack presets

	private List<PackPreset> packPresets;

	// The preset in use, or null for Custom.
	private PackPreset CurrentPreset
	{
		get
		{
			int i = presetCombo.SelectedIndex - (presetCombo.Items.Count - packPresets.Count);
			return i >= 0 && i < packPresets.Count ? packPresets[i] : null;
		}
	}

	private void FillPresetCombo()
	{
		packPresets = PackPreset.Available();
		if (!Studio.IsLocked("pack.preset") || packPresets.Count == 0)
		{
			presetCombo.Items.Add("Custom");
		}
		presetCombo.Items.AddRange(packPresets.Select(p => (object)p.Name).ToArray());
		presetCombo.SelectedIndexChanged += delegate { ApplyPreset(); };
		presetCombo.SelectedIndex = 0;
		ApplyPreset();
	}

	// Names each channel after its map and sets how it's read.
	private void ApplyPreset()
	{
		PackPreset p = CurrentPreset;
		ChannelSlot[] slots = { slotR, slotG, slotB, slotA };
		for (int c = 0; c < 4; c++)
		{
			slots[c].Role = p?.Channels[c];
			slots[c].SetPick(p == null ? ImageCore.ChannelPick.R : p.White(c) ? ImageCore.ChannelPick.White : p.Black(c) ? ImageCore.ChannelPick.Black : p.Inverted(c) ? ImageCore.ChannelPick.InvertedR : ImageCore.ChannelPick.R);
			slots[c].PickEnabled = p == null || !Studio.IsLocked("pack.preset");
		}
	}

	// Several files dropped on a channel: with a preset, each goes to the channel its suffix names.
	private void DropPackFiles(string[] files)
	{
		PackPreset p = CurrentPreset;
		if (p == null)
		{
			Notifier.Info("Choose a preset first to sort several files into the channels by suffix.");
			return;
		}
		ChannelSlot[] slots = { slotR, slotG, slotB, slotA };
		HashSet<string> used = new HashSet<string>();
		bool[] filled = new bool[4];
		foreach (string f in files.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
		{
			if (!File.Exists(f) || !AtlasCore.Detect(f, out AtlasCore.Map map, out _))
			{
				continue;
			}
			for (int c = 0; c < 4; c++)
			{
				if (!filled[c] && p.Kind(c) == AtlasCore.KindOf(map))
				{
					slots[c].LoadFile(f);
					filled[c] = true;
					used.Add(f);
				}
			}
		}
		string[] left = files.Where(f => !used.Contains(f)).Select(Path.GetFileName).ToArray();
		string text = "Loaded " + Count(used.Count, "map") + ".";
		if (left.Length == 0)
		{
			Notifier.Success(text);
		}
		else
		{
			Notifier.Info(text + " Not used by this preset: " + string.Join(", ", left));
		}
	}

	// T_Rock_AO.png with the Unreal ORM preset gives T_Rock_ORM.
	private string PackedName()
	{
		string source = new[] { slotR, slotG, slotB, slotA }.Select(s => s.FilePath).FirstOrDefault(f => f != null);
		if (source == null || !AtlasCore.Detect(source, out _, out string name))
		{
			return "packed";
		}
		return Settings.TexturePrefix + name + (CurrentPreset == null ? "_packed" : CurrentPreset.Suffix);
	}

	// ---------------------------------------------------------------- Batch stacks

	private ThemedComboBox bpStudioCombo;

	private void BuildStudioStacks()
	{
		bpStudioCombo = new ThemedComboBox { Placeholder = "Load a studio stack…", MaxDropDownItems = 12, Visible = Studio.Stacks.Count > 0 };
		bpStudioCombo.Items.AddRange(Studio.Stacks.Select(s => (object)s.Name).ToArray());
		bpStudioCombo.SelectedIndex = -1;
		bpStudioCombo.SelectedIndexChanged += delegate
		{
			if (bpStudioCombo.SelectedIndex >= 0)
			{
				Studio.Stack s = Studio.Stacks[bpStudioCombo.SelectedIndex];
				UseStack(s.Text, s.Name);
			}
		};
		bpStackCard.Controls.Add(bpStudioCombo);
	}
}
