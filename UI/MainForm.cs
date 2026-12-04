using System.Drawing;
using YMH219_ImageClassifier.Models;
using YMH219_ImageClassifier.Services;

namespace YMH219_ImageClassifier.UI;

/// <summary>
/// VisionML ana penceresi: tekil görüntü tahmini, klasör toplu tahmini,
/// tüm sınıf skorlarının görselleştirilmesi, model eğitimi ve sonuç dışa aktarma işlemlerini yönetir.
/// </summary>
public sealed partial class MainForm : Form
{
    private readonly ImageClassifierService _classifier = new();
    private readonly DatasetLoader _datasetLoader = new();
    private readonly List<PredictionResult> _history = new();

    private string _datasetDirectory;
    private string _defaultModelPath;
    private string _testSamplesDirectory;
    private int _quickSampleIndex;
    private bool _isBusy;
    private CancellationTokenSource? _currentCts;

    public MainForm()
    {
        InitializeComponent();

        string baseDir = AppContext.BaseDirectory;
        _datasetDirectory = ResolveResourceDirectory(baseDir, "dataset");
        _testSamplesDirectory = ResolveResourceDirectory(baseDir, "test_samples");
        _defaultModelPath = Path.Combine(ResolveResourceDirectory(baseDir, "models"), "image_classifier.zip");

        WireDragAndDrop(this);
        WireDragAndDrop(pnlPreviewStage);
        WireDragAndDrop(pbPreview);
        WireDragAndDrop(lblEmptyPrompt);

        Load += MainForm_Load;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyDarkTitleBar(Handle);
    }

    private void MainForm_Load(object? sender, EventArgs e)
    {
        RefreshDatasetInfo();
        TryLoadDefaultModel();
    }

