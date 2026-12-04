using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using YMH219_ImageClassifier.Models;

namespace YMH219_ImageClassifier.UI;

/// <summary>Yuvarlatılmış köşeli, simgeli ve etkileşimli modern buton.</summary>
public sealed class ModernButton : Button
{
    private bool _hover;
    private bool _pressed;
    private Color _fill = Theme.SurfaceAlt;

    public ModernButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI Semibold", 9.5f);
        Cursor = Cursors.Hand;
        Height = 40;
    }

    public Color FillColor
    {
        get => _fill;
        set { _fill = value; Invalidate(); }
    }

    public string Icon { get; set; } = string.Empty;

    public float CornerRadius { get; set; } = 10f;

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Parent?.BackColor ?? Theme.Background);

        Color fill = !Enabled
            ? Color.FromArgb(65, _fill)
            : _pressed
                ? Color.FromArgb(_fill.A, _fill.R * 84 / 100, _fill.G * 84 / 100, _fill.B * 84 / 100)
                : _hover
                    ? Theme.Lighten(_fill, 0.12f)
                    : _fill;

        using (var path = Theme.RoundedRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), CornerRadius))
        using (var brush = new SolidBrush(fill))
        {
            g.FillPath(brush, path);
        }

        Color textColor = Enabled ? ForeColor : Color.FromArgb(120, ForeColor);
        using var textBrush = new SolidBrush(textColor);
        using var iconFont = new Font(Theme.IconFont, Font.Size + 1f);

        SizeF textSize = g.MeasureString(Text, Font);
        float iconWidth = Icon.Length > 0 ? g.MeasureString(Icon, iconFont).Width + 4f : 0f;
        float startX = (Width - textSize.Width - iconWidth) / 2f;

        if (Icon.Length > 0)
        {
            SizeF iconSize = g.MeasureString(Icon, iconFont);
            g.DrawString(Icon, iconFont, textBrush, startX, (Height - iconSize.Height) / 2f + 1f);
        }

        g.DrawString(Text, Font, textBrush, startX + iconWidth, (Height - textSize.Height) / 2f);

        if (Focused && ShowFocusCues)
        {
            using var focusPen = new Pen(Color.FromArgb(130, Color.White), 1.5f);
            using var focusPath = Theme.RoundedRect(new RectangleF(2, 2, Width - 5, Height - 5), Math.Max(4f, CornerRadius - 2f));
            g.DrawPath(focusPen, focusPath);
        }
    }
}

/// <summary>Üst başlıklı, yuvarlatılmış köşeli koyu kart konteyneri.</summary>
public sealed class CardPanel : Panel
{
    private static readonly System.Globalization.CultureInfo TurkishCulture =
        System.Globalization.CultureInfo.GetCultureInfo("tr-TR");

    private string _title = string.Empty;
    private string _subtitle = string.Empty;

    public CardPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        Padding = new Padding(16, 42, 16, 16);
    }

    public string Title
    {
        get => _title;
        set { _title = value; Invalidate(); }
    }

    public string Subtitle
    {
        get => _subtitle;
        set { _subtitle = value; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Parent?.BackColor ?? Theme.Background);

        using (var path = Theme.RoundedRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 14f))
        using (var fill = new SolidBrush(BackColor))
        using (var border = new Pen(Theme.Border, 1f))
        {
            g.FillPath(fill, path);
            g.DrawPath(border, path);
        }

        using var titleFont = new Font("Segoe UI Semibold", 8.5f);
        using var titleBrush = new SolidBrush(Theme.Muted);
        g.DrawString(_title.ToUpper(TurkishCulture), titleFont, titleBrush, 16, 14);

        if (!string.IsNullOrWhiteSpace(_subtitle))
        {
            using var subFont = new Font("Segoe UI", 8.5f);
            SizeF subSize = g.MeasureString(_subtitle, subFont);
            g.DrawString(_subtitle, subFont, titleBrush, Width - subSize.Width - 16, 14);
        }
    }
}

/// <summary>En yüksek sınıfın güven yüzdesini halka şeklinde gösteren gösterge.</summary>
public sealed class ConfidenceGauge : Control
{
    private double? _confidence;
    private string _label = "Henüz tahmin yok";
    private string _caption = "Bir görüntü seçin veya sürükleyip bırakın";
    private Color _accent = Theme.Muted;

