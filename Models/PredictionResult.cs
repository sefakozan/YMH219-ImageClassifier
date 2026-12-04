namespace YMH219_ImageClassifier.Models;

/// <summary>Bir görüntü için yapılan sınıflandırma tahmininin tam sonucu.</summary>
public sealed class PredictionResult
{
    public string ImagePath { get; init; } = string.Empty;

    public string FileName => string.IsNullOrWhiteSpace(ImagePath)
        ? string.Empty
        : Path.GetFileName(ImagePath);

    /// <summary>En yüksek skorlu tahmin edilen kategori.</summary>
    public string PredictedLabel { get; init; } = string.Empty;

    /// <summary>En yüksek skorun yüzde değeri (0-100).</summary>
    public double ConfidencePercentage { get; init; }

    /// <summary>Azalan sırayla tüm sınıfların güven skorları.</summary>
    public IReadOnlyList<ClassScore> AllScores { get; init; } = Array.Empty<ClassScore>();

    /// <summary>Tahmin süresi (milisaniye).</summary>
    public long ElapsedMilliseconds { get; init; }

    /// <summary>Tahminin yapıldığı tarih/saat.</summary>
    public DateTime Timestamp { get; init; } = DateTime.Now;

    /// <summary>Tahminin hatasız tamamlanıp tamamlanmadığı.</summary>
    public bool IsSuccess { get; init; } = true;

    /// <summary>Başarısız tahminlerde hata açıklaması.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>Hatalı veya okunamayan bir dosya için hata sonucu üretir.</summary>
    public static PredictionResult Failure(string imagePath, string errorMessage) => new()
    {
        ImagePath = imagePath,
        PredictedLabel = "Hata",
        ConfidencePercentage = 0,
        AllScores = Array.Empty<ClassScore>(),
        ElapsedMilliseconds = 0,
        Timestamp = DateTime.Now,
        IsSuccess = false,
        ErrorMessage = errorMessage
    };
}
