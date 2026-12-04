using Microsoft.ML.Data;

namespace YMH219_ImageClassifier.Models;

/// <summary>ML.NET + MobileNetV2 ONNX görüntü sınıflandırma hattı için girdi veri modeli.</summary>
public sealed class ImageInput
{
    public const int ImageSize = 224;
    public const int Channels = 3;
    public const int TensorLength = Channels * ImageSize * ImageSize;

    /// <summary>ImageNet standartlarına göre normalize edilmiş NCHW (1x3x224x224) görüntü tensörü.</summary>
    [VectorType(1, Channels, ImageSize, ImageSize)]
    [ColumnName("input")]
    public float[] Input { get; set; } = new float[TensorLength];

    /// <summary>Kaynak dosyanın tam yolu.</summary>
    public string ImagePath { get; set; } = string.Empty;

    /// <summary>Eğitim sırasında görüntünün ait olduğu kategori etiketi.</summary>
    public string Label { get; set; } = string.Empty;
}
