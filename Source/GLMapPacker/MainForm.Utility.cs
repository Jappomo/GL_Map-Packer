using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GLMapPacker;

// "Utility" tab: quick one-image operations that stack (Apply runs on the current result).
// Adjust: flips and invert. Edit size: tiling, resize, upscale (AI or filters) and fill alpha.
public partial class MainForm
{
	private static readonly int[] UtilSides = new int[6] { 256, 512, 1024, 2048, 4096, 8192 };

	private TitledCard utilCard;

	private PreviewBox utilPreview;

	private FlatButton utilLoadBtn;

	private FlatButton utilApplyBtn;

	private FlatButton utilSaveBtn;

	private ThemedComboBox utilOpCombo;

	private ThemedComboBox utilFormatCombo;

	private Bitmap utilImage;

	private Bitmap utilOriginal;

	private string utilPath;

	private Label capTool;

	private SegmentedToggle utilToolToggle;

	private Label capOperation;

	private Label capUtilFormat;

	private Label utilHint;

	private ThemedProgress utilProgress;

	private bool utilBusy;

	// Tiling
	private Panel utilPanelTile;

	private ThemedSlider utilTilesX;

	private ThemedSlider utilTilesY;

	private ThemedCheckBox utilKeepSizeChk;

	private ThemedCheckBox utilOffsetChk;

	// Resize
	private Panel utilPanelResize;

	private Label capUtilSide;

	private ThemedComboBox utilSideCombo;

	private LabeledField utilWidthField;

	private LabeledField utilHeightField;

	private ThemedCheckBox utilAspectChk;

	private Label capUtilFilter;

	private ThemedComboBox utilFilterCombo;

	private bool utilSyncingSize;

	// Upscale
	private Panel utilPanelUpscale;

	private Label capUtilFactor;

	private SegmentedToggle utilFactorToggle;

	private Label capUtilMethod;

	private ThemedComboBox utilMethodCombo;

	private Label utilAiStatus;

	private FlatButton utilAiDownloadBtn;

	// Fill alpha
	private Panel utilPanelAlpha;

	private ThemedSlider utilAlphaSlider;

	private Label utilAlphaHint;

	private static readonly string[] AdjustOps = new string[4] { "Flip Y (normal map: OpenGL <-> DirectX)", "Flip vertical (whole image)", "Flip horizontal (whole image)", "Invert RGB" };

	private static readonly string[] SizeOps = new string[4] { "Tiling", "Resize", "Upscale", "Fill alpha" };

	private bool UtilEditSize => utilToolToggle.SelectedIndex == 1;

	private void BuildUtilityPage()
	{
		pageUtility = new Panel
		{
			Dock = DockStyle.Fill
		};
		utilPreview = new PreviewBox
		{
			EmptyText = "Drop a texture to process",
			EmptyHint = "After Apply, drag the divider to compare",
			AcceptsFiles = true,
			CompareLabel = "Original",
			ImageLabel = "Result"
		};
		utilPreview.FileDropped += LoadUtilFile;
		utilCard = Card("Operation");
		capTool = Caption("Tool");
		utilToolToggle = new SegmentedToggle
		{
			Options = new string[2] { "Adjust", "Edit size" }
		};
		utilToolToggle.SelectedIndexChanged += delegate
		{
			FillUtilOps();
		};
		capOperation = Caption("Operation");
		utilOpCombo = new ThemedComboBox();
		utilOpCombo.SelectedIndexChanged += delegate
		{
			ShowUtilOptions();
		};
		BuildUtilOptionPanels();
		capUtilFormat = Caption("Format");
		utilFormatCombo = new ThemedComboBox();
		utilFormatCombo.Items.AddRange(OutputFormats);
		utilFormatCombo.SelectedIndex = FormatIndex(Settings.Format);
		utilLoadBtn = new FlatButton
		{
			Text = "Load texture",
			Role = FlatButton.ButtonRole.Secondary
		};
		utilLoadBtn.Click += delegate
		{
			LoadUtil();
		};
		utilApplyBtn = new FlatButton
		{
			Text = "Apply",
			Role = FlatButton.ButtonRole.Secondary,
			Enabled = false
		};
		utilApplyBtn.Click += async delegate
		{
			await ApplyUtil();
		};
		utilSaveBtn = new FlatButton
		{
			Text = "Save result",
			Role = FlatButton.ButtonRole.Accent,
			Enabled = false
		};
		utilSaveBtn.Click += delegate
		{
			SaveUtil();
		};
		utilHint = new Label
		{
			Name = "capHint",
			AutoSize = false,
			Text = "Operations stack: Apply runs on the current result. Load the file again to start over.",
			Font = Ui.Small
		};
		utilProgress = new ThemedProgress();
		utilCard.Controls.AddRange(new Control[15] { capTool, utilToolToggle, capOperation, utilOpCombo, utilPanelTile, utilPanelResize, utilPanelUpscale, utilPanelAlpha, capUtilFormat, utilFormatCombo, utilHint, utilProgress, utilLoadBtn, utilApplyBtn, utilSaveBtn });
		pageUtility.Controls.Add(utilCard);
		pageUtility.Controls.Add(utilPreview);
		pageUtility.Resize += delegate
		{
			LayoutUtilityPage();
		};
		FillUtilOps();
	}

