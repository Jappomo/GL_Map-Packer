using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GLMapPacker;

// "Batch" tab: pick a folder, build a stack of operations (pack, unpack, flips, resize, conversions,
// PBR auto-correct, rename), choose how to export and what happens to the source files, then run it.
public partial class MainForm
{
	private static readonly string[] BatchAddItems = new string[12]
	{
		"Pack channels", "Unpack channels", "Flip green (normal)", "Flip vertical", "Flip horizontal", "Invert RGB", "Resize", "Normal → Height", "Height → Normal", "Height → AO",
		"PBR auto-correct", "Rename"
	};

	private Panel pageBatch;

	private TitledCard bpSourceCard;

	private TitledCard bpStackCard;

	private TitledCard bpParamsCard;

	private TitledCard bpPreviewCard;

	private TitledCard bpExportCard;

	private LabeledField bpFolder;

	private FlatButton bpBrowse;

	private ThemedCheckBox bpRecurse;

	private Label bpFolderInfo;

	private ThemedComboBox bpAddCombo;

	private BatchStackList bpStack;

	private FlatButton bpSaveStack;

	private FlatButton bpLoadStack;

	private Panel bpParams;

	private ThinScrollBar bpParamsBar;

	// Wheel scrolling of the step settings when they are taller than their card.
	private int bpParamsScroll;

	private RenamePreviewList bpPreview;

	private Label bpSummary;

	private Label bpCapFormat;

	private ThemedComboBox bpFormat;

	private Label bpCapDepth;

	private SegmentedToggle bpDepth;

	private Label bpCapPlace;

	private SegmentedToggle bpPlace;

	private LabeledField bpPlaceField;

	private FlatButton bpPlaceBrowse;

	private Label bpCapSources;

	private SegmentedToggle bpSources;

	private Label bpSourcesHint;

	private ThemedProgress bpProgress;

	private FlatButton bpRunBtn;

	private System.Windows.Forms.Timer bpPlanTimer;

	private readonly List<BatchCore.Op> bpOps = new List<BatchCore.Op>();

	private readonly BatchCore.Export bpExport = new BatchCore.Export();

	// Rows of the step settings: each row's controls share its width by weight.
	private readonly List<KeyValuePair<Control[], float[]>> bpRows = new List<KeyValuePair<Control[], float[]>>();

	private BatchCore.Plan bpPlan;

	private CancellationTokenSource bpCancel;

	private bool bpSyncing;

	private static string BatchSessionFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GLMapPacker");

	private void BuildBatchPage()
	{
		pageBatch = new Panel
		{
			Dock = DockStyle.Fill
		};
		bpPlanTimer = new System.Windows.Forms.Timer
		{
			Interval = 220
		};
		bpPlanTimer.Tick += delegate
		{
			bpPlanTimer.Stop();
			RefreshBatchPlan();
		};
		// Source folder.
		bpSourceCard = Card("Source folder");
		bpFolder = new LabeledField("Folder");
		bpFolder.Box.ReadOnly = true;
		bpBrowse = new FlatButton
		{
			Text = "Browse",
			Role = FlatButton.ButtonRole.Secondary
		};
		bpBrowse.Click += delegate
		{
			BrowseBatchFolder();
		};
		bpRecurse = new ThemedCheckBox
		{
			Text = "Include subfolders"
		};
		bpRecurse.CheckedChanged += delegate
		{
			QueueBatchPlan();
		};
		bpFolderInfo = new Label
		{
			Name = "capBpInfo",
			AutoSize = false,
			AutoEllipsis = true,
			Font = Ui.Small,
			Text = "Choose the folder with your textures"
		};
		bpSourceCard.Controls.AddRange(new Control[4] { bpFolder, bpBrowse, bpRecurse, bpFolderInfo });
		bpSourceCard.AllowDrop = true;
		bpSourceCard.DragEnter += AtlasDragEnter;
		bpSourceCard.DragDrop += BatchFolderDrop;
		// Operation stack.
		bpStackCard = Card("Operation stack");
		bpAddCombo = new ThemedComboBox
		{
			Placeholder = "+  Add operation…",
			MaxDropDownItems = 12
		};
		bpAddCombo.Items.AddRange(BatchAddItems);
		bpAddCombo.SelectedIndexChanged += delegate
		{
			if (bpAddCombo.SelectedIndex >= 0)
			{
				AddBatchOp(bpAddCombo.SelectedIndex);
				bpAddCombo.SelectedIndex = -1;
			}
		};
		bpStack = new BatchStackList();
		bpStack.SetOps(bpOps);
		bpStack.StackChanged += delegate
		{
			BuildBatchParams();
			QueueBatchPlan();
		};
		bpStack.SelectionChanged += delegate
		{
			BuildBatchParams();
		};
		bpSaveStack = new FlatButton
		{
			Text = "Save stack…",
			Role = FlatButton.ButtonRole.Secondary
		};
		bpSaveStack.Click += delegate
		{
			SaveBatchStack();
		};
		bpLoadStack = new FlatButton
		{
			Text = "Load stack…",
			Role = FlatButton.ButtonRole.Secondary
		};
		bpLoadStack.Click += delegate
		{
			LoadBatchStack();
		};
		bpStackCard.Controls.AddRange(new Control[4] { bpAddCombo, bpStack, bpSaveStack, bpLoadStack });
		BuildStudioStacks();
		// Step settings and preview.
		bpParamsCard = Card("Step settings");
		bpParams = new Panel
		{
			BackColor = Color.Transparent
		};
		bpParams.MouseWheel += BatchParamsWheel;
		bpParamsBar = new ThinScrollBar();
		bpParamsCard.Controls.Add(bpParams);
		bpParamsCard.Controls.Add(bpParamsBar);
		bpPreviewCard = Card("Preview");
		bpPreview = new RenamePreviewList
		{
			LeftHeader = "FROM",
			RightHeader = "RESULT",
			EmptyText = "Choose a folder and add operations to see what the batch will do"
		};
		bpSummary = new Label
		{
			Name = "capBpSummary",
			AutoSize = false,
			AutoEllipsis = true,
			Font = Ui.Small,
			TextAlign = ContentAlignment.MiddleLeft
		};
		bpPreviewCard.Controls.Add(bpPreview);
		bpPreviewCard.Controls.Add(bpSummary);
		// Export.
		bpExportCard = Card("Export");
		bpCapFormat = Caption("Format");
		bpFormat = new ThemedComboBox();
		bpFormat.Items.AddRange(new object[5] { "Same as source", "PNG", "TGA", "TIFF", "JPEG" });
		bpFormat.SelectedIndex = 0;
		bpFormat.SelectedIndexChanged += delegate
		{
			ExportChanged();
		};
		bpCapDepth = Caption("Bit depth");
		bpDepth = new SegmentedToggle
		{
			Options = new string[3] { "Source", "8-bit", "16-bit" }
		};
		bpDepth.SelectedIndexChanged += delegate
		{
			ExportChanged();
		};
		bpCapPlace = Caption("Save to");
		bpPlace = new SegmentedToggle
		{
			Options = new string[3] { "Same folder", "Subfolder", "Folder…" }
		};
		bpPlace.SelectedIndexChanged += delegate
		{
			if (!bpSyncing)
			{
				SyncPlaceField();
			}
			ExportChanged();
		};
		bpPlaceField = new LabeledField("Subfolder name");
		bpPlaceField.ValueChanged += delegate
		{
			ExportChanged();
		};
		bpPlaceBrowse = new FlatButton
		{
			Text = "Browse",
			Role = FlatButton.ButtonRole.Secondary
		};
		bpPlaceBrowse.Click += delegate
		{
			using FolderBrowserDialog d = new FolderBrowserDialog();
			if (d.ShowDialog(this) == DialogResult.OK)
			{
				bpPlaceField.Value = d.SelectedPath;
			}
		};
		bpCapSources = Caption("Source files after processing");
		bpSources = new SegmentedToggle
		{
			Options = new string[3] { "Keep", "Move", "Delete" }
		};
		bpSources.SelectedIndexChanged += delegate
		{
			ExportChanged();
		};
		bpSourcesHint = new Label
		{
			Name = "capBpSourcesHint",
			AutoSize = false,
			Font = Ui.Small
		};
		bpProgress = new ThemedProgress();
		bpRunBtn = new FlatButton
		{
			Text = "Run batch",
			Role = FlatButton.ButtonRole.Accent,
			Enabled = false
		};
		bpRunBtn.Click += async delegate
		{
			await RunBatch();
		};
		bpExportCard.Controls.AddRange(new Control[13]
		{
			bpCapFormat, bpFormat, bpCapDepth, bpDepth, bpCapPlace, bpPlace, bpPlaceField, bpPlaceBrowse, bpCapSources, bpSources,
			bpSourcesHint, bpProgress, bpRunBtn
		});
		pageBatch.Controls.AddRange(new Control[5] { bpSourceCard, bpStackCard, bpParamsCard, bpPreviewCard, bpExportCard });
		pageBatch.Resize += delegate
		{
			LayoutBatchPage();
		};
		LoadBatchSession();
		SyncExportControls();
		BuildBatchParams();
		QueueBatchPlan();
	}

