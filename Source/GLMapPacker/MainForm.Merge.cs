using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GLMapPacker;

// The Merge half of the Mesh tab: load a model, assign each material's textures, choose which materials to combine, and bake
// them into one texture set (and optionally a single-material model) using the UVs as masks. Core logic is
// in MergeCore / ModelMesh / MergeExport.
public partial class MainForm
{
	private Panel pageMerge;
	private TitledCard mgModelCard;
	private TitledCard mgMatCard;
	private TitledCard mgPreviewCard;

	private FileDropBox mgModelBox;
	private Label mgSummary;
	private Label mgCapRes;
	private ThemedComboBox mgResCombo;
	private ThemedSlider mgBleed;
	private Label mgCapPad;
	private ThemedComboBox mgPadCombo;
	private ThemedCheckBox mgExportTex;
	private ThemedCheckBox mgExportModel;
	private Label mgCapBits;
	private SegmentedToggle mgBitToggle;
	private FlatButton mgCombineBtn;
	private ThemedProgress mgProgress;

	private Panel mgListPanel;         // scrollable material rows
	private Label mgTexCaption;
	private LabeledField mgNameField;
	private readonly Dictionary<Settings.MapKind, FileDropBox> mgSlots = new Dictionary<Settings.MapKind, FileDropBox>();
	private Label mgSlotHint;
	private SlotList mgSlotList;

	private PreviewBox mgPreview;
	private Label mgOverlapStatus;

	private ModelMesh mgModel;
	private readonly List<bool> mgChecked = new List<bool>();
	private int mgSelected = -1;
	private bool mgBusy;

	private static readonly Settings.MapKind[] MergeSlots =
	{
		Settings.MapKind.Albedo, Settings.MapKind.Normal, Settings.MapKind.Roughness,
		Settings.MapKind.Metallic, Settings.MapKind.AO, Settings.MapKind.Height
	};

	private static readonly Color[] MergeTints =
	{
		Color.FromArgb(79, 142, 255), Color.FromArgb(242, 153, 74), Color.FromArgb(39, 174, 96),
		Color.FromArgb(187, 107, 217), Color.FromArgb(235, 87, 87), Color.FromArgb(45, 206, 196),
		Color.FromArgb(242, 201, 76), Color.FromArgb(120, 144, 156),
	};

	private static Color MergeTint(int i) => MergeTints[((i % MergeTints.Length) + MergeTints.Length) % MergeTints.Length];