	private static Panel UtilPanel(params Control[] controls)
	{
		Panel p = new Panel
		{
			BackColor = Color.Transparent,
			Visible = false
		};
		p.Controls.AddRange(controls);
		return p;
	}

	private void BuildUtilOptionPanels()
	{
		utilTilesX = new ThemedSlider("Tiles across", 1.0, 8.0, 2.0, 0)
		{
			Step = 1.0
		};
		utilTilesY = new ThemedSlider("Tiles down", 1.0, 8.0, 2.0, 0)
		{
			Step = 1.0
		};
		utilKeepSizeChk = new ThemedCheckBox
		{
			Text = "Keep original size"
		};
		utilOffsetChk = new ThemedCheckBox
		{
			Text = "Offset by half (check the seams)"
		};
		utilPanelTile = UtilPanel(utilTilesX, utilTilesY, utilKeepSizeChk, utilOffsetChk);
		capUtilSide = Caption("Longest side");
		utilSideCombo = new ThemedComboBox();
		utilSideCombo.Items.Add("Custom");
		foreach (int side in UtilSides)
		{
			utilSideCombo.Items.Add(side + " px");
		}
		utilSideCombo.SelectedIndex = 0;
		utilSideCombo.SelectedIndexChanged += delegate
		{
			ApplySidePreset();
		};
		utilWidthField = new LabeledField("Width (px)");
		utilHeightField = new LabeledField("Height (px)");
		utilWidthField.ValueChanged += delegate
		{
			SyncUtilSize(widthChanged: true);
		};
		utilHeightField.ValueChanged += delegate
		{
			SyncUtilSize(widthChanged: false);
		};
		utilAspectChk = new ThemedCheckBox
		{
			Text = "Keep aspect ratio",
			Checked = true
		};
		utilAspectChk.CheckedChanged += delegate
		{
			SyncUtilSize(widthChanged: true);
		};
		capUtilFilter = Caption("Filter");
		utilFilterCombo = new ThemedComboBox();
		utilFilterCombo.Items.AddRange(new object[3] { "Smooth", "Sharp (Lanczos)", "Nearest" });
		utilFilterCombo.SelectedIndex = 0;
		utilPanelResize = UtilPanel(capUtilSide, utilSideCombo, utilWidthField, utilHeightField, utilAspectChk, capUtilFilter, utilFilterCombo);
		capUtilFactor = Caption("Factor");
		utilFactorToggle = new SegmentedToggle
		{
			Options = new string[2] { "×2", "×4" }
		};
		capUtilMethod = Caption("Method");
		utilMethodCombo = new ThemedComboBox();
		utilMethodCombo.Items.AddRange(new object[3] { "AI (DeepBump)", "Sharp (Lanczos)", "Smooth" });
		utilMethodCombo.SelectedIndex = 0;
		utilMethodCombo.SelectedIndexChanged += delegate
		{
			UpdateUtilAiStatus();
			LayoutUtilityPage();
		};
		utilAiStatus = new Label
		{
			Name = "capUtilAiStatus",
			AutoSize = false,
			Font = Ui.Small
		};
		utilAiDownloadBtn = new FlatButton
		{
			Text = "Download model (" + DeepBump.SizeText(DeepBump.Model.Upscale) + ")",
			Role = FlatButton.ButtonRole.Secondary
		};
		utilAiDownloadBtn.Click += async delegate
		{
			await DownloadAiModel(DeepBump.Model.Upscale, utilProgress);
			LayoutUtilityPage();
		};
		utilPanelUpscale = UtilPanel(capUtilFactor, utilFactorToggle, capUtilMethod, utilMethodCombo, utilAiStatus, utilAiDownloadBtn);
		utilAlphaSlider = new ThemedSlider("Alpha", 0.0, 1.0, 1.0, 2)
		{
			Step = 0.05
		};
		utilAlphaHint = new Label
		{
			Name = "capUtilAlphaHint",
			AutoSize = false,
			Font = Ui.Small,
			Text = "Steps of 5%: 0 is fully transparent, 1 fully opaque. Replaces the alpha channel; save as PNG, TGA or TIFF to keep it."
		};
		utilPanelAlpha = UtilPanel(utilAlphaSlider, utilAlphaHint);
		UpdateUtilAiStatus();
	}

