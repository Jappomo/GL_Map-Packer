using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GLMapPacker;

// The Transfer half of the Mesh tab: a textured source model, a destination model with other UVs, one button
// that carries the textures across, and a preview of every map before exporting. Core logic: TransferCore.
public partial class MainForm
{
	private static readonly string[] ModelExtensions = { ".obj", ".gltf", ".glb" };

	private const string ModelFilter = "Models|*.obj;*.gltf;*.glb|All files|*.*";

	// The operation picker tops the left card of every layout; they all show the same choice. A studio can hide
	// operations, so a picker holds only the visible ones.
	private static readonly string[] MeshOperations = { "Merge materials", "Transfer textures", "Optimize textures" };

	private static readonly string[] MeshHideKeys = { "mesh.merge", "mesh.transfer", "mesh.optimize" };

	private static int[] VisibleOperations()
	{
		int[] all = Enumerable.Range(0, MeshOperations.Length).ToArray();
		int[] visible = all.Where(i => !Studio.IsHidden(MeshHideKeys[i])).ToArray();
		return visible.Length > 0 ? visible : all;
	}

	private static bool MeshHasChoice => VisibleOperations().Length > 1;
	private Label mgCapOp;
	private ThemedComboBox mgOpCombo;
	private Label tfCapOp;
	private ThemedComboBox tfOpCombo;

	private TitledCard tfSourceCard;
	private FileDropBox tfSourceBox;
	private Label tfSourceInfo;
	private Label tfCapMaterial;
	private ThemedComboBox tfMaterialCombo;
	private readonly Dictionary<Settings.MapKind, FileDropBox> tfSlots = new Dictionary<Settings.MapKind, FileDropBox>();
	private Label tfSlotHint;
	private SlotList tfSlotList;

	private TitledCard tfDestCard;
	private FileDropBox tfDestBox;
	private Label tfDestInfo;
	private Label tfCapRes;
	private ThemedComboBox tfResCombo;
	private Label tfCapAlign;
	private SegmentedToggle tfAlignToggle;
	private ThemedSlider tfDistance;
	private Label tfCapNormal;
	private SegmentedToggle tfNormalToggle;
	private Label tfCapBits;
	private SegmentedToggle tfBitToggle;
	private ThemedCheckBox tfExportModel;
	private ThemedProgress tfProgress;
	private FlatButton tfRunBtn;
	private FlatButton tfExportBtn;

	private TitledCard tfPreviewCard;
	private ThemedComboBox tfMapCombo;
	private PreviewBox tfPreview;
	private Label tfStatus;

	private ModelMesh tfSource;
	private ModelMesh tfDest;
	private TransferCore.Result tfResult;
	private readonly List<KeyValuePair<int, Settings.MapKind>> tfViews = new List<KeyValuePair<int, Settings.MapKind>>();
	private bool tfBusy;
	private bool tfSyncing;