	private void BuildMergePage()
	{
		pageMerge = new Panel { Dock = DockStyle.Fill };

		// ---- Model + output card ----
		mgModelCard = Card("Mesh");
		mgModelBox = new FileDropBox
		{
			Caption = "Model",
			Prompt = "drop or click  (OBJ, glTF, GLB)",
			Filter = "Models|*.obj;*.gltf;*.glb|All files|*.*"
		};
		mgModelBox.FileChanged += delegate
		{
			if (!string.IsNullOrEmpty(mgModelBox.FilePath))
			{
				LoadMergeModel(mgModelBox.FilePath);
			}
		};
		mgSummary = new Label { AutoSize = false, Font = Ui.Small, Text = "No model loaded." };

		mgCapRes = Caption("Output resolution");
		mgResCombo = new ThemedComboBox();
		mgResCombo.Items.AddRange(new object[] { "Auto (largest)", "512 px", "1024 px", "2048 px", "4096 px", "8192 px" });
		mgResCombo.SelectedIndex = 0;

		mgBleed = new ThemedSlider("Edge bleed", 0.0, 32.0, 8.0, 0, " px");

		mgCapPad = Caption("Padding");
		mgPadCombo = new ThemedComboBox();
		mgPadCombo.Items.AddRange(new object[] { "Normal (edge bleed, black fill)", "Infinite (fill all gaps)" });
		mgPadCombo.SelectedIndex = 0;
		mgPadCombo.SelectedIndexChanged += delegate { mgBleed.Enabled = mgPadCombo.SelectedIndex == 0; };

		mgExportTex = new ThemedCheckBox { Text = "Export textures", Checked = true };
		mgExportModel = new ThemedCheckBox { Text = "Export model (single material)", Checked = true };

		mgCapBits = Caption("PNG bit depth");
		mgBitToggle = new SegmentedToggle { Options = new[] { "8-bit", "16-bit" }, SelectedIndex = 0 };

		mgProgress = new ThemedProgress { Visible = false };
		mgCombineBtn = new FlatButton { Text = "Combine and export", Role = FlatButton.ButtonRole.Accent, Enabled = false };
		mgCombineBtn.Click += async delegate { await RunMerge(); };

		mgModelCard.Controls.AddRange(new Control[]
		{
			mgModelBox, mgSummary, mgCapRes, mgResCombo, mgBleed, mgCapPad, mgPadCombo,
			mgExportTex, mgExportModel, mgCapBits, mgBitToggle, mgProgress, mgCombineBtn
		});

		// ---- Materials + per-material textures card ----
		mgMatCard = Card("Materials");
		mgListPanel = new Panel { AutoScroll = true };
		mgTexCaption = new Label { AutoSize = false, Font = Ui.Strong, Text = "Textures" };
		mgSlotList = new SlotList();
		foreach (Settings.MapKind k in MeshSlots)
		{
			FileDropBox box = new FileDropBox
			{
				Caption = SlotLabel(k),
				Prompt = "drop or click",
				Filter = "Images|*.png;*.tga;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff|All files|*.*",
				Visible = false
			};
			Settings.MapKind kind = k;
			box.FileChanged += delegate { OnMergeSlotChanged(kind, box.FilePath); };
			box.MultipleDropped += AutoFillMergeSlots;
			mgSlots[k] = box;
			mgSlotList.Controls.Add(box);
		}
		int capW = MergeSlots.Select(k => mgSlots[k]).Max(b => TextRenderer.MeasureText(b.Caption, Ui.Label).Width) + Ui.S(18);
		foreach (FileDropBox b in mgSlots.Values)
		{
			b.CaptionWidth = Math.Max(b.CaptionWidth, capW);
		}
		mgSlotHint = new Label { AutoSize = false, Font = Ui.Small, Visible = false,
			Text = "Drop a texture on a slot, or several at once to fill the slots by suffix." };
		mgMatCard.AllowDrop = true;
		mgMatCard.DragEnter += AtlasDragEnter;
		mgMatCard.DragDrop += delegate(object sender, DragEventArgs e)
		{
			if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
			{
				AutoFillMergeSlots(files);
			}
		};
		mgMatCard.Controls.Add(mgSlotList);
		mgMatCard.Controls.Add(mgListPanel);
		mgNameField = new LabeledField("Merged material name") { Placeholder = "First ticked material" };
		mgMatCard.Controls.Add(mgNameField);
		mgMatCard.Controls.Add(mgTexCaption);
		mgMatCard.Controls.Add(mgSlotHint);

		// ---- UV preview card ----
		mgPreviewCard = Card("UV preview");
		mgPreview = new PreviewBox();
		mgOverlapStatus = new Label { AutoSize = false, Font = Ui.Small, Text = "Load a model to begin." };
		mgPreviewCard.Controls.Add(mgPreview);
		mgPreviewCard.Controls.Add(mgOverlapStatus);

		pageMerge.Controls.Add(mgModelCard);
		pageMerge.Controls.Add(mgMatCard);
		pageMerge.Controls.Add(mgPreviewCard);
		BuildTransferPage();
		pageMerge.Resize += delegate { LayoutMergePage(); };
	}

	private static string SlotLabel(Settings.MapKind k) => k switch
	{
		Settings.MapKind.Albedo => "Albedo",
		Settings.MapKind.Normal => "Normal",
		Settings.MapKind.Roughness => "Roughness",
		Settings.MapKind.Metallic => "Metallic",
		Settings.MapKind.AO => "AO",
		_ when CustomMaps.Is(k) => CustomMaps.Name(k),
		_ => "Height",
	};