    public ConfidenceGauge()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
    }

    public void SetResult(double? confidencePercentage, string label, string caption, Color accent)
    {
        _confidence = confidencePercentage;
        _label = label;
        _caption = caption;
        _accent = accent;
        Invalidate();
    }

    public void Reset()
    {
        SetResult(null, "Henüz tahmin yok", "Bir görüntü seçin veya sürükleyip bırakın", Theme.Muted);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(BackColor);

        const float thickness = 12f;
        float ringSize = Math.Max(90f, Math.Min(Width - 60f, 146f));
        var ring = new RectangleF((Width - ringSize) / 2f, 4f, ringSize, ringSize);

        using (var trackPen = new Pen(Theme.SurfaceAlt, thickness))
        {
            g.DrawEllipse(trackPen, ring);
        }

        if (_confidence is double val && val > 0)
        {
            float sweep = (float)(360.0 * Math.Clamp(val, 0, 100) / 100.0);
            using var arcPen = new Pen(_accent, thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(arcPen, ring, -90f, sweep);
        }

        using var center = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter
        };

        using (var bigFont = new Font("Segoe UI Semibold", 24f))
        using (var bigBrush = new SolidBrush(Theme.Text))
        {
            string valueText = _confidence is double c ? $"%{c:F1}" : "—";
            g.DrawString(valueText, bigFont, bigBrush, new RectangleF(ring.X, ring.Y - 8f, ring.Width, ring.Height), center);
        }

        if (_confidence.HasValue)
        {
            using var smallFont = new Font("Segoe UI", 8.5f);
            using var smallBrush = new SolidBrush(Theme.Muted);
            g.DrawString("güven skoru", smallFont, smallBrush, new RectangleF(ring.X, ring.Y + 28f, ring.Width, ring.Height), center);
        }

        float textY = ring.Bottom + 12f;
        using (var labelFont = new Font("Segoe UI Semibold", 15f))
        using (var labelBrush = new SolidBrush(_confidence.HasValue ? _accent : Theme.Text))
        {
            g.DrawString(_label, labelFont, labelBrush, new RectangleF(6, textY, Width - 12, 30), center);
        }

        using (var captionFont = new Font("Segoe UI", 8.8f))
        using (var captionBrush = new SolidBrush(Theme.Muted))
        {
            g.DrawString(_caption, captionFont, captionBrush, new RectangleF(8, textY + 30f, Width - 16, 34), center);
        }
    }
}

/// <summary>Tüm sınıfların güven skorlarını yatay ilerleme çubuklarıyla listeleyen özel kontrol.</summary>
public sealed class ClassScoreBarList : Control
{
    private IReadOnlyList<ClassScore> _scores = Array.Empty<ClassScore>();

    public ClassScoreBarList()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
    }

    public void SetScores(IReadOnlyList<ClassScore> scores)
    {
        _scores = scores;
        Invalidate();
    }

    public void Clear()
    {
        _scores = Array.Empty<ClassScore>();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(BackColor);

        if (_scores.Count == 0)
        {
            using var emptyFont = new Font("Segoe UI", 9.5f);
            using var emptyBrush = new SolidBrush(Theme.Muted);
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("Tahmin yapıldığında tüm sınıfların\ngüven dağılımı burada listelenir.", emptyFont, emptyBrush, ClientRectangle, center);
            return;
        }

        const float rowHeight = 46f;
        const float barHeight = 9f;
        float y = 2f;

        using var topLabelFont = new Font("Segoe UI Semibold", 9.5f);
        using var normalLabelFont = new Font("Segoe UI", 9.2f);
        using var valueFont = new Font("Segoe UI Semibold", 9.2f);
        using var rightFormat = new StringFormat { Alignment = StringAlignment.Far };

        for (int i = 0; i < _scores.Count && y + rowHeight <= Height + 6; i++)
        {
            ClassScore score = _scores[i];
            bool isTop = i == 0;
            Color barColor = isTop ? Theme.ForConfidence(score.Percentage) : Theme.Indigo;
            Color nameColor = isTop ? Theme.Text : Theme.Muted;
            Color pctColor = isTop ? barColor : Theme.Muted;

            using var nameBrush = new SolidBrush(nameColor);
            using var pctBrush = new SolidBrush(pctColor);

            string rankPrefix = isTop ? "★ " : $"{i + 1}. ";
            g.DrawString(rankPrefix + score.Label, isTop ? topLabelFont : normalLabelFont, nameBrush, new RectangleF(0, y, Width - 70, 20));
            g.DrawString($"%{score.Percentage:F1}", valueFont, pctBrush, new RectangleF(Width - 72, y, 72, 20), rightFormat);

            var trackRect = new RectangleF(0, y + 23f, Width - 2f, barHeight);
            using (var trackPath = Theme.RoundedRect(trackRect, barHeight / 2f))
            using (var trackBrush = new SolidBrush(Theme.SurfaceAlt))
            {
                g.FillPath(trackBrush, trackPath);
            }

            float fillWidth = (float)(trackRect.Width * Math.Clamp(score.Probability, 0.0, 1.0));
            if (fillWidth >= 3f)
            {
                var fillRect = new RectangleF(trackRect.X, trackRect.Y, fillWidth, barHeight);
                using var fillPath = Theme.RoundedRect(fillRect, barHeight / 2f);
                using var fillBrush = new SolidBrush(barColor);
                g.FillPath(fillBrush, fillPath);
            }

            y += rowHeight;
        }
    }
}