	private void BuildTransferPage()
	{
		mgCapOp = Caption("Operation");
		mgOpCombo = MeshOperationCombo();
		mgModelCard.Controls.Add(mgCapOp);
		mgModelCard.Controls.Add(mgOpCombo);
		tfCapOp = Caption("Operation");
		tfOpCombo = MeshOperationCombo();

		// ---- Source ----
		tfSourceCard = Card("Mesh");
		tfSourceBox = new FileDropBox { Caption = "Source", Prompt = "drop or click  (OBJ, glTF, GLB)", Filter = ModelFilter };
		tfSourceBox.FileChanged += delegate { LoadTransferSource(tfSourceBox.FilePath); };
		tfSourceBox.MultipleDropped += DropOnSource;
		tfSourceInfo = new Label { AutoSize = false, Font = Ui.Small, Text = "The model with the textures. A GLB brings its own." };
		tfCapMaterial = Caption("Textures for material");
		tfMaterialCombo = new ThemedComboBox();
		tfMaterialCombo.SelectedIndexChanged += delegate { ShowTransferSlots(); };
		tfSlotList = new SlotList();
		tfSourceCard.Controls.Add(tfSlotList);
		foreach (Settings.MapKind k in MeshSlots)
		{
			Settings.MapKind kind = k;
			FileDropBox box = new FileDropBox
			{
				Caption = SlotLabel(k),
				Prompt = "drop or click",
				Filter = ImageFilter
			};
			box.FileChanged += delegate { OnTransferSlotChanged(kind, box.FilePath); };
			box.MultipleDropped += DropOnSource;
			tfSlots[k] = box;
		}
		int capW = MergeSlots.Select(k => tfSlots[k]).Max(b => TextRenderer.MeasureText(b.Caption, Ui.Label).Width) + Ui.S(18);
		foreach (FileDropBox b in tfSlots.Values)
		{
			b.CaptionWidth = Math.Max(b.CaptionWidth, capW);
			tfSlotList.Controls.Add(b);
		}
		tfSlotHint = new Label { AutoSize = false, Font = Ui.Small, Text = "Drop several textures at once to fill the slots by suffix." };
		tfSourceCard.AllowDrop = true;
		tfSourceCard.DragEnter += AtlasDragEnter;
		tfSourceCard.DragDrop += delegate(object sender, DragEventArgs e)
		{
			if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
			{
				DropOnSource(files);
			}
		};
		tfSourceCard.Controls.AddRange(new Control[] { tfCapOp, tfOpCombo, tfSourceBox, tfSourceInfo, tfCapMaterial, tfMaterialCombo, tfSlotHint });

		// ---- Destination ----
		tfDestCard = Card("Destination");
		tfDestBox = new FileDropBox { Caption = "Model", Prompt = "drop or click  (OBJ, glTF, GLB)", Filter = ModelFilter };
		tfDestBox.FileChanged += delegate { LoadTransferDest(tfDestBox.FilePath); };
		tfDestInfo = new Label { AutoSize = false, Font = Ui.Small, Text = "The model that receives them. It needs UVs." };
		tfCapRes = Caption("Output resolution");
		tfResCombo = new ThemedComboBox();
		tfResCombo.Items.AddRange(new object[] { "Auto (largest source)", "512 px", "1024 px", "2048 px", "4096 px", "8192 px" });
		tfResCombo.SelectedIndex = 0;
		tfCapAlign = Caption("Position");
		tfAlignToggle = new SegmentedToggle { Options = new[] { "As placed", "Fit to source" }, SelectedIndex = 0 };
		tfDistance = new ThemedSlider("Search distance", 0.5, 25.0, 5.0, 1, "%");
		tfCapNormal = Caption("Normal maps");
		tfNormalToggle = new SegmentedToggle { Options = new[] { "OpenGL", "DirectX" }, SelectedIndex = Settings.DirectX ? 1 : 0 };
		tfCapBits = Caption("PNG bit depth");
		tfBitToggle = new SegmentedToggle { Options = new[] { "8-bit", "16-bit" }, SelectedIndex = 0 };
		tfExportModel = new ThemedCheckBox { Text = "Export the model with its textures", Checked = true };
		tfProgress = new ThemedProgress { Visible = false };
		tfRunBtn = new FlatButton { Text = "Transfer", Role = FlatButton.ButtonRole.Accent, Enabled = false };
		tfRunBtn.Click += async delegate { await RunTransfer(); };
		tfExportBtn = new FlatButton { Text = "Export", Role = FlatButton.ButtonRole.Secondary, Enabled = false };
		tfExportBtn.Click += async delegate { await ExportTransfer(); };
		// A changed setting makes the shown result out of date.
		tfResCombo.SelectedIndexChanged += delegate { ClearTransferResult(); };
		tfAlignToggle.SelectedIndexChanged += delegate { ClearTransferResult(); };
		tfDistance.ValueChanged += delegate { ClearTransferResult(); };
		tfNormalToggle.SelectedIndexChanged += delegate { ClearTransferResult(); };
		tfDestCard.Controls.AddRange(new Control[]
		{
			tfDestBox, tfDestInfo, tfCapRes, tfResCombo, tfCapAlign, tfAlignToggle, tfDistance, tfCapNormal, tfNormalToggle,
			tfCapBits, tfBitToggle, tfExportModel, tfProgress, tfRunBtn, tfExportBtn
		});

		// ---- Preview ----
		tfPreviewCard = Card("Result");
		tfMapCombo = new ThemedComboBox { Enabled = false };
		tfMapCombo.SelectedIndexChanged += delegate { ShowTransferMap(); };
		tfPreview = new PreviewBox
		{
			EmptyText = "The new textures appear here",
			EmptyHint = "Load both models, then press Transfer"
		};
		tfStatus = new Label { AutoSize = false, Font = Ui.Small, Text = "" };
		tfPreviewCard.Controls.AddRange(new Control[] { tfMapCombo, tfPreview, tfStatus });

		pageMerge.Controls.Add(tfSourceCard);
		pageMerge.Controls.Add(tfDestCard);
		pageMerge.Controls.Add(tfPreviewCard);
		BuildOptimizePage();
		SetMeshOperation(VisibleOperations()[0]);
		ShowTransferSlots();
	}

