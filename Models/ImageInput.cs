namespace YMH219_ImageClassifier.Models;

/// <summary>ML.NET görüntü sınıflandırma hattı için girdi veri modeli.</summary>
public sealed class ImageInput
{
    /// <summary>Görüntünün ham bayt içeriği (JPEG/PNG/BMP).</summary>
    public byte[] Image { get; set; } = Array.Empty<byte>();

    /// <summary>Kaynak dosyanın tam yolu.</summary>
    public string ImagePath { get; set; } = string.Empty;

    /// <summary>Eğitim sırasında görüntünün ait olduğu kategori etiketi.</summary>
    public string Label { get; set; } = string.Empty;
}
