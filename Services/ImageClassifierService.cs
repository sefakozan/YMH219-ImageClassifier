using System.Diagnostics;
using System.Text.Json;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Vision;
using YMH219_ImageClassifier.Models;

namespace YMH219_ImageClassifier.Services;

/// <summary>
/// ML.NET tabanlı görüntü sınıflandırma modelinin eğitimi, yüklenmesi, tekil ve toplu tahmin işlemlerini yönetir.
/// </summary>
public sealed class ImageClassifierService : IDisposable
{
    private readonly MLContext _mlContext;
    private readonly DatasetLoader _datasetLoader;
    private readonly object _predictionLock = new();

    private ITransformer? _model;
    private DataViewSchema? _modelSchema;
    private PredictionEngine<ImageInput, ImagePrediction>? _predictionEngine;
    private IReadOnlyList<string> _labels = Array.Empty<string>();
    private TrainingReport? _currentReport;
    private string? _loadedModelPath;

    public ImageClassifierService()
    {
        _mlContext = new MLContext(seed: 42);
        _datasetLoader = new DatasetLoader();
    }

    /// <summary>Geçerli bir modelin belleğe yüklenip yüklenmediğini döndürür.</summary>
    public bool IsModelLoaded => _predictionEngine is not null;

    /// <summary>Yüklü modelin desteklediği sınıf etiketleri.</summary>
    public IReadOnlyList<string> Labels => _labels;

    /// <summary>Yüklü modelin dosya yolu.</summary>
    public string? LoadedModelPath => _loadedModelPath;

    /// <summary>Yüklü modele ait eğitim/doğruluk raporu (varsa).</summary>
    public TrainingReport? CurrentReport => _currentReport;

    /// <summary>Model yan bilgisini (model_info.json) kaydetmek için yardımcı dosya yolu üretir.</summary>
    public static string GetReportPath(string modelPath) =>
        Path.ChangeExtension(modelPath, ".info.json");

