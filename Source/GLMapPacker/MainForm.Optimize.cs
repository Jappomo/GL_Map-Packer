using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GLMapPacker;

// The Optimize part of the Mesh tab: the textures inside a GLB, made smaller, with a before/after of each. The
// list follows the settings as they change; only Export writes a file. Core logic: OptimizeCore.
public partial class MainForm
{
	private static readonly int[] OptimizeSizes = { 0, 4096, 2048, 1024, 512, 256 };

	private Label opCapOp;
	private ThemedComboBox opOpCombo;
	private TitledCard opModelCard;
	private FileDropBox opModelBox;
	private Label opInfo;
	private Label opCapSize;
	private ThemedComboBox opSizeCombo;
	private Label opCapFormat;
	private SegmentedToggle opFormatToggle;
	private ThemedSlider opQuality;
	private ThemedSlider opDataQuality;
	private ThemedProgress opProgress;
	private FlatButton opExportBtn;

	private TitledCard opListCard;
	private OptimizeList opList;
	private Label opTotals;

	private TitledCard opPreviewCard;
	private PreviewBox opPreview;
	private Label opStatus;

	private OptimizeCore.Model opModel;
	private bool opBusy;
	// Counts changes of model or settings; work started for an older count is dropped.
	private int opRun;
	private int opShown;
	private Timer opDelay;

	private void BuildOptimizePage()
	{
		opCapOp = Caption("Operation");
		opOpCombo = MeshOperationCombo();

		opModelCard = Card("Mesh");
		opModelBox = new FileDropBox { Caption = "Model", Prompt = "drop or click  (GLB, glTF)", Filter = "glTF models|*.glb;*.gltf|All files|*.*" };
		opModelBox.FileChanged += delegate { LoadOptimizeModel(opModelBox.FilePath); };
		opInfo = new Label { AutoSize = false, Font = Ui.Small, Text = OptimizeIntro };
		opCapSize = Caption("Maximum size");
		opSizeCombo = new ThemedComboBox();
		opSizeCombo.Items.AddRange(OptimizeSizes.Select(s => (object)(s == 0 ? "Keep" : s + " px")).ToArray());
		opSizeCombo.SelectedIndex = 2;
		opCapFormat = Caption("Format");
		opFormatToggle = new SegmentedToggle { Options = new[] { "JPEG", "Keep format" }, SelectedIndex = 0 };
		opQuality = new ThemedSlider("JPEG quality, color", 40, 100, 85, 0);
		opDataQuality = new ThemedSlider("JPEG quality, normal and masks", 40, 100, 88, 0);
		opProgress = new ThemedProgress { Visible = false };
		opExportBtn = new FlatButton { Text = "Export GLB", Role = FlatButton.ButtonRole.Accent, Enabled = false };
		opExportBtn.Click += async delegate { await ExportOptimized(); };
		opDelay = new Timer { Interval = 350 };
		opDelay.Tick += async delegate
		{
			opDelay.Stop();
			await RunOptimize();
		};
		opSizeCombo.SelectedIndexChanged += delegate { OptimizeSettingsChanged(); };
		opFormatToggle.SelectedIndexChanged += delegate { OptimizeSettingsChanged(); };
		opQuality.ValueChanged += delegate { OptimizeSettingsChanged(); };
		opDataQuality.ValueChanged += delegate { OptimizeSettingsChanged(); };
		opModelCard.AllowDrop = true;
		opModelCard.DragEnter += AtlasDragEnter;
		opModelCard.DragDrop += delegate(object sender, DragEventArgs e)
		{
			if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
			{
				opModelBox.SetFileSilently(files[0]);
				LoadOptimizeModel(files[0]);
			}
		};
		opModelCard.Controls.AddRange(new Control[]
		{
			opCapOp, opOpCombo, opModelBox, opInfo, opCapSize, opSizeCombo, opCapFormat, opFormatToggle, opQuality, opDataQuality, opProgress, opExportBtn
		});

		opListCard = Card("Textures");
		opList = new OptimizeList { EmptyText = "The textures inside the model appear here." };
		opList.SelectionChanged += async delegate { await ShowOptimizeTexture(); };
		opList.TicksChanged += async delegate
		{
			UpdateOptimizeTotals();
			await ShowOptimizeTexture();
		};
		opTotals = new Label { AutoSize = false, Font = Ui.Small, Text = "" };
		opListCard.Controls.AddRange(new Control[] { opList, opTotals });

		opPreviewCard = Card("Before and after");
		opPreview = new PreviewBox { EmptyText = "Compare each texture here", EmptyHint = "Load a GLB, then drag the divider", CompareLabel = "Original", ImageLabel = "Optimized" };
		opStatus = new Label { AutoSize = false, Font = Ui.Small, Text = "" };
		opPreviewCard.Controls.AddRange(new Control[] { opPreview, opStatus });

		pageMerge.Controls.Add(opModelCard);
		pageMerge.Controls.Add(opListCard);
		pageMerge.Controls.Add(opPreviewCard);
		Disposed += delegate { opDelay.Dispose(); };
	}

