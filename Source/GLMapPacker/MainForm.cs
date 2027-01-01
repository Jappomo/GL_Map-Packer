using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GLMapPacker;

public partial class MainForm : Form
{
	private const string AppVersion = "2.0.5";

	// Exposed for the command line (Cli.cs) and the Automation settings panel.
	public static string VersionString => AppVersion;

	private Panel header;


	private TabStrip tabs;

	private Panel pageHost;

	private StatusBar statusBar;

	private Toast toast;

	private Panel pagePack;

	private Panel pageUnpack;

	private Panel pageConvert;

	private Panel pageUtility;

	private ThemedComboBox formatCombo;

	private ChannelSlot slotR;

	private ChannelSlot slotG;

	private ChannelSlot slotB;

	private ChannelSlot slotA;

	private PreviewBox packResult;

	private TitledCard packCard;

	private FlatButton packBtn;

	private FlatButton packSaveBtn;

	private ThemedComboBox presetCombo;

	private Bitmap packedImage;

	private ThemedProgress packProgress;

	private TitledCard unpackCard;

	private PreviewBox unpackSource;

	private FlatButton unpackLoadBtn;

	private FlatButton unpackSaveAllBtn;

	private ThemedCheckBox sameFolderChk;

	private ChannelView viewR;

	private ChannelView viewG;

	private ChannelView viewB;

	private ChannelView viewA;

	private string unpackPath;

	private ThemedProgress unpackProgress;

	private Panel pageRenamer;

	private TitledCard renameRulesCard;

	private TitledCard renamePreviewCard;

	private LabeledField dirField;

	private LabeledField searchField;

	private LabeledField replaceField;

	private LabeledField prefixField;

	private LabeledField suffixField;

	private LabeledField digitsField;

	private FlatButton browseBtn;

	private FlatButton renameBtn;

	private ThemedCheckBox recurseChk;

	private ThemedCheckBox keepExtChk;

	private RenamePreviewList renamePreview;

	private Label renameStatus;

	private Panel pageInjector;

	private TitledCard injectorMapsCard;

	private TitledCard injectorMaterialCard;

	private Dictionary<MapType, MapSlotRow> slotRows;

	private SlotList injectorSlots;

	private ThemedComboBox shaderCombo;

	private LabeledField materialNameField;

	private FlatButton injectBtn;

	private FlatButton injectorClearBtn;

	private Label injectorStatus;

	// Blender only: caption above the packed ORM slot.
	private Label ormSectionCap;

	private List<RenameEngine.Item> currentPlan;

	// Shared layout metrics (96 DPI values, scaled).
	private static int Gap => Ui.S(16);

	private static int SideWidth => Ui.S(320);

	private static int Pad => TitledCard.Pad;