    private void TryLoadDefaultModel()
    {
        if (!File.Exists(_defaultModelPath))
        {
            UpdateModelInfoUi();
            SetStatus("Varsayılan model bulunamadı. 'Modeli Eğit' veya 'Model Yükle (.zip)' ile devam edebilirsiniz.", Theme.Warning);
            return;
        }

        try
        {
            _classifier.LoadModel(_defaultModelPath);
            UpdateModelInfoUi();
            SetStatus($"Model yüklendi: {Path.GetFileName(_defaultModelPath)} ({_classifier.Labels.Count} kategori)", Theme.Success);
        }
        catch (Exception ex)
        {
            UpdateModelInfoUi();
            SetStatus($"Varsayılan model yüklenemedi: {ex.Message}", Theme.Danger);
            MessageBox.Show(
                this,
                $"Varsayılan model dosyası okunamadı:\n\n{ex.Message}\n\n'Modeli Eğit' butonunu kullanarak yeni bir model eğitebilirsiniz.",
                "Model Yükleme Hatası",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private void RefreshDatasetInfo()
    {
        try
        {
            if (Directory.Exists(_datasetDirectory))
            {
                DatasetSummary summary = _datasetLoader.Scan(_datasetDirectory);
                string cats = string.Join(", ", summary.CategoryCounts.Keys);
                lblDatasetInfo.Text = $"Veri seti: {summary.TotalValidImages} görüntü ({summary.CategoryCount} sınıf)\n{cats}";
                lblDatasetInfo.ForeColor = Theme.Sky;
            }
            else
            {
                lblDatasetInfo.Text = "Veri seti klasörü seçilmedi.";
                lblDatasetInfo.ForeColor = Theme.Muted;
            }
        }
        catch (Exception ex)
        {
            lblDatasetInfo.Text = $"Veri seti okunamadı: {ex.Message}";
            lblDatasetInfo.ForeColor = Theme.Warning;
        }
    }

    private void UpdateModelInfoUi()
    {
        if (_classifier.IsModelLoaded)
        {
            TrainingReport? report = _classifier.CurrentReport;
            int catCount = _classifier.Labels.Count;
            lblModelState.Text = "● Model hazır";
            lblModelState.ForeColor = Theme.Success;

            if (report is not null)
            {
                lblModelDetails.Text =
                    $"{catCount} kategori · Doğruluk %{report.MicroAccuracy * 100:F1}\nMobileNetV2 · {report.TrainingDurationSeconds:F1} sn";
            }
            else
            {
                string fileName = Path.GetFileName(_classifier.LoadedModelPath ?? "model.zip");
                lblModelDetails.Text = $"{catCount} kategori · {fileName}\nHarici ML.NET modeli";
            }

            lblStatusRight.Text = $"{catCount} kategori · Model hazır";
            lblStatusRight.ForeColor = Theme.Success;
        }
        else
        {
            lblModelState.Text = "● Model yüklü değil";
            lblModelState.ForeColor = Theme.Warning;
            lblModelDetails.Text = "Tahmin yapmak için modeli eğitin\nveya geçerli bir .zip modeli yükleyin.";
            lblStatusRight.Text = "Model yüklü değil";
            lblStatusRight.ForeColor = Theme.Warning;
        }
    }

    private void BtnSelectImage_Click(object? sender, EventArgs e)
    {
        if (_isBusy)
        {
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = "Sınıflandırılacak Görüntüyü Seçin",
            Filter = ImageFileValidator.FileDialogFilter,
            InitialDirectory = Directory.Exists(_testSamplesDirectory)
                ? _testSamplesDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            ClassifySingleImage(dialog.FileName);
        }
    }

    private void BtnQuickSample_Click(object? sender, EventArgs e)
    {
        if (_isBusy)
        {
            return;
        }

        if (!Directory.Exists(_testSamplesDirectory))
        {
            ShowWarning("Örnek Test Bulunamadı", "test_samples klasörü bulunamadı. 'Görüntü Seç' butonunu kullanabilirsiniz.");
            return;
        }

        string[] samples = Directory.GetFiles(_testSamplesDirectory)
            .Where(ImageFileValidator.IsSupportedExtension)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (samples.Length == 0)
        {
            ShowWarning("Örnek Test Bulunamadı", "test_samples klasöründe desteklenen görüntü dosyası yok.");
            return;
        }

        string nextFile = samples[_quickSampleIndex % samples.Length];
        _quickSampleIndex++;
        ClassifySingleImage(nextFile);
    }

    private void ClassifySingleImage(string filePath)
    {
        if (!_classifier.IsModelLoaded)
        {
            ShowWarning(
                "Model Yüklü Değil",
                "Tahmin yapabilmek için önce 'Modeli Eğit' butonu ile modeli eğitin veya 'Model Yükle (.zip)' ile geçerli bir model seçin.");
            SetStatus("Model yüklü olmadığı için tahmin yapılamadı.", Theme.Warning);
            return;
        }

        try
        {
            ShowImageInPreview(filePath);
            PredictionResult result = _classifier.Predict(filePath);
            DisplayPredictionResult(result);
            AddHistoryItem(result, selectRow: true);
            SetStatus(
                $"Tahmin tamamlandı: {result.FileName} → {result.PredictedLabel} (%{result.ConfidencePercentage:F1} · {result.ElapsedMilliseconds} ms)",
                Theme.ForConfidence(result.ConfidencePercentage));
        }
        catch (Exception ex)
        {
            PredictionResult failed = PredictionResult.Failure(filePath, ex.Message);
            AddHistoryItem(failed, selectRow: true);
            gaugeConfidence.SetResult(0, "Hatalı Dosya", ex.Message, Theme.Danger);
            scoreBarList.Clear();
            SetStatus($"Görüntü işlenemedi: {ex.Message}", Theme.Danger);
            ShowError("Görüntü Sınıflandırma Hatası", ex.Message);
        }
    }

    private async void BtnBatchFolder_Click(object? sender, EventArgs e)
    {
        if (_isBusy)
        {
            return;
        }

        if (!_classifier.IsModelLoaded)
        {
            ShowWarning("Model Yüklü Değil", "Toplu tahmin için önce geçerli bir model yükleyin veya eğitin.");
            return;
        }

        using var dialog = new FolderBrowserDialog
        {
            Description = "Toplu tahmin yapılacak görüntü klasörünü seçin",
            UseDescriptionForTitle = true,
            InitialDirectory = Directory.Exists(_testSamplesDirectory)
                ? _testSamplesDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        SetBusyState(true, indeterminate: false);
        _currentCts = new CancellationTokenSource();

        try
        {
            string folder = dialog.SelectedPath;
            SetStatus($"Klasör taranıyor: {Path.GetFileName(folder)}...", Theme.Sky);

            var progress = new Progress<(int Completed, int Total, PredictionResult Latest)>(update =>
            {
                progressBar.Maximum = update.Total;
                progressBar.Value = update.Completed;
                AddHistoryItem(update.Latest, selectRow: false);
                SetStatus(
                    $"Toplu tahmin ({update.Completed}/{update.Total}): {update.Latest.FileName} → {update.Latest.PredictedLabel}",
                    Theme.Sky);
            });

            List<PredictionResult> results = await _classifier.PredictFolderAsync(folder, progress, _currentCts.Token);

            PredictionResult? lastSuccess = results.LastOrDefault(r => r.IsSuccess);
            if (lastSuccess is not null)
            {
                try
                {
                    ShowImageInPreview(lastSuccess.ImagePath);
                    DisplayPredictionResult(lastSuccess);
                }
                catch
                {
                    // Önizleme hatası toplu özeti engellemesin.
                }
            }

            int okCount = results.Count(r => r.IsSuccess);
            int errCount = results.Count - okCount;
            SetStatus(
                $"Toplu tahmin tamamlandı: {okCount} başarılı, {errCount} hatalı ({results.Count} görüntü).",
                errCount == 0 ? Theme.Success : Theme.Warning);
        }
        catch (OperationCanceledException)
        {
            SetStatus("Toplu tahmin kullanıcı tarafından iptal edildi.", Theme.Warning);
        }
        catch (Exception ex)
        {
            SetStatus($"Toplu tahmin hatası: {ex.Message}", Theme.Danger);
            ShowError("Toplu Tahmin Hatası", ex.Message);
        }
        finally
        {
            SetBusyState(false, indeterminate: false);
            _currentCts?.Dispose();
            _currentCts = null;
        }
    }

    private async void BtnTrainModel_Click(object? sender, EventArgs e)
    {
        if (_isBusy)
        {
            return;
        }

        if (!Directory.Exists(_datasetDirectory))
        {
            ShowWarning("Veri Seti Bulunamadı", "Lütfen önce 'Veri Seti Klasörü' butonu ile etiketli klasör yapısını seçin.");
            return;
        }

        try
        {
            DatasetSummary precheck = _datasetLoader.Scan(_datasetDirectory);
            _datasetLoader.ValidateForTraining(precheck);

            DialogResult confirm = MessageBox.Show(
                this,
                $"Seçili veri seti ile ML.NET MobileNetV2 modeli eğitilecek:\n\n" +
                $"• Kategori sayısı: {precheck.CategoryCount} ({string.Join(", ", precheck.CategoryCounts.Keys)})\n" +
                $"• Geçerli görüntü: {precheck.TotalValidImages}\n" +
                (precheck.SkippedFiles.Count > 0 ? $"• Atlanan geçersiz dosya: {precheck.SkippedFiles.Count}\n" : string.Empty) +
                $"\nCPU üzerinde eğitim yaklaşık 20-60 saniye sürebilir. Başlatılsın mı?",
                "Model Eğitimi",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (confirm != DialogResult.Yes)
            {
                return;
            }
        }
        catch (Exception ex)
        {
            ShowError("Veri Seti Doğrulama Hatası", ex.Message);
            return;
        }

        SetBusyState(true, indeterminate: true);
        _currentCts = new CancellationTokenSource();

        try
        {
            var progress = new Progress<string>(msg => SetStatus(msg, Theme.Violet));
            string targetModelPath = _defaultModelPath;
            string sourceDataset = _datasetDirectory;
            CancellationToken token = _currentCts.Token;

            TrainingReport report = await Task.Run(
                () => _classifier.Train(sourceDataset, targetModelPath, progress, token),
                token);

            UpdateModelInfoUi();
            RefreshDatasetInfo();
            SetStatus(
                $"Model eğitildi ve kaydedildi: Doğruluk %{report.MicroAccuracy * 100:F1} ({report.TrainingDurationSeconds:F1} sn)",
                Theme.Success);

            MessageBox.Show(
                this,
                $"ML.NET görüntü sınıflandırma modeli başarıyla eğitildi!\n\n" +
                $"• Mimari: {report.Architecture}\n" +
                $"• Kategoriler: {string.Join(", ", report.Categories)}\n" +
                $"• Eğitim / Doğrulama: {report.TrainImageCount} / {report.ValidationImageCount} görüntü\n" +
                $"• Micro Doğruluk: %{report.MicroAccuracy * 100:F1}\n" +
                $"• Macro Doğruluk: %{report.MacroAccuracy * 100:F1}\n" +
                $"• Süre: {report.TrainingDurationSeconds:F1} saniye ({report.HardwareEnvironment})",
                "Eğitim Tamamlandı",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (OperationCanceledException)
        {
            SetStatus("Model eğitimi iptal edildi.", Theme.Warning);
        }
        catch (Exception ex)
        {
            SetStatus($"Model eğitimi başarısız: {ex.Message}", Theme.Danger);
            ShowError("Model Eğitim Hatası", ex.Message);
        }
        finally
        {
            SetBusyState(false, indeterminate: false);
            _currentCts?.Dispose();
            _currentCts = null;
        }
    }

    private void BtnSelectDataset_Click(object? sender, EventArgs e)
    {
        if (_isBusy)
        {
            return;
        }

        using var dialog = new FolderBrowserDialog
        {
            Description = "Her kategorinin alt klasör olarak bulunduğu veri seti kök klasörünü seçin",
            UseDescriptionForTitle = true,
            InitialDirectory = Directory.Exists(_datasetDirectory) ? _datasetDirectory : AppContext.BaseDirectory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            DatasetSummary summary = _datasetLoader.Scan(dialog.SelectedPath);
            _datasetLoader.ValidateForTraining(summary);
            _datasetDirectory = dialog.SelectedPath;
            RefreshDatasetInfo();
            SetStatus($"Veri seti güncellendi: {summary.CategoryCount} kategori, {summary.TotalValidImages} geçerli görüntü.", Theme.Sky);
        }
        catch (Exception ex)
        {
            ShowError("Geçersiz Veri Seti Klasörü", ex.Message);
            SetStatus($"Veri seti seçilemedi: {ex.Message}", Theme.Danger);
        }
    }

    private void BtnLoadModel_Click(object? sender, EventArgs e)
    {
        if (_isBusy)
        {
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = "ML.NET Model Dosyası (.zip) Seçin",
            Filter = "ML.NET Model Dosyası (*.zip)|*.zip|Tüm Dosyalar (*.*)|*.*",
            InitialDirectory = Path.GetDirectoryName(_defaultModelPath) ?? AppContext.BaseDirectory
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            _classifier.LoadModel(dialog.FileName);
            UpdateModelInfoUi();
            SetStatus($"Model yüklendi: {Path.GetFileName(dialog.FileName)} ({_classifier.Labels.Count} kategori)", Theme.Success);
        }
        catch (Exception ex)
        {
            SetStatus($"Model yüklenemedi: {ex.Message}", Theme.Danger);
            ShowError("Model Yükleme Hatası", ex.Message);
        }
    }

    private void BtnExportResults_Click(object? sender, EventArgs e)
    {
        if (_history.Count == 0)
        {
            ShowWarning("Kayıt Bulunamadı", "Kaydedilecek tahmin sonucu bulunmuyor.");
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Title = "Tahmin Sonuçlarını Kaydet",
            Filter = ResultExporter.SaveDialogFilter,
            FileName = $"tahmin_sonuclari_{DateTime.Now:yyyyMMdd_HHmmss}.csv"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            ResultExporter.Export(dialog.FileName, _history, _classifier.CurrentReport);
            SetStatus($"Sonuçlar kaydedildi: {Path.GetFileName(dialog.FileName)} ({_history.Count} kayıt)", Theme.Success);
            MessageBox.Show(
                this,
                $"{_history.Count} adet tahmin sonucu başarıyla kaydedildi:\n{dialog.FileName}",
                "Dışa Aktarma Başarılı",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            SetStatus($"Dosya kaydetme hatası: {ex.Message}", Theme.Danger);
            ShowError("Kaydetme Hatası", ex.Message);
        }
    }

    private void BtnClearPreview_Click(object? sender, EventArgs e)
    {
        Image? old = pbPreview.Image;
        pbPreview.Image = null;
        old?.Dispose();
        lblEmptyPrompt.Visible = true;
        lblImageMeta.Text = "Seçili görüntü yok";
        gaugeConfidence.Reset();
        scoreBarList.Clear();
    }

    private void BtnClearHistory_Click(object? sender, EventArgs e)
    {
        _history.Clear();
        lvHistory.Items.Clear();
        UpdateHistorySummary();
        SetStatus("Tahmin geçmişi temizlendi.", Theme.Muted);
    }

    private void LvHistory_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (lvHistory.SelectedItems.Count == 0)
        {
            return;
        }

        if (lvHistory.SelectedItems[0].Tag is not PredictionResult item)
        {
            return;
        }

        if (!item.IsSuccess)
        {
            BtnClearPreview_Click(this, EventArgs.Empty);
            gaugeConfidence.SetResult(0, "Hatalı Dosya", item.ErrorMessage ?? "Görüntü okunamadı", Theme.Danger);
            return;
        }

        try
        {
            if (File.Exists(item.ImagePath))
            {
                ShowImageInPreview(item.ImagePath);
            }

            DisplayPredictionResult(item);
        }
        catch (Exception ex)
        {
            SetStatus($"Önizleme yüklenemedi: {ex.Message}", Theme.Warning);
        }
    }

    private void ShowImageInPreview(string filePath)
    {
        Bitmap bmp = ImageFileValidator.LoadPreviewBitmap(filePath);
        Image? old = pbPreview.Image;
        pbPreview.Image = bmp;
        old?.Dispose();
        lblEmptyPrompt.Visible = false;

        var info = new FileInfo(filePath);
        string sizeText = info.Length >= 1024 * 1024
            ? $"{info.Length / (1024.0 * 1024.0):F2} MB"
            : $"{info.Length / 1024.0:F1} KB";
        lblImageMeta.Text = $"{info.Name}  ·  {bmp.Width} × {bmp.Height} px  ·  {sizeText}";
    }

    private void DisplayPredictionResult(PredictionResult result)
    {
        Color accent = Theme.ForConfidence(result.ConfidencePercentage);
        string caption = $"{result.FileName} · {result.ElapsedMilliseconds} ms";
        gaugeConfidence.SetResult(result.ConfidencePercentage, result.PredictedLabel, caption, accent);
        scoreBarList.SetScores(result.AllScores);
    }

    private void AddHistoryItem(PredictionResult result, bool selectRow)
    {
        _history.Insert(0, result);

        var row = new ListViewItem(result.Timestamp.ToString("HH:mm:ss"))
        {
            Tag = result,
            UseItemStyleForSubItems = false
        };
        row.SubItems.Add(result.FileName);

        var labelSub = row.SubItems.Add(result.PredictedLabel);
        labelSub.ForeColor = result.IsSuccess ? Theme.Text : Theme.Danger;

        var confSub = row.SubItems.Add(result.IsSuccess ? $"%{result.ConfidencePercentage:F1}" : "—");
        confSub.ForeColor = result.IsSuccess ? Theme.ForConfidence(result.ConfidencePercentage) : Theme.Danger;

        row.SubItems.Add(result.IsSuccess ? $"{result.ElapsedMilliseconds} ms" : "—");

        var statusSub = row.SubItems.Add(result.IsSuccess ? "Başarılı" : (result.ErrorMessage ?? "Hata"));
        statusSub.ForeColor = result.IsSuccess ? Theme.Muted : Theme.Danger;

        lvHistory.Items.Insert(0, row);

        if (selectRow)
        {
            lvHistory.SelectedItems.Clear();
            row.Selected = true;
            row.EnsureVisible();
        }

        UpdateHistorySummary();
    }

    private void UpdateHistorySummary()
    {
        btnExportResults.Enabled = _history.Count > 0 && !_isBusy;
        btnClearHistory.Enabled = _history.Count > 0 && !_isBusy;

        if (_history.Count == 0)
        {
            lblHistorySummary.Text = "Henüz tahmin kaydı yok · Bir satıra tıklayarak ayrıntıları inceleyebilirsiniz.";
            return;
        }

        int successCount = _history.Count(r => r.IsSuccess);
        int failCount = _history.Count - successCount;
        double avgConf = successCount > 0
            ? _history.Where(r => r.IsSuccess).Average(r => r.ConfidencePercentage)
            : 0;

        lblHistorySummary.Text =
            $"Toplam: {_history.Count}  ·  Başarılı: {successCount}  ·  Hatalı: {failCount}  ·  Ort. Güven: %{avgConf:F1}";
    }

    private void SetBusyState(bool busy, bool indeterminate)
    {
        _isBusy = busy;
        btnSelectImage.Enabled = !busy;
        btnBatchFolder.Enabled = !busy;
        btnTrainModel.Enabled = !busy;
        btnSelectDataset.Enabled = !busy;
        btnLoadModel.Enabled = !busy;
        btnQuickSample.Enabled = !busy;
        btnClearPreview.Enabled = !busy;
        btnExportResults.Enabled = !busy && _history.Count > 0;
        btnClearHistory.Enabled = !busy && _history.Count > 0;

        progressBar.Visible = busy;
        progressBar.Indeterminate = indeterminate;
        progressBar.Value = 0;
        btnCancelTask.Visible = busy;

        if (busy && indeterminate)
        {
            marqueeTimer.Start();
        }
        else
        {
            marqueeTimer.Stop();
        }
    }

    private void SetStatus(string message, Color color)
    {
        lblStatusText.Text = "● " + message;
        lblStatusText.ForeColor = color;
    }

    private void WireDragAndDrop(Control control)
    {
        control.AllowDrop = true;
        control.DragEnter += (_, e) =>
        {
            if (!_isBusy && e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
            {
                e.Effect = DragDropEffects.Copy;
            }
        };
        control.DragDrop += (_, e) =>
        {
            if (_isBusy || e.Data?.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0)
            {
                return;
            }

            string first = paths[0];
            if (Directory.Exists(first))
            {
                _ = ClassifyDroppedFolderAsync(first);
            }
            else
            {
                ClassifySingleImage(first);
            }
        };
    }

    private async Task ClassifyDroppedFolderAsync(string folderPath)
    {
        if (!_classifier.IsModelLoaded)
        {
            ShowWarning("Model Yüklü Değil", "Toplu tahmin için önce geçerli bir model yükleyin veya eğitin.");
            return;
        }

        SetBusyState(true, indeterminate: false);
        _currentCts = new CancellationTokenSource();
        try
        {
            var progress = new Progress<(int Completed, int Total, PredictionResult Latest)>(update =>
            {
                progressBar.Maximum = update.Total;
                progressBar.Value = update.Completed;
                AddHistoryItem(update.Latest, selectRow: false);
                SetStatus($"Toplu tahmin ({update.Completed}/{update.Total}): {update.Latest.FileName}", Theme.Sky);
            });

            List<PredictionResult> results = await _classifier.PredictFolderAsync(folderPath, progress, _currentCts.Token);
            PredictionResult? lastSuccess = results.LastOrDefault(r => r.IsSuccess);
            if (lastSuccess is not null)
            {
                ShowImageInPreview(lastSuccess.ImagePath);
                DisplayPredictionResult(lastSuccess);
            }

            SetStatus($"Sürüklenen klasör analiz edildi: {results.Count} görüntü.", Theme.Success);
        }
        catch (Exception ex)
        {
            ShowError("Klasör Analiz Hatası", ex.Message);
        }
        finally
        {
            SetBusyState(false, indeterminate: false);
            _currentCts?.Dispose();
            _currentCts = null;
        }
    }

    private static string ResolveResourceDirectory(string baseDir, string folderName)
    {
        string inBase = Path.Combine(baseDir, folderName);
        if (Directory.Exists(inBase))
        {
            return inBase;
        }

        // Visual Studio'dan çalışırken proje köküne doğru yukarı çık
        DirectoryInfo? current = new DirectoryInfo(baseDir);
        for (int i = 0; i < 4 && current is not null; i++)
        {
            string candidate = Path.Combine(current.FullName, folderName);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            current = current.Parent;
        }

        return inBase;
    }

    private void ShowWarning(string title, string message) =>
        MessageBox.Show(this, message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    private void ShowError(string title, string message) =>
        MessageBox.Show(this, message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
}