	private const string OptimizeIntro = "A model for the web or a game that loads GLB files directly. Unreal and Unity compress textures on import.";

	private void LayoutOptimizePage(int leftW, int midW, int rightW, int gap, int h)
	{
		int pad = TitledCard.Pad;
		opModelCard.Bounds = new Rectangle(0, 0, leftW, h);
		opListCard.Bounds = new Rectangle(leftW + gap, 0, midW, h);
		opPreviewCard.Bounds = new Rectangle(leftW + gap + midW + gap, 0, rightW, h);

		int cw = leftW - pad * 2;
		int y = MeshHasChoice ? Stack(opCapOp, opOpCombo, pad, opModelCard.ContentTop, cw) : opModelCard.ContentTop;
		opModelBox.Bounds = new Rectangle(pad, y, cw, Ui.S(44));
		opInfo.Bounds = new Rectangle(pad, opModelBox.Bottom + Ui.S(8), cw, Ui.S(50));
		opFormatToggle.Height = Ui.S(34);
		y = Stack(opCapSize, opSizeCombo, pad, opInfo.Bottom + Ui.S(6), cw);
		y = Stack(opCapFormat, opFormatToggle, pad, y, cw);
		opQuality.Location = new Point(pad, y);
		opQuality.Width = cw;
		opDataQuality.Location = new Point(pad, opQuality.Bottom + Ui.S(10));
		opDataQuality.Width = cw;
		int by = h - pad - Ui.S(42);
		opExportBtn.Bounds = new Rectangle(pad, by, cw, Ui.S(42));
		opProgress.Bounds = new Rectangle(pad, by - Ui.S(16), cw, Ui.S(8));

		cw = midW - pad * 2;
		int totalsH = Ui.S(40);
		opTotals.Bounds = new Rectangle(pad, h - pad - totalsH, cw, totalsH);
		opList.Bounds = new Rectangle(pad, opListCard.ContentTop, cw, opTotals.Top - opListCard.ContentTop - Ui.S(10));

		cw = rightW - pad * 2;
		opStatus.Bounds = new Rectangle(pad, h - pad - totalsH, cw, totalsH);
		opPreview.Bounds = new Rectangle(pad, opPreviewCard.ContentTop, cw, opStatus.Top - opPreviewCard.ContentTop - Ui.S(10));
	}

	private OptimizeCore.Options OptimizeOptions => new OptimizeCore.Options
	{
		MaxSize = OptimizeSizes[Math.Max(0, opSizeCombo.SelectedIndex)],
		Jpeg = opFormatToggle.SelectedIndex == 0,
		Quality = (int)Math.Round(opQuality.Value),
		DataQuality = (int)Math.Round(opDataQuality.Value)
	};