    /// <summary>
    /// Etiketli görüntü veri seti üzerinde MobileNetV2 transfer öğrenme modeli eğitir,
    /// doğrulama metriklerini hesaplar ve eğitilen modeli .zip olarak kaydeder.
    /// </summary>
    public TrainingReport Train(
        string datasetDirectory,
        string modelOutputPath,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        progress?.Report("Veri seti taranıyor ve doğrulanıyor...");
        DatasetSummary summary = _datasetLoader.Scan(datasetDirectory);
        _datasetLoader.ValidateForTraining(summary);
        cancellationToken.ThrowIfCancellationRequested();

        progress?.Report($"{summary.CategoryCount} kategori, {summary.TotalValidImages} geçerli görüntü hazırlanıyor...");
        var stopwatch = Stopwatch.StartNew();

        var inputs = new List<ImageInput>(summary.TotalValidImages);
        foreach (DatasetSample sample in summary.Samples)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ImageFileValidator.TryValidateAndReadBytes(sample.ImagePath, out byte[] bytes, out _))
            {
                inputs.Add(new ImageInput
                {
                    Image = bytes,
                    ImagePath = sample.ImagePath,
                    Label = sample.Label
                });
            }
        }

        IDataView fullData = _mlContext.Data.LoadFromEnumerable(inputs);
        IDataView shuffledData = _mlContext.Data.ShuffleRows(fullData, seed: 42);

        // Etiketleri anahtar (Key) türüne dönüştüren ön işleme adımı
        var labelMappingEstimator = _mlContext.Transforms.Conversion
            .MapValueToKey(outputColumnName: "LabelAsKey", inputColumnName: nameof(ImageInput.Label));

        ITransformer labelMappingTransformer = labelMappingEstimator.Fit(shuffledData);
        IDataView mappedData = labelMappingTransformer.Transform(shuffledData);

        DataOperationsCatalog.TrainTestData split = _mlContext.Data.TrainTestSplit(
            mappedData,
            testFraction: 0.2,
            samplingKeyColumnName: "LabelAsKey",
            seed: 42);

        IDataView trainSet = split.TrainSet;
        IDataView validationSet = split.TestSet;

        int trainCount = (int)_mlContext.Data.CreateEnumerable<ImageInput>(trainSet, reuseRowObject: false).Count();
        int validationCount = Math.Max(0, inputs.Count - trainCount);

        progress?.Report($"MobileNetV2 transfer öğrenme başlıyor ({trainCount} eğitim / {validationCount} doğrulama)...");
        cancellationToken.ThrowIfCancellationRequested();

        var classifierOptions = new ImageClassificationTrainer.Options
        {
            FeatureColumnName = nameof(ImageInput.Image),
            LabelColumnName = "LabelAsKey",
            ValidationSet = validationSet,
            Arch = ImageClassificationTrainer.Architecture.MobilenetV2,
            Epoch = 25,
            BatchSize = 10,
            LearningRate = 0.01f,
            ReuseTrainSetBottleneckCachedValues = false,
            ReuseValidationSetBottleneckCachedValues = false,
            MetricsCallback = metrics =>
            {
                if (metrics.Train is not null)
                {
                    progress?.Report(
                        $"Eğitim Epoch {metrics.Train.Epoch}: Doğruluk %{metrics.Train.Accuracy * 100:F1} · Kayıp {metrics.Train.CrossEntropy:F3}");
                }
                else if (metrics.Bottleneck is not null)
                {
                    progress?.Report(
                        $"Özellik çıkarımı ({metrics.Bottleneck.DatasetUsed}): {metrics.Bottleneck.Index + 1} görüntü işlendi...");
                }
            }
        };

        var trainerPipeline = _mlContext.MulticlassClassification.Trainers
            .ImageClassification(classifierOptions)
            .Append(_mlContext.Transforms.Conversion.MapKeyToValue(
                outputColumnName: nameof(ImagePrediction.PredictedLabel),
                inputColumnName: "PredictedLabel"));

        ITransformer classifierTransformer = trainerPipeline.Fit(trainSet);
        cancellationToken.ThrowIfCancellationRequested();

        progress?.Report("Doğrulama kümesi üzerinde model değerlendiriliyor...");
        IDataView validationPredictions = classifierTransformer.Transform(validationSet);
        MulticlassClassificationMetrics evalMetrics = _mlContext.MulticlassClassification.Evaluate(
            validationPredictions,
            labelColumnName: "LabelAsKey",
            predictedLabelColumnName: "PredictedLabel");

        // Ön işleme + sınıflandırıcıyı tek bir taşınabilir ML.NET modeli olarak birleştir
        ITransformer fullModel = labelMappingTransformer.Append(classifierTransformer);

        string? outputDir = Path.GetDirectoryName(modelOutputPath);
        if (!string.IsNullOrWhiteSpace(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        progress?.Report("Eğitilen model diske kaydediliyor...");
        _mlContext.Model.Save(fullModel, fullData.Schema, modelOutputPath);
        stopwatch.Stop();

        var report = new TrainingReport
        {
            ModelPath = modelOutputPath,
            DatasetPath = datasetDirectory,
            Architecture = "MobileNetV2 (ML.NET ImageClassification)",
            Categories = summary.CategoryCounts.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList(),
            TotalImages = inputs.Count,
            TrainImageCount = trainCount,
            ValidationImageCount = validationCount,
            MacroAccuracy = double.IsNaN(evalMetrics.MacroAccuracy) ? 0 : evalMetrics.MacroAccuracy,
            MicroAccuracy = double.IsNaN(evalMetrics.MicroAccuracy) ? 0 : evalMetrics.MicroAccuracy,
            LogLoss = double.IsNaN(evalMetrics.LogLoss) || double.IsInfinity(evalMetrics.LogLoss) ? 0 : evalMetrics.LogLoss,
            TrainingDurationSeconds = Math.Round(stopwatch.Elapsed.TotalSeconds, 1),
            TrainedAt = DateTime.Now,
            HardwareEnvironment = $"CPU ({Environment.ProcessorCount} mantıksal çekirdek)"
        };

        SaveReport(modelOutputPath, report);
        LoadModel(modelOutputPath);

        progress?.Report($"Eğitim tamamlandı! Doğruluk: %{report.MicroAccuracy * 100:F1} ({report.TrainingDurationSeconds:F1} sn)");
        return report;
    }

    /// <summary>Diskteki .zip uzantılı ML.NET modelini doğrular ve belleğe yükler.</summary>
    public void LoadModel(string modelPath)
    {
        if (string.IsNullOrWhiteSpace(modelPath) || !File.Exists(modelPath))
        {
            throw new FileNotFoundException($"Model dosyası bulunamadı: {modelPath}", modelPath);
        }

        var fileInfo = new FileInfo(modelPath);
        if (fileInfo.Length == 0)
        {
            throw new InvalidOperationException("Seçilen model dosyası boş (0 bayt).");
        }

        ITransformer loadedModel;
        DataViewSchema loadedSchema;
        PredictionEngine<ImageInput, ImagePrediction> engine;

        try
        {
            loadedModel = _mlContext.Model.Load(modelPath, out loadedSchema);
            engine = _mlContext.Model.CreatePredictionEngine<ImageInput, ImagePrediction>(loadedModel);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"Geçersiz veya bozuk ML.NET model dosyası ({Path.GetFileName(modelPath)}): {ex.Message}", ex);
        }

        IReadOnlyList<string> extractedLabels = ExtractLabels(engine.OutputSchema);
        TrainingReport? report = TryLoadReport(modelPath);

        lock (_predictionLock)
        {
            _predictionEngine?.Dispose();
            _model = loadedModel;
            _modelSchema = loadedSchema;
            _predictionEngine = engine;
            _labels = extractedLabels;
            _loadedModelPath = modelPath;
            _currentReport = report;
        }
    }

    /// <summary>Yüklü modeli bellekten kaldırır (ör. hata testi veya sıfırlama için).</summary>
    public void UnloadModel()
    {
        lock (_predictionLock)
        {
            _predictionEngine?.Dispose();
            _predictionEngine = null;
            _model = null;
            _modelSchema = null;
            _labels = Array.Empty<string>();
            _loadedModelPath = null;
            _currentReport = null;
        }
    }

    /// <summary>Tek bir görüntü dosyası üzerinde sınıf tahmini yapar.</summary>
    public PredictionResult Predict(string imagePath)
    {
        if (!IsModelLoaded)
        {
            throw new InvalidOperationException(
                "Yüklü bir model bulunmuyor. Lütfen önce bir model eğitin veya geçerli bir .zip model dosyası yükleyin.");
        }

        if (!ImageFileValidator.TryValidateAndReadBytes(imagePath, out byte[] bytes, out string error))
        {
            throw new InvalidDataException(error);
        }

        var input = new ImageInput
        {
            Image = bytes,
            ImagePath = imagePath,
            Label = string.Empty
        };

        var sw = Stopwatch.StartNew();
        ImagePrediction raw;
        IReadOnlyList<string> labelsSnapshot;

        lock (_predictionLock)
        {
            if (_predictionEngine is null)
            {
                throw new InvalidOperationException("Model kullanılamıyor.");
            }

            raw = _predictionEngine.Predict(input);
            labelsSnapshot = _labels;
        }

        sw.Stop();

        List<ClassScore> scores = BuildSortedScores(raw, labelsSnapshot);
        string topLabel = scores.Count > 0 ? scores[0].Label : raw.PredictedLabel;
        double topConfidence = scores.Count > 0 ? scores[0].Percentage : 0.0;

        return new PredictionResult
        {
            ImagePath = imagePath,
            PredictedLabel = string.IsNullOrWhiteSpace(topLabel) ? "Bilinmiyor" : topLabel,
            ConfidencePercentage = topConfidence,
            AllScores = scores,
            ElapsedMilliseconds = sw.ElapsedMilliseconds,
            Timestamp = DateTime.Now,
            IsSuccess = true
        };
    }

    /// <summary>
    /// Bir klasördeki tüm dosyaları asenkron olarak tarar ve görüntü olanları toplu şekilde sınıflandırır.
    /// Bozuk veya okunamayan dosyalar hata olarak işaretlenir, akış kesilmez.
    /// </summary>
    public Task<List<PredictionResult>> PredictFolderAsync(
        string folderPath,
        IProgress<(int Completed, int Total, PredictionResult Latest)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (!IsModelLoaded)
            {
                throw new InvalidOperationException(
                    "Toplu tahmin için önce geçerli bir model yüklenmeli veya eğitilmelidir.");
            }

            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            {
                throw new DirectoryNotFoundException($"Klasör bulunamadı: {folderPath}");
            }

            string[] candidateFiles = Directory.GetFiles(folderPath)
                .Where(f => !Path.GetFileName(f).StartsWith('.'))
                .Where(ImageFileValidator.IsSupportedExtension)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (candidateFiles.Length == 0)
            {
                throw new InvalidOperationException(
                    "Seçilen klasörde desteklenen uzantıda (JPG, PNG, BMP, GIF) görüntü dosyası bulunamadı.");
            }

            var results = new List<PredictionResult>(candidateFiles.Length);
            for (int i = 0; i < candidateFiles.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string file = candidateFiles[i];
                PredictionResult item;
                try
                {
                    item = Predict(file);
                }
                catch (Exception ex)
                {
                    item = PredictionResult.Failure(file, ex.Message);
                }

                results.Add(item);
                progress?.Report((i + 1, candidateFiles.Length, item));
            }

            return results;
        }, cancellationToken);
    }

    private static List<ClassScore> BuildSortedScores(ImagePrediction raw, IReadOnlyList<string> labels)
    {
        float[] rawScores = raw.Score ?? Array.Empty<float>();
        if (rawScores.Length == 0)
        {
            return string.IsNullOrWhiteSpace(raw.PredictedLabel)
                ? new List<ClassScore>()
                : new List<ClassScore> { new(raw.PredictedLabel, 1.0) };
        }

        // Skorlar olasılık dağılımı (toplam ~1) değilse softmax uygula
        double sum = rawScores.Sum(s => (double)s);
        bool looksLikeProbabilities = rawScores.All(s => s >= -0.001f && s <= 1.001f) && sum > 0.95 && sum < 1.05;

        double[] probs = new double[rawScores.Length];
        if (looksLikeProbabilities)
        {
            for (int i = 0; i < rawScores.Length; i++)
            {
                probs[i] = Math.Clamp(rawScores[i], 0.0, 1.0);
            }
        }
        else
        {
            double max = rawScores.Max();
            double expSum = 0;
            for (int i = 0; i < rawScores.Length; i++)
            {
                probs[i] = Math.Exp(rawScores[i] - max);
                expSum += probs[i];
            }

            if (expSum > 0)
            {
                for (int i = 0; i < probs.Length; i++)
                {
                    probs[i] /= expSum;
                }
            }
        }

        var scores = new List<ClassScore>(rawScores.Length);
        for (int i = 0; i < rawScores.Length; i++)
        {
            string label = i < labels.Count ? labels[i] : $"Sınıf {i + 1}";
            scores.Add(new ClassScore(label, probs[i]));
        }

        return scores
            .OrderByDescending(s => s.Probability)
            .ToList();
    }

    private static IReadOnlyList<string> ExtractLabels(DataViewSchema outputSchema)
    {
        // 1. Öncelik: Score sütununun SlotNames metadata'sı (Score dizisiyle birebir aynı sıradadır)
        DataViewSchema.Column? scoreCol = outputSchema.GetColumnOrNull(nameof(ImagePrediction.Score));
        if (scoreCol.HasValue && scoreCol.Value.HasSlotNames())
        {
            VBuffer<ReadOnlyMemory<char>> slotNames = default;
            scoreCol.Value.GetSlotNames(ref slotNames);
            var list = slotNames.DenseValues().Select(v => v.ToString()).ToList();
            if (list.Count > 0)
            {
                return list;
            }
        }

        // 2. Yedek: LabelAsKey sütununun KeyValues metadata'sı
        DataViewSchema.Column? keyCol = outputSchema.GetColumnOrNull("LabelAsKey");
        if (keyCol.HasValue && keyCol.Value.HasKeyValues())
        {
            VBuffer<ReadOnlyMemory<char>> keyValues = default;
            keyCol.Value.GetKeyValues(ref keyValues);
            var list = keyValues.DenseValues().Select(v => v.ToString()).ToList();
            if (list.Count > 0)
            {
                return list;
            }
        }

        return Array.Empty<string>();
    }

    private static void SaveReport(string modelPath, TrainingReport report)
    {
        try
        {
            string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(GetReportPath(modelPath), json);
        }
        catch (IOException)
        {
            // Yan bilgi dosyası yazılamazsa modelin kendisi yine de kullanılabilir.
        }
    }

    private static TrainingReport? TryLoadReport(string modelPath)
    {
        try
        {
            string reportPath = GetReportPath(modelPath);
            if (!File.Exists(reportPath))
            {
                return null;
            }

            string json = File.ReadAllText(reportPath);
            return JsonSerializer.Deserialize<TrainingReport>(json);
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        UnloadModel();
    }
}
