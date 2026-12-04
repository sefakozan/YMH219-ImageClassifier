using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.ML;
using Microsoft.ML.Data;
using YMH219_ImageClassifier.Models;

namespace YMH219_ImageClassifier.Services;

/// <summary>
/// ML.NET + ONNX MobileNetV2 tabanlı görüntü sınıflandırma modelinin eğitimi, yüklenmesi,
/// tekil ve toplu tahmin işlemlerini yönetir.
/// </summary>
public sealed class ImageClassifierService : IDisposable
{
    private const string BackboneFileName = "mobilenetv2-12.onnx";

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

    /// <summary>Model yan bilgisini (.info.json) kaydetmek için yardımcı dosya yolu üretir.</summary>
    public static string GetReportPath(string modelPath) =>
        Path.ChangeExtension(modelPath, ".info.json");

    /// <summary>Önceden eğitilmiş MobileNetV2 ONNX özellik çıkarıcı dosyasını arar.</summary>
    public static string ResolveOnnxBackbonePath(string? modelOutputPath = null)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(modelOutputPath))
        {
            string? modelDir = Path.GetDirectoryName(modelOutputPath);
            if (!string.IsNullOrWhiteSpace(modelDir))
            {
                candidates.Add(Path.Combine(modelDir, BackboneFileName));
            }
        }

        candidates.Add(Path.Combine(AppContext.BaseDirectory, "models", BackboneFileName));
        candidates.Add(Path.Combine(Environment.CurrentDirectory, "models", BackboneFileName));

        DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 6 && dir is not null; i++)
        {
            candidates.Add(Path.Combine(dir.FullName, "models", BackboneFileName));
            dir = dir.Parent;
        }

        foreach (string candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (File.Exists(candidate) && new FileInfo(candidate).Length > 0)
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(
            $"MobileNetV2 temel ONNX dosyası ({BackboneFileName}) bulunamadı. " +
            $"Dosyanın 'models/{BackboneFileName}' konumunda bulunduğundan emin olun.");
    }

    /// <summary>
    /// Etiketli görüntü veri seti üzerinde MobileNetV2 (ONNX) + ML.NET LbfgsMaximumEntropy transfer öğrenme modeli eğitir,
    /// doğrulama metriklerini hesaplar ve eğitilen modeli tek bir .zip dosyası olarak kaydeder.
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

        string onnxPath = ResolveOnnxBackbonePath(modelOutputPath);
        progress?.Report($"{summary.CategoryCount} kategori, {summary.TotalValidImages} görüntü ön işleniyor (224x224 ImageNet)...");
        var stopwatch = Stopwatch.StartNew();

        var inputs = new List<ImageInput>(summary.TotalValidImages);
        for (int i = 0; i < summary.Samples.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DatasetSample sample = summary.Samples[i];

            if (ImageFileValidator.TryExtractImageNetTensor(sample.ImagePath, out float[] tensor, out _))
            {
                inputs.Add(new ImageInput
                {
                    Input = tensor,
                    ImagePath = sample.ImagePath,
                    Label = sample.Label
                });
            }

            if ((i + 1) % 10 == 0 || i + 1 == summary.Samples.Count)
            {
                progress?.Report($"Görüntüler ön işleniyor: {i + 1}/{summary.Samples.Count}");
            }
        }

        if (inputs.Count < 4)
        {
            throw new InvalidOperationException("Eğitim için yeterli sayıda geçerli görüntü işlenemedi.");
        }

        // Her sınıftan dengeli (stratified) %80 eğitim / %20 doğrulama ayrımı yap
        var rng = new Random(42);
        var trainInputs = new List<ImageInput>();
        var valInputs = new List<ImageInput>();
        foreach (var group in inputs.GroupBy(x => x.Label, StringComparer.OrdinalIgnoreCase))
        {
            var shuffledGroup = group.OrderBy(_ => rng.Next()).ToList();
            int valCount = Math.Max(1, (int)Math.Round(shuffledGroup.Count * 0.2));
            if (shuffledGroup.Count - valCount < 1)
            {
                valCount = Math.Max(0, shuffledGroup.Count - 1);
            }

            valInputs.AddRange(shuffledGroup.Take(valCount));
            trainInputs.AddRange(shuffledGroup.Skip(valCount));
        }

        // Eğitim ve doğrulama sıralarını karıştır
        trainInputs = trainInputs.OrderBy(_ => rng.Next()).ToList();
        valInputs = valInputs.OrderBy(_ => rng.Next()).ToList();

        IDataView fullData = _mlContext.Data.LoadFromEnumerable(inputs);
        IDataView trainRaw = _mlContext.Data.LoadFromEnumerable(trainInputs);
        IDataView valRaw = _mlContext.Data.LoadFromEnumerable(valInputs);

        // 1) Etiketleri sayısal anahtarlara dönüştür ve MobileNetV2 ONNX özellik çıkarıcısını hazırla
        var shapeDict = new Dictionary<string, int[]>
        {
            ["input"] = new[] { 1, ImageInput.Channels, ImageInput.ImageSize, ImageInput.ImageSize },
            ["output"] = new[] { 1, 1000 }
        };

        var featurePipeline = _mlContext.Transforms.Conversion
            .MapValueToKey(outputColumnName: "LabelAsKey", inputColumnName: nameof(ImageInput.Label))
            .Append(_mlContext.Transforms.ApplyOnnxModel(
                outputColumnNames: new[] { "output" },
                inputColumnNames: new[] { "input" },
                modelFile: onnxPath,
                shapeDictionary: shapeDict,
                gpuDeviceId: null,
                fallbackToCpu: true))
            .Append(_mlContext.Transforms.Concatenate("Features", "output"));

        progress?.Report("MobileNetV2 (ONNX) ile görsel öznitelikler çıkarılıyor...");
        cancellationToken.ThrowIfCancellationRequested();

        ITransformer featureTransformer = featurePipeline.Fit(fullData);
        IDataView trainSet = _mlContext.Data.Cache(featureTransformer.Transform(trainRaw));
        IDataView validationSet = _mlContext.Data.Cache(featureTransformer.Transform(valRaw));

        int trainCount = trainInputs.Count;
        int validationCount = valInputs.Count;

        progress?.Report($"Çok sınıflı sınıflandırıcı eğitiliyor ({trainCount} eğitim / {validationCount} doğrulama)...");
        cancellationToken.ThrowIfCancellationRequested();

        var trainer = _mlContext.MulticlassClassification.Trainers
            .LbfgsMaximumEntropy(
                labelColumnName: "LabelAsKey",
                featureColumnName: "Features",
                l2Regularization: 0.5f,
                l1Regularization: 0.05f);

        ITransformer trainedClassifier = trainer.Fit(trainSet);
        cancellationToken.ThrowIfCancellationRequested();

        progress?.Report("Doğrulama kümesi üzerinde model değerlendiriliyor...");
        IDataView validationPredictions = trainedClassifier.Transform(validationSet);
        MulticlassClassificationMetrics evalMetrics = _mlContext.MulticlassClassification.Evaluate(
            validationPredictions,
            labelColumnName: "LabelAsKey",
            predictedLabelColumnName: "PredictedLabel");

        var labelToValue = _mlContext.Transforms.Conversion.MapKeyToValue(
            outputColumnName: nameof(ImagePrediction.PredictedLabel),
            inputColumnName: "PredictedLabel");
        ITransformer keyToValueTransformer = labelToValue.Fit(validationPredictions);

        // Öznitelik çıkarıcı (MobileNetV2 ONNX) + eğitilmiş sınıflandırıcı + etiket çözücüyü tek .zip modelinde birleştir
        ITransformer fullModel = featureTransformer
            .Append(trainedClassifier)
            .Append(keyToValueTransformer);

        string? outputDir = Path.GetDirectoryName(modelOutputPath);
        if (!string.IsNullOrWhiteSpace(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        progress?.Report("Eğitilen model diske kaydediliyor (.zip)...");
        _mlContext.Model.Save(fullModel, fullData.Schema, modelOutputPath);
        stopwatch.Stop();

        var report = new TrainingReport
        {
            ModelPath = modelOutputPath,
            DatasetPath = datasetDirectory,
            Architecture = "MobileNetV2 (ONNX) + ML.NET LbfgsMaximumEntropy",
            Categories = summary.CategoryCounts.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList(),
            TotalImages = inputs.Count,
            TrainImageCount = trainCount,
            ValidationImageCount = validationCount,
            MacroAccuracy = double.IsNaN(evalMetrics.MacroAccuracy) ? 0 : evalMetrics.MacroAccuracy,
            MicroAccuracy = double.IsNaN(evalMetrics.MicroAccuracy) ? 0 : evalMetrics.MicroAccuracy,
            LogLoss = double.IsNaN(evalMetrics.LogLoss) || double.IsInfinity(evalMetrics.LogLoss) ? 0 : evalMetrics.LogLoss,
            TrainingDurationSeconds = Math.Round(stopwatch.Elapsed.TotalSeconds, 1),
            TrainedAt = DateTime.Now,
            HardwareEnvironment = $"CPU ({RuntimeInformation.ProcessArchitecture}, {Environment.ProcessorCount} çekirdek)"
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

        if (!ImageFileValidator.TryExtractImageNetTensor(imagePath, out float[] tensor, out string error))
        {
            throw new InvalidDataException(error);
        }

        var input = new ImageInput
        {
            Input = tensor,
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