	private async void LoadOptimizeModel(string path)
	{
		int run = ++opRun;
		opDelay.Stop();
		opModel = null;
		opReady = false;
		opProgress.Visible = false;
		opList.SetItems(new List<OptimizeCore.Texture>());
		SetOptimizePreview(null, null);
		opStatus.Text = "";
		opInfo.Text = OptimizeIntro;
		UpdateOptimizeTotals();
		if (string.IsNullOrEmpty(path))
		{
			return;
		}
		try
		{
			OptimizeCore.Model model = await Task.Run(() => OptimizeCore.Load(path));
			if (run != opRun)
			{
				return;
			}
			opModel = model;
		}
		catch (Exception ex)
		{
			if (run == opRun)
			{
				opModelBox.SetFileSilently(null);
				Notifier.Error("Couldn't load the model: " + ex.Message);
			}
			return;
		}
		opInfo.Text = OptimizeCore.Bytes(opModel.FileSize) + ", " + OptimizeCore.Bytes(opModel.TextureBytes) + " of it in " + opModel.Textures.Count + (opModel.Textures.Count == 1 ? " texture." : " textures.");
		opList.SetItems(opModel.Textures);
		UpdateOptimizeTotals();
		if (opModel.Textures.Count == 0)
		{
			opInfo.Text = "This model has no textures inside.";
			return;
		}
		await RunOptimize();
	}

	private void OptimizeSettingsChanged()
	{
		if (opModel != null)
		{
			opRun++;
			opReady = false;
			UpdateOptimizeTotals();
			opDelay.Stop();
			opDelay.Start();
		}
	}

	// True when every texture matches the current settings, so Export writes what the list shows.
	private bool opReady;

	private async Task RunOptimize()
	{
		OptimizeCore.Model model = opModel;
		if (model == null)
		{
			return;
		}
		int run = ++opRun;
		opReady = false;
		UpdateOptimizeTotals();
		// Only one run works on the textures at a time; an older one stops after its current texture.
		while (opBusy)
		{
			await Task.Delay(30);
			if (run != opRun)
			{
				return;
			}
		}
		OptimizeCore.Options opt = OptimizeOptions;
		opBusy = true;
		opProgress.Value = 0;
		opProgress.Visible = true;
		try
		{
			for (int i = 0; i < model.Textures.Count && run == opRun; i++)
			{
				OptimizeCore.Texture t = model.Textures[i];
				await Task.Run(() => OptimizeCore.Process(t, opt));
				if (IsDisposed || run != opRun)
				{
					return;
				}
				opProgress.Value = (i + 1) * 100 / model.Textures.Count;
				opList.Invalidate();
				if (i == opList.SelectedIndex)
				{
					_ = ShowOptimizeTexture();
				}
			}
			opReady = true;
		}
		catch (OutOfMemoryException)
		{
			Notifier.Error("Not enough memory for a texture this large.");
		}
		catch (Exception ex)
		{
			Notifier.Error("Couldn't optimize the textures: " + ex.Message);
		}
		finally
		{
			opBusy = false;
			if (!IsDisposed && run == opRun)
			{
				opProgress.Visible = false;
				UpdateOptimizeTotals();
			}
		}
	}

	private void UpdateOptimizeTotals()
	{
		bool ready = opModel != null && opReady && !opBusy && !opDelay.Enabled;
		opExportBtn.Enabled = ready && opModel.Textures.Any(t => t.Changes);
		if (opModel == null || opModel.Textures.Count == 0)
		{
			opTotals.Text = "";
			return;
		}
		if (!ready)
		{
			opTotals.Text = "Working out the new sizes…";
			return;
		}
		long before = opModel.TextureBytes, after = opModel.Textures.Sum(t => (long)t.Bytes);
		long video = opModel.Textures.Sum(t => t.OldVideoMemory), newVideo = opModel.Textures.Sum(t => t.VideoMemory);
		opTotals.Text = after == before ? "Nothing to save with these settings."
			: "Textures " + OptimizeCore.Bytes(before) + " → " + OptimizeCore.Bytes(after)
			+ "\nVideo memory " + OptimizeCore.Bytes(video) + (video == newVideo ? ", no change" : " → " + OptimizeCore.Bytes(newVideo));
	}