	// ---------------------------------------------------------------- source folder

	private void BrowseBatchFolder()
	{
		using FolderBrowserDialog d = new FolderBrowserDialog();
		if (Directory.Exists(bpFolder.Value))
		{
			d.SelectedPath = bpFolder.Value;
		}
		if (d.ShowDialog(this) == DialogResult.OK)
		{
			SetBatchFolder(d.SelectedPath);
		}
	}

	private void BatchFolderDrop(object sender, DragEventArgs e)
	{
		if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
		{
			SetBatchFolder(Directory.Exists(files[0]) ? files[0] : Path.GetDirectoryName(files[0]));
		}
	}

	private void SetBatchFolder(string folder)
	{
		bpFolder.Value = folder ?? "";
		QueueBatchPlan();
	}

	// ---------------------------------------------------------------- operation stack

	private void AddBatchOp(int kind)
	{
		BatchCore.Op op = kind switch
		{
			0 => new BatchCore.PackOp(),
			1 => new BatchCore.UnpackOp(),
			2 => new BatchCore.PixelOp(),
			3 => new BatchCore.PixelOp
			{
				Action = BatchCore.PixelAction.FlipVertical,
				Filter = ""
			},
			4 => new BatchCore.PixelOp
			{
				Action = BatchCore.PixelAction.FlipHorizontal,
				Filter = ""
			},
			5 => new BatchCore.PixelOp
			{
				Action = BatchCore.PixelAction.InvertRgb,
				Filter = ""
			},
			6 => new BatchCore.ResizeOp(),
			7 => ConvertStep(ConvertCore.Mode.NormalToHeight),
			8 => ConvertStep(ConvertCore.Mode.HeightToNormal),
			9 => ConvertStep(ConvertCore.Mode.HeightToAO),
			10 => new BatchCore.PbrFixOp(),
			_ => new BatchCore.RenameOp(),
		};
		int at = bpStack.Selected != null ? bpOps.IndexOf(bpStack.Selected) + 1 : bpOps.Count;
		bpOps.Insert(at, op);
		bpStack.SetOps(bpOps);
		bpStack.Selected = op;
		QueueBatchPlan();
	}

	private static BatchCore.ConvertOp ConvertStep(ConvertCore.Mode mode)
	{
		BatchCore.ConvertOp op = new BatchCore.ConvertOp();
		op.SetDefaultsFor(mode);
		return op;
	}

	// A step's setting changed: refresh its summary and the preview.
	private void BatchOpEdited()
	{
		bpStack.Invalidate();
		QueueBatchPlan();
	}

	private void SaveBatchStack()
	{
		using SaveFileDialog d = new SaveFileDialog
		{
			Filter = "Batch stack (*.glbatch)|*.glbatch",
			FileName = "Batch.glbatch"
		};
		if (d.ShowDialog(this) != DialogResult.OK)
		{
			return;
		}
		try
		{
			File.WriteAllText(d.FileName, BatchCore.Serialize(bpOps, bpExport));
			Notifier.Success("Saved the stack to " + Path.GetFileName(d.FileName));
		}
		catch (Exception ex)
		{
			Notifier.Error("Couldn't save the stack: " + ex.Message);
		}
	}

	private void LoadBatchStack()
	{
		using OpenFileDialog d = new OpenFileDialog
		{
			Filter = "Batch stack (*.glbatch)|*.glbatch|All files|*.*"
		};
		if (d.ShowDialog(this) != DialogResult.OK)
		{
			return;
		}
		try
		{
			UseStack(File.ReadAllText(d.FileName), Path.GetFileName(d.FileName));
		}
		catch (Exception ex)
		{
			Notifier.Error("Couldn't load the stack: " + ex.Message);
		}
	}