	private void FillUtilOps()
	{
		utilOpCombo.Items.Clear();
		utilOpCombo.Items.AddRange(UtilEditSize ? SizeOps : AdjustOps);
		utilOpCombo.SelectedIndex = 0;
		ShowUtilOptions();
	}

	private void ShowUtilOptions()
	{
		int op = utilOpCombo.SelectedIndex;
		bool size = UtilEditSize;
		utilPanelTile.Visible = size && op == 0;
		utilPanelResize.Visible = size && op == 1;
		utilPanelUpscale.Visible = size && op == 2;
		utilPanelAlpha.Visible = size && op == 3;
		LayoutUtilityPage();
	}

	private void LayoutUtilityPage()
	{
		if (pageUtility == null || utilCard == null)
		{
			return;
		}
		int width = pageUtility.Width;
		int height = pageUtility.Height;
		int side = SideWidth;
		int inner = side - Pad * 2;
		utilCard.Location = new Point(0, 0);
		utilCard.Size = new Size(side, height);
		int y = Stack(capTool, utilToolToggle, Pad, utilCard.ContentTop, inner);
		y = Stack(capOperation, utilOpCombo, Pad, y, inner);
		foreach (Panel p in new Panel[4] { utilPanelTile, utilPanelResize, utilPanelUpscale, utilPanelAlpha })
		{
			p.Location = new Point(Pad, y);
			p.Width = inner;
		}
		LayoutUtilPanels(inner);
		Panel shown = utilPanelTile.Visible ? utilPanelTile : (utilPanelResize.Visible ? utilPanelResize : (utilPanelUpscale.Visible ? utilPanelUpscale : (utilPanelAlpha.Visible ? utilPanelAlpha : null)));
		if (shown != null)
		{
			y = shown.Bottom + Ui.S(10);
		}
		y = Stack(capUtilFormat, utilFormatCombo, Pad, y, inner);
		int by = utilCard.Height - Pad - utilSaveBtn.Height;
		utilSaveBtn.Location = new Point(Pad, by);
		utilSaveBtn.Width = inner;
		int half = (inner - Ui.S(8)) / 2;
		utilLoadBtn.Location = new Point(Pad, by - Ui.S(8) - utilLoadBtn.Height);
		utilLoadBtn.Width = half;
		utilApplyBtn.Location = new Point(Pad + half + Ui.S(8), utilLoadBtn.Top);
		utilApplyBtn.Width = inner - half - Ui.S(8);
		utilProgress.Location = new Point(Pad, utilLoadBtn.Top - Ui.S(14));
		utilProgress.Width = inner;
		utilHint.Location = new Point(Pad, y);
		utilHint.Size = new Size(inner, Ui.S(40));
		// On short windows the general hint gives way to the options.
		utilHint.Visible = utilHint.Bottom <= utilProgress.Top - Ui.S(4);
		utilPreview.Location = new Point(side + Gap, 0);
		utilPreview.Size = new Size(width - side - Gap, height);
	}