	private ThemedComboBox MeshOperationCombo()
	{
		ThemedComboBox combo = new ThemedComboBox();
		combo.Items.AddRange(VisibleOperations().Select(i => (object)MeshOperations[i]).ToArray());
		combo.SelectedIndex = 0;
		combo.SelectedIndexChanged += delegate { SetMeshOperation(VisibleOperations()[combo.SelectedIndex]); };
		return combo;
	}

	private void SetMeshOperation(int index)
	{
		// Setting the same index again raises no event, so the pickers settle at once.
		mgOpCombo.SelectedIndex = tfOpCombo.SelectedIndex = opOpCombo.SelectedIndex = Math.Max(0, Array.IndexOf(VisibleOperations(), index));
		Redraw.Once(pageMerge, delegate
		{
			mgModelCard.Visible = mgMatCard.Visible = mgPreviewCard.Visible = index == 0;
			tfSourceCard.Visible = tfDestCard.Visible = tfPreviewCard.Visible = index == 1;
			opModelCard.Visible = opListCard.Visible = opPreviewCard.Visible = index == 2;
		});
	}

	private void LayoutTransferPage(int leftW, int midW, int rightW, int gap, int h)
	{
		int pad = TitledCard.Pad;
		tfSourceCard.Bounds = new Rectangle(0, 0, leftW, h);
		tfDestCard.Bounds = new Rectangle(leftW + gap, 0, midW, h);
		tfPreviewCard.Bounds = new Rectangle(leftW + gap + midW + gap, 0, rightW, h);

		int cw = leftW - pad * 2;
		int y = MeshHasChoice ? Stack(tfCapOp, tfOpCombo, pad, tfSourceCard.ContentTop, cw) : tfSourceCard.ContentTop;
		tfSourceBox.Bounds = new Rectangle(pad, y, cw, Ui.S(44));
		tfSourceInfo.Bounds = new Rectangle(pad, tfSourceBox.Bottom + Ui.S(8), cw, Ui.S(32));
		y = Stack(tfCapMaterial, tfMaterialCombo, pad, tfSourceInfo.Bottom + Ui.S(6), cw) - Ui.S(2);
		foreach (FileDropBox box in tfSlots.Values)
		{
			box.Height = Ui.S(40);
		}
		int slots = ShownMeshSlots.Count();
		tfSlotList.Bounds = new Rectangle(pad, y, cw, Math.Min(slots * Ui.S(46) - Ui.S(6), h - Ui.S(10) - y));
		tfSlotList.Arrange(SlotItems(ShownMeshSlots.Select(k => tfSlots[k]), Ui.S(6)));
		tfSlotHint.Bounds = new Rectangle(pad, tfSlotList.Bottom + Ui.S(6), cw, Ui.S(32));
		tfSlotHint.Visible = tfSlotHint.Bottom <= h;

		cw = midW - pad * 2;
		int half = (cw - Ui.S(10)) / 2;
		y = tfDestCard.ContentTop;
		tfDestBox.Bounds = new Rectangle(pad, y, cw, Ui.S(44));
		tfDestInfo.Bounds = new Rectangle(pad, tfDestBox.Bottom + Ui.S(8), cw, Ui.S(32));
		y = Stack(tfCapRes, tfResCombo, pad, tfDestInfo.Bottom + Ui.S(6), cw);
		tfAlignToggle.Height = tfNormalToggle.Height = tfBitToggle.Height = Ui.S(34);
		y = Stack(tfCapAlign, tfAlignToggle, pad, y, cw);
		tfDistance.Location = new Point(pad, y);
		tfDistance.Width = cw;
		y = tfDistance.Bottom + Ui.S(12);
		Stack(tfCapNormal, tfNormalToggle, pad, y, half);
		y = Stack(tfCapBits, tfBitToggle, pad + half + Ui.S(10), y, half);
		tfExportModel.Bounds = new Rectangle(pad, y, cw, Ui.S(24));
		int by = h - pad - Ui.S(42);
		tfRunBtn.Bounds = new Rectangle(pad, by, half, Ui.S(42));
		tfExportBtn.Bounds = new Rectangle(pad + half + Ui.S(10), by, cw - half - Ui.S(10), Ui.S(42));
		tfProgress.Bounds = new Rectangle(pad, by - Ui.S(16), cw, Ui.S(8));

		cw = rightW - pad * 2;
		y = tfPreviewCard.ContentTop;
		tfMapCombo.Location = new Point(pad, y);
		tfMapCombo.Width = cw;
		y = tfMapCombo.Bottom + Ui.S(10);
		int statusH = Ui.S(62);
		tfStatus.Bounds = new Rectangle(pad, h - pad - statusH, cw, statusH);
		tfPreview.Bounds = new Rectangle(pad, y, cw, tfStatus.Top - y - Ui.S(10));
	}

