using System.Globalization;
using System.Text;
using YMH219_ImageClassifier.Models;

namespace YMH219_ImageClassifier.Services;

/// <summary>Tahmin sonuçlarını CSV ve okunabilir TXT raporu olarak dışa aktarır.</summary>
public static class ResultExporter
{
    public const string SaveDialogFilter =
        "CSV Tablosu (*.csv)|*.csv|Metin Raporu (*.txt)|*.txt";

    /// <summary>Seçilen dosya uzantısına göre CSV veya TXT formatında dışa aktarır.</summary>
    public static void Export(string outputPath, IReadOnlyList<PredictionResult> results, TrainingReport? modelInfo = null)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("Kayıt dosya yolu boş olamaz.", nameof(outputPath));
        }

        if (results.Count == 0)
        {
            throw new InvalidOperationException("Kaydedilecek tahmin sonucu bulunmuyor.");
        }

        string ext = Path.GetExtension(outputPath).ToLowerInvariant();
        if (ext == ".txt")
        {
            ExportText(outputPath, results, modelInfo);
        }
        else
        {
            ExportCsv(outputPath, results);
        }
    }

    /// <summary>Türkçe karakterler için UTF-8 BOM ile Excel uyumlu CSV dosyası yazar.</summary>
    public static void ExportCsv(string outputPath, IReadOnlyList<PredictionResult> results)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Tarih,DosyaAdi,Durum,TahminEdilenKategori,GuvenSkoruYuzde,SureMs,TumSinifSkorlari,DosyaYolu,HataMesaji");

        foreach (PredictionResult r in results)
        {
            string allScores = string.Join(" | ",
                r.AllScores.Select(s => $"{s.Label}: %{s.Percentage.ToString("F1", CultureInfo.InvariantCulture)}"));

            sb.AppendLine(string.Join(",",
                EscapeCsv(r.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
                EscapeCsv(r.FileName),
                EscapeCsv(r.IsSuccess ? "Basarili" : "Hata"),
                EscapeCsv(r.PredictedLabel),
                EscapeCsv(r.IsSuccess ? r.ConfidencePercentage.ToString("F2", CultureInfo.InvariantCulture) : "0.00"),
                EscapeCsv(r.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture)),
                EscapeCsv(allScores),
                EscapeCsv(r.ImagePath),
                EscapeCsv(r.ErrorMessage ?? string.Empty)));
        }

        File.WriteAllText(outputPath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    /// <summary>Özet istatistikler ve tüm sınıf skorlarıyla biçimlendirilmiş TXT raporu yazar.</summary>
    public static void ExportText(string outputPath, IReadOnlyList<PredictionResult> results, TrainingReport? modelInfo = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=================================================================");
        sb.AppendLine("  YMH219 · ML.NET Görüntü Sınıflandırma — Tahmin Raporu");
        sb.AppendLine("=================================================================");
        sb.AppendLine($"Oluşturma Tarihi : {DateTime.Now:dd.MM.yyyy HH:mm:ss}");
        if (modelInfo is not null)
        {
            sb.AppendLine($"Model Mimarisi   : {modelInfo.Architecture}");
            sb.AppendLine($"Kategoriler      : {string.Join(", ", modelInfo.Categories)}");
            sb.AppendLine($"Doğrulama Başarı : %{modelInfo.MicroAccuracy * 100:F1}");
        }

        int successCount = results.Count(r => r.IsSuccess);
        int failCount = results.Count - successCount;
        double avgConf = successCount > 0
            ? results.Where(r => r.IsSuccess).Average(r => r.ConfidencePercentage)
            : 0;

        sb.AppendLine($"Toplam Görüntü   : {results.Count} (Başarılı: {successCount}, Hatalı: {failCount})");
        sb.AppendLine($"Ortalama Güven   : %{avgConf:F1}");
        sb.AppendLine();
        sb.AppendLine("Kategori Dağılımı:");
        foreach (var group in results.Where(r => r.IsSuccess)
                     .GroupBy(r => r.PredictedLabel)
                     .OrderByDescending(g => g.Count()))
        {
            sb.AppendLine($"  - {group.Key}: {group.Count()} görüntü");
        }

        sb.AppendLine();
        sb.AppendLine("-----------------------------------------------------------------");
        sb.AppendLine("Ayrıntılı Tahmin Sonuçları");
        sb.AppendLine("-----------------------------------------------------------------");

        for (int i = 0; i < results.Count; i++)
        {
            PredictionResult r = results[i];
            sb.AppendLine($"[{i + 1}] {r.FileName}  ({r.Timestamp:HH:mm:ss})");
            if (!r.IsSuccess)
            {
                sb.AppendLine($"    Durum : HATA — {r.ErrorMessage}");
            }
            else
            {
                sb.AppendLine($"    Tahmin: {r.PredictedLabel} (Güven: %{r.ConfidencePercentage:F1}, Süre: {r.ElapsedMilliseconds} ms)");
                if (r.AllScores.Count > 0)
                {
                    sb.AppendLine("    Skorlar:");
                    foreach (ClassScore score in r.AllScores)
                    {
                        sb.AppendLine($"      • {score.Label,-14} %{score.Percentage,5:F1}");
                    }
                }
            }

            sb.AppendLine($"    Yol   : {r.ImagePath}");
            sb.AppendLine();
        }

        File.WriteAllText(outputPath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    private static string EscapeCsv(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }

        return value;
    }
}
