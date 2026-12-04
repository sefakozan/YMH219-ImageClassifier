using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using YMH219_ImageClassifier.Models;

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

    /// <summary>
    /// Görüntüyü doğrular, 224x224 boyutuna yeniden ölçekler ve MobileNetV2 ONNX modeli için
    /// ImageNet ortalaması/standart sapmasıyla normalize edilmiş NCHW (3x224x224) tensörüne dönüştürür.
    /// </summary>
    public static bool TryExtractImageNetTensor(string? path, out float[] tensor, out string error)
    {
        tensor = Array.Empty<float>();
        if (!TryValidateAndReadBytes(path, out byte[] bytes, out error))
        {
            return false;
        }

        try
        {
            const int size = ImageInput.ImageSize;
            const int planeSize = size * size;
            const float meanR = 0.485f, meanG = 0.456f, meanB = 0.406f;
            const float stdR = 0.229f, stdG = 0.224f, stdB = 0.225f;

            using var ms = new MemoryStream(bytes);
            using var source = Image.FromStream(ms);
            using var resized = new Bitmap(size, size, PixelFormat.Format24bppRgb);

            using (var g = Graphics.FromImage(resized))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                using var wrapMode = new ImageAttributes();
                wrapMode.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(
                    source,
                    new Rectangle(0, 0, size, size),
                    0, 0, source.Width, source.Height,
                    GraphicsUnit.Pixel,
                    wrapMode);
            }

            var rect = new Rectangle(0, 0, size, size);
            BitmapData bmpData = resized.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                int stride = bmpData.Stride;
                byte[] pixels = new byte[stride * size];
                Marshal.Copy(bmpData.Scan0, pixels, 0, pixels.Length);

                float[] result = new float[ImageInput.TensorLength];
                for (int y = 0; y < size; y++)
                {
                    int rowOffset = y * stride;
                    int dstRow = y * size;
                    for (int x = 0; x < size; x++)
                    {
                        int srcIdx = rowOffset + x * 3;
                        // GDI+ 24bppRgb bellekte BGR sırasındadır
                        float b = pixels[srcIdx] / 255f;
                        float g = pixels[srcIdx + 1] / 255f;
                        float r = pixels[srcIdx + 2] / 255f;

                        int dstIdx = dstRow + x;
                        result[dstIdx] = (r - meanR) / stdR;
                        result[planeSize + dstIdx] = (g - meanG) / stdG;
                        result[2 * planeSize + dstIdx] = (b - meanB) / stdB;
                    }
                }

                tensor = result;
                return true;
            }
            finally
            {
                resized.UnlockBits(bmpData);
            }
        }
        catch (Exception ex)
        {
            error = $"Görüntü ön işleme hatası: {ex.Message}";
            return false;
        }
    }
}