	private void UseStack(string text, string name)
	{
		List<BatchCore.Op> ops = BatchCore.Deserialize(text, bpExport);
		bpOps.Clear();
		bpOps.AddRange(ops);
		bpStack.SetOps(bpOps);
		bpStack.Selected = bpOps.FirstOrDefault();
		SyncExportControls();
		BuildBatchParams();
		QueueBatchPlan();
		Notifier.Info("Loaded " + ops.Count + (ops.Count == 1 ? " step" : " steps") + " from " + name);
	}

	// The stack, export settings and folder are kept between sessions.
	private void LoadBatchSession()
	{
		if (!Settings.RememberBatch)
		{
			return;
		}
		try
		{
			string stack = Path.Combine(BatchSessionFolder, "batch.glbatch");
			if (File.Exists(stack))
			{
				bpOps.AddRange(BatchCore.Deserialize(File.ReadAllText(stack), bpExport));
				bpStack.SetOps(bpOps);
				bpStack.Selected = bpOps.FirstOrDefault();
			}
			string folder = Path.Combine(BatchSessionFolder, "batch.folder");
			if (File.Exists(folder))
			{
				string[] lines = File.ReadAllLines(folder);
				if (lines.Length > 0 && Directory.Exists(lines[0]))
				{
					bpFolder.Value = lines[0];
				}
				bpRecurse.Checked = lines.Length > 1 && lines[1] == "recurse";
			}
		}
		catch (Exception)
		{
		}
	}

	private void SaveBatchSession()
	{
		if (!Settings.RememberBatch)
		{
			return;
		}
		try
		{
			Directory.CreateDirectory(BatchSessionFolder);
			File.WriteAllText(Path.Combine(BatchSessionFolder, "batch.glbatch"), BatchCore.Serialize(bpOps, bpExport));
			File.WriteAllLines(Path.Combine(BatchSessionFolder, "batch.folder"), new string[2]
			{
				bpFolder.Value,
				bpRecurse.Checked ? "recurse" : ""
			});
		}
		catch (Exception)
		{
		}
	}

	// ---------------------------------------------------------------- step settings

	private void BuildBatchParams()
	{
		foreach (Control c in bpParams.Controls.Cast<Control>().ToArray())
		{
			c.Dispose();
		}
		bpRows.Clear();
		bpParamsScroll = 0;
		BatchCore.Op op = bpStack.Selected;
		bpParamsCard.Title = op == null ? "Step settings" : "Step " + (bpOps.IndexOf(op) + 1) + " · " + op.Title;
		bpParamsCard.Invalidate();
		switch (op)
		{
		case null:
			BpRow(BpHint(bpOps.Count == 0 ? "Add an operation to the stack to start. Steps run top to bottom, each on the result of the ones above, so you can chain them (pack, then rename, for example)." : "Select a step in the stack to edit its settings."));
			break;
		case BatchCore.PackOp p:
			BuildPackParams(p);
			break;
		case BatchCore.UnpackOp u:
			BuildUnpackParams(u);
			break;
		case BatchCore.PixelOp x:
			BuildPixelParams(x);
			break;
		case BatchCore.ResizeOp r:
			BuildResizeParams(r);
			break;
		case BatchCore.ConvertOp cv:
			BuildConvertParams(cv);
			break;
		case BatchCore.PbrFixOp f:
			BuildPbrFixParams(f);
			break;
		case BatchCore.RenameOp rn:
			BuildRenameParams(rn);
			break;
		}
		foreach (KeyValuePair<Control[], float[]> row in bpRows)
		{
			foreach (Control c in row.Key.Where(c => c != null))
			{
				if (!(c is Label))
				{
					Lock(c, "batch.stack");
				}
				bpParams.Controls.Add(c);
				HookParamsWheel(c);
			}
		}
		StyleLabels(bpParams, Theme.Current);
		ThemeAll(bpParams, Theme.Current);
		LayoutBatchPage();
	}

	private static readonly string[] PickNames = new string[6] { "Red", "Green", "Blue", "Alpha", "Grey", "Inverted" };

	private static readonly string[] FillNames = new string[3] { "Fill black", "Fill white", "Skip set" };

	private void BuildPackParams(BatchCore.PackOp p)
	{
		List<PackPreset> presets = PackPreset.Available();
		ThemedComboBox preset = new ThemedComboBox { Placeholder = "Fill from a packing preset…" };
		preset.Items.AddRange(presets.Select(x => (object)x.Name).ToArray());
		preset.SelectedIndex = -1;
		preset.SelectedIndexChanged += delegate
		{
			if (preset.SelectedIndex >= 0)
			{
				presets[preset.SelectedIndex].ApplyTo(p);
				// The step's controls, this one included, are rebuilt once its own event is over.
				BeginInvoke((Action)delegate
				{
					BuildBatchParams();
					BatchOpEdited();
				});
			}
		};
		BpRow(preset);
		string[] sufs = p.Suffixes();
		BatchCore.Pick[] picks = p.Picks();
		BatchCore.Fill[] missing = p.Missing();
		BpRow(new float[4] { 0.32f, 2f, 1f, 1.15f }, null, BpCap("Suffix to look for"), BpCap("Read"), BpCap("If missing"));
		for (int c = 0; c < 4; c++)
		{
			int ch = c;
			BpRow(new float[4] { 0.32f, 2f, 1f, 1.15f }, BpChannelLabel(c), BpBox(sufs[c], delegate(string v)
			{
				switch (ch)
				{
				case 0:
					p.SuffixR = v;
					break;
				case 1:
					p.SuffixG = v;
					break;
				case 2:
					p.SuffixB = v;
					break;
				default:
					p.SuffixA = v;
					break;
				}
			}), BpCombo(PickNames, (int)picks[c], delegate(int i)
			{
				BatchCore.Pick v = (BatchCore.Pick)i;
				switch (ch)
				{
				case 0:
					p.PickR = v;
					break;
				case 1:
					p.PickG = v;
					break;
				case 2:
					p.PickB = v;
					break;
				default:
					p.PickA = v;
					break;
				}
			}), BpCombo(FillNames, (int)missing[c], delegate(int i)
			{
				BatchCore.Fill v = (BatchCore.Fill)i;
				switch (ch)
				{
				case 0:
					p.MissingR = v;
					break;
				case 1:
					p.MissingG = v;
					break;
				case 2:
					p.MissingB = v;
					break;
				default:
					p.MissingA = v;
					break;
				}
			}));
		}
		BpRow(new float[2] { 1f, 1f }, BpField("Output suffix", p.OutputSuffix, delegate(string v)
		{
			p.OutputSuffix = v;
		}), null);
		BpRow(BpHint("Files that share the name before the suffix are packed together: T_Rock_AO + T_Rock_Roughness + T_Rock_Metallic → T_Rock_ORM. Separate several suffixes with commas (_AO, _Occlusion). Leave A empty for an RGB texture; sizes are matched to the largest map."));
	}