	private void LayoutMergePage()
	{
		int gap = Ui.S(16);
		int w = pageMerge.Width;
		int h = pageMerge.Height;
		if (w <= 0 || h <= 0)
		{
			return;
		}
		// The side columns narrow with the window so the preview always fits.
		bool narrow = w < Ui.S(340 + 380 + 300) + gap * 2;
		int leftW = Ui.S(narrow ? 300 : 340);
		int midW = Ui.S(narrow ? 320 : 380);
		int rightW = Math.Max(Ui.S(narrow ? 270 : 300), w - leftW - midW - gap * 2);
		int pad = TitledCard.Pad;

		LayoutTransferPage(leftW, midW, rightW, gap, h);
		LayoutOptimizePage(leftW, midW, rightW, gap, h);

		mgModelCard.Location = new Point(0, 0);
		mgModelCard.Size = new Size(leftW, h);
		mgMatCard.Location = new Point(leftW + gap, 0);
		mgMatCard.Size = new Size(midW, h);
		mgPreviewCard.Location = new Point(leftW + gap + midW + gap, 0);
		mgPreviewCard.Size = new Size(rightW, h);

		// Model card contents.
		int x = pad;
		int cw = leftW - pad * 2;
		int y = MeshHasChoice ? Stack(mgCapOp, mgOpCombo, x, mgModelCard.ContentTop, cw) : mgModelCard.ContentTop;
		mgModelBox.Location = new Point(x, y); mgModelBox.Size = new Size(cw, Ui.S(44)); y = mgModelBox.Bottom + Ui.S(10);
		mgSummary.Location = new Point(x, y); mgSummary.Size = new Size(cw, Ui.S(48)); y = mgSummary.Bottom + Ui.S(8);
		// Resolution and bit depth share a row so everything fits the smallest window.
		int bitW = Ui.S(108);
		mgBitToggle.Height = Ui.S(34);
		Stack(mgCapBits, mgBitToggle, x + cw - bitW, y, bitW);
		y = Stack(mgCapRes, mgResCombo, x, y, cw - bitW - Ui.S(10));
		mgBleed.Location = new Point(x, y); mgBleed.Width = cw; y = mgBleed.Bottom + Ui.S(12);
		mgCapPad.Location = new Point(x, y); y += Ui.S(20);
		mgPadCombo.Location = new Point(x, y); mgPadCombo.Width = cw; y = mgPadCombo.Bottom + Ui.S(12);
		mgExportTex.Location = new Point(x, y); mgExportTex.Size = new Size(cw, Ui.S(24)); y = mgExportTex.Bottom + Ui.S(6);
		mgExportModel.Location = new Point(x, y); mgExportModel.Size = new Size(cw, Ui.S(24)); y = mgExportModel.Bottom + Ui.S(12);
		int botY = h - pad - Ui.S(42);
		mgCombineBtn.Location = new Point(x, botY); mgCombineBtn.Size = new Size(cw, Ui.S(42));
		mgProgress.Location = new Point(x, botY - Ui.S(12)); mgProgress.Size = new Size(cw, Ui.S(8));

		// Materials card: list on top, slots below.
		int mx = pad;
		int mcw = midW - pad * 2;
		int my = mgMatCard.ContentTop;
		// The list gives up height first when the window is short.
		int below = mgNameField.Height + Ui.S(8 + 12 + 22 + 6 + 40) + MergeSlots.Length * Ui.S(48) + pad;
		int listH = Math.Max(Ui.S(84), Math.Min(Ui.S(200), h - my - below));
		if (CustomMaps.Active.Any() && mgModel != null)
		{
			// A short list leaves its spare height to the slots.
			listH = Math.Min(listH, Math.Max(Ui.S(72), mgModel.Materials.Count * Ui.S(36)));
		}
		mgListPanel.Location = new Point(mx, my); mgListPanel.Size = new Size(mcw, listH);
		mgNameField.Location = new Point(mx, mgListPanel.Bottom + Ui.S(8));
		mgNameField.Width = mcw;
		my = mgNameField.Bottom + Ui.S(12);
		mgTexCaption.Location = new Point(mx, my); mgTexCaption.Size = new Size(mcw, Ui.S(22)); my = mgTexCaption.Bottom + Ui.S(6);
		foreach (FileDropBox box in mgSlots.Values)
		{
			box.Height = Ui.S(40);
		}
		// Room for the six standard slots at least; with more, all of the card's height is used.
		int slotsH = MergeSlots.Length * Ui.S(48) - Ui.S(8);
		if (CustomMaps.Active.Any())
		{
			slotsH = Math.Max(slotsH, h - pad - Ui.S(48) - my);
		}
		mgSlotList.Bounds = new Rectangle(mx, my, mcw, slotsH);
		ArrangeMergeSlots();
		my = mgSlotList.Bottom + Ui.S(8);
		mgSlotHint.Location = new Point(mx, my); mgSlotHint.Size = new Size(mcw, Ui.S(40));
		LayoutMergeRows();

		// Preview card.
		int px = pad;
		int pcw = rightW - pad * 2;
		int py = mgPreviewCard.ContentTop;
		mgOverlapStatus.Location = new Point(px, h - pad - Ui.S(40));
		mgOverlapStatus.Size = new Size(pcw, Ui.S(40));
		mgPreview.Location = new Point(px, py);
		mgPreview.Size = new Size(pcw, mgOverlapStatus.Top - py - Ui.S(10));
	}

