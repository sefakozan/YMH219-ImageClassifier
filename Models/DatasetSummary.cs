namespace YMH219_ImageClassifier.Models;

/// <summary>Bir veri seti klasörünün tarama özetini tutar.</summary>
public sealed class DatasetSummary
{
    public string RootDirectory { get; init; } = string.Empty;

    /// <summary>Kategori adı -> geçerli görüntü sayısı eşlemesi.</summary>
    public IReadOnlyDictionary<string, int> CategoryCounts { get; init; } =
        new Dictionary<string, int>();

    /// <summary>Eğitimde kullanılabilecek doğrulanmış (dosya yolu, etiket) çiftleri.</summary>
    public IReadOnlyList<DatasetSample> Samples { get; init; } = Array.Empty<DatasetSample>();

    /// <summary>Bozuk veya desteklenmeyen olduğu için atlanan dosyalar.</summary>
    public IReadOnlyList<string> SkippedFiles { get; init; } = Array.Empty<string>();

    public int CategoryCount => CategoryCounts.Count;

    public int TotalValidImages => Samples.Count;
}

/// <summary>Veri setindeki tek bir etiketli görüntü örneği.</summary>
public sealed record DatasetSample(string ImagePath, string Label);
