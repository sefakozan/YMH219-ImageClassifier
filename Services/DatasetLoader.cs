using YMH219_ImageClassifier.Models;

namespace YMH219_ImageClassifier.Services;

/// <summary>Alt klasörleri kategori etiketi kabul ederek veri setini tarar ve doğrular.</summary>
public sealed class DatasetLoader
{
    public const int MinimumCategoryCount = 2;
    public const int MinimumImagesPerCategory = 2;

    /// <summary>
    /// Verilen kök klasördeki her alt klasörü bir kategori olarak tarar; geçerli ve geçersiz dosyaları raporlar.
    /// </summary>
    public DatasetSummary Scan(string rootDirectory)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory) || !Directory.Exists(rootDirectory))
        {
            throw new DirectoryNotFoundException($"Veri seti klasörü bulunamadı: {rootDirectory}");
        }

        var categoryCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var samples = new List<DatasetSample>();
        var skipped = new List<string>();

        string[] subDirectories = Directory.GetDirectories(rootDirectory)
            .OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)
            .ToArray();

        foreach (string dir in subDirectories)
        {
            string label = Path.GetFileName(dir);
            if (string.IsNullOrWhiteSpace(label) || label.StartsWith('.'))
            {
                continue;
            }

            int validInCategory = 0;
            foreach (string file in Directory.GetFiles(dir).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                string fileName = Path.GetFileName(file);
                if (fileName.StartsWith('.'))
                {
                    continue;
                }

                if (ImageFileValidator.TryValidateAndReadBytes(file, out _, out _))
                {
                    samples.Add(new DatasetSample(file, label));
                    validInCategory++;
                }
                else
                {
                    skipped.Add(file);
                }
            }

            if (validInCategory > 0)
            {
                categoryCounts[label] = validInCategory;
            }
        }

        return new DatasetSummary
        {
            RootDirectory = rootDirectory,
            CategoryCounts = categoryCounts,
            Samples = samples,
            SkippedFiles = skipped
        };
    }

    /// <summary>Taranan veri setinin ML.NET eğitimi için asgari koşulları sağladığını denetler.</summary>
    public void ValidateForTraining(DatasetSummary summary)
    {
        if (summary.CategoryCount < MinimumCategoryCount)
        {
            throw new InvalidOperationException(
                $"Eğitim için en az {MinimumCategoryCount} geçerli kategori klasörü gerekir. Bulunan: {summary.CategoryCount}.");
        }

        var insufficient = summary.CategoryCounts
            .Where(kv => kv.Value < MinimumImagesPerCategory)
            .Select(kv => $"{kv.Key} ({kv.Value})")
            .ToList();

        if (insufficient.Count > 0)
        {
            throw new InvalidOperationException(
                $"Her kategoride en az {MinimumImagesPerCategory} geçerli görüntü bulunmalıdır. Yetersiz kategoriler: {string.Join(", ", insufficient)}.");
        }
    }
}
