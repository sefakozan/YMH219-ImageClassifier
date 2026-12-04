using System.Drawing;

namespace YMH219_ImageClassifier.Services;

/// <summary>Görüntü dosyalarının varlığını, uzantısını ve okunabilirliğini doğrular.</summary>
public static class ImageFileValidator
{
    public static readonly IReadOnlySet<string> SupportedExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".bmp", ".gif"
        };

    /// <summary>OpenFileDialog için görüntü dosyası filtresi.</summary>
    public const string FileDialogFilter =
        "Görüntü Dosyaları (*.jpg;*.jpeg;*.png;*.bmp;*.gif)|*.jpg;*.jpeg;*.png;*.bmp;*.gif|Tüm Dosyalar (*.*)|*.*";

    /// <summary>Dosya uzantısının desteklenen bir görüntü biçimi olup olmadığını döndürür.</summary>
    public static bool IsSupportedExtension(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        string ext = Path.GetExtension(path);
        return SupportedExtensions.Contains(ext);
    }

    /// <summary>
    /// Dosyanın varlığını, boş olmadığını, desteklenen uzantıya sahip olduğunu ve geçerli bir görüntü
    /// olarak çözümlenebildiğini doğrular; geçerliyse ham baytlarını döndürür.
    /// </summary>
    public static bool TryValidateAndReadBytes(string? path, out byte[] bytes, out string error)
    {
        bytes = Array.Empty<byte>();
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(path))
        {
            error = "Dosya yolu boş olamaz.";
            return false;
        }

        if (!File.Exists(path))
        {
            error = $"Görüntü dosyası bulunamadı: {Path.GetFileName(path)}";
            return false;
        }

        if (!IsSupportedExtension(path))
        {
            error = $"Desteklenmeyen dosya uzantısı ({Path.GetExtension(path)}). Yalnızca JPG, PNG, BMP ve GIF desteklenir.";
            return false;
        }

        try
        {
            byte[] raw = File.ReadAllBytes(path);
            if (raw.Length == 0)
            {
                error = "Dosya boş (0 bayt).";
                return false;
            }

            // Dosyanın gerçekten geçerli bir görüntü içeriğine sahip olduğunu doğrula
            using var ms = new MemoryStream(raw);
            using var img = Image.FromStream(ms, useEmbeddedColorManagement: false, validateImageData: true);
            if (img.Width <= 0 || img.Height <= 0)
            {
                error = "Görüntü boyutları geçersiz.";
                return false;
            }

            // ML.NET ImageClassification (TensorFlow DecodeImage) JPEG/PNG/BMP/GIF okuyabilir;
            // BMP veya egzotik alt biçimlerde uyumluluk için JPEG/PNG dışındakileri PNG baytına normalize et.
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext is ".jpg" or ".jpeg" or ".png")
            {
                bytes = raw;
            }
            else
            {
                using var outStream = new MemoryStream();
                img.Save(outStream, System.Drawing.Imaging.ImageFormat.Png);
                bytes = outStream.ToArray();
            }

            return true;
        }
        catch (OutOfMemoryException)
        {
            error = "Dosya geçerli bir görüntü biçiminde değil veya bozuk.";
            return false;
        }
        catch (ArgumentException)
        {
            error = "Görüntü dosyası çözümlenemedi (bozuk veya desteklenmeyen içerik).";
            return false;
        }
        catch (IOException ex)
        {
            error = $"Dosya okuma hatası: {ex.Message}";
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            error = "Dosyaya erişim izni reddedildi.";
            return false;
        }
    }

    /// <summary>
    /// Diskteki dosyayı kilitlemeden PictureBox önizlemesi için kopyalanmış bir <see cref="Bitmap"/> yükler.
    /// </summary>
    public static Bitmap LoadPreviewBitmap(string path)
    {
        if (!TryValidateAndReadBytes(path, out byte[] bytes, out string error))
        {
            throw new InvalidDataException(error);
        }

        using var ms = new MemoryStream(bytes);
        using var original = Image.FromStream(ms);
        return new Bitmap(original);
    }
}