	private void BuildUnpackParams(BatchCore.UnpackOp u)
	{
		BpRow(BpField("Unpack files ending with", u.Filter, delegate(string v)
		{
			u.Filter = v;
		}));
		string[] outs = u.Outputs();
		BpRow(new float[2] { 0.32f, 3f }, null, BpCap("Output suffix for each channel"));
		for (int c = 0; c < 4; c++)
		{
			int ch = c;
			BpRow(new float[2] { 0.32f, 3f }, BpChannelLabel(c), BpBox(outs[c], delegate(string v)
			{
				switch (ch)
				{
				case 0:
					u.OutputR = v;
					break;
				case 1:
					u.OutputG = v;
					break;
				case 2:
					u.OutputB = v;
					break;
				default:
					u.OutputA = v;
					break;
				}
			}));
		}
		BpRow(BpHint("T_Rock_ORM → T_Rock_AO, T_Rock_Roughness, T_Rock_Metallic as greyscale maps. Leave a channel empty to skip it."));
	}

	private void BuildPixelParams(BatchCore.PixelOp x)
	{
		BpRow(BpCaptioned("Operation", BpCombo(new string[4] { "Flip green (OpenGL ↔ DirectX)", "Flip vertical", "Flip horizontal", "Invert RGB" }, (int)x.Action, delegate(int i)
		{
			x.Action = (BatchCore.PixelAction)i;
			bpParamsCard.Title = "Step " + (bpOps.IndexOf(x) + 1) + " · " + x.Title;
			bpParamsCard.Invalidate();
		})));
		BpRow(BpField("Apply to files ending with", x.Filter, delegate(string v)
		{
			x.Filter = v;
		}));
		BpRow(BpHint("Leave it empty to apply to every file. Separate several suffixes with commas (_N, _Normal). The file keeps its name."));
	}

	private static readonly int[] ResizeSides = new int[6] { 256, 512, 1024, 2048, 4096, 8192 };

	private void BuildResizeParams(BatchCore.ResizeOp r)
	{
		BpRow(BpField("Apply to files ending with", r.Filter, delegate(string v)
		{
			r.Filter = v;
		}));
		BpRow(BpCaptioned("Size", BpToggle(new string[2] { "Longest side", "Percent" }, r.Mode == BatchCore.ResizeMode.Percent ? 1 : 0, delegate(int i)
		{
			r.Mode = i == 1 ? BatchCore.ResizeMode.Percent : BatchCore.ResizeMode.LongestSide;
			BeginInvoke(new Action(BuildBatchParams));
		})));
		if (r.Mode == BatchCore.ResizeMode.Percent)
		{
			BpRow(BpSlider("Scale", 5.0, 200.0, r.Percent, 50.0, 0, "%", delegate(double v)
			{
				r.Percent = (int)Math.Round(v);
			}));
		}
		else
		{
			int idx = Array.IndexOf(ResizeSides, r.LongestSide);
			BpRow(new float[2] { 1f, 1f }, BpCaptioned("Longest side", BpCombo(ResizeSides.Select(s => s + " px").ToArray(), idx < 0 ? 3 : idx, delegate(int i)
			{
				r.LongestSide = ResizeSides[i];
			})), null);
			BpRow(BpCheck("Only shrink (leave smaller textures as they are)", r.OnlyShrink, delegate(bool v)
			{
				r.OnlyShrink = v;
			}));
		}
	}

	private void BuildConvertParams(BatchCore.ConvertOp cv)
	{
		BatchCore.ConvertOp d = new BatchCore.ConvertOp();
		BpRow(BpCaptioned("Conversion", BpToggle(new string[3] { "Normal → Height", "Height → Normal", "Height → AO" }, (int)cv.Mode, delegate(int i)
		{
			cv.SetDefaultsFor((ConvertCore.Mode)i);
			BeginInvoke(new Action(BuildBatchParams));
		})));
		BpRow(new float[2] { 1f, 1f }, BpField("Convert files ending with", cv.Filter, delegate(string v)
		{
			cv.Filter = v;
		}), BpField("Output suffix", cv.OutputSuffix, delegate(string v)
		{
			cv.OutputSuffix = v;
		}));
		switch (cv.Mode)
		{
		case ConvertCore.Mode.NormalToHeight:
			BpRow(BpCaptioned("Normal map input", BpToggle(new string[2] { "OpenGL (Y+)", "DirectX (Y−)" }, cv.DirectX ? 1 : 0, delegate(int i)
			{
				cv.DirectX = i == 1;
			})));
			BpRow(new float[2] { 1f, 1f }, BpSlider("Height intensity", 0.0, 4.0, cv.HeightIntensity, d.HeightIntensity, 2, "", delegate(double v)
			{
				cv.HeightIntensity = (float)v;
			}), BpSlider("Baseline", 0.0, 1.0, cv.Baseline, d.Baseline, 2, "", delegate(double v)
			{
				cv.Baseline = (float)v;
			}));
			BpRow(new float[2] { 1f, 1f }, BpSlider("Contrast", -1.0, 1.0, cv.Contrast, d.Contrast, 2, "", delegate(double v)
			{
				cv.Contrast = (float)v;
			}), BpSlider("Surface blur", 0.0, 20.0, cv.SurfaceBlur, d.SurfaceBlur, 1, " px", delegate(double v)
			{
				cv.SurfaceBlur = (float)v;
			}));
			BpRow(new float[2] { 1f, 1f }, BpSlider("Detail boost", 1.0, 4.0, cv.DetailBoost, d.DetailBoost, 2, "×", delegate(double v)
			{
				cv.DetailBoost = (float)v;
			}), null);
			break;
		case ConvertCore.Mode.HeightToNormal:
			BpRow(BpCaptioned("Normal map output", BpToggle(new string[2] { "OpenGL (Y+)", "DirectX (Y−)" }, cv.DirectX ? 1 : 0, delegate(int i)
			{
				cv.DirectX = i == 1;
			})));
			BpRow(new float[2] { 1f, 1f }, BpSlider("Strength", 0.0, 20.0, cv.NormalStrength, d.NormalStrength, 2, "", delegate(double v)
			{
				cv.NormalStrength = (float)v;
			}), BpSlider("Smoothing", 0.0, 10.0, cv.NormalSmoothing, d.NormalSmoothing, 1, " px", delegate(double v)
			{
				cv.NormalSmoothing = (float)v;
			}));
			BpRow(BpCheck("Invert height", cv.InvertHeight, delegate(bool v)
			{
				cv.InvertHeight = v;
			}));
			break;
		default:
			BpRow(new float[2] { 1f, 1f }, BpSlider("Radius", 1.0, 128.0, cv.AoRadius, d.AoRadius, 0, " px", delegate(double v)
			{
				cv.AoRadius = (float)v;
			}), BpSlider("Height depth", 0.0, 20.0, cv.AoDepth, d.AoDepth, 2, "", delegate(double v)
			{
				cv.AoDepth = (float)v;
			}));
			BpRow(new float[2] { 1f, 1f }, BpSlider("Intensity", 0.0, 3.0, cv.AoIntensity, d.AoIntensity, 2, "", delegate(double v)
			{
				cv.AoIntensity = (float)v;
			}), BpSlider("Contrast", 0.2, 4.0, cv.AoContrast, d.AoContrast, 2, "", delegate(double v)
			{
				cv.AoContrast = (float)v;
			}));
			break;
		}
		BpRow(BpHint("Each result is a new file next to its input, which stays as it is. Tileable integration; for UV islands or a mesh use the Convert tab. With bit depth Source, Height and AO save as 16-bit PNG."));
	}

