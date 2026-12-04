using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace YMH219_ImageClassifier.UI;

/// <summary>Uygulamanın koyu tema renk paleti ve ortak çizim yardımcıları.</summary>
internal static class Theme
{
    public static readonly Color Background = Color.FromArgb(14, 16, 22);
    public static readonly Color Sidebar = Color.FromArgb(20, 23, 32);
    public static readonly Color Surface = Color.FromArgb(26, 30, 41);
    public static readonly Color SurfaceAlt = Color.FromArgb(36, 42, 57);
    public static readonly Color Stage = Color.FromArgb(10, 12, 18);
    public static readonly Color Border = Color.FromArgb(48, 55, 74);
    public static readonly Color Text = Color.FromArgb(236, 240, 248);
    public static readonly Color Muted = Color.FromArgb(141, 151, 174);

    public static readonly Color Teal = Color.FromArgb(20, 184, 166);
    public static readonly Color Indigo = Color.FromArgb(99, 102, 241);
    public static readonly Color Violet = Color.FromArgb(139, 92, 246);
    public static readonly Color Sky = Color.FromArgb(56, 189, 248);
    public static readonly Color Success = Color.FromArgb(52, 211, 153);
    public static readonly Color Warning = Color.FromArgb(251, 191, 36);
    public static readonly Color Danger = Color.FromArgb(244, 63, 94);

    /// <summary>Windows 10/11 yerleşik simge yazı tipi.</summary>
    public const string IconFont = "Segoe MDL2 Assets";

    public static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = Math.Max(1f, Math.Min(radius * 2f, Math.Min(r.Width, r.Height)));
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Color Lighten(Color c, float amount) => Color.FromArgb(
        c.A,
        Math.Clamp((int)(c.R + (255 - c.R) * amount), 0, 255),
        Math.Clamp((int)(c.G + (255 - c.G) * amount), 0, 255),
        Math.Clamp((int)(c.B + (255 - c.B) * amount), 0, 255));

    /// <summary>Güven yüzdesine göre anlamsal vurgu rengi döndürür.</summary>
    public static Color ForConfidence(double percentage) =>
        percentage >= 75 ? Success : percentage >= 50 ? Warning : Danger;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    /// <summary>Windows 10/11 pencere başlık çubuğunu koyu moda geçirir.</summary>
    public static void ApplyDarkTitleBar(IntPtr handle)
    {
        try
        {
            int enabled = 1;
            const int dwmwaUseImmersiveDarkMode = 20;
            const int dwmwaUseImmersiveDarkModeBefore20H1 = 19;
            if (DwmSetWindowAttribute(handle, dwmwaUseImmersiveDarkMode, ref enabled, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(handle, dwmwaUseImmersiveDarkModeBefore20H1, ref enabled, sizeof(int));
            }
        }
        catch
        {
            // Desteklenmeyen sürümlerde sessizce yok sayılır.
        }
    }
}
