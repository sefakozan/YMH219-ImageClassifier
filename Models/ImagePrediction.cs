using Microsoft.ML.Data;

namespace YMH219_ImageClassifier.Models;

/// <summary>ML.NET modelinden dönen ham tahmin çıktısı.</summary>
public sealed class ImagePrediction
{
    /// <summary>En yüksek olasılığa sahip tahmin edilen kategori etiketi.</summary>
    [ColumnName("PredictedLabel")]
    public string PredictedLabel { get; set; } = string.Empty;

    /// <summary>Tüm sınıflara ait olasılık (güven) skorları dizisi.</summary>
    [ColumnName("Score")]
    public float[] Score { get; set; } = Array.Empty<float>();
}
