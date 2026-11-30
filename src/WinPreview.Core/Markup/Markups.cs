namespace WinPreview.Core.Markup;

public readonly record struct RgbaColor(byte R, byte G, byte B, byte A = 255)
{
    public static readonly RgbaColor Black = new(0, 0, 0);
    public static readonly RgbaColor White = new(255, 255, 255);
    public static readonly RgbaColor Red = new(0xFF, 0x3B, 0x30);
    public static readonly RgbaColor Orange = new(0xFF, 0x95, 0x00);
    public static readonly RgbaColor Yellow = new(0xFF, 0xD6, 0x0A);
    public static readonly RgbaColor Green = new(0x34, 0xC7, 0x59);
    public static readonly RgbaColor Blue = new(0x00, 0x7A, 0xFF);
    public static readonly RgbaColor Pink = new(0xFF, 0x2D, 0x55);
    public static readonly RgbaColor Purple = new(0xAF, 0x52, 0xDE);
    public static readonly RgbaColor Gray = new(0x8E, 0x8E, 0x93);
    public static readonly RgbaColor HighlightYellow = new(0xFF, 0xE0, 0x66);

    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}{A:X2}";

    public static RgbaColor FromHex(string s)
    {
        s = s.TrimStart('#');
        byte P(int i) => Convert.ToByte(s.Substring(i, 2), 16);
        return new(P(0), P(2), P(4), s.Length >= 8 ? P(6) : (byte)255);
    }
}

/// <summary>
/// A user-editable mark on a page. All coordinates are in page user space
/// (PDF points y-up for PDFs, pixels y-down for images); see <see cref="PageTransforms"/>.
/// </summary>
public abstract class MarkupItem
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public RgbaColor Color { get; set; } = RgbaColor.Red;
    public double StrokeWidth { get; set; } = 2;

    public abstract RectD Bounds { get; }

    /// <summary>Maps every coordinate through <paramref name="m"/>. Widths and font sizes scale by sqrt(|det|).</summary>
    public abstract void Transform(Affine m);

    public void Offset(double dx, double dy) => Transform(new Affine(1, 0, 0, 1, dx, dy));

    /// <summary>A deep copy that keeps the same <see cref="Id"/> (used for undo snapshots).</summary>
    public MarkupItem Clone() => CloneCore();
    protected abstract MarkupItem CloneCore();

    protected static double ScaleOf(Affine m) => Math.Sqrt(Math.Abs(m.M11 * m.M22 - m.M12 * m.M21));
}

public sealed class InkMarkup : MarkupItem
{
    public List<List<PointD>> Strokes { get; set; } = [];
    /// <summary>True when this ink was placed from the signature library.</summary>
    public bool IsSignature { get; set; }

    public override RectD Bounds => RectD.Bounding(Strokes.SelectMany(s => s)).Inflate(StrokeWidth / 2);

    public override void Transform(Affine m)
    {
        Strokes = Strokes.Select(s => s.Select(m.Apply).ToList()).ToList();
        StrokeWidth *= ScaleOf(m);
    }

    protected override MarkupItem CloneCore() => new InkMarkup
    {
        Id = Id, Color = Color, StrokeWidth = StrokeWidth, IsSignature = IsSignature,
        Strokes = Strokes.Select(s => s.ToList()).ToList(),
    };
}

public enum ShapeKind { Rectangle, Oval }

public sealed class ShapeMarkup : MarkupItem
{
    public ShapeKind Shape { get; set; }
    public RectD Rect { get; set; }
    public RgbaColor? Fill { get; set; }

    public override RectD Bounds => Rect.Inflate(StrokeWidth / 2);
    public override void Transform(Affine m) { Rect = m.Apply(Rect); StrokeWidth *= ScaleOf(m); }
    protected override MarkupItem CloneCore() => new ShapeMarkup
    {
        Id = Id, Color = Color, StrokeWidth = StrokeWidth, Shape = Shape, Rect = Rect, Fill = Fill,
    };
}

public sealed class LineMarkup : MarkupItem
{
    public PointD Start { get; set; }
    public PointD End { get; set; }
    public bool ArrowAtEnd { get; set; }

    /// <summary>Arrowhead length, scaled with the stroke so thick arrows stay proportional.</summary>
    public double ArrowLength => Math.Max(11, StrokeWidth * 5);

    public override RectD Bounds => RectD.FromPoints(Start, End).Inflate(ArrowAtEnd ? ArrowLength : StrokeWidth);
    public override void Transform(Affine m)
    {
        Start = m.Apply(Start);
        End = m.Apply(End);
        StrokeWidth *= ScaleOf(m);
    }
    protected override MarkupItem CloneCore() => new LineMarkup
    {
        Id = Id, Color = Color, StrokeWidth = StrokeWidth, Start = Start, End = End, ArrowAtEnd = ArrowAtEnd,
    };