	// ---- loading --------------------------------------------------------------

	private void LoadMergeModel(string path)
	{
		try
		{
			mgModel = ModelMesh.Load(path);
		}
		catch (Exception ex)
		{
			mgModel = null;
			Notifier.Error("Couldn't load the model: " + ex.Message);
			mgSummary.Text = "No model loaded.";
			mgCombineBtn.Enabled = false;
			RebuildMergeRows();
			return;
		}
		mgChecked.Clear();
		for (int i = 0; i < mgModel.Materials.Count; i++)
		{
			mgChecked.Add(true);
		}
		mgSelected = mgModel.Materials.Count > 0 ? 0 : -1;
		mgSummary.Text = mgModel.Name + "\n" + mgModel.VertexCount.ToString("N0") + " verts, "
			+ mgModel.TriCount.ToString("N0") + " tris\n" + mgModel.Materials.Count + " material(s), 1 UV channel";
		mgCombineBtn.Enabled = true;
		RebuildMergeRows();
		LayoutMergePage();
		ShowMergeSlots();
		UpdateMergePreview();
	}

	// ---- material rows --------------------------------------------------------

	private void RebuildMergeRows()
	{
		mgListPanel.Controls.Clear();
		if (mgModel == null)
		{
			return;
		}
		for (int i = 0; i < mgModel.Materials.Count; i++)
		{
			int id = i;
			ModelMesh.Material mat = mgModel.Materials[i];
			MergeMatRow row = new MergeMatRow { Tag = id, Tint = MergeTint(id), Selected = id == mgSelected };
			ThemedCheckBox chk = new ThemedCheckBox { Checked = mgChecked[i], Text = "" };
			chk.CheckedChanged += delegate
			{
				mgChecked[id] = chk.Checked;
				UpdateMergePreview();
			};
			Label name = new Label
			{
				AutoSize = false,
				BackColor = Color.Transparent,
				Font = id == mgSelected ? Ui.Strong : Ui.Body,
				Text = MergeRowText(mat),
				Cursor = Cursors.Hand,
				ForeColor = Theme.Current.Text,
				TextAlign = ContentAlignment.MiddleLeft
			};
			name.Click += delegate { SelectMergeMaterial(id); };
			row.Cursor = Cursors.Hand;
			row.Click += delegate { SelectMergeMaterial(id); };
			row.Controls.Add(chk);
			row.Controls.Add(name);
			mgListPanel.Controls.Add(row);
		}
		LayoutMergeRows();
	}

	private void LayoutMergeRows()
	{
		if (mgListPanel == null)
		{
			return;
		}
		int rh = Ui.S(32);
		// Leave room for the vertical scroll bar when the rows don't fit, or a horizontal one appears too.
		bool scrolls = mgListPanel.Controls.Count * (rh + Ui.S(4)) > mgListPanel.Height;
		int rw = mgListPanel.Width - Ui.S(4) - (scrolls ? SystemInformation.VerticalScrollBarWidth : 0);
		int y = mgListPanel.AutoScrollPosition.Y;
		foreach (Control row in mgListPanel.Controls)
		{
			row.Location = new Point(0, y);
			row.Size = new Size(rw, rh);
			if (row.Controls.Count == 2)
			{
				row.Controls[0].Location = new Point(Ui.S(10), (rh - Ui.S(22)) / 2);
				row.Controls[0].Size = new Size(Ui.S(22), Ui.S(22));
				// leaves room for the tint swatch the row paints at x = Ui.S(40)
				row.Controls[1].Location = new Point(Ui.S(60), 0);
				row.Controls[1].Size = new Size(rw - Ui.S(68), rh);
			}
			y += rh + Ui.S(4);
		}
	}

	private void SelectMergeMaterial(int id)
	{
		mgSelected = id;
		foreach (Control row in mgListPanel.Controls)
		{
			if (row is MergeMatRow mr && mr.Tag is int rid)
			{
				mr.Selected = rid == id;
				if (mr.Controls.Count == 2 && mr.Controls[1] is Label lbl)
				{
					lbl.Font = rid == id ? Ui.Strong : Ui.Body;
				}
				mr.Invalidate();
			}
		}
		ShowMergeSlots();
	}