	private void BuildPbrFixParams(BatchCore.PbrFixOp f)
	{
		BpRow(BpField("Albedo files end with", f.AlbedoSuffix, delegate(string v)
		{
			f.AlbedoSuffix = v;
		}));
		BpRow(new float[2] { 1f, 1f }, BpField("ORM files end with", f.OrmSuffix, delegate(string v)
		{
			f.OrmSuffix = v;
		}), BpCaptioned("Metal reflectance", BpToggle(new string[2] { "60–100%", "70–100%" }, f.Metal60 ? 0 : 1, delegate(int i)
		{
			f.Metal60 = i == 0;
		})));
		BpRow(BpHint("Runs the Validator's Auto-correct on each albedo + ORM set (matched by name) with the default checks, and writes the fixed maps under the same names. Maps that already pass come out unchanged."));
	}

	private void BuildRenameParams(BatchCore.RenameOp rn)
	{
		BpRow(BpField("Apply to files ending with", rn.Filter, delegate(string v)
		{
			rn.Filter = v;
		}));
		BpRow(new float[2] { 1f, 1f }, BpField("Search", rn.Search, delegate(string v)
		{
			rn.Search = v;
		}), BpField("Replace with", rn.ReplaceWith, delegate(string v)
		{
			rn.ReplaceWith = v;
		}));
		BpRow(new float[2] { 1f, 1f }, BpField("Prefix to replace", rn.Prefix, delegate(string v)
		{
			rn.Prefix = v;
		}), BpField("New prefix", rn.NewPrefix, delegate(string v)
		{
			rn.NewPrefix = v;
		}));
		BpRow(new float[2] { 1f, 1f }, BpField("Suffix to replace", rn.Suffix, delegate(string v)
		{
			rn.Suffix = v;
		}), BpField("New suffix", rn.NewSuffix, delegate(string v)
		{
			rn.NewSuffix = v;
		}));
		BpRow(new float[2] { 1f, 1f }, BpCheck("Match case", rn.MatchCase, delegate(bool v)
		{
			rn.MatchCase = v;
		}), BpCheck("Only files changed above", rn.OnlyProcessed, delegate(bool v)
		{
			rn.OnlyProcessed = v;
		}));
		BpRow(BpHint("Works on the name without its extension: search and replace first, then prefix, then suffix. Leave \"Prefix to replace\" empty to add the new prefix to every name (the same for suffixes)."));
	}

	// Sliders keep the wheel for fine steps, as on the other tabs.
	private void HookParamsWheel(Control c)
	{
		if (c is ThemedSlider)
		{
			return;
		}
		c.MouseWheel += BatchParamsWheel;
		foreach (Control child in c.Controls)
		{
			HookParamsWheel(child);
		}
	}

	private void BatchParamsWheel(object sender, MouseEventArgs e)
	{
		if (bpParamsBar.Content <= bpParamsBar.View)
		{
			return;
		}
		bpParamsScroll -= Math.Sign(e.Delta) * Ui.S(48);
		LayoutBatchPage();
	}

	// A slim scroll position indicator for the step settings (scrolled with the mouse wheel).
	private sealed class ThinScrollBar : Control, IThemeable
	{
		public int Content;

		public int View;

		public int Offset;

		// Dragging or clicking the bar asks for a new offset.
		public event Action<int> Scrolled;

		protected override void OnMouseDown(MouseEventArgs e)
		{
			base.OnMouseDown(e);
			Drag(e);
		}

		protected override void OnMouseMove(MouseEventArgs e)
		{
			base.OnMouseMove(e);
			if (e.Button == MouseButtons.Left)
			{
				Drag(e);
			}
		}

		private void Drag(MouseEventArgs e)
		{
			if (Scrolled != null && Height > 0)
			{
				Scrolled((int)((long)e.Y * Content / Height) - View / 2);
			}
		}

