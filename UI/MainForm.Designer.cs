#nullable enable
using System.Drawing;

namespace YMH219_ImageClassifier.UI;

partial class MainForm
{
    private readonly System.ComponentModel.IContainer? components = null;

    // Ana yerleşim panelleri
    private Panel pnlSidebar = null!;
    private Panel pnlRight = null!;
    private Panel pnlCenter = null!;
    private Panel pnlStatus = null!;

    // Sol kenar çubuğu kontrolleri
    private Label lblBrand = null!;
    private Label lblSubBrand = null!;
    private Label lblSecAnalysis = null!;
    private ModernButton btnSelectImage = null!;
    private ModernButton btnBatchFolder = null!;
    private ModernButton btnExportResults = null!;
    private Label lblSecModel = null!;
    private ModernButton btnTrainModel = null!;
    private ModernButton btnSelectDataset = null!;
    private ModernButton btnLoadModel = null!;
    private Panel pnlModelInfo = null!;
    private Label lblModelState = null!;
    private Label lblModelDetails = null!;
    private Label lblDatasetInfo = null!;
    private Label lblFooter = null!;

    // Orta alan (PictureBox önizleme + geçmiş/toplu sonuçlar)
    private CardPanel cardPreview = null!;
    private Panel pnlPreviewStage = null!;
    private PictureBox pbPreview = null!;
    private Label lblEmptyPrompt = null!;
    private Panel pnlImageMeta = null!;
    private Label lblImageMeta = null!;
    private ModernButton btnQuickSample = null!;
    private ModernButton btnClearPreview = null!;

    private CardPanel cardHistory = null!;
    private Panel pnlHistoryHeader = null!;
    private Label lblHistorySummary = null!;
    private ModernButton btnClearHistory = null!;
    private DarkListView lvHistory = null!;

    // Sağ alan (güven göstergesi + tüm sınıfların skorları)
    private CardPanel cardResult = null!;
    private ConfidenceGauge gaugeConfidence = null!;
    private CardPanel cardScores = null!;
    private ClassScoreBarList scoreBarList = null!;