	private static string MergeRowText(ModelMesh.Material mat) => mat.Name + "   (" + mat.Maps.Count + "/" + MergeCore.OutputMaps.Length + " maps)";

	private void ShowMergeSlots()
	{
		bool show = mgModel != null && mgSelected >= 0 && mgSelected < mgModel.Materials.Count;
		mgTexCaption.Text = show ? "Textures for " + mgModel.Materials[mgSelected].Name : "Textures";
		mgSlotHint.Visible = show;
		ArrangeMergeSlots();
		foreach (Settings.MapKind k in MeshSlots)
		{
			FileDropBox box = mgSlots[k];
			if (show)
			{
				mgModel.Materials[mgSelected].Maps.TryGetValue(k, out string p);
				box.SetFileSilently(p);
			}
		}
	}

	// Puts each dropped texture in the selected material's slot its suffix names (Settings > Naming).
	private void ArrangeMergeSlots()
	{
		bool show = mgModel != null && mgSelected >= 0 && mgSelected < mgModel.Materials.Count;
		mgSlotList.Arrange(SlotItems(show ? ShownMeshSlots.Select(k => mgSlots[k]) : Enumerable.Empty<Control>(), Ui.S(8)));
	}

	private void AutoFillMergeSlots(string[] files)
	{
		if (mgModel == null || mgSelected < 0)
		{
			Notifier.Warning("Load a model first, then drop its textures.");
			return;
		}
		Dictionary<Settings.MapKind, string> found = SortBySuffix(files, out List<string> skipped);
		foreach (KeyValuePair<Settings.MapKind, string> kv in found)
		{
			OnMergeSlotChanged(kv.Key, kv.Value);
		}
		ShowMergeSlots();
		ReportSorted(found.Count, mgModel.Materials[mgSelected].Name, skipped);
	}