		public ThinScrollBar()
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, value: true);
			BackColor = Color.Transparent;
		}

		public void ApplyTheme(Palette p)
		{
			Invalidate();
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			Palette p = Theme.Current;
			e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
			e.Graphics.Clear(GfxUtil.ResolveBack(this));
			if (Content <= View || View <= 0)
			{
				return;
			}
			int thumbH = Math.Max(Ui.S(24), base.Height * View / Content);
			int thumbY = (base.Height - thumbH) * Offset / Math.Max(1, Content - View);
			GfxUtil.FillRounded(e.Graphics, new Rectangle(0, thumbY, base.Width, thumbH), base.Width / 2, Theme.Mix(p.Border, p.TextMuted, 0.4));
		}
	}

	// ---------------------------------------------------------------- settings controls

	private void BpRow(params Control[] cells)
	{
		BpRow(Enumerable.Repeat(1f, cells.Length).ToArray(), cells);
	}

	private void BpRow(float[] weights, params Control[] cells)
	{
		bpRows.Add(new KeyValuePair<Control[], float[]>(cells, weights));
	}

	private static Label BpCap(string text)
	{
		return new Label
		{
			Name = "capBp",
			AutoSize = false,
			Text = text,
			Font = Ui.Small,
			Height = Ui.S(18),
			AutoEllipsis = true
		};
	}

	private static Label BpHint(string text)
	{
		return new Label
		{
			Name = "capBpHint",
			AutoSize = false,
			Text = text,
			Font = Ui.Small
		};
	}

	private static Label BpChannelLabel(int c)
	{
		return new Label
		{
			Name = "bpChannel",
			AutoSize = false,
			Text = "RGBA"[c].ToString(),
			Font = Ui.Strong,
			Height = Ui.S(34),
			TextAlign = ContentAlignment.MiddleLeft,
			ForeColor = c switch
			{
				0 => Color.FromArgb(232, 84, 80),
				1 => Color.FromArgb(108, 196, 92),
				2 => Color.FromArgb(66, 133, 255),
				_ => Color.FromArgb(160, 168, 180),
			}
		};
	}

	private ThemedTextBox BpBox(string value, Action<string> set)
	{
		ThemedTextBox box = new ThemedTextBox
		{
			Text = value ?? ""
		};
		box.TextChanged += delegate
		{
			set(box.Text);
			BatchOpEdited();
		};
		return box;
	}

	private LabeledField BpField(string caption, string value, Action<string> set)
	{
		LabeledField f = new LabeledField(caption)
		{
			Value = value ?? ""
		};
		f.ValueChanged += delegate
		{
			set(f.Value);
			BatchOpEdited();
		};
		return f;
	}

	private ThemedComboBox BpCombo(string[] options, int index, Action<int> set)
	{
		ThemedComboBox c = new ThemedComboBox();
		c.Items.AddRange(options);
		c.SelectedIndex = index;
		c.SelectedIndexChanged += delegate
		{
			if (c.SelectedIndex >= 0)
			{
				set(c.SelectedIndex);
				BatchOpEdited();
			}
		};
		return c;
	}

	private SegmentedToggle BpToggle(string[] options, int index, Action<int> set)
	{
		SegmentedToggle t = new SegmentedToggle
		{
			Options = options
		};
		t.SelectedIndex = index;
		t.SelectedIndexChanged += delegate
		{
			set(t.SelectedIndex);
			BatchOpEdited();
		};
		return t;
	}

	private ThemedCheckBox BpCheck(string text, bool value, Action<bool> set)
	{
		ThemedCheckBox c = new ThemedCheckBox
		{
			Text = text,
			Checked = value
		};
		c.CheckedChanged += delegate
		{
			set(c.Checked);
			BatchOpEdited();
		};
		return c;
	}

	private ThemedSlider BpSlider(string caption, double min, double max, double value, double def, int decimals, string suffix, Action<double> set)
	{
		ThemedSlider s = new ThemedSlider(caption, min, max, value, decimals, suffix)
		{
			DefaultValue = def
		};
		s.ValueChanged += delegate
		{
			set(s.Value);
			BatchOpEdited();
		};
		return s;
	}

	// A caption above a control, like LabeledField.
	private static Panel BpCaptioned(string caption, Control control)
	{
		Panel p = new Panel
		{
			BackColor = Color.Transparent,
			Height = Ui.S(20) + control.Height
		};
		Label cap = Caption(caption);
		cap.Location = new Point(0, 0);
		control.Location = new Point(0, Ui.S(20));
		p.Controls.Add(cap);
		p.Controls.Add(control);
		p.Resize += delegate
		{
			control.Width = p.Width;
		};
		return p;
	}

	// ---------------------------------------------------------------- export settings

	private void SyncExportControls()
	{
		bpSyncing = true;
		bpFormat.SelectedIndex = (int)bpExport.Format;
		bpDepth.SelectedIndex = (int)bpExport.Depth;
		bpPlace.SelectedIndex = (int)bpExport.Place;
		bpSources.SelectedIndex = (int)bpExport.Sources;
		SyncPlaceField();
		bpSyncing = false;
		ExportChanged();
	}

	private void SyncPlaceField()
	{
		bool wasSyncing = bpSyncing;
		bpSyncing = true;
		int i = bpPlace.SelectedIndex;
		bpPlaceField.Visible = i != 0;
		bpPlaceBrowse.Visible = i == 2;
		bpPlaceField.LabelText = i == 2 ? "Output folder" : "Subfolder name";
		bpPlaceField.Box.ReadOnly = Studio.IsLocked("batch.stack") || i == 2;
		bpPlaceField.Value = i == 2 ? bpExport.FolderPath : bpExport.SubfolderName;
		bpSyncing = wasSyncing;
		LayoutBatchPage();
	}

	private void ExportChanged()
	{
		if (bpSyncing)
		{
			return;
		}
		bpExport.Format = (BatchCore.FormatChoice)Math.Max(0, bpFormat.SelectedIndex);
		bpExport.Depth = (BatchCore.DepthChoice)Math.Max(0, bpDepth.SelectedIndex);
		bpExport.Place = (BatchCore.OutputPlace)Math.Max(0, bpPlace.SelectedIndex);
		bpExport.Sources = (BatchCore.SourceAction)Math.Max(0, bpSources.SelectedIndex);
		if (bpExport.Place == BatchCore.OutputPlace.Subfolder)
		{
			bpExport.SubfolderName = bpPlaceField.Value;
		}
		else if (bpExport.Place == BatchCore.OutputPlace.Folder)
		{
			bpExport.FolderPath = bpPlaceField.Value;
		}
		bpSourcesHint.Text = bpExport.Sources switch
		{
			BatchCore.SourceAction.MoveToRaw => "Files that were processed move into a " + BatchCore.RawFolder + " folder next to them, after their results are saved.",
			BatchCore.SourceAction.Delete => (Settings.DeletePermanently ? "Files that were processed are deleted permanently after their results are saved." : "Files that were processed go to the Recycle Bin after their results are saved."),
			_ => "Source files stay where they are. A result with the same name replaces its file.",
		};
		QueueBatchPlan();
	}

	// ---------------------------------------------------------------- preview

	private void QueueBatchPlan()
	{
		if (bpPlanTimer == null)
		{
			return;
		}
		bpPlanTimer.Stop();
		bpPlanTimer.Start();
	}

	private void RefreshBatchPlan()
	{
		if (bpCancel != null)
		{
			return;
		}
		string folder = bpFolder.Value;
		if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
		{
			bpPlan = null;
			bpFolderInfo.Text = string.IsNullOrEmpty(folder) ? "Choose the folder with your textures" : "Folder not found";
			bpPreview.SetRows(null);
			bpSummary.Text = "";
			bpRunBtn.Enabled = false;
			return;
		}
		List<string> files = BatchCore.Scan(folder, bpRecurse.Checked, bpExport);
		bpPlan = BatchCore.MakePlan(files, bpOps, bpExport);
		bpFolderInfo.Text = files.Count + (files.Count == 1 ? " image" : " images") + (bpRecurse.Checked ? " (with subfolders)" : "");
		List<RenamePreviewList.Row> rows = bpPlan.Notes.Select(n => new RenamePreviewList.Row
		{
			Left = "⚠  " + n,
			Note = true
		}).ToList();
		foreach (BatchCore.Output o in bpPlan.Outputs)
		{
			bool overSource = o.Overwrites && o.Sources.Any(s => string.Equals(s, o.Target, StringComparison.OrdinalIgnoreCase));
			rows.Add(new RenamePreviewList.Row
			{
				Left = string.Join(", ", o.Sources.Select(Path.GetFileName)),
				Right = Relative(folder, o.Target) + "   ·   " + o.Steps + (o.Overwrites ? (overSource ? "  (replaces the source)" : "  (replaces an existing file)") : ""),
				Warn = o.Overwrites
			});
		}
		bpPreview.SetRows(rows);
		int n = bpPlan.Outputs.Count;
		string sources = bpExport.Sources switch
		{
			BatchCore.SourceAction.MoveToRaw => " · " + bpPlan.Consumed.Count + " sources move to " + BatchCore.RawFolder,
			BatchCore.SourceAction.Delete => " · " + bpPlan.Consumed.Count + (Settings.DeletePermanently ? " sources are deleted" : " sources go to the Recycle Bin"),
			_ => "",
		};
		bpSummary.Text = bpOps.Count(o => o.Enabled) == 0 ? "The stack is empty" : (n == 0 ? "Nothing to do: no file matches the steps" : n + (n == 1 ? " file to write" : " files to write") + sources + (bpPlan.Notes.Count > 0 ? " · " + bpPlan.Notes.Count + (bpPlan.Notes.Count == 1 ? " note" : " notes") : ""));
		bpRunBtn.Enabled = n > 0;
	}

	private static string Relative(string root, string path)
	{
		string r = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
		return path.StartsWith(r, StringComparison.OrdinalIgnoreCase) ? path.Substring(r.Length) : path;
	}

	// ---------------------------------------------------------------- run

	private async Task RunBatch()
	{
		if (bpCancel != null)
		{
			bpCancel.Cancel();
			bpRunBtn.Enabled = false;
			bpRunBtn.Text = "Cancelling…";
			return;
		}
		bpPlanTimer.Stop();
		RefreshBatchPlan();
		BatchCore.Plan plan = bpPlan;
		if (plan == null || plan.Outputs.Count == 0)
		{
			return;
		}
		int replaced = plan.Outputs.Count(o => o.Overwrites);
		List<string> confirm = new List<string>();
		if (bpExport.Sources == BatchCore.SourceAction.Delete && plan.Consumed.Count > 0)
		{
			confirm.Add(plan.Consumed.Count + " source " + (plan.Consumed.Count == 1 ? "file " : "files ") + (Settings.DeletePermanently ? (plan.Consumed.Count == 1 ? "is" : "are") + " deleted permanently after processing." : (plan.Consumed.Count == 1 ? "goes" : "go") + " to the Recycle Bin after processing."));
		}
		if (replaced > 0 && Settings.ConfirmOverwrite)
		{
			confirm.Add(replaced + " existing " + (replaced == 1 ? "file is" : "files are") + " replaced.");
		}
		if (confirm.Count > 0 && MessageBox.Show(this, string.Join("\n", confirm) + "\n\nRun the batch?", "Run batch", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
		{
			return;
		}
		SaveBatchSession();
		BatchCore.Export ex = new BatchCore.Export
		{
			Format = bpExport.Format,
			Depth = bpExport.Depth,
			Place = bpExport.Place,
			SubfolderName = bpExport.SubfolderName,
			FolderPath = bpExport.FolderPath,
			Sources = bpExport.Sources
		};
		bpCancel = new CancellationTokenSource();
		CancellationToken token = bpCancel.Token;
		bpRunBtn.Text = "Cancel";
		bpRunBtn.Role = FlatButton.ButtonRole.Secondary;
		bpRunBtn.ApplyTheme(Theme.Current);
		Progress<int> progress = new Progress<int>(delegate(int v)
		{
			bpProgress.Value = v;
		});
		try
		{
			BatchCore.Result r = await Task.Run(() => BatchCore.Run(plan, ex, progress, token));
			if (r.Cancelled)
			{
				Notifier.Warning("Batch cancelled. Nothing was saved, moved or deleted.");
			}
			else
			{
				string moved = r.Moved > 0 ? ", moved " + r.Moved + " to " + BatchCore.RawFolder : (r.Deleted > 0 ? (Settings.DeletePermanently ? ", deleted " + r.Deleted : ", sent " + r.Deleted + " to the Recycle Bin") : "");
				if (r.Errors.Count == 0)
				{
					Notifier.Success("Batch done: wrote " + r.Written + (r.Written == 1 ? " file" : " files") + moved + ".");
					OpenOutputFolder(r.FirstOutput);
				}
				else
				{
					Notifier.Error("Batch finished with " + r.Errors.Count + (r.Errors.Count == 1 ? " error" : " errors") + " (wrote " + r.Written + moved + "). " + string.Join("; ", r.Errors.Take(3)));
				}
			}
		}
		catch (Exception e)
		{
			Notifier.Error("Batch failed: " + e.Message);
		}
		finally
		{
			bpCancel.Dispose();
			bpCancel = null;
			bpProgress.Value = 0;
			bpRunBtn.Text = "Run batch";
			bpRunBtn.Role = FlatButton.ButtonRole.Accent;
			bpRunBtn.ApplyTheme(Theme.Current);
			RefreshBatchPlan();
		}
	}

	// ---------------------------------------------------------------- layout

	private void LayoutBatchPage()
	{
		if (pageBatch == null || bpRunBtn == null)
		{
			return;
		}
		int width = pageBatch.Width;
		int height = pageBatch.Height;
		// Side columns give way on small windows so the step settings keep room.
		int side = Math.Max(Ui.S(250), Math.Min(Ui.S(290), width / 4));
		int inner = side - Pad * 2;
		// Left: folder, then the stack.
		bpSourceCard.Location = new Point(0, 0);
		int y = bpSourceCard.ContentTop;
		int bw = Ui.S(84);
		bpFolder.Location = new Point(Pad, y);
		bpFolder.Width = inner - bw - Ui.S(8);
		bpBrowse.Location = new Point(bpFolder.Right + Ui.S(8), y + Ui.S(20) + (Ui.S(34) - bpBrowse.Height) / 2);
		bpBrowse.Width = bw;
		bpBrowse.Height = Ui.S(34);
		y = bpFolder.Bottom + Ui.S(4);
		bpRecurse.Location = new Point(Pad, y);
		bpRecurse.Width = inner;
		bpFolderInfo.Location = new Point(Pad, bpRecurse.Bottom + Ui.S(2));
		bpFolderInfo.Size = new Size(inner, Ui.S(18));
		bpSourceCard.Size = new Size(side, bpFolderInfo.Bottom + Pad);
		bpStackCard.Location = new Point(0, bpSourceCard.Bottom + Gap);
		bpStackCard.Size = new Size(side, Math.Max(Ui.S(200), height - bpStackCard.Top));
		int sy = bpStackCard.ContentTop;
		if (Studio.Stacks.Count > 0)
		{
			bpStudioCombo.Location = new Point(Pad, sy);
			bpStudioCombo.Width = inner;
			sy = bpStudioCombo.Bottom + Ui.S(8);
		}
		bpAddCombo.Location = new Point(Pad, sy);
		bpAddCombo.Width = inner;
		int sby = bpStackCard.Height - Pad - Ui.S(34);
		int half = (inner - Ui.S(8)) / 2;
		bpSaveStack.SetBounds(Pad, sby, half, Ui.S(34));
		bpLoadStack.SetBounds(Pad + half + Ui.S(8), sby, inner - half - Ui.S(8), Ui.S(34));
		bpStack.Location = new Point(Pad, bpAddCombo.Bottom + Ui.S(10));
		bpStack.Size = new Size(inner, Math.Max(Ui.S(60), sby - Ui.S(10) - bpStack.Top));
		// Right: export settings and Run.
		int rside = Math.Max(Ui.S(272), Math.Min(Ui.S(290), width / 4));
		inner = rside - Pad * 2;
		int rx = width - rside;
		bpExportCard.Location = new Point(rx, 0);
		bpExportCard.Size = new Size(rside, height);
		y = bpExportCard.ContentTop;
		y = Stack(bpCapFormat, bpFormat, Pad, y, inner);
		y = Stack(bpCapDepth, bpDepth, Pad, y, inner);
		y = Stack(bpCapPlace, bpPlace, Pad, y, inner);
		if (bpPlaceField.Visible)
		{
			bpPlaceField.Location = new Point(Pad, y - Ui.S(4));
			bpPlaceField.Width = bpPlaceBrowse.Visible ? inner - bw - Ui.S(8) : inner;
			bpPlaceBrowse.SetBounds(bpPlaceField.Right + Ui.S(8), bpPlaceField.Top + Ui.S(20), bw, Ui.S(34));
			y = bpPlaceField.Bottom + Ui.S(10);
		}
		y = Stack(bpCapSources, bpSources, Pad, y, inner);
		bpSourcesHint.Location = new Point(Pad, y - Ui.S(6));
		bpSourcesHint.Size = new Size(inner, Ui.S(54));
		int ry = bpExportCard.Height - Pad - bpRunBtn.Height;
		bpRunBtn.Location = new Point(Pad, ry);
		bpRunBtn.Width = inner;
		bpProgress.Location = new Point(Pad, ry - Ui.S(14));
		bpProgress.Width = inner;
		// Centre: step settings over the preview.
		int mx = side + Gap;
		int mw = Math.Max(Ui.S(200), rx - Gap - mx);
		int pw = mw - Pad * 2;
		int rowsW = pw - Ui.S(10);
		int contentH = LayoutBatchParams(rowsW);
		// The preview keeps at least about ten rows; longer settings scroll.
		int maxParams = Math.Max(Ui.S(160), height - Gap - Ui.S(210));
		int paramsH = Math.Min(maxParams, bpParamsCard.ContentTop + contentH + Pad);
		int viewH = paramsH - bpParamsCard.ContentTop - Ui.S(8);
		int clamped = Math.Max(0, Math.Min(bpParamsScroll, contentH - viewH));
		if (clamped != bpParamsScroll)
		{
			bpParamsScroll = clamped;
			LayoutBatchParams(rowsW);
		}
		bpParamsCard.SetBounds(mx, 0, mw, paramsH);
		bpParams.SetBounds(Pad, bpParamsCard.ContentTop, pw, viewH);
		bpParamsBar.SetBounds(mw - Ui.S(10), bpParamsCard.ContentTop, Ui.S(4), viewH);
		bpParamsBar.Content = contentH;
		bpParamsBar.View = viewH;
		bpParamsBar.Offset = bpParamsScroll;
		bpParamsBar.Invalidate();
		bpPreviewCard.SetBounds(mx, paramsH + Gap, mw, Math.Max(Ui.S(120), height - paramsH - Gap));
		bpSummary.SetBounds(Pad, bpPreviewCard.Height - Pad - Ui.S(20), pw, Ui.S(20));
		bpPreview.SetBounds(Pad, bpPreviewCard.ContentTop, pw, Math.Max(Ui.S(40), bpSummary.Top - Ui.S(8) - bpPreviewCard.ContentTop));
	}

	// Places the step settings rows; returns their total height.
	private int LayoutBatchParams(int width)
	{
		int y = -bpParamsScroll;
		int gap = Ui.S(10);
		foreach (KeyValuePair<Control[], float[]> row in bpRows)
		{
			Control[] cells = row.Key;
			float[] weights = row.Value;
			float total = weights.Sum();
			int avail = width - gap * (cells.Length - 1);
			int x = 0;
			int rowH = 0;
			for (int i = 0; i < cells.Length; i++)
			{
				int w = i == cells.Length - 1 ? width - x : (int)(avail * weights[i] / total);
				Control c = cells[i];
				if (c != null)
				{
					c.Location = new Point(x, y);
					c.Width = w;
					if (c is Label hint && hint.Name == "capBpHint")
					{
						hint.Height = TextRenderer.MeasureText(hint.Text, hint.Font, new Size(w, 0), TextFormatFlags.WordBreak).Height + Ui.S(4);
					}
					rowH = Math.Max(rowH, c.Height);
				}
				x += w + gap;
			}
			// Column captions sit close to the row they label.
			bool header = cells.Any(c => c is Label l && l.Name == "capBp");
			y += rowH + (header ? Ui.S(2) : gap);
		}
		return y + bpParamsScroll;
	}
}