/// <summary>Koyu temaya uyumlu ince ilerleme çubuğu.</summary>
public sealed class ModernProgressBar : Control
{
    private int _value;
    private int _maximum = 100;
    private bool _indeterminate;
    private float _marqueePhase;

    public ModernProgressBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Sidebar;
        Height = 8;
    }

    public int Maximum
    {
        get => _maximum;
        set { _maximum = Math.Max(1, value); Invalidate(); }
    }

    public int Value
    {
        get => _value;
        set { _value = Math.Clamp(value, 0, _maximum); Invalidate(); }
    }

    public bool Indeterminate
    {
        get => _indeterminate;
        set { _indeterminate = value; Invalidate(); }
    }

    public void StepMarquee()
    {
        _marqueePhase = (_marqueePhase + 0.04f) % 1.4f;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Sidebar);

        var track = new RectangleF(0, 1, Width - 1, Height - 2);
        using (var trackPath = Theme.RoundedRect(track, track.Height / 2f))
        using (var trackBrush = new SolidBrush(Theme.SurfaceAlt))
        {
            g.FillPath(trackBrush, trackPath);
        }

        if (_indeterminate)
        {
            float segWidth = track.Width * 0.32f;
            float x = (_marqueePhase - 0.32f) * track.Width;
            float left = Math.Max(0, x);
            float right = Math.Min(track.Width, x + segWidth);
            if (right - left > 4f)
            {
                var seg = new RectangleF(left, track.Y, right - left, track.Height);
                using var segPath = Theme.RoundedRect(seg, track.Height / 2f);
                using var segBrush = new SolidBrush(Theme.Violet);
                g.FillPath(segBrush, segPath);
            }
            return;
        }

        float ratio = (float)_value / _maximum;
        float fillW = track.Width * ratio;
        if (fillW > 3f)
        {
            var fill = new RectangleF(track.X, track.Y, fillW, track.Height);
            using var fillPath = Theme.RoundedRect(fill, track.Height / 2f);
            using var fillBrush = new SolidBrush(Theme.Teal);
            g.FillPath(fillBrush, fillPath);
        }
    }
}

/// <summary>Koyu tema sütun başlıkları ve satır renklendirmesiyle özel ListView.</summary>
public sealed class DarkListView : ListView
{
    public DarkListView()
    {
        OwnerDraw = true;
        View = View.Details;
        FullRowSelect = true;
        MultiSelect = false;
        HideSelection = false;
        BorderStyle = BorderStyle.None;
        HeaderStyle = ColumnHeaderStyle.Nonclickable;
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9.2f);
        DoubleBuffered = true;
    }

    protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
    {
        using var bg = new SolidBrush(Theme.SurfaceAlt);
        e.Graphics.FillRectangle(bg, e.Bounds);
        using var font = new Font("Segoe UI Semibold", 8.5f);
        TextRenderer.DrawText(
            e.Graphics,
            e.Header?.Text ?? string.Empty,
            font,
            new Rectangle(e.Bounds.X + 8, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 8), e.Bounds.Height),
            Theme.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }

    protected override void OnDrawItem(DrawListViewItemEventArgs e)
    {
        // Satırlar OnDrawSubItem içinde çizilir.
    }

    protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
    {
        bool selected = e.Item?.Selected == true;
        Color rowBg = selected
            ? Color.FromArgb(72, Theme.Indigo)
            : (e.ItemIndex % 2 == 1 ? Color.FromArgb(30, 35, 48) : BackColor);

        using var bg = new SolidBrush(rowBg);
        e.Graphics.FillRectangle(bg, e.Bounds);

        Color textColor = e.SubItem?.ForeColor is { IsEmpty: false } c && c != ForeColor ? c : Theme.Text;
        TextRenderer.DrawText(
            e.Graphics,
            e.SubItem?.Text ?? string.Empty,
            Font,
            new Rectangle(e.Bounds.X + 8, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 10), e.Bounds.Height),
            textColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hWnd, string? appName, string? idList);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            SetWindowTheme(Handle, "DarkMode_Explorer", null);
        }
        catch (DllNotFoundException)
        {
        }

        FillLastColumn();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        FillLastColumn();
    }

    private void FillLastColumn()
    {
        if (Columns.Count > 0)
        {
            Columns[Columns.Count - 1].Width = -2;
        }
    }
}