    /// <summary>The two far corners of the arrowhead, given the direction of the line.</summary>
    public (PointD Left, PointD Right) ArrowHead()
    {
        var d = End - Start;
        double len = d.Length;
        if (len < 1e-6) return (End, End);
        double ux = d.X / len, uy = d.Y / len, l = ArrowLength, w = l * 0.5;
        var back = new PointD(End.X - ux * l, End.Y - uy * l);
        return (new(back.X - uy * w, back.Y + ux * w), new(back.X + uy * w, back.Y - ux * w));
    }
}

/// <summary>
/// Text box fonts are names. The three standard ones are the PDF base-14 fonts, which every viewer has, so a saved PDF
/// needn't carry them; any other name is an installed font (see <see cref="SystemFonts"/>) that gets embedded.
/// </summary>
public static class TextFonts
{
    public const string Helvetica = "Helvetica", Times = "Times", Courier = "Courier";

    public static IReadOnlyList<string> Standard { get; } = [Helvetica, Times, Courier];

    /// <summary>The PDF base-14 font name for a standard font, or null for an installed one.</summary>
    public static string? Base14Name(string font) => font switch
    {
        Helvetica => "Helvetica",
        Times => "Times-Roman",
        Courier => "Courier",
        _ => null,
    };

    // The characters of the standard fonts' encoding (Windows-1252) that lie outside Latin-1.
    private const string WinAnsiExtras = "€‚ƒ„…†‡ˆ‰Š‹ŒŽ‘’“”•–—˜™š›œžŸ";

    /// <summary>
    /// The font to write <paramref name="text"/> with in a saved PDF. The standard PDF fonts hold only Western
    /// European characters; anything else (Polish ł, Greek, Cyrillic) would be saved as "ÿ". Such text is written
    /// in the Windows font with the same character widths instead, which the saved file embeds.
    /// </summary>
    public static string SavedFont(string font, string text) =>
        Base14Name(font) == null || text.All(c => c is < '\u007F' or >= '\u00A0' and <= '\u00FF' || WinAnsiExtras.Contains(c))
            ? font
            : font switch { Times => "Times New Roman", Courier => "Courier New", _ => "Arial" };
}

public sealed class TextBoxMarkup : MarkupItem
{
    public RectD Rect { get; set; }
    public string Text { get; set; } = "";
    public double FontSize { get; set; } = 14;
    public string Font { get; set; } = TextFonts.Helvetica;
    public RgbaColor? Fill { get; set; }

    public TextBoxMarkup() => Color = RgbaColor.Black;

    public override RectD Bounds => Rect;
    public override void Transform(Affine m)
    {
        Rect = m.Apply(Rect);
        double s = ScaleOf(m);
        StrokeWidth *= s;
        FontSize *= s;
    }
    protected override MarkupItem CloneCore() => new TextBoxMarkup
    {
        Id = Id, Color = Color, StrokeWidth = StrokeWidth, Rect = Rect, Text = Text, FontSize = FontSize, Font = Font, Fill = Fill,
    };
}

public sealed class NoteMarkup : MarkupItem
{
    public const double IconSize = 20;

    /// <summary>Where the note icon sits, in user space.</summary>
    public RectD Rect { get; set; }
    public string Text { get; set; } = "";

    public NoteMarkup() => Color = RgbaColor.Yellow;

    public override RectD Bounds => Rect;
    public override void Transform(Affine m)
    {
        // The icon stays a fixed size; only its position moves.
        var c = m.Apply(Rect.Center);
        double hw = Rect.Width / 2, hh = Rect.Height / 2;
        Rect = new(c.X - hw, c.Y - hh, c.X + hw, c.Y + hh);
    }
    protected override MarkupItem CloneCore() => new NoteMarkup { Id = Id, Color = Color, Rect = Rect, Text = Text };
}

public enum TextMarkupStyle { Highlight, Underline, Strikeout }

/// <summary>Highlight / underline / strike-through over runs of text, one rect per line.</summary>
public sealed class TextMarkup : MarkupItem
{
    public TextMarkupStyle Style { get; set; }
    public List<RectD> Rects { get; set; } = [];
    /// <summary>The marked-up text, kept for copy and the Highlights &amp; Notes sidebar; may be empty.</summary>
    public string Text { get; set; } = "";

    public TextMarkup() => Color = RgbaColor.HighlightYellow;

    public override RectD Bounds => Rects.Aggregate(default(RectD), (a, r) => a.Union(r));
    public override void Transform(Affine m) => Rects = Rects.Select(m.Apply).ToList();
    protected override MarkupItem CloneCore() => new TextMarkup
    {
        Id = Id, Color = Color, StrokeWidth = StrokeWidth, Style = Style, Rects = Rects.ToList(), Text = Text,
    };
}