	private void LayoutUtilPanels(int w)
	{
		int gap = Ui.S(8);
		int half = (w - gap) / 2;
		// Tiling
		int y = 0;
		utilTilesX.Bounds = new Rectangle(0, y, w, utilTilesX.Height);
		y = utilTilesX.Bottom + Ui.S(4);
		utilTilesY.Bounds = new Rectangle(0, y, w, utilTilesY.Height);
		y = utilTilesY.Bottom + Ui.S(8);
		utilKeepSizeChk.Location = new Point(0, y);
		utilKeepSizeChk.Width = w;
		y = utilKeepSizeChk.Bottom + Ui.S(6);
		utilOffsetChk.Location = new Point(0, y);
		utilOffsetChk.Width = w;
		utilPanelTile.Height = utilOffsetChk.Bottom;
		// Resize: preset and filter share a row, then width and height.
		Stack(capUtilSide, utilSideCombo, 0, 0, half);
		y = Stack(capUtilFilter, utilFilterCombo, half + gap, 0, w - half - gap) - Ui.S(4);
		utilWidthField.Location = new Point(0, y);
		utilWidthField.Width = half;
		utilHeightField.Location = new Point(half + gap, y);
		utilHeightField.Width = w - half - gap;
		y = utilWidthField.Bottom + Ui.S(8);
		utilAspectChk.Location = new Point(0, y);
		utilAspectChk.Width = w;
		utilPanelResize.Height = utilAspectChk.Bottom;
		// Upscale: factor and method share a row.
		Stack(capUtilFactor, utilFactorToggle, 0, 0, half);
		y = Stack(capUtilMethod, utilMethodCombo, half + gap, 0, w - half - gap) - Ui.S(6);
		utilAiStatus.Location = new Point(0, y);
		utilAiStatus.Size = new Size(w, Ui.S(48));
		y = utilAiStatus.Bottom + Ui.S(4);
		utilAiDownloadBtn.Location = new Point(0, y);
		utilAiDownloadBtn.Width = w;
		utilPanelUpscale.Height = utilAiDownloadBtn.Visible ? utilAiDownloadBtn.Bottom : utilAiStatus.Bottom;
		// Fill alpha
		utilAlphaSlider.Bounds = new Rectangle(0, 0, w, utilAlphaSlider.Height);
		utilAlphaHint.Location = new Point(0, utilAlphaSlider.Bottom + Ui.S(6));
		utilAlphaHint.Size = new Size(w, Ui.S(48));
		utilPanelAlpha.Height = utilAlphaHint.Bottom;
	}

	private void UpdateUtilAiStatus()
	{
		if (utilAiStatus == null)
		{
			return;
		}
		int method = utilMethodCombo.SelectedIndex;
		bool runtime = DeepBump.PluginAvailable;
		bool model = DeepBump.IsInstalled(DeepBump.Model.Upscale);
		if (method != 0)
		{
			utilAiStatus.Text = method == 1 ? "Lanczos filter: crisp edges, no new detail." : "Smooth filter: soft, no ringing.";
		}
		else if (!runtime)
		{
			utilAiStatus.Text = "The DeepBump plug-in isn't installed. It ships in the DeepBump folder of the release zip (a separate GPL-3.0 program), next to GLMapPacker.exe.";
		}
		else if (!model)
		{
			utilAiStatus.Text = "The DeepBump plug-in needs its upscale model (" + DeepBump.SizeText(DeepBump.Model.Upscale) + ", by Hugo Tini, GPL-3.0), downloaded once from GitHub.";
		}
		else
		{
			utilAiStatus.Text = "DeepBump adds detail while enlarging (color maps work best). Images up to " + DeepBump.MaxUpscaleInput + " px.";
		}
		utilAiDownloadBtn.Visible = method == 0 && runtime && !model;
		utilAiDownloadBtn.Enabled = !cvAiDownloading;
	}

	// ---------------------------------------------------------------- Resize fields

