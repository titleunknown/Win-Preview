using System.Text;
using WinPreview.Core.Pdf;

namespace WinPreview.Core.Tests;

internal static class TestPdfs
{
    public static PdfDocument TextDocument(int pages = 1)
    {
        var doc = PdfDocument.CreateEmpty();
        for (int i = 0; i < pages; i++)
            doc.AddTextPage([$"Page {i + 1} heading", "The quick brown fox jumps over the lazy dog.", "Preview for Windows"]);
        return doc;
    }

    public static byte[] Save(PdfDocument doc)
    {
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>A hand-built one-page PDF with an AcroForm text field named "name" at [100 700 300 720].</summary>
    public static byte[] FormPdf()
    {
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] /DA (/Helv 0 Tf 0 g) /DR << /Font << /Helv 5 0 R >> >> >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (name) /Rect [100 700 300 720] /F 4 /DA (/Helv 12 Tf 0 g) /P 3 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
        ];
        return Build(objects);
    }

    /// <summary>
    /// A hand-built page with one of every field kind: text "name" [100 700 300 720], multiline text "notes"
    /// [100 730 300 780], a check box [100 650 120 670], two radio buttons [100 600 120 620] and [140 600 160 620],
    /// a dropdown [100 550 300 570] and a list box [100 470 300 520]. All start blank.
    /// </summary>
    public static byte[] AllFieldsPdf() => Build(
    [
        "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R 7 0 R 8 0 R 11 0 R 12 0 R 13 0 R] /DA (/Helv 0 Tf 0 g) /DR << /Font << /Helv 5 0 R >> >> >> >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Annots [4 0 R 7 0 R 9 0 R 10 0 R 11 0 R 12 0 R 13 0 R] >>",
        "<< /Type /Annot /Subtype /Widget /FT /Tx /T (name) /Rect [100 700 300 720] /F 4 /DA (/Helv 12 Tf 0 g) /P 3 0 R >>",
        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
        "<< /Type /XObject /Subtype /Form /BBox [0 0 20 20] /Length 0 >>\nstream\n\nendstream",
        "<< /Type /Annot /Subtype /Widget /FT /Btn /T (check) /Rect [100 650 120 670] /F 4 /V /Off /AS /Off /AP << /N << /Yes 6 0 R /Off 6 0 R >> >> /P 3 0 R >>",
        "<< /FT /Btn /Ff 49152 /T (radio) /V /Off /Kids [9 0 R 10 0 R] >>",
        "<< /Type /Annot /Subtype /Widget /Parent 8 0 R /Rect [100 600 120 620] /F 4 /AS /Off /AP << /N << /A 6 0 R /Off 6 0 R >> >> /P 3 0 R >>",
        "<< /Type /Annot /Subtype /Widget /Parent 8 0 R /Rect [140 600 160 620] /F 4 /AS /Off /AP << /N << /B 6 0 R /Off 6 0 R >> >> /P 3 0 R >>",
        "<< /Type /Annot /Subtype /Widget /FT /Ch /Ff 131072 /T (combo) /Opt [(Red) (Green) (Blue)] /Rect [100 550 300 570] /F 4 /DA (/Helv 12 Tf 0 g) /P 3 0 R >>",
        "<< /Type /Annot /Subtype /Widget /FT /Ch /T (list) /Opt [(One) (Two) (Three)] /Rect [100 470 300 520] /F 4 /DA (/Helv 12 Tf 0 g) /P 3 0 R >>",
        "<< /Type /Annot /Subtype /Widget /FT /Tx /Ff 4096 /T (notes) /Rect [100 730 300 780] /F 4 /DA (/Helv 12 Tf 0 g) /P 3 0 R >>",
    ]);

    private static byte[] Build(string[] objects)
    {
        var sb = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (int i = 0; i < objects.Length; i++)
        {
            offsets.Add(sb.Length);
            sb.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        int xref = sb.Length;
        sb.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) sb.Append($"{o:D10} 00000 n \n");
        sb.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }
}