	private void SetOptimizePreview(Bitmap after, Bitmap before)
	{
		Image old = opPreview.Image, oldCompare = opPreview.CompareImage;
		opPreview.CompareImage = before;
		opPreview.Image = after;
		if (oldCompare != old)
		{
			oldCompare?.Dispose();
		}
		old?.Dispose();
	}

	private async Task ShowOptimizeTexture()
	{
		int shown = ++opShown;
		OptimizeCore.Model model = opModel;
		if (model == null || opList.SelectedIndex < 0)
		{
			return;
		}
		OptimizeCore.Texture t = model.Textures[opList.SelectedIndex];
		if (t.Kept != null)
		{
			SetOptimizePreview(null, null);
			opStatus.Text = t.Name + ": " + t.Kept + ".";
			return;
		}
		byte[] changed = t.Changes ? t.NewData : null;
		string mime = t.NewMime;
		int w = changed == null ? t.Width : t.NewWidth, h = changed == null ? t.Height : t.NewHeight;
		try
		{
			Bitmap[] pair = await Task.Run(() =>
			{
				Bitmap before = PreviewOf(t.Data, t.Mime);
				return new[] { changed == null ? before : PreviewOf(changed, mime), changed == null ? null : before };
			});
			if (shown != opShown || model != opModel || IsDisposed)
			{
				pair[0].Dispose();
				pair[1]?.Dispose();
				return;
			}
			opPreview.PixelRatio = (float)w / pair[0].Width;
			opPreview.InfoText = OptimizeList.RoleName(t.Role) + " • " + w + "×" + h;
			SetOptimizePreview(pair[0], pair[1]);
			opStatus.Text = changed == null ? t.Name + " stays as it is." : t.Name + ": " + OptimizeCore.Bytes(t.Data.Length) + " → " + OptimizeCore.Bytes(changed.Length) + (t.Note.Length > 0 ? " (" + t.Note + ")" : "") + ".";
		}
		catch (Exception ex)
		{
			if (shown == opShown)
			{
				opStatus.Text = "No preview: " + ex.Message;
			}
		}
	}

	private static Bitmap PreviewOf(byte[] data, string mime)
	{
		FloatImage img = OptimizeCore.Decode(data, mime);
		Size s = FloatImage.FitSize(img.Width, img.Height, Math.Min(2048, Math.Max(img.Width, img.Height)));
		return img.Resize(s.Width, s.Height).ToBitmap();
	}

	private async Task ExportOptimized()
	{
		OptimizeCore.Model model = opModel;
		if (model == null || !opExportBtn.Enabled)
		{
			return;
		}
		string path = OptimizeCore.DefaultOutput(model.Path);
		if (!ConfirmReplace(new[] { path }))
		{
			return;
		}
		// Nothing may change under the export.
		opBusy = true;
		opModelCard.Enabled = opList.Enabled = false;
		UpdateOptimizeTotals();
		try
		{
			await Task.Run(() => OptimizeCore.Save(model, path));
			long size = new FileInfo(path).Length;
			Notifier.Success(Path.GetFileName(path) + ": " + OptimizeCore.Bytes(model.FileSize) + " → " + OptimizeCore.Bytes(size));
			OpenOutputFolder(path);
		}
		catch (Exception ex)
		{
			Notifier.Error("Export failed: " + ex.Message);
		}
		finally
		{
			opBusy = false;
			opModelCard.Enabled = opList.Enabled = true;
			UpdateOptimizeTotals();
		}
	}
}