	public MainForm()
	{
		Text = "GL Map Packer";
		Font = Ui.Body;
		MinimumSize = Ui.S(1000, 740);
		Rectangle work = Screen.PrimaryScreen.WorkingArea;
		base.Size = new Size(Math.Min(Ui.S(1180), work.Width), Math.Min(Ui.S(820), work.Height));
		base.StartPosition = FormStartPosition.CenterScreen;
		DoubleBuffered = true;
		try
		{
			Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
		}
		catch (Exception)
		{
		}
		BuildHeader();
		BuildPages();
		statusBar = new StatusBar
		{
			Dock = DockStyle.Bottom,
			RightText = StatusRightText()
		};
		toast = new Toast
		{
			BottomOffset = statusBar.Height
		};
		base.Controls.Add(toast);
		base.Controls.Add(pageHost);
		base.Controls.Add(header);
		base.Controls.Add(statusBar);
		base.Resize += delegate
		{
			toast.Reposition();
		};
		Notifier.Posted += OnNotice;
		Theme.ThemeChanged += delegate
		{
			ApplyTheme();
		};
		ApplyTheme();
		ShowPage(tabs.FirstVisible);
		ReportStudio();
	}

	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		Ui.ApplyWindowFrame(this, Theme.Current);
	}

	protected override void OnFormClosed(FormClosedEventArgs e)
	{
		Notifier.Posted -= OnNotice;
		SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
		stSaveTimer.Stop();
		Settings.Save();
		SaveBatchSession();
		base.OnFormClosed(e);
	}

	private void OnNotice(NoticeKind kind, string message)
	{
		statusBar.SetMessage(kind, message);
		toast.Show(kind, message);
	}

	// ---------------------------------------------------------------- header

	private void BuildHeader()
	{
		header = new Panel
		{
			Dock = DockStyle.Top,
			Height = Ui.S(64)
		};
		header.Paint += PaintHeader;
		gear = new GearButton();
		gear.Click += delegate
		{
			ToggleSettings();
		};
		new ToolTip().SetToolTip(gear, "Settings");
		// The tutorial isn't a setting, so it gets its own button in the corner.
		helpButton = new GearButton
		{
			Glyph = GearButton.GlyphKind.Help
		};
		helpButton.Click += delegate
		{
			OpenExternal(TutorialUrl);
		};
		new ToolTip().SetToolTip(helpButton, "Tutorial");
		tabs = new TabStrip();
		tabs.PillWidth = Ui.S(80);
		tabs.Tabs = Studio.Tabs;
		// Injector always stays last, set apart by a small dotted separator.
		tabs.SeparatorBefore = tabs.Tabs.Length - 1;
		tabs.Width = tabs.PreferredWidth;
		tabs.SelectedIndexChanged += delegate
		{
			// -1 means the settings page took over; the page is already showing.
			if (tabs.SelectedIndex >= 0)
			{
				ShowPage(tabs.SelectedIndex);
			}
		};
		header.Controls.Add(gear);
		header.Controls.Add(helpButton);
		header.Controls.Add(tabs);
		header.Resize += delegate
		{
			LayoutHeader();
		};
	}

	private void LayoutHeader()
	{
		tabs.Location = new Point(Ui.S(24), (header.Height - tabs.Height) / 2);
		gear.Location = new Point(header.Width - Ui.S(24) - gear.Width, (header.Height - gear.Height) / 2);
		helpButton.Location = new Point(gear.Left - Ui.S(8) - helpButton.Width, gear.Top);
	}

	// The header's bottom border (the app name and icon are in the title bar).
	private void PaintHeader(object sender, PaintEventArgs e)
	{
		Palette p = Theme.Current;
		Graphics g = e.Graphics;
		using Pen pen = new Pen(p.Border);
		g.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
	}

	// ---------------------------------------------------------------- pages

	private void BuildPages()
	{
		pageHost = new Panel
		{
			Dock = DockStyle.Fill,
			Padding = new Padding(Ui.S(24), Ui.S(20), Ui.S(24), Ui.S(20))
		};
		BuildPackPage();
		BuildUnpackPage();
		BuildConvertPage();
		BuildAtlasPage();
		BuildMergePage();
		BuildValidatorPage();
		BuildBatchPage();
		BuildUtilityPage();
		BuildRenamerPage();
		BuildInjectorPage();
		BuildSettingsPage();
		ApplyStudio();
		pageHost.Controls.Add(pagePack);
		pageHost.Controls.Add(pageUnpack);
		pageHost.Controls.Add(pageConvert);
		pageHost.Controls.Add(pageAtlas);
		pageHost.Controls.Add(pageMerge);
		pageHost.Controls.Add(pageValidator);
		pageHost.Controls.Add(pageBatch);
		pageHost.Controls.Add(pageUtility);
		pageHost.Controls.Add(pageRenamer);
		pageHost.Controls.Add(pageInjector);
		pageHost.Controls.Add(pageSettings);
	}

	private void ShowPage(int index)
	{
		pagePack.Visible = index == 0;
		pageUnpack.Visible = index == 1;
		pageConvert.Visible = index == 2;
		pageAtlas.Visible = index == 3;
		pageMerge.Visible = index == 4;
		pageValidator.Visible = index == 5;
		pageUtility.Visible = index == 6;
		pageRenamer.Visible = index == 7;
		pageBatch.Visible = index == 8;
		pageInjector.Visible = index == 9;
		pageSettings.Visible = index == SettingsPageIndex;
		currentPage = index;
		gear.Active = index == SettingsPageIndex;
		if (index != SettingsPageIndex)
		{
			lastPage = index;
		}
		else
		{
			LayoutSettingsPage();
		}
		int tab = index == SettingsPageIndex ? -1 : index;
		if (tabs.SelectedIndex != tab)
		{
			tabs.SelectedIndex = tab;
		}
	}

	private static TitledCard Card(string title)
	{
		return new TitledCard
		{
			Title = title
		};
	}

	// Small muted caption above a control; names starting with "cap" are styled muted.
	private static Label Caption(string text)
	{
		return new Label
		{
			Name = "cap" + text,
			AutoSize = true,
			Text = text,
			Font = Ui.Small
		};
	}

	// Places a caption and its control at (x, y) and returns the y below them.
	private static int Stack(Label caption, Control control, int x, int y, int width)
	{
		caption.Location = new Point(x, y);
		control.Location = new Point(x, y + Ui.S(20));
		control.Width = width;
		return control.Bottom + Ui.S(14);
	}

	private static object[] OutputFormats => new object[5] { "PNG", "TGA", "TIFF", "BMP", "JPEG" };

	private const string ImageFilter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.tga|All files|*.*";

	// ---------------------------------------------------------------- Pack

	private Label capPreset;

	private Label capFormat;

	private void BuildPackPage()
	{
		pagePack = new Panel
		{
			Dock = DockStyle.Fill
		};
		slotR = new ChannelSlot("Channel R", Color.FromArgb(232, 84, 80));
		slotG = new ChannelSlot("Channel G", Color.FromArgb(108, 196, 92));
		slotB = new ChannelSlot("Channel B", Color.FromArgb(66, 133, 255));
		slotA = new ChannelSlot("Channel A", Color.FromArgb(160, 168, 180));
		ChannelSlot[] array = new ChannelSlot[4] { slotR, slotG, slotB, slotA };
		foreach (ChannelSlot channelSlot in array)
		{
			channelSlot.Changed += delegate
			{
				packedImage = null;
				packResult.Image = null;
				packSaveBtn.Enabled = false;
			};
			channelSlot.MultipleDropped += DropPackFiles;
			pagePack.Controls.Add(channelSlot);
		}
		packResult = new PreviewBox
		{
			EmptyText = "Packed result appears here",
			EmptyHint = "Load channel images above, then press Pack now"
		};
		pagePack.Controls.Add(packResult);
		packCard = Card("Output");
		capPreset = Caption("Preset");
		presetCombo = new ThemedComboBox();
		FillPresetCombo();
		capFormat = Caption("Format");
		formatCombo = new ThemedComboBox();
		formatCombo.Items.AddRange(OutputFormats);
		formatCombo.SelectedIndex = FormatIndex(Settings.Format);
		packProgress = new ThemedProgress();
		packBtn = new FlatButton
		{
			Text = "Pack now",
			Role = FlatButton.ButtonRole.Secondary
		};
		packBtn.Click += async delegate
		{
			await DoPack();
		};
		packSaveBtn = new FlatButton
		{
			Text = "Save packed map",
			Role = FlatButton.ButtonRole.Accent,
			Enabled = false
		};
		packSaveBtn.Click += delegate
		{
			SavePacked();
		};
		packCard.Controls.Add(capPreset);
		packCard.Controls.Add(presetCombo);
		packCard.Controls.Add(capFormat);
		packCard.Controls.Add(formatCombo);
		packCard.Controls.Add(packProgress);
		packCard.Controls.Add(packBtn);
		packCard.Controls.Add(packSaveBtn);
		pagePack.Controls.Add(packCard);
		pagePack.Resize += delegate
		{
			LayoutPackPage();
		};
	}

	private void LayoutPackPage()
	{
		int width = pagePack.Width;
		int height = pagePack.Height;
		int gap = Gap;
		int slotW = (width - gap * 3) / 4;
		int slotH = Math.Max(Ui.S(180), Math.Min(Ui.S(260), (int)(height * 0.42)));
		ChannelSlot[] array = new ChannelSlot[4] { slotR, slotG, slotB, slotA };
		for (int i = 0; i < 4; i++)
		{
			array[i].Location = new Point(i * (slotW + gap), 0);
			array[i].Size = new Size(slotW, slotH);
		}
		int top = slotH + gap;
		int side = SideWidth;
		packCard.Location = new Point(width - side, top);
		packCard.Size = new Size(side, height - top);
		packResult.Location = new Point(0, top);
		packResult.Size = new Size(width - side - gap, height - top);
		int inner = side - Pad * 2;
		int y = Stack(capPreset, presetCombo, Pad, packCard.ContentTop, inner);
		Stack(capFormat, formatCombo, Pad, y, inner);
		int by = packCard.Height - Pad - packSaveBtn.Height;
		packSaveBtn.Location = new Point(Pad, by);
		packSaveBtn.Width = inner;
		packBtn.Location = new Point(Pad, by - Ui.S(8) - packBtn.Height);
		packBtn.Width = inner;
		packProgress.Location = new Point(Pad, packBtn.Top - Ui.S(18));
		packProgress.Width = inner;
	}

	private async Task DoPack()
	{
		if (slotR.SourceImage == null && slotG.SourceImage == null && slotB.SourceImage == null && slotA.SourceImage == null)
		{
			Notifier.Warning("Load at least one channel image first.");
			return;
		}
		packBtn.Enabled = false;
		Progress<int> progress = new Progress<int>(delegate(int v)
		{
			packProgress.Value = v;
		});
		try
		{
			// The slot previews keep painting their bitmaps, so the worker gets its own copies:
			// GDI+ throws "Bitmap region is already locked" if a paint hits a bitmap under LockBits.
			Bitmap r = Snapshot(slotR.SourceImage), g = Snapshot(slotG.SourceImage), b = Snapshot(slotB.SourceImage), a = Snapshot(slotA.SourceImage);
			Bitmap result;
			try
			{
				result = await Task.Run(() => ImageCore.Pack(r, slotR.Pick, g, slotG.Pick, b, slotB.Pick, a, slotA.Pick, progress));
			}
			finally
			{
				r?.Dispose(); g?.Dispose(); b?.Dispose(); a?.Dispose();
			}
			packedImage = result;
			packResult.Image = result;
			packSaveBtn.Enabled = result != null;
			if (result != null)
			{
				Notifier.Success("Packed a " + result.Width + "×" + result.Height + " map.");
			}
		}
		catch (Exception ex)
		{
			Notifier.Error("Packing failed: " + ex.Message);
		}
		finally
		{
			packBtn.Enabled = true;
			packProgress.Value = 0;
		}
	}

	private void SavePacked()
	{
		if (packedImage == null)
		{
			return;
		}
		ImageCore.OutputFormat outputFormat = SelectedFormat(formatCombo);
		using SaveFileDialog saveFileDialog = new SaveFileDialog();
		saveFileDialog.OverwritePrompt = Settings.ConfirmOverwrite;
		saveFileDialog.Filter = FilterFor(outputFormat);
		saveFileDialog.FileName = PackedName() + ImageCore.ExtensionFor(outputFormat);
		if (saveFileDialog.ShowDialog() == DialogResult.OK)
		{
			try
			{
				ImageCore.Save(packedImage, saveFileDialog.FileName, ImageCore.FormatFromExtension(saveFileDialog.FileName, outputFormat));
				Notifier.Success("Saved " + Path.GetFileName(saveFileDialog.FileName));
				OpenOutputFolder(saveFileDialog.FileName);
			}
			catch (Exception ex)
			{
				Notifier.Error("Save failed: " + ex.Message);
			}
		}
	}

	// ---------------------------------------------------------------- Unpack

	private void BuildUnpackPage()
	{
		pageUnpack = new Panel
		{
			Dock = DockStyle.Fill
		};
		unpackCard = Card("Source texture");
		unpackSource = new PreviewBox
		{
			EmptyText = "Drop a packed texture",
			EmptyHint = "or use Load texture",
			AcceptsFiles = true
		};
		unpackSource.FileDropped += LoadUnpackFile;
		unpackLoadBtn = new FlatButton
		{
			Text = "Load texture",
			Role = FlatButton.ButtonRole.Secondary
		};
		unpackLoadBtn.Click += delegate
		{
			LoadUnpack();
		};
		sameFolderChk = new ThemedCheckBox
		{
			Text = "Save next to the source (no dialog)"
		};
		unpackSaveAllBtn = new FlatButton
		{
			Text = "Save all channels",
			Role = FlatButton.ButtonRole.Accent
		};
		unpackSaveAllBtn.Click += delegate
		{
			SaveAllChannels();
		};
		unpackProgress = new ThemedProgress();
		unpackCard.Controls.Add(unpackSource);
		unpackCard.Controls.Add(unpackLoadBtn);
		unpackCard.Controls.Add(unpackProgress);
		unpackCard.Controls.Add(sameFolderChk);
		unpackCard.Controls.Add(unpackSaveAllBtn);
		pageUnpack.Controls.Add(unpackCard);
		viewR = new ChannelView("Channel R", Color.FromArgb(232, 84, 80), "_R");
		viewG = new ChannelView("Channel G", Color.FromArgb(108, 196, 92), "_G");
		viewB = new ChannelView("Channel B", Color.FromArgb(66, 133, 255), "_B");
		viewA = new ChannelView("Channel A", Color.FromArgb(160, 168, 180), "_A");
		ChannelView[] array = new ChannelView[4] { viewR, viewG, viewB, viewA };
		foreach (ChannelView value in array)
		{
			pageUnpack.Controls.Add(value);
		}
		pageUnpack.Resize += delegate
		{
			LayoutUnpackPage();
		};
	}

	private void LayoutUnpackPage()
	{
		int width = pageUnpack.Width;
		int height = pageUnpack.Height;
		int side = SideWidth;
		int inner = side - Pad * 2;
		unpackCard.Location = new Point(0, 0);
		unpackCard.Size = new Size(side, height);
		int by = unpackCard.Height - Pad - unpackSaveAllBtn.Height;
		unpackSaveAllBtn.Location = new Point(Pad, by);
		unpackSaveAllBtn.Width = inner;
		sameFolderChk.Location = new Point(Pad, by - Ui.S(10) - sameFolderChk.Height);
		sameFolderChk.Width = inner;
		unpackLoadBtn.Location = new Point(Pad, sameFolderChk.Top - Ui.S(18) - unpackLoadBtn.Height);
		unpackLoadBtn.Width = inner;
		unpackProgress.Location = new Point(Pad, unpackLoadBtn.Top - Ui.S(16));
		unpackProgress.Width = inner;
		int top = unpackCard.ContentTop;
		unpackSource.Location = new Point(Pad, top);
		unpackSource.Size = new Size(inner, Math.Max(Ui.S(80), unpackProgress.Top - Ui.S(12) - top));
		int gx = side + Gap;
		int gw = (width - gx - Gap) / 2;
		int gh = (height - Gap) / 2;
		ChannelView[] array = new ChannelView[4] { viewR, viewG, viewB, viewA };
		for (int i = 0; i < 4; i++)
		{
			array[i].Location = new Point(gx + i % 2 * (gw + Gap), i / 2 * (gh + Gap));
			array[i].Size = new Size(gw, gh);
		}
	}

	private static Bitmap Snapshot(Bitmap bmp)
	{
		return bmp == null ? null : ImageCore.CloneArgb32(bmp);
	}

	private void LoadUnpack()
	{
		using OpenFileDialog openFileDialog = new OpenFileDialog();
		openFileDialog.Filter = ImageFilter;
		if (openFileDialog.ShowDialog() == DialogResult.OK)
		{
			LoadUnpackFile(openFileDialog.FileName);
		}
	}

	private async void LoadUnpackFile(string path)
	{
		try
		{
			Bitmap src = ImageCore.Load(path);
			unpackPath = path;
			unpackSource.Image = src;
			unpackSource.InfoText = src.Width + "×" + src.Height;
			Progress<int> progress = new Progress<int>(delegate(int v)
			{
				unpackProgress.Value = v;
			});
			// unpackSource paints src while the worker runs, so split a copy (see DoPack).
			Bitmap work = Snapshot(src);
			Bitmap[] outs = await Task.Run(delegate
			{
				using (work)
				{
					ImageCore.Split(work, forceOpaqueAlpha: true, out var outR, out var outG, out var outB, out var outA, progress);
					return new Bitmap[4] { outR, outG, outB, outA };
				}
			});
			viewR.SetImage(outs[0], path);
			viewG.SetImage(outs[1], path);
			viewB.SetImage(outs[2], path);
			viewA.SetImage(outs[3], path);
			Notifier.Info("Split " + Path.GetFileName(path) + " into 4 channels.");
		}
		catch (Exception ex)
		{
			Notifier.Error("Couldn't load or split: " + ex.Message);
		}
		finally
		{
			unpackProgress.Value = 0;
		}
	}

	private void SaveAllChannels()
	{
		if (!viewR.HasImage)
		{
			Notifier.Warning("Load a texture to split first.");
			return;
		}
		bool autoSameFolder = sameFolderChk.Checked;
		ChannelView[] array = new ChannelView[4] { viewR, viewG, viewB, viewA };
		if (autoSameFolder && unpackPath != null)
		{
			string dir = Path.GetDirectoryName(unpackPath);
			string stem = Path.GetFileNameWithoutExtension(unpackPath);
			if (!ConfirmReplace(array.Select(v => Path.Combine(dir, stem + v.Suffix + ".png"))))
			{
				return;
			}
		}
		foreach (ChannelView channelView in array)
		{
			channelView.Save(autoSameFolder);
		}
		if (autoSameFolder && unpackPath != null)
		{
			Notifier.Success("Saved 4 channels next to " + Path.GetFileName(unpackPath));
			OpenOutputFolder(Path.Combine(Path.GetDirectoryName(unpackPath), Path.GetFileNameWithoutExtension(unpackPath) + viewR.Suffix + ".png"));
		}
	}

	// ---------------------------------------------------------------- Renamer

	private void BuildRenamerPage()
	{
		pageRenamer = new Panel
		{
			Dock = DockStyle.Fill
		};
		renameRulesCard = Card("Rename rules");
		renamePreviewCard = Card("Preview");
		dirField = new LabeledField("Folder");
		dirField.Box.ReadOnly = true;
		browseBtn = new FlatButton
		{
			Text = "Browse",
			Role = FlatButton.ButtonRole.Secondary
		};
		browseBtn.Click += delegate
		{
			BrowseFolder();
		};
		searchField = new LabeledField("Search");
		replaceField = new LabeledField("Replace with");
		prefixField = new LabeledField("Prefix");
		suffixField = new LabeledField("Suffix");
		digitsField = new LabeledField("Increment index (digits, 0 = off)");
		digitsField.Value = "0";
		recurseChk = new ThemedCheckBox
		{
			Text = "Include subfolders"
		};
		keepExtChk = new ThemedCheckBox
		{
			Text = "Keep file extension",
			Checked = true
		};
		LabeledField[] array = new LabeledField[5] { searchField, replaceField, prefixField, suffixField, digitsField };
		foreach (LabeledField labeledField in array)
		{
			labeledField.ValueChanged += delegate
			{
				RefreshRenamePreview();
			};
		}
		recurseChk.CheckedChanged += delegate
		{
			RefreshRenamePreview();
		};
		keepExtChk.CheckedChanged += delegate
		{
			RefreshRenamePreview();
		};
		renamePreview = new RenamePreviewList();
		renameStatus = new Label
		{
			AutoSize = false,
			Text = "",
			Font = Ui.Small,
			AutoEllipsis = true,
			TextAlign = ContentAlignment.MiddleLeft
		};
		renameBtn = new FlatButton
		{
			Text = "Rename files",
			Role = FlatButton.ButtonRole.Accent
		};
		renameBtn.Click += delegate
		{
			DoRename();
		};
		renameRulesCard.Controls.Add(dirField);
		renameRulesCard.Controls.Add(browseBtn);
		foreach (LabeledField field in array)
		{
			renameRulesCard.Controls.Add(field);
		}
		renameRulesCard.Controls.Add(recurseChk);
		renameRulesCard.Controls.Add(keepExtChk);
		renamePreviewCard.Controls.Add(renamePreview);
		renamePreviewCard.Controls.Add(renameStatus);
		renamePreviewCard.Controls.Add(renameBtn);
		pageRenamer.Controls.Add(renameRulesCard);
		pageRenamer.Controls.Add(renamePreviewCard);
		pageRenamer.Resize += delegate
		{
			LayoutRenamerPage();
		};
	}

	private void LayoutRenamerPage()
	{
		int width = pageRenamer.Width;
		int height = pageRenamer.Height;
		int side = Ui.S(360);
		int inner = side - Pad * 2;
		renameRulesCard.Location = new Point(0, 0);
		renameRulesCard.Size = new Size(side, height);
		int y = renameRulesCard.ContentTop;
		int browseW = Ui.S(96);
		dirField.Location = new Point(Pad, y);
		dirField.Width = inner - browseW - Ui.S(8);
		browseBtn.Size = new Size(browseW, Ui.S(34));
		browseBtn.Location = new Point(Pad + inner - browseW, y + Ui.S(20));
		y += dirField.Height + Ui.S(4);
		LabeledField[] array = new LabeledField[5] { searchField, replaceField, prefixField, suffixField, digitsField };
		foreach (LabeledField labeledField in array)
		{
			labeledField.Location = new Point(Pad, y);
			labeledField.Width = inner;
			y += labeledField.Height + Ui.S(4);
		}
		recurseChk.Location = new Point(Pad, y + Ui.S(4));
		recurseChk.Width = inner;
		keepExtChk.Location = new Point(Pad, recurseChk.Bottom + Ui.S(4));
		keepExtChk.Width = inner;
		int px = side + Gap;
		renamePreviewCard.Location = new Point(px, 0);
		renamePreviewCard.Size = new Size(width - px, height);
		int pin = renamePreviewCard.Width - Pad * 2;
		int by = height - Pad - renameBtn.Height;
		renameBtn.Width = Ui.S(180);
		renameBtn.Location = new Point(renamePreviewCard.Width - Pad - renameBtn.Width, by);
		renameStatus.Location = new Point(Pad, by);
		renameStatus.Size = new Size(pin - renameBtn.Width - Ui.S(12), renameBtn.Height);
		renamePreview.Location = new Point(Pad, renamePreviewCard.ContentTop);
		renamePreview.Size = new Size(pin, by - Ui.S(12) - renamePreviewCard.ContentTop);
	}

	private void BrowseFolder()
	{
		using FolderBrowserDialog folderBrowserDialog = new FolderBrowserDialog();
		if (folderBrowserDialog.ShowDialog() == DialogResult.OK)
		{
			dirField.Value = folderBrowserDialog.SelectedPath;
			RefreshRenamePreview();
		}
	}

	private RenameEngine.Rule CurrentRule()
	{
		int.TryParse(digitsField.Value.Trim(), out var result);
		if (result < 0)
		{
			result = 0;
		}
		RenameEngine.Rule rule = new RenameEngine.Rule();
		rule.Search = searchField.Value;
		rule.Replace = replaceField.Value;
		rule.Prefix = prefixField.Value;
		rule.Suffix = suffixField.Value;
		rule.Digits = result;
		rule.KeepExtension = keepExtChk.Checked;
		rule.IncludeSubfolders = recurseChk.Checked;
		rule.SortByName = true;
		return rule;
	}

	private void RefreshRenamePreview()
	{
		string value = dirField.Value;
		if (string.IsNullOrEmpty(value) || !Directory.Exists(value))
		{
			renamePreview.SetRows(null);
			renameStatus.Text = "";
			currentPlan = null;
			return;
		}
		currentPlan = RenameEngine.Plan(value, CurrentRule());
		List<RenamePreviewList.Row> list = new List<RenamePreviewList.Row>();
		int num = 0;
		int num2 = 0;
		foreach (RenameEngine.Item item in currentPlan)
		{
			if (item.Changed)
			{
				num++;
			}
			if (!string.IsNullOrEmpty(item.Warning))
			{
				num2++;
			}
			list.Add(new RenamePreviewList.Row
			{
				Left = item.OldName,
				Right = ((!string.IsNullOrEmpty(item.Warning)) ? (item.NewName + "  (" + item.Warning + ")") : item.NewName),
				Warn = !string.IsNullOrEmpty(item.Warning),
				Changed = item.Changed
			});
		}
		renamePreview.SetRows(list);
		renameStatus.Text = currentPlan.Count + " files • " + num + " will change" + ((num2 <= 0) ? "" : (" • " + num2 + " warning" + ((num2 != 1) ? "s" : "")));
		renameStatus.ForeColor = ((num2 <= 0) ? Theme.Current.TextMuted : Theme.Current.Danger);
	}

	private void DoRename()
	{
		if (currentPlan == null || currentPlan.Count == 0)
		{
			Notifier.Warning("Pick a folder first.");
			return;
		}
		int count = currentPlan.FindAll((RenameEngine.Item i) => i.Changed).Count;
		if (count == 0)
		{
			Notifier.Info("These settings don't change any file names.");
			return;
		}
		int count2 = currentPlan.FindAll((RenameEngine.Item i) => !string.IsNullOrEmpty(i.Warning)).Count;
		string text = "Rename " + count + " file(s)?";
		if (count2 > 0)
		{
			text = text + "\n\n" + count2 + " have warnings (name collisions) and will be skipped.";
		}
		if (MessageBox.Show(text, "Confirm rename", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK)
		{
			List<string> errors;
			int num = RenameEngine.Apply(currentPlan, force: false, out errors);
			RefreshRenamePreview();
			if (errors.Count > 0)
			{
				Notifier.Warning(num + " file(s) renamed, " + errors.Count + " failed: " + string.Join("; ", errors.ToArray()));
			}
			else
			{
				Notifier.Success(num + " file(s) renamed.");
			}
		}
	}

	// ---------------------------------------------------------------- Injector

	private Label capShader;

	private Label capSoftware;

	private ThemedComboBox softwareCombo;

	// Pack AO, Roughness and Metallic into one ORM texture and send that.
	private ThemedCheckBox ormChk;

	private Label injectorDropHint;

	private List<InjectorTarget> injectorTargets;

	private InjectorTarget Target => injectorTargets[Math.Max(0, softwareCombo.SelectedIndex)];

	private bool IsBlender => softwareCombo != null && Target.Kind == InjectorTarget.TargetKind.Blender;

	private void SelectTarget(InjectorTarget.TargetKind kind)
	{
		int i = injectorTargets.FindIndex(t => t.Kind == kind);
		if (i >= 0)
		{
			softwareCombo.SelectedIndex = i;
		}
	}

	private void BuildInjectorPage()
	{
		pageInjector = new Panel
		{
			Dock = DockStyle.Fill
		};
		injectorMapsCard = Card("Texture maps");
		injectorMaterialCard = Card("Material");
		slotRows = new Dictionary<MapType, MapSlotRow>();
		injectorSlots = new SlotList();
		injectorMapsCard.Controls.Add(injectorSlots);
		MapType[] array = (MapType[])Enum.GetValues(typeof(MapType));
		foreach (MapType mapType in array)
		{
			MapSlotRow mapSlotRow = new MapSlotRow(mapType);
			mapSlotRow.Changed += delegate
			{
				OnInjectorChanged();
			};
			mapSlotRow.MultipleDropped += AutoSortInjectorFiles;
			slotRows[mapType] = mapSlotRow;
			injectorSlots.Controls.Add(mapSlotRow);
		}
		ormSectionCap = new Label
		{
			Name = "capOrmSection",
			AutoSize = false,
			Font = Ui.Small,
			Text = "Packed ORM (AO in red, Roughness in green, Metallic in blue). When loaded it is sent as is, and the AO, Roughness and Metallic slots are ignored."
		};
		injectorSlots.Controls.Add(ormSectionCap);
		injectorDropHint = new Label
		{
			Name = "capInjectorDrop",
			AutoSize = false,
			Font = Ui.Small,
			Text = "Drop several files at once (on the card or any slot) to sort them by suffix, using the suffixes in Settings > Naming. Files that match no slot are left out."
		};
		injectorMapsCard.Controls.Add(injectorDropHint);
		injectorMapsCard.AllowDrop = true;
		injectorMapsCard.DragEnter += AtlasDragEnter;
		injectorMapsCard.DragDrop += delegate(object sender, DragEventArgs e)
		{
			if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
			{
				AutoSortInjectorFiles(files);
			}
		};
		capSoftware = Caption("Software");
		softwareCombo = new ThemedComboBox();
		injectorTargets = InjectorTarget.All();
		softwareCombo.Items.AddRange(injectorTargets.Select(t => (object)t.Name).ToArray());
		softwareCombo.SelectedIndex = 0;
		softwareCombo.SelectedIndexChanged += delegate
		{
			OnSoftwareChanged();
		};
		capShader = Caption("Shader type");
		shaderCombo = new ThemedComboBox();
		ormChk = new ThemedCheckBox
		{
			Text = "Import as ORM (pack AO, Rough, Metal)",
			Checked = Settings.InjectorOrm
		};
		ormChk.CheckedChanged += delegate
		{
			Settings.InjectorOrm = ormChk.Checked;
			Settings.Save();
			injectorStatus.ForeColor = Theme.Current.TextMuted;
			injectorStatus.Text = InjectorHint();
		};
		materialNameField = new LabeledField("Material name (derived)");
		materialNameField.Box.ReadOnly = true;
		materialNameField.Value = Settings.MaterialPrefix + "material";
		injectorClearBtn = new FlatButton
		{
			Text = "Clear",
			Role = FlatButton.ButtonRole.Secondary
		};
		injectorClearBtn.Click += delegate
		{
			ClearInjector();
		};
		injectBtn = new FlatButton
		{
			Text = "Export preset",
			Role = FlatButton.ButtonRole.Accent
		};
		injectBtn.Click += delegate
		{
			ExportPreset();
		};
		injectorStatus = new Label
		{
			AutoSize = false,
			Text = InjectorHint(),
			Font = Ui.Small
		};
		int start = injectorTargets.FindIndex(t => t.IsDefault);
		softwareCombo.SelectedIndex = start >= 0 ? start : Math.Max(0, injectorTargets.FindIndex(t => t.Kind == (Settings.BlenderDefault ? InjectorTarget.TargetKind.Blender : InjectorTarget.TargetKind.Maya)));
		OnSoftwareChanged();
		injectorMaterialCard.Controls.Add(capSoftware);
		injectorMaterialCard.Controls.Add(softwareCombo);
		injectorMaterialCard.Controls.Add(capShader);
		injectorMaterialCard.Controls.Add(shaderCombo);
		injectorMaterialCard.Controls.Add(ormChk);
		injectorMaterialCard.Controls.Add(materialNameField);
		injectorMaterialCard.Controls.Add(injectorStatus);
		injectorMaterialCard.Controls.Add(injectorClearBtn);
		injectorMaterialCard.Controls.Add(injectBtn);
		pageInjector.Controls.Add(injectorMapsCard);
		pageInjector.Controls.Add(injectorMaterialCard);
		pageInjector.Resize += delegate
		{
			LayoutInjectorPage();
		};
	}

	private void LayoutInjectorPage()
	{
		if (slotRows == null)
		{
			return;
		}
		int width = pageInjector.Width;
		int height = pageInjector.Height;
		int side = SideWidth;
		int mapsW = Math.Min(width - side - Gap, Ui.S(720));
		injectorMapsCard.Location = new Point(0, 0);
		injectorMapsCard.Size = new Size(mapsW, height);
		int inner = mapsW - Pad * 2;
		// Built-in maps, the studio's own, then the packed ORM in its own section. They scroll when the custom
		// maps no longer fit; the hint stays in place.
		int y = injectorMapsCard.ContentTop;
		ormSectionCap.Height = Ui.S(34);
		List<KeyValuePair<Control, int>> items = SlotItems(MaterialPreset.Slots.Where(m => m != MapType.ORM).Select(m => slotRows[m]), Ui.S(4));
		items[items.Count - 1] = new KeyValuePair<Control, int>(items[items.Count - 1].Key, Ui.S(16));
		items.Add(new KeyValuePair<Control, int>(ormSectionCap, Ui.S(4)));
		items.Add(new KeyValuePair<Control, int>(slotRows[MapType.ORM], 0));
		int wanted = items.Sum(i => i.Key.Height + i.Value);
		injectorSlots.Bounds = new Rectangle(Pad, y, inner, Math.Min(wanted, height - y - Ui.S(62)));
		injectorSlots.Arrange(items);
		injectorDropHint.Location = new Point(Pad, injectorSlots.Bottom + Ui.S(14));
		injectorDropHint.Size = new Size(inner, Ui.S(36));
		int mx = mapsW + Gap;
		int mw = Math.Max(side, width - mx);
		injectorMaterialCard.Location = new Point(mx, 0);
		injectorMaterialCard.Size = new Size(mw, height);
		int min = mw - Pad * 2;
		int my = Stack(capSoftware, softwareCombo, Pad, injectorMaterialCard.ContentTop, min);
		my = Stack(capShader, shaderCombo, Pad, my, min);
		ormChk.Location = new Point(Pad, my - Ui.S(4));
		ormChk.Width = min;
		my = ormChk.Bottom + Ui.S(12);
		materialNameField.Location = new Point(Pad, my);
		materialNameField.Width = min;
		injectorStatus.Location = new Point(Pad, materialNameField.Bottom + Ui.S(10));
		injectorStatus.Size = new Size(min, Ui.S(72));
		int by = height - Pad - injectBtn.Height;
		injectBtn.Location = new Point(Pad, by);
		injectBtn.Width = min;
		injectorClearBtn.Location = new Point(Pad, by - Ui.S(8) - injectorClearBtn.Height);
		injectorClearBtn.Width = min;
	}

	private Dictionary<MapType, string> CurrentMaps()
	{
		Dictionary<MapType, string> dictionary = new Dictionary<MapType, string>();
		foreach (KeyValuePair<MapType, MapSlotRow> slotRow in slotRows)
		{
			if (!string.IsNullOrEmpty(slotRow.Value.FilePath) && (!MaterialPreset.IsCustom(slotRow.Key) || CustomMaps.InUse(MaterialPreset.KindOf(slotRow.Key))))
			{
				dictionary[slotRow.Key] = slotRow.Value.FilePath;
			}
		}
		return dictionary;
	}

	// Puts each dropped file in the slot its suffix names (Settings > Naming). Files that match no slot
	// (or a second file for a slot already filled by this drop) are left out and listed.
	private void AutoSortInjectorFiles(string[] files)
	{
		List<string> assigned = new List<string>();
		List<string> skipped = new List<string>();
		HashSet<MapType> filled = new HashSet<MapType>();
		foreach (string f in files.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
		{
			MapType? slot = null;
			if (File.Exists(f) && AtlasCore.Detect(f, out var map, out _))
			{
				slot = map switch
				{
					AtlasCore.Map.Albedo => MapType.Albedo,
					AtlasCore.Map.Roughness => MapType.Roughness,
					AtlasCore.Map.Metallic => MapType.Metallic,
					AtlasCore.Map.Normal => MapType.Normal,
					AtlasCore.Map.AO => MapType.AO,
					AtlasCore.Map.Opacity => MapType.Opacity,
					AtlasCore.Map.Emissive => MapType.Emission,
					AtlasCore.Map.ORM => MapType.ORM,
					_ when map >= AtlasCore.Map.User0 => MapType.User0 + (map - AtlasCore.Map.User0),
					_ => null,
				};
			}
			if (slot == null || filled.Contains(slot.Value))
			{
				skipped.Add(Path.GetFileName(f));
				continue;
			}
			filled.Add(slot.Value);
			slotRows[slot.Value].SetPath(f);
			assigned.Add(MaterialPreset.Label(slot.Value));
		}
		if (assigned.Count == 0)
		{
			Notifier.Warning("No file matched a map suffix (Settings > Naming): " + string.Join(", ", skipped));
		}
		else
		{
			string count = "Assigned " + assigned.Count + (assigned.Count == 1 ? " map" : " maps") + " by suffix.";
			if (skipped.Count > 0)
			{
				Notifier.Info(count + " Not assigned: " + string.Join(", ", skipped));
			}
			else
			{
				Notifier.Success(count);
			}
		}
	}

	private void OnInjectorChanged()
	{
		materialNameField.Value = MaterialPreset.DeriveMaterialName(CurrentMaps());
		UpdateOrmState();
	}

	private bool OrmLoaded => !string.IsNullOrEmpty(slotRows[MapType.ORM].FilePath);

	// A loaded ORM map replaces AO, Roughness and Metallic: those rows are muted (their files are kept
	// in case the ORM is cleared) and there is nothing left for Import as ORM to pack.
	private void UpdateOrmState()
	{
		if (slotRows == null || ormChk == null)
		{
			return;
		}
		bool orm = OrmLoaded;
		foreach (KeyValuePair<MapType, MapSlotRow> slotRow in slotRows)
		{
			slotRow.Value.IgnoredNote = orm && MaterialPreset.IsOrmInput(slotRow.Key) ? "ignored, ORM loaded" : null;
		}
		ormChk.Enabled = !orm;
		if (injectorStatus != null)
		{
			injectorStatus.ForeColor = Theme.Current.TextMuted;
			injectorStatus.Text = InjectorHint();
		}
	}

	private void ClearInjector()
	{
		foreach (KeyValuePair<MapType, MapSlotRow> slotRow in slotRows)
		{
			slotRow.Value.Clear();
		}
		shaderCombo.SelectedIndex = 0;
		materialNameField.Value = Settings.MaterialPrefix + "material";
	}

	private string InjectorHint()
	{
		InjectorTarget target = Target;
		if (target.Kind == InjectorTarget.TargetKind.Custom)
		{
			string path = MaterialPreset.ForwardSlashes(target.OutputPath(materialNameField?.Value ?? "material"));
			return "Writes " + path + " for " + target.Name + (target.HasCommand ? ", then runs its import command." : ".") + (slotRows != null && OrmLoaded ? " Sends the loaded ORM map." : "");
		}
		MaterialPreset.Software software = (IsBlender ? MaterialPreset.Software.Blender : MaterialPreset.Software.Maya);
		string text = (IsBlender ? "the Blender add-on (Injector_Blender.py)" : "the Maya importer (Injector.py)");
		string orm = slotRows != null && OrmLoaded ? " Sends the loaded ORM map." : ormChk != null && ormChk.Checked ? " AO, Roughness and Metallic are packed into " + Settings.TexturePrefix + "<name>" + Settings.Primary(Settings.MapKind.ORM) + ".png next to the roughness map." : "";
		return "Writes " + MaterialPreset.DisplayPath(software) + " for " + text + "." + orm;
	}

	private void OnSoftwareChanged()
	{
		shaderCombo.SelectedIndex = -1;
		shaderCombo.Items.Clear();
		shaderCombo.Items.AddRange(Target.Shaders.Select(x => (object)x.Key).ToArray());
		shaderCombo.SelectedIndex = 0;
		shaderCombo.Enabled = shaderCombo.Items.Count > 1;
		UpdateOrmState();
		LayoutInjectorPage();
	}

	private async void ExportPreset()
	{
		Dictionary<MapType, string> dictionary = CurrentMaps();
		if (dictionary.Count == 0)
		{
			Notifier.Warning("Assign at least one texture map first.");
			return;
		}
		InjectorTarget target = Target;
		string shaderType = target.Shaders[Math.Max(0, shaderCombo.SelectedIndex)].Value;
		string text = MaterialPreset.DeriveMaterialName(dictionary);
		string message = text + " exported " + DateTime.Now.ToString("yyyy-MM-dd HH:mm");
		string ormPath = null;
		if (OrmLoaded)
		{
			// A packed ORM was loaded: send it and drop the separate AO, Roughness and Metallic maps.
			dictionary = MaterialPreset.WithoutOrmInputs(dictionary);
		}
		else if (ormChk.Checked)
		{
			if (MaterialPreset.HasOrmInputs(dictionary))
			{
				ormPath = MaterialPreset.OrmPath(dictionary, text);
				if (!ConfirmReplace(new string[1] { ormPath }))
				{
					return;
				}
				Dictionary<MapType, string> inputs = dictionary;
				injectBtn.Enabled = false;
				try
				{
					await Task.Run(() => MaterialPreset.PackOrm(inputs, ormPath));
				}
				catch (Exception ex)
				{
					injectorStatus.ForeColor = Theme.Current.Danger;
					injectorStatus.Text = "Packing ORM failed: " + ex.Message;
					Notifier.Error("Couldn't pack the ORM texture: " + ex.Message);
					return;
				}
				finally
				{
					injectBtn.Enabled = true;
				}
				dictionary = MaterialPreset.WithoutOrmInputs(dictionary);
			}
			else
			{
				Notifier.Info("No AO, Roughness or Metallic map to pack; exported without ORM.");
			}
		}
		try
		{
			string path = target.Write(message, text, shaderType, dictionary, ormPath);
			injectorStatus.ForeColor = Theme.Current.TextMuted;
			injectorStatus.Text = "Wrote " + MaterialPreset.ForwardSlashes(path) + (ormPath == null ? "" : " and " + Path.GetFileName(ormPath));
			Notifier.Success("Exported the " + text + " preset for " + target.Name + ".");
			if (target.HasCommand)
			{
				await RunInjectorCommand(target, text, path);
			}
		}
		catch (Exception ex)
		{
			injectorStatus.ForeColor = Theme.Current.Danger;
			injectorStatus.Text = "Export failed: " + ex.Message;
			Notifier.Error("Couldn't write the preset: " + ex.Message);
		}
	}

	// Runs a studio target's import command. A command comes from a shared file, so each PC confirms it once.
	private async Task RunInjectorCommand(InjectorTarget target, string material, string preset)
	{
		if (!target.IsTrusted)
		{
			string ask = target.Name + " runs this command after each export:\n\n" + target.CommandText + "\n\nIt comes from " + Studio.SourcePath + ".\n\nAllow it on this PC? You are asked again if the command or its script changes.";
			if (MessageBox.Show(this, ask, "Run import command", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
			{
				Notifier.Info("Exported the preset. The import command was not run.");
				return;
			}
			target.Trust();
		}
		injectBtn.Enabled = false;
		try
		{
			string output = "";
			int code = await Task.Run(() => target.RunCommand(material, preset, out output));
			string last = output.Split('\n').LastOrDefault()?.Trim() ?? "";
			if (code == 0)
			{
				Notifier.Success(last.Length > 0 ? target.Name + ": " + last : target.Name + " imported " + material + ".");
			}
			else
			{
				Notifier.Error(target.Name + "'s import command failed (code " + code + ")" + (last.Length > 0 ? ": " + last : "."));
			}
		}
		catch (Exception ex)
		{
			Notifier.Error("Couldn't run " + target.Name + "'s import command: " + ex.Message);
		}
		finally
		{
			injectBtn.Enabled = true;
		}
	}

	// ---------------------------------------------------------------- shared

	private static ImageCore.OutputFormat SelectedFormat(ThemedComboBox combo)
	{
		return combo.SelectedIndex switch
		{
			1 => ImageCore.OutputFormat.Tga,
			2 => ImageCore.OutputFormat.Tiff,
			3 => ImageCore.OutputFormat.Bmp,
			4 => ImageCore.OutputFormat.Jpeg,
			_ => ImageCore.OutputFormat.Png,
		};
	}

	private static string FilterFor(ImageCore.OutputFormat fmt)
	{
		return fmt switch
		{
			ImageCore.OutputFormat.Tga => "Targa|*.tga",
			ImageCore.OutputFormat.Tiff => "TIFF|*.tif",
			ImageCore.OutputFormat.Bmp => "Bitmap|*.bmp",
			ImageCore.OutputFormat.Jpeg => "JPEG|*.jpg",
			_ => "PNG|*.png",
		};
	}

	private void ApplyTheme()
	{
		Palette current = Theme.Current;
		BackColor = current.AppBackground;
		header.BackColor = current.Surface;
		pageHost.BackColor = current.AppBackground;
		Panel[] array = new Panel[11] { pagePack, pageUnpack, pageConvert, pageAtlas, pageMerge, pageValidator, pageBatch, pageUtility, pageRenamer, pageInjector, pageSettings };
		foreach (Panel panel in array)
		{
			panel.BackColor = current.AppBackground;
		}
		StyleLabels(this, current);
		ThemeAll(this, current);
		Ui.ApplyWindowFrame(this, current);
		LayoutHeader();
		LayoutPackPage();
		LayoutUnpackPage();
		LayoutConvertPage();
		LayoutAtlasPage();
		LayoutMergePage();
		LayoutValidatorPage();
		LayoutBatchPage();
		LayoutUtilityPage();
		LayoutRenamerPage();
		LayoutInjectorPage();
		LayoutSettingsPage();
		Invalidate(invalidateChildren: true);
	}

	private void StyleLabels(Control c, Palette p)
	{
		if (c is LabeledField)
		{
			return;
		}
		foreach (Control control in c.Controls)
		{
			// Batch channel letters keep their channel colour.
			if (control is Label label && !(control is LinkLabel) && label.Name != "bpChannel")
			{
				bool muted = label.Name.StartsWith("cap") || label == injectorStatus || label == renameStatus || label == cvStatus;
				label.ForeColor = muted ? p.TextMuted : p.Text;
				label.BackColor = Color.Transparent;
			}
			StyleLabels(control, p);
		}
	}

	private void ThemeAll(Control c, Palette p)
	{
		foreach (Control control in c.Controls)
		{
			if (control is IThemeable themeable)
			{
				themeable.ApplyTheme(p);
			}
			ThemeAll(control, p);
		}
	}
}