	private static int ParsePx(LabeledField f)
	{
		return int.TryParse(f.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
	}

	private void SetUtilSizeFields(int w, int h)
	{
		utilSyncingSize = true;
		utilWidthField.Value = w.ToString(CultureInfo.InvariantCulture);
		utilHeightField.Value = h.ToString(CultureInfo.InvariantCulture);
		utilSyncingSize = false;
	}

	private void ApplySidePreset()
	{
		int idx = utilSideCombo.SelectedIndex;
		if (idx <= 0 || utilImage == null || utilSyncingSize)
		{
			return;
		}
		Size s = FloatImage.FitSize(utilImage.Width, utilImage.Height, UtilSides[idx - 1]);
		if (!utilAspectChk.Checked)
		{
			s = new Size(UtilSides[idx - 1], UtilSides[idx - 1]);
		}
		SetUtilSizeFields(s.Width, s.Height);
	}

	// Typing a size switches the preset to Custom; with Keep aspect ratio the other side follows.
	private void SyncUtilSize(bool widthChanged)
	{
		if (utilSyncingSize || utilImage == null)
		{
			return;
		}
		utilSyncingSize = true;
		utilSideCombo.SelectedIndex = 0;
		if (utilAspectChk.Checked)
		{
			double ratio = (double)utilImage.Height / utilImage.Width;
			if (widthChanged)
			{
				int w = ParsePx(utilWidthField);
				if (w > 0)
				{
					utilHeightField.Value = Math.Max(1, (int)Math.Round(w * ratio)).ToString(CultureInfo.InvariantCulture);
				}
			}
			else
			{
				int h = ParsePx(utilHeightField);
				if (h > 0)
				{
					utilWidthField.Value = Math.Max(1, (int)Math.Round(h / ratio)).ToString(CultureInfo.InvariantCulture);
				}
			}
		}
		utilSyncingSize = false;
	}

	// ---------------------------------------------------------------- Load / apply / save

	private void LoadUtil()
	{
		using OpenFileDialog openFileDialog = new OpenFileDialog();
		openFileDialog.Filter = ImageFilter;
		if (openFileDialog.ShowDialog() == DialogResult.OK)
		{
			LoadUtilFile(openFileDialog.FileName);
		}
	}

	private void LoadUtilFile(string path)
	{
		if (utilBusy)
		{
			return;
		}
		try
		{
			Bitmap loaded = ImageCore.Load(path);
			utilPreview.CompareImage = null;
			utilImage?.Dispose();
			utilOriginal?.Dispose();
			utilImage = loaded;
			utilOriginal = ImageCore.CloneArgb32(loaded);
			utilPath = path;
			ShowUtilImage();
			utilApplyBtn.Enabled = true;
			utilSaveBtn.Enabled = true;
		}
		catch (Exception ex)
		{
			Notifier.Error("Couldn't load: " + ex.Message);
		}
	}

	private void ShowUtilImage()
	{
		utilPreview.Image = utilImage;
		utilPreview.InfoText = utilImage.Width + "×" + utilImage.Height;
		utilSideCombo.SelectedIndex = 0;
		SetUtilSizeFields(utilImage.Width, utilImage.Height);
	}

	private async Task ApplyUtil()
	{
		if (utilImage == null || utilBusy)
		{
			return;
		}
		if (!UtilEditSize)
		{
			Bitmap bitmap = utilOpCombo.SelectedIndex switch
			{
				1 => ImageCore.FlipVertical(utilImage),
				2 => ImageCore.FlipHorizontal(utilImage),
				3 => ImageCore.InvertRgb(utilImage),
				_ => ImageCore.FlipGreen(utilImage),
			};
			SetUtilResult(bitmap, utilOpCombo.Text);
			return;
		}
		int op = utilOpCombo.SelectedIndex;
		Func<FloatImage, IProgress<int>, FloatImage> run;
		string label;
		switch (op)
		{
		case 0:
		{
			int across = (int)utilTilesX.Value;
			int down = (int)utilTilesY.Value;
			bool keep = utilKeepSizeChk.Checked;
			bool offset = utilOffsetChk.Checked;
			run = (img, p) => EditSize.Tile(img, across, down, keep, offset);
			label = "Tiling " + across + "×" + down + (offset ? ", offset by half" : "");
			break;
		}
		case 1:
		{
			int w = ParsePx(utilWidthField);
			int h = ParsePx(utilHeightField);
			if (w < 1 || h < 1 || Math.Max(w, h) > EditSize.MaxSide)
			{
				Notifier.Warning("Enter a width and height from 1 to " + EditSize.MaxSide + " px.");
				return;
			}
			EditSize.Filter filter = (EditSize.Filter)Math.Max(0, utilFilterCombo.SelectedIndex);
			run = (img, p) => EditSize.Resize(img, w, h, filter);
			label = "Resize to " + w + "×" + h;
			break;
		}
		case 2:
		{
			int factor = utilFactorToggle.SelectedIndex == 1 ? 4 : 2;
			int method = utilMethodCombo.SelectedIndex;
			int ow = utilImage.Width * factor;
			int oh = utilImage.Height * factor;
			if (method == 0)
			{
				if (!DeepBump.PluginAvailable)
				{
					Notifier.Warning("The DeepBump plug-in isn't installed. Put the DeepBump folder from the release zip next to GLMapPacker.exe.");
					return;
				}
				if (!await DownloadAiModel(DeepBump.Model.Upscale, utilProgress))
				{
					return;
				}
				UpdateUtilAiStatus();
				LayoutUtilityPage();
				if (Math.Max(utilImage.Width, utilImage.Height) > DeepBump.MaxUpscaleInput)
				{
					Notifier.Warning("AI upscaling takes images up to " + DeepBump.MaxUpscaleInput + " px. Resize first or use Sharp.");
					return;
				}
				run = (img, p) => DeepBump.Upscale(img, factor, p);
			}
			else
			{
				if (Math.Max(ow, oh) > EditSize.MaxSide)
				{
					Notifier.Warning("The result would be larger than " + EditSize.MaxSide + " px.");
					return;
				}
				EditSize.Filter filter = method == 1 ? EditSize.Filter.Sharp : EditSize.Filter.Smooth;
				run = (img, p) => EditSize.Resize(img, ow, oh, filter);
			}
			label = "Upscale ×" + factor + " (" + utilMethodCombo.Text + ")";
			break;
		}
		default:
		{
			float alpha = (float)utilAlphaSlider.Value;
			run = (img, p) => EditSize.FillAlpha(img, alpha);
			label = "Fill alpha " + alpha.ToString("0.00", CultureInfo.InvariantCulture);
			break;
		}
		}
		Bitmap current = utilImage;
		Progress<int> progress = new Progress<int>(delegate(int v)
		{
			utilProgress.Value = v;
		});
		utilBusy = true;
		utilApplyBtn.Enabled = false;
		utilLoadBtn.Enabled = false;
		utilSaveBtn.Enabled = false;
		try
		{
			FloatImage src = FloatImage.FromBitmap(current);
			Bitmap result = await Task.Run(() => run(src, progress).ToBitmap());
			SetUtilResult(result, label);
		}
		catch (Exception ex)
		{
			Notifier.Error(label + " failed: " + ex.Message);
		}
		finally
		{
			utilBusy = false;
			utilApplyBtn.Enabled = true;
			utilLoadBtn.Enabled = true;
			utilSaveBtn.Enabled = true;
			utilProgress.Value = 0;
		}
	}

	private void SetUtilResult(Bitmap bitmap, string label)
	{
		Bitmap old = utilImage;
		utilImage = bitmap;
		utilPreview.CompareImage = utilOriginal;
		ShowUtilImage();
		old.Dispose();
		Notifier.Info("Applied: " + label + " (" + bitmap.Width + "×" + bitmap.Height + ")");
	}

	private void SaveUtil()
	{
		if (utilImage == null)
		{
			return;
		}
		ImageCore.OutputFormat outputFormat = SelectedFormat(utilFormatCombo);
		using SaveFileDialog saveFileDialog = new SaveFileDialog();
		saveFileDialog.OverwritePrompt = Settings.ConfirmOverwrite;
		saveFileDialog.Filter = FilterFor(outputFormat);
		string text = ((utilPath == null) ? "texture" : Path.GetFileNameWithoutExtension(utilPath));
		saveFileDialog.FileName = text + "_util" + ImageCore.ExtensionFor(outputFormat);
		if (utilPath != null)
		{
			saveFileDialog.InitialDirectory = Path.GetDirectoryName(utilPath);
		}
		if (saveFileDialog.ShowDialog() == DialogResult.OK)
		{
			try
			{
				ImageCore.Save(utilImage, saveFileDialog.FileName, ImageCore.FormatFromExtension(saveFileDialog.FileName, outputFormat));
				Notifier.Success("Saved " + Path.GetFileName(saveFileDialog.FileName));
				OpenOutputFolder(saveFileDialog.FileName);
			}
			catch (Exception ex)
			{
				Notifier.Error("Save failed: " + ex.Message);
			}
		}
	}
}