	// ---- loading ----------------------------------------------------------------

	private static string Describe(ModelMesh m)
	{
		return m.TriCount.ToString("N0") + " triangles, " + m.Materials.Count + (m.Materials.Count == 1 ? " material" : " materials");
	}

	private ModelMesh TryLoadModel(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			return null;
		}
		try
		{
			Cursor.Current = Cursors.WaitCursor;
			return ModelMesh.Load(path);
		}
		catch (Exception ex)
		{
			Notifier.Error("Couldn't load the model: " + ex.Message);
			return null;
		}
		finally
		{
			Cursor.Current = Cursors.Default;
		}
	}

	private void LoadTransferSource(string path)
	{
		tfSource = TryLoadModel(path);
		if (tfSource == null)
		{
			tfSourceBox.SetFileSilently(null);
		}
		tfSyncing = true;
		tfMaterialCombo.SelectedIndex = -1;
		tfMaterialCombo.Items.Clear();
		if (tfSource != null)
		{
			tfMaterialCombo.Items.AddRange(tfSource.Materials.Select(m => (object)m.Name).ToArray());
			tfMaterialCombo.SelectedIndex = 0;
		}
		tfSyncing = false;
		UpdateSourceInfo();
		ShowTransferSlots();
		ClearTransferResult();
	}

	private void LoadTransferDest(string path)
	{
		tfDest = TryLoadModel(path);
		if (tfDest == null)
		{
			tfDestBox.SetFileSilently(null);
		}
		tfDestInfo.Text = tfDest == null ? "The model that receives them. It needs UVs." : Describe(tfDest);
		ClearTransferResult();
	}

	private void UpdateSourceInfo()
	{
		if (tfSource == null)
		{
			tfSourceInfo.Text = "The model with the textures. A GLB brings its own.";
			return;
		}
		int bare = tfSource.Materials.Count(m => m.Maps.Count == 0);
		tfSourceInfo.Text = Describe(tfSource) + (bare == 0 ? "" : "\n" + (bare == tfSource.Materials.Count ? "No textures yet: add them below." : bare + " without textures."));
	}

	private ModelMesh.Material TransferMaterial => tfSource != null && tfMaterialCombo.SelectedIndex >= 0 ? tfSource.Materials[tfMaterialCombo.SelectedIndex] : null;

	private void ShowTransferSlots()
	{
		if (tfSyncing)
		{
			return;
		}
		ModelMesh.Material mat = TransferMaterial;
		tfMaterialCombo.Enabled = tfSource != null;
		foreach (Settings.MapKind k in MeshSlots)
		{
			string path = null;
			mat?.Maps.TryGetValue(k, out path);
			tfSlots[k].SetFileSilently(path);
			tfSlots[k].Enabled = mat != null;
		}
	}

	private void OnTransferSlotChanged(Settings.MapKind kind, string path)
	{
		ModelMesh.Material mat = TransferMaterial;
		if (mat == null)
		{
			return;
		}
		if (string.IsNullOrEmpty(path))
		{
			mat.Maps.Remove(kind);
		}
		else
		{
			mat.Maps[kind] = path;
		}
		UpdateSourceInfo();
		ClearTransferResult();
	}

	// Several files dropped on the source: a model is loaded, textures go to the shown material's slots.
	private void DropOnSource(string[] files)
	{
		string model = files.FirstOrDefault(f => ModelExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()));
		if (model != null)
		{
			tfSourceBox.SetFileSilently(model);
			LoadTransferSource(model);
		}
		string[] rest = files.Where(f => f != model).ToArray();
		if (rest.Length == 0)
		{
			return;
		}
		ModelMesh.Material mat = TransferMaterial;
		if (mat == null)
		{
			Notifier.Warning("Load the source model first, then drop its textures.");
			return;
		}
		Dictionary<Settings.MapKind, string> found = SortBySuffix(rest, out List<string> skipped);
		foreach (KeyValuePair<Settings.MapKind, string> kv in found)
		{
			mat.Maps[kv.Key] = kv.Value;
		}
		ShowTransferSlots();
		UpdateSourceInfo();
		ClearTransferResult();
		ReportSorted(found.Count, mat.Name, skipped);
	}

	// ---- transfer ---------------------------------------------------------------

	private void ClearTransferResult()
	{
		if (tfPreview == null)
		{
			return;
		}
		tfResult = null;
		tfViews.Clear();
		tfSyncing = true;
		tfMapCombo.SelectedIndex = -1;
		tfMapCombo.Items.Clear();
		tfSyncing = false;
		SetTransferPreview(null);
		tfStatus.Text = "";
		UpdateTransferButtons();
	}

	private void UpdateTransferButtons()
	{
		tfRunBtn.Enabled = !tfBusy && tfSource != null && tfDest != null;
		tfExportBtn.Enabled = !tfBusy && tfResult != null;
		tfMapCombo.Enabled = tfResult != null;
		// The models and settings can't change under a running transfer.
		foreach (FileDropBox box in tfSlots.Values)
		{
			box.Enabled = !tfBusy && TransferMaterial != null;
		}
		tfMaterialCombo.Enabled = !tfBusy && tfSource != null;
		tfSourceCard.AllowDrop = !tfBusy;
		tfSourceBox.Enabled = tfDestBox.Enabled = tfResCombo.Enabled = tfAlignToggle.Enabled = tfDistance.Enabled = tfNormalToggle.Enabled = tfBitToggle.Enabled = tfExportModel.Enabled = !tfBusy;
		tfProgress.Visible = tfBusy;
	}

	private async Task RunTransfer()
	{
		if (tfBusy || tfSource == null || tfDest == null)
		{
			return;
		}
		if (TransferCore.Kinds(tfSource).Count == 0)
		{
			Notifier.Warning("The source has no textures. Drop at least one on its slots.");
			return;
		}
		ClearTransferResult();
		TransferCore.Options opt = new TransferCore.Options
		{
			Resolution = tfResCombo.SelectedIndex <= 0
				? MergeCore.AutoResolution(tfSource, Enumerable.Range(0, tfSource.Materials.Count).ToList())
				: new[] { 0, 512, 1024, 2048, 4096, 8192 }[tfResCombo.SelectedIndex],
			Distance = (float)(tfDistance.Value / 100.0),
			Fit = tfAlignToggle.SelectedIndex == 1,
			DirectX = tfNormalToggle.SelectedIndex == 1
		};
		tfBusy = true;
		tfProgress.Value = 0;
		UpdateTransferButtons();
		Progress<int> progress = new Progress<int>(v => tfProgress.Value = Math.Max(tfProgress.Value, v));
		ModelMesh source = tfSource, dest = tfDest;
		try
		{
			tfResult = await Task.Run(() => TransferCore.Run(source, dest, opt, progress));
			ShowTransferResult();
		}
		catch (OutOfMemoryException)
		{
			Notifier.Error("Not enough memory at this size. Pick a lower output resolution.");
		}
		catch (Exception ex)
		{
			tfStatus.Text = ex.Message;
			Notifier.Error("Transfer failed: " + ex.Message);
		}
		finally
		{
			tfBusy = false;
			UpdateTransferButtons();
		}
	}

	private void ShowTransferResult()
	{
		tfSyncing = true;
		for (int i = 0; i < tfResult.Sets.Count; i++)
		{
			foreach (Settings.MapKind k in tfResult.Sets[i].Maps.Keys)
			{
				tfViews.Add(new KeyValuePair<int, Settings.MapKind>(i, k));
				tfMapCombo.Items.Add(tfResult.Sets.Count == 1 ? SlotLabel(k) : tfResult.Sets[i].Name + " / " + SlotLabel(k));
			}
		}
		tfMapCombo.SelectedIndex = 0;
		tfSyncing = false;
		ShowTransferMap();
		string covered = (Math.Floor(tfResult.Coverage * 1000) / 10).ToString("0.#") + "% covered";
		tfStatus.Text = covered + ", " + tfResult.Resolution + " px, " + tfViews.Count + (tfViews.Count == 1 ? " map." : " maps.") + (tfResult.Warnings.Count == 0 ? "" : " " + string.Join(" ", tfResult.Warnings));
		if (tfResult.Warnings.Count == 0)
		{
			Notifier.Success("Textures transferred. Check them, then press Export.");
		}
		else
		{
			Notifier.Warning("Transferred, with a note under the preview.");
		}
	}

	private void SetTransferPreview(Bitmap bmp)
	{
		Image old = tfPreview.Image;
		tfPreview.Image = bmp;
		old?.Dispose();
	}

	private void ShowTransferMap()
	{
		if (tfSyncing || tfResult == null || tfMapCombo.SelectedIndex < 0)
		{
			return;
		}
		KeyValuePair<int, Settings.MapKind> view = tfViews[tfMapCombo.SelectedIndex];
		MergeCore.Result set = tfResult.Sets[view.Key];
		FloatImage map = set.Maps[view.Value];
		Size shown = FloatImage.FitSize(map.Width, map.Height, Math.Min(1024, map.Width));
		Bitmap bmp = map.Resize(shown.Width, shown.Height).ToBitmap();
		MarkMissed(bmp, set);
		tfPreview.PixelRatio = (float)map.Width / shown.Width;
		tfPreview.InfoText = SlotLabel(view.Value) + " • " + map.Width + "×" + map.Height;
		SetTransferPreview(bmp);
	}

	// Texels that found nothing are red in the preview only; the exported files are filled from around them.
	private static void MarkMissed(Bitmap bmp, MergeCore.Result set)
	{
		int step = Math.Max(1, set.Resolution / bmp.Width);
		for (int y = 0; y < set.Resolution; y++)
		{
			for (int x = 0; x < set.Resolution; x++)
			{
				if (set.Missed[y * set.Resolution + x])
				{
					bmp.SetPixel(Math.Min(bmp.Width - 1, x / step), Math.Min(bmp.Height - 1, y / step), Color.FromArgb(240, 60, 60));
				}
			}
		}
	}

	private async Task ExportTransfer()
	{
		if (tfBusy || tfResult == null)
		{
			return;
		}
		ModelMesh dest = tfDest;
		TransferCore.Result result = tfResult;
		bool model = tfExportModel.Checked;
		bool sixteen = tfBitToggle.SelectedIndex == 1;
		string baseName = Path.GetFileNameWithoutExtension(dest.SourcePath) + "_Transfer";
		string dir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dest.SourcePath)), baseName);
		if (!ConfirmReplace(MergeExport.TransferTargets(dest, result, dir, baseName, true, model)))
		{
			return;
		}
		tfBusy = true;
		UpdateTransferButtons();
		try
		{
			List<string> files = await Task.Run(() => MergeExport.WriteTransfer(dest, result, dir, baseName, true, model, sixteen));
			Notifier.Success("Exported " + files.Count + " files to " + dir);
			OpenOutputFolder(files[0]);
		}
		catch (Exception ex)
		{
			Notifier.Error("Export failed: " + ex.Message);
		}
		finally
		{
			tfBusy = false;
			UpdateTransferButtons();
		}
	}
}