	// Which map each file is, by its suffix (Settings > Naming). The first file wins a map.
	private static Dictionary<Settings.MapKind, string> SortBySuffix(string[] files, out List<string> skipped)
	{
		Dictionary<Settings.MapKind, string> found = new Dictionary<Settings.MapKind, string>();
		skipped = new List<string>();
		foreach (string f in files.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
		{
			Settings.MapKind? kind = !File.Exists(f) || !AtlasCore.Detect(f, out AtlasCore.Map map, out _) ? null : map switch
			{
				AtlasCore.Map.Albedo => Settings.MapKind.Albedo,
				AtlasCore.Map.Normal => Settings.MapKind.Normal,
				AtlasCore.Map.Roughness => Settings.MapKind.Roughness,
				AtlasCore.Map.Metallic => Settings.MapKind.Metallic,
				AtlasCore.Map.AO => Settings.MapKind.AO,
				AtlasCore.Map.Height => Settings.MapKind.Height,
				_ when map >= AtlasCore.Map.User0 => AtlasCore.KindOf(map),
				_ => (Settings.MapKind?)null,
			};
			if (kind == null || found.ContainsKey(kind.Value))
			{
				skipped.Add(Path.GetFileName(f));
			}
			else
			{
				found[kind.Value] = f;
			}
		}
		return found;
	}

	private static void ReportSorted(int count, string material, List<string> skipped)
	{
		string text = "Assigned " + count + (count == 1 ? " map" : " maps") + " to " + material + ".";
		if (skipped.Count > 0)
		{
			Notifier.Info(text + " Not assigned: " + string.Join(", ", skipped));
		}
		else
		{
			Notifier.Success(text);
		}
	}

	private void OnMergeSlotChanged(Settings.MapKind kind, string path)
	{
		if (mgModel == null || mgSelected < 0)
		{
			return;
		}
		ModelMesh.Material mat = mgModel.Materials[mgSelected];
		if (string.IsNullOrEmpty(path))
		{
			mat.Maps.Remove(kind);
		}
		else
		{
			mat.Maps[kind] = path;
		}
		// Refresh that row's map count.
		foreach (Control row in mgListPanel.Controls)
		{
			if (row.Tag is int rid && rid == mgSelected && row.Controls.Count == 2 && row.Controls[1] is Label lbl)
			{
				lbl.Text = MergeRowText(mat);
			}
		}
	}

	// A material row that paints the app's selected-row look (accent-tinted fill + accent border) and a
	// small swatch of the material's tint, so "which material am I editing" reads at a glance. Its BackColor
	// is kept equal to the painted fill so the child checkbox (which clears to its resolved background)
	// blends in instead of showing a mismatched box on the selected row.
	private sealed class MergeMatRow : Panel, IThemeable
	{
		private bool selected;
		private Color tint = Color.Gray;

		public bool Selected
		{
			get => selected;
			set { selected = value; UpdateBack(); Invalidate(); }
		}

		public Color Tint
		{
			get => tint;
			set { tint = value; Invalidate(); }
		}

		public MergeMatRow()
		{
			SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
			UpdateBack();
		}

		public void ApplyTheme(Palette p)
		{
			UpdateBack();
			Invalidate();
		}

		private void UpdateBack()
		{
			Palette p = Theme.Current;
			BackColor = selected ? Theme.Mix(p.SurfaceAlt, p.Accent, 0.16) : p.SurfaceAlt;
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			Palette p = Theme.Current;
			Graphics g = e.Graphics;
			g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
			// Corners blend with the card surface behind the row; the rounded fill matches BackColor.
			g.Clear(p.Surface);
			Rectangle row = new Rectangle(0, 0, Width - 1, Height - 1);
			GfxUtil.FillRounded(g, row, Ui.S(8), BackColor);
			GfxUtil.DrawRounded(g, row, Ui.S(8), selected ? p.Accent : p.Border, selected ? Ui.S(1.5f) : 1f);
			int s = Ui.S(14);
			Rectangle sw = new Rectangle(Ui.S(40), (Height - s) / 2, s, s);
			GfxUtil.FillRounded(g, sw, Ui.S(4), tint);
			GfxUtil.DrawRounded(g, sw, Ui.S(4), Theme.Mix(tint, Color.Black, 0.25), 1f);
		}
	}

	// ---- preview + overlap ----------------------------------------------------

	private void UpdateMergePreview()
	{
		if (mgModel == null)
		{
			mgPreview.Image = null;
			mgOverlapStatus.Text = "Load a model to begin.";
			return;
		}
		List<int> sel = SelectedMaterials();
		mgNameField.Placeholder = sel.Count == 0 ? "First ticked material" : mgModel.Materials[sel[0]].Name;
		mgPreview.Image = RenderUvPreview(512, sel);
		if (sel.Count < 2)
		{
			mgOverlapStatus.Text = sel.Count == 0 ? "Tick the materials to combine." : "Tick at least two materials to check for UV overlap.";
			return;
		}
		ModelMesh.Overlap o = mgModel.CheckOverlap(sel, 1024, 1024);
		if (o.Clean)
		{
			mgOverlapStatus.Text = "No UV overlap between the " + sel.Count + " selected materials. Safe to merge.";
		}
		else
		{
			string a = o.MatA >= 0 ? mgModel.Materials[o.MatA].Name : "?";
			string b = o.MatB >= 0 ? mgModel.Materials[o.MatB].Name : "?";
			mgOverlapStatus.Text = "UV overlap: " + a + " and " + b + " share texels (shown in red). The material higher in the list wins there.";
		}
	}

	private List<int> SelectedMaterials()
	{
		List<int> list = new List<int>();
		for (int i = 0; i < mgChecked.Count; i++)
		{
			if (mgChecked[i])
			{
				list.Add(i);
			}
		}
		return list;
	}

	private Bitmap RenderUvPreview(int size, List<int> sel)
	{
		Bitmap bmp = new Bitmap(size, size);
		using (Graphics g = Graphics.FromImage(bmp))
		{
			g.Clear(Color.FromArgb(24, 24, 28));
			g.SmoothingMode = SmoothingMode.AntiAlias;
			foreach (int id in sel)
			{
				using SolidBrush fill = new SolidBrush(Color.FromArgb(70, MergeTint(id)));
				using Pen pen = new Pen(Color.FromArgb(180, MergeTint(id)), 1f);
				for (int t = 0; t < mgModel.TriCount; t++)
				{
					if (mgModel.TriMat[t] != id)
					{
						continue;
					}
					PointF[] tri = TriPoints(t, size);
					g.FillPolygon(fill, tri);
					g.DrawPolygon(pen, tri);
				}
			}
			// Overlap in red.
			if (sel.Count >= 2)
			{
				ModelMesh.Overlap o = mgModel.CheckOverlap(sel, size, size);
				if (!o.Clean)
				{
					for (int i = 0; i < o.Conflict.Length; i++)
					{
						if (o.Conflict[i])
						{
							bmp.SetPixel(i % size, i / size, Color.FromArgb(240, 60, 60));
						}
					}
				}
			}
		}
		return bmp;
	}

	private PointF[] TriPoints(int t, int size)
	{
		PointF P(int ui) => new PointF(mgModel.Tu[ui] * size, (1f - mgModel.Tv[ui]) * size);
		return new[] { P(mgModel.TriUv[t * 3]), P(mgModel.TriUv[t * 3 + 1]), P(mgModel.TriUv[t * 3 + 2]) };
	}

	// ---- combine + export -----------------------------------------------------

	private async Task RunMerge()
	{
		if (mgModel == null || mgBusy)
		{
			return;
		}
		List<int> sel = SelectedMaterials();
		if (sel.Count == 0)
		{
			Notifier.Warning("Tick at least one material to combine.");
			return;
		}
		if (!mgExportTex.Checked && !mgExportModel.Checked)
		{
			Notifier.Warning("Choose what to export: textures, the model, or both.");
			return;
		}

		int res = mgResCombo.SelectedIndex == 0
			? MergeCore.AutoResolution(mgModel, sel)
			: new[] { 0, 512, 1024, 2048, 4096, 8192 }[mgResCombo.SelectedIndex];
		MergeCore.Options opt = new MergeCore.Options
		{
			Materials = sel,
			Resolution = res,
			Bleed = (int)mgBleed.Value,
			Name = mgNameField.Value,
			Padding = mgPadCombo.SelectedIndex == 1 ? MergeCore.PaddingMode.Infinite : MergeCore.PaddingMode.Normal
		};
		bool sixteen = mgBitToggle.SelectedIndex == 1;
		bool wantTex = mgExportTex.Checked;
		bool wantModel = mgExportModel.Checked;

		string baseName = Path.GetFileNameWithoutExtension(mgModel.SourcePath) + "_Merged";
		string outDir = Path.Combine(Path.GetDirectoryName(mgModel.SourcePath), baseName);

		mgBusy = true;
		mgCombineBtn.Enabled = false;
		mgProgress.Visible = true;
		mgProgress.Value = 0;
		Progress<int> progress = new Progress<int>(v => mgProgress.Value = v);
		try
		{
			ModelMesh model = mgModel;
			MergeCore.Result result = await Task.Run(() => MergeCore.Combine(model, opt, progress));
			// A GLB embeds its textures, so files are only needed when asked for or for an OBJ to point at.
			bool writeTex = wantTex || !model.IsGltf;
			List<string> targets = new List<string>();
			if (writeTex)
			{
				targets.AddRange(result.Maps.Keys.Select(k => Path.Combine(outDir, baseName + "_" + MergeExport.SuffixFor(k) + ".png")));
			}
			if (wantModel)
			{
				targets.Add(Path.Combine(outDir, baseName + (model.IsGltf ? ".glb" : ".obj")));
			}
			if (!ConfirmReplace(targets))
			{
				return;
			}
			string firstFile = null;
			await Task.Run(() =>
			{
				Dictionary<Settings.MapKind, string> tex = null;
				if (writeTex)
				{
					tex = MergeExport.WriteTextures(result, outDir, baseName, sixteen);
					firstFile = tex.Count > 0 ? Path.Combine(outDir, tex.Values.First()) : null;
				}
				if (wantModel)
				{
					string modelOut = model.IsGltf
						? ModelLoaders.WriteGlb(model, outDir, baseName, result)
						: MergeExport.WriteObj(model, outDir, baseName, new[] { result }, new[] { tex });
					firstFile ??= modelOut;
				}
			});

			string msg = "Merged " + sel.Count + " materials at " + res + " px";
			if (result.Overlap != null && !result.Overlap.Clean)
			{
				msg += " (overlap resolved by list order)";
			}
			Notifier.Success(msg + ".");
			if (firstFile != null)
			{
				OpenOutputFolder(firstFile);
			}
		}
		catch (Exception ex)
		{
			Notifier.Error("Merge failed: " + ex.Message);
		}
		finally
		{
			mgBusy = false;
			mgCombineBtn.Enabled = true;
			mgProgress.Visible = false;
		}
	}
}