    // Alt durum çubuğu
    private Label lblStatusText = null!;
    private ModernProgressBar progressBar = null!;
    private ModernButton btnCancelTask = null!;
    private Label lblStatusRight = null!;
    private System.Windows.Forms.Timer marqueeTimer = null!;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            components?.Dispose();
            marqueeTimer?.Dispose();
            _classifier.Dispose();
            _currentCts?.Dispose();
            pbPreview?.Image?.Dispose();
        }

        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        SuspendLayout();

        Text = "YMH219 · VisionML — ML.NET ile Görüntü Sınıflandırma";
        ClientSize = new Size(1260, 780);
        MinimumSize = new Size(1100, 680);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9.5f);
        DoubleBuffered = true;
        AllowDrop = true;

        marqueeTimer = new System.Windows.Forms.Timer { Interval = 45 };
        marqueeTimer.Tick += (_, _) => progressBar.StepMarquee();

        BuildSidebar();
        BuildRightPanel();
        BuildCenterPanel();
        BuildStatusBar();

        Controls.Add(pnlCenter);
        Controls.Add(pnlRight);
        Controls.Add(pnlSidebar);
        Controls.Add(pnlStatus);
        pnlCenter.BringToFront();

        ResumeLayout(false);
    }

    private void BuildSidebar()
    {
        pnlSidebar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 256,
            BackColor = Theme.Sidebar,
            Padding = new Padding(20, 20, 20, 16)
        };

        lblBrand = new Label
        {
            Text = "VisionML",
            Font = new Font("Segoe UI", 19f, FontStyle.Bold),
            ForeColor = Theme.Text,
            Location = new Point(20, 18),
            AutoSize = true
        };

        lblSubBrand = new Label
        {
            Text = "ML.NET · Görüntü Sınıflandırma",
            Font = new Font("Segoe UI", 9f),
            ForeColor = Theme.Muted,
            Location = new Point(22, 54),
            AutoSize = true
        };

        lblSecAnalysis = CreateSectionLabel("GÖRÜNTÜ ANALİZİ", 94);

        btnSelectImage = new ModernButton
        {
            Text = "Görüntü Seç",
            Icon = "\uEB9F",
            FillColor = Theme.Teal,
            Location = new Point(20, 118),
            Size = new Size(216, 42)
        };
        btnSelectImage.Click += BtnSelectImage_Click;

        btnBatchFolder = new ModernButton
        {
            Text = "Klasörü Toplu Tahmin Et",
            Icon = "\uE8B7",
            FillColor = Theme.Indigo,
            Location = new Point(20, 170),
            Size = new Size(216, 42)
        };
        btnBatchFolder.Click += BtnBatchFolder_Click;

        btnExportResults = new ModernButton
        {
            Text = "Sonuçları Kaydet",
            Icon = "\uE74E",
            FillColor = Theme.SurfaceAlt,
            Location = new Point(20, 222),
            Size = new Size(216, 40),
            Enabled = false
        };
        btnExportResults.Click += BtnExportResults_Click;

        lblSecModel = CreateSectionLabel("MODEL YÖNETİMİ", 286);

        btnTrainModel = new ModernButton
        {
            Text = "Modeli Eğit",
            Icon = "\uE768",
            FillColor = Theme.Violet,
            Location = new Point(20, 310),
            Size = new Size(216, 42)
        };
        btnTrainModel.Click += BtnTrainModel_Click;

        btnSelectDataset = new ModernButton
        {
            Text = "Veri Seti Klasörü",
            Icon = "\uE8A5",
            FillColor = Theme.SurfaceAlt,
            Location = new Point(20, 362),
            Size = new Size(216, 38)
        };
        btnSelectDataset.Click += BtnSelectDataset_Click;

        btnLoadModel = new ModernButton
        {
            Text = "Model Yükle (.zip)",
            Icon = "\uE8E5",
            FillColor = Theme.SurfaceAlt,
            Location = new Point(20, 410),
            Size = new Size(216, 38)
        };
        btnLoadModel.Click += BtnLoadModel_Click;

        pnlModelInfo = new Panel
        {
            Location = new Point(20, 462),
            Size = new Size(216, 142),
            BackColor = Theme.Surface,
            Padding = new Padding(12)
        };

        lblModelState = new Label
        {
            Text = "● Model yükleniyor...",
            Font = new Font("Segoe UI Semibold", 9.2f),
            ForeColor = Theme.Warning,
            Location = new Point(12, 10),
            Size = new Size(192, 20)
        };

        lblModelDetails = new Label
        {
            Text = "Hazırlanıyor...",
            Font = new Font("Segoe UI", 8.5f),
            ForeColor = Theme.Muted,
            Location = new Point(12, 34),
            Size = new Size(192, 54)
        };

        lblDatasetInfo = new Label
        {
            Text = "Veri seti taranıyor...",
            Font = new Font("Segoe UI", 8.3f),
            ForeColor = Theme.Sky,
            Location = new Point(12, 92),
            Size = new Size(192, 42)
        };

        pnlModelInfo.Controls.AddRange(new Control[] { lblModelState, lblModelDetails, lblDatasetInfo });

        lblFooter = new Label
        {
            Text = "YMH 219 · Nesne Tabanlı Programlama\nGörüntüleri pencereye sürükleyebilirsiniz.",
            Font = new Font("Segoe UI", 8.2f),
            ForeColor = Color.FromArgb(108, 117, 138),
            Dock = DockStyle.Bottom,
            Height = 40,
            TextAlign = ContentAlignment.BottomLeft
        };

        pnlSidebar.Controls.AddRange(new Control[]
        {
            lblBrand, lblSubBrand,
            lblSecAnalysis, btnSelectImage, btnBatchFolder, btnExportResults,
            lblSecModel, btnTrainModel, btnSelectDataset, btnLoadModel,
            pnlModelInfo, lblFooter
        });
    }

    private void BuildRightPanel()
    {
        pnlRight = new Panel
        {
            Dock = DockStyle.Right,
            Width = 340,
            BackColor = Theme.Background,
            Padding = new Padding(6, 16, 16, 12)
        };

        cardResult = new CardPanel
        {
            Title = "Tahmin Sonucu",
            Dock = DockStyle.Top,
            Height = 290,
            Padding = new Padding(14, 42, 14, 14)
        };

        gaugeConfidence = new ConfidenceGauge
        {
            Dock = DockStyle.Fill
        };
        cardResult.Controls.Add(gaugeConfidence);

        var spacer = new Panel
        {
            Dock = DockStyle.Top,
            Height = 12,
            BackColor = Theme.Background
        };

        cardScores = new CardPanel
        {
            Title = "Tüm Sınıfların Güven Skorları",
            Dock = DockStyle.Fill,
            Padding = new Padding(16, 44, 16, 16)
        };

        scoreBarList = new ClassScoreBarList
        {
            Dock = DockStyle.Fill
        };
        cardScores.Controls.Add(scoreBarList);

        pnlRight.Controls.Add(cardScores);
        pnlRight.Controls.Add(spacer);
        pnlRight.Controls.Add(cardResult);
        cardScores.BringToFront();
    }

    private void BuildCenterPanel()
    {
        pnlCenter = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Background,
            Padding = new Padding(16, 16, 8, 12)
        };

        cardPreview = new CardPanel
        {
            Title = "Görüntü Önizleme",
            Subtitle = "Sürükle & Bırak Destekli",
            Dock = DockStyle.Fill,
            Padding = new Padding(16, 42, 16, 12)
        };

        pnlPreviewStage = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Stage,
            Padding = new Padding(8),
            AllowDrop = true
        };

        pbPreview = new PictureBox
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Theme.Stage,
            AllowDrop = true
        };

        lblEmptyPrompt = new Label
        {
            Text = "Bir görüntü seçin veya buraya sürükleyip bırakın\n\nDesteklenen biçimler: JPG · PNG · BMP · GIF",
            Font = new Font("Segoe UI", 10.5f),
            ForeColor = Theme.Muted,
            BackColor = Theme.Stage,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Cursor = Cursors.Hand
        };
        lblEmptyPrompt.Click += BtnSelectImage_Click;

        pnlPreviewStage.Controls.Add(pbPreview);
        pnlPreviewStage.Controls.Add(lblEmptyPrompt);
        lblEmptyPrompt.BringToFront();

        pnlImageMeta = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 40,
            BackColor = Theme.Surface,
            Padding = new Padding(0, 8, 0, 0)
        };

        lblImageMeta = new Label
        {
            Text = "Seçili görüntü yok",
            Font = new Font("Segoe UI", 8.8f),
            ForeColor = Theme.Muted,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };

        btnQuickSample = new ModernButton
        {
            Text = "Örnek Test Et",
            Icon = "\uE768",
            FillColor = Theme.SurfaceAlt,
            Dock = DockStyle.Right,
            Width = 134,
            Height = 30,
            Font = new Font("Segoe UI Semibold", 8.6f),
            CornerRadius = 8f
        };
        btnQuickSample.Click += BtnQuickSample_Click;

        var metaGap = new Panel
        {
            Dock = DockStyle.Right,
            Width = 8,
            BackColor = Theme.Surface
        };

        btnClearPreview = new ModernButton
        {
            Text = "Temizle",
            FillColor = Theme.SurfaceAlt,
            Dock = DockStyle.Right,
            Width = 76,
            Height = 30,
            Font = new Font("Segoe UI Semibold", 8.6f),
            CornerRadius = 8f
        };
        btnClearPreview.Click += BtnClearPreview_Click;

        pnlImageMeta.Controls.Add(lblImageMeta);
        pnlImageMeta.Controls.Add(btnQuickSample);
        pnlImageMeta.Controls.Add(metaGap);
        pnlImageMeta.Controls.Add(btnClearPreview);
        lblImageMeta.BringToFront();

        cardPreview.Controls.Add(pnlPreviewStage);
        cardPreview.Controls.Add(pnlImageMeta);
        pnlPreviewStage.BringToFront();

        var centerSpacer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 12,
            BackColor = Theme.Background
        };

        cardHistory = new CardPanel
        {
            Title = "Tahmin Geçmişi ve Toplu Analiz Sonuçları",
            Dock = DockStyle.Bottom,
            Height = 250,
            Padding = new Padding(16, 40, 16, 12)
        };

        pnlHistoryHeader = new Panel
        {
            Dock = DockStyle.Top,
            Height = 32,
            BackColor = Theme.Surface,
            Padding = new Padding(0, 0, 0, 6)
        };

        lblHistorySummary = new Label
        {
            Text = "Henüz tahmin kaydı yok · Bir satıra tıklayarak ayrıntıları inceleyebilirsiniz.",
            Font = new Font("Segoe UI", 8.6f),
            ForeColor = Theme.Muted,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };

        btnClearHistory = new ModernButton
        {
            Text = "Listeyi Temizle",
            FillColor = Theme.SurfaceAlt,
            Dock = DockStyle.Right,
            Width = 114,
            Height = 26,
            Font = new Font("Segoe UI Semibold", 8.3f),
            CornerRadius = 7f,
            Enabled = false
        };
        btnClearHistory.Click += BtnClearHistory_Click;

        pnlHistoryHeader.Controls.Add(lblHistorySummary);
        pnlHistoryHeader.Controls.Add(btnClearHistory);
        lblHistorySummary.BringToFront();

        lvHistory = new DarkListView
        {
            Dock = DockStyle.Fill
        };
        lvHistory.Columns.Add("Saat", 72);
        lvHistory.Columns.Add("Dosya", 190);
        lvHistory.Columns.Add("Tahmin", 105);
        lvHistory.Columns.Add("Güven", 82);
        lvHistory.Columns.Add("Süre", 68);
        lvHistory.Columns.Add("Durum", 140);
        lvHistory.SelectedIndexChanged += LvHistory_SelectedIndexChanged;

        cardHistory.Controls.Add(lvHistory);
        cardHistory.Controls.Add(pnlHistoryHeader);
        lvHistory.BringToFront();

        pnlCenter.Controls.Add(cardPreview);
        pnlCenter.Controls.Add(centerSpacer);
        pnlCenter.Controls.Add(cardHistory);
        cardPreview.BringToFront();
    }

    private void BuildStatusBar()
    {
        pnlStatus = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 36,
            BackColor = Theme.Sidebar,
            Padding = new Padding(18, 0, 18, 0)
        };

        lblStatusText = new Label
        {
            Text = "● Hazır",
            Font = new Font("Segoe UI", 8.8f),
            ForeColor = Theme.Muted,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };

        progressBar = new ModernProgressBar
        {
            Width = 180,
            Height = 8,
            Visible = false,
            Anchor = AnchorStyles.Right | AnchorStyles.Top
        };

        btnCancelTask = new ModernButton
        {
            Text = "İptal",
            FillColor = Theme.Danger,
            Width = 64,
            Height = 24,
            Font = new Font("Segoe UI Semibold", 8.2f),
            CornerRadius = 6f,
            Visible = false,
            Anchor = AnchorStyles.Right | AnchorStyles.Top
        };
        btnCancelTask.Click += (_, _) => _currentCts?.Cancel();

        lblStatusRight = new Label
        {
            Text = "ML.NET · Model bekleniyor",
            Font = new Font("Segoe UI", 8.6f),
            ForeColor = Theme.Muted,
            Dock = DockStyle.Right,
            Width = 230,
            TextAlign = ContentAlignment.MiddleRight
        };

        var rightBarHost = new Panel
        {
            Dock = DockStyle.Right,
            Width = 260,
            BackColor = Theme.Sidebar
        };
        progressBar.Location = new Point(4, 14);
        btnCancelTask.Location = new Point(192, 6);
        rightBarHost.Controls.Add(progressBar);
        rightBarHost.Controls.Add(btnCancelTask);

        pnlStatus.Controls.Add(lblStatusText);
        pnlStatus.Controls.Add(rightBarHost);
        pnlStatus.Controls.Add(lblStatusRight);
        lblStatusText.BringToFront();
    }

    private static Label CreateSectionLabel(string text, int top) => new()
    {
        Text = text,
        Font = new Font("Segoe UI Semibold", 8.2f),
        ForeColor = Theme.Muted,
        Location = new Point(22, top),
        AutoSize = true
    };
}
