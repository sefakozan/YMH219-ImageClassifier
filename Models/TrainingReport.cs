namespace YMH219_ImageClassifier.Models;

/// <summary>Eğitilen modelin doğruluk metriklerini ve ortam bilgilerini içerir.</summary>
public sealed class TrainingReport
{
    public string ModelPath { get; set; } = string.Empty;

    public string DatasetPath { get; set; } = string.Empty;

    public string Architecture { get; set; } = "MobileNetV2 (Transfer Öğrenme)";

    public List<string> Categories { get; set; } = new();

    public int TotalImages { get; set; }

    public int TrainImageCount { get; set; }

    public int ValidationImageCount { get; set; }

    public double MacroAccuracy { get; set; }

    public double MicroAccuracy { get; set; }

    public double LogLoss { get; set; }

    public double TrainingDurationSeconds { get; set; }

    public DateTime TrainedAt { get; set; } = DateTime.Now;

    public string HardwareEnvironment { get; set; } = "CPU";
}
