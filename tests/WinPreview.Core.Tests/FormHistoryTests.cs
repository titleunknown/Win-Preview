using WinPreview.Core.Pdf;

namespace WinPreview.Core.Tests;

public class FormHistoryTests
{
    private static readonly PointD Text = new(150, 710), Notes = new(150, 750), Check = new(110, 660),
        RadioA = new(110, 610), RadioB = new(150, 610), Combo = new(150, 560), List = new(150, 500);

    private static (PdfDocument Doc, List<PdfFormEdit> Edits) Open()
    {
        var doc = PdfDocument.Open(TestPdfs.AllFieldsPdf());
        var edits = new List<PdfFormEdit>();
        doc.FormEdited += edits.Add;
        return (doc, edits);
    }

    private static void Click(PdfDocument doc, PointD at)
    {
        doc.FormMouseMove(0, at, 0); // PDFium ignores a click on a button the pointer never entered
        doc.FormMouseDown(0, at, 0);
        doc.FormMouseUp(0, at, 0);
    }

    private static void Type(PdfDocument doc, PointD field, string text)
    {
        Click(doc, field);
        doc.FormSelectAll(0);
        doc.FormReplaceSelection(0, text);
        doc.FormKillFocus();
    }

    private static string Read(PdfDocument doc, PointD field)
    {
        Click(doc, field);
        doc.FormSelectAll(0);
        string text = doc.FormSelectedText(0);
        doc.FormKillFocus();
        return text;
    }

    [Theory]
    [InlineData(false, "first", "second")]
    [InlineData(false, "", "typed")]
    [InlineData(true, "line one\r\nline two", "changed")]
    public void A_text_field_change_can_be_undone_and_redone(bool multiline, string from, string to)
    {
        var (doc, edits) = Open();
        using var _ = doc;
        var field = multiline ? Notes : Text;
        if (from.Length > 0) Type(doc, field, from);
        string before = Read(doc, field);
        edits.Clear();

        Type(doc, field, to);
        var edit = Assert.Single(edits);
        Assert.True(PdfDocument.CanRestoreForm(edit.Before));

        doc.RestoreFormFields(edit.Before);
        Assert.Equal(before, Read(doc, field));
        doc.RestoreFormFields(edit.After);
        Assert.Equal(to, Read(doc, field));
        Assert.Single(edits); // restoring isn't a new change
    }

    [Fact]
    public void Restored_values_are_the_ones_saved()
    {
        var (doc, edits) = Open();
        using var _ = doc;
        Type(doc, Text, "keep me");
        Type(doc, Text, "take me back");
        doc.RestoreFormFields(edits[^1].Before);

        using var reopened = PdfDocument.Open(TestPdfs.Save(doc));
        Assert.Equal("keep me", Read(reopened, Text));
    }

    [Fact]
    public void Typing_is_one_change_reported_when_the_field_loses_focus()
    {
        var (doc, edits) = Open();
        using var _ = doc;
        Click(doc, Text);
        foreach (char c in "abc") doc.FormChar(0, c, 0);
        Assert.Empty(edits);
        doc.FormKillFocus();
        Assert.Equal("abc", Assert.Single(Assert.Single(edits).After).Value);
    }

    [Fact]
    public void Check_boxes_list_boxes_and_later_choices_can_be_undone_and_redone()
    {
        var (doc, edits) = Open();
        using var _ = doc;
        Click(doc, RadioA); // the first radio choice: from blank, so only a copy of the document undoes it
        doc.FormKillFocus();
        Assert.False(PdfDocument.CanRestoreForm(edits[^1].Before));
        Assert.True(PdfDocument.CanRestoreForm(edits[^1].After));

        foreach (var act in new Action[]
        {
            () => Click(doc, Check),
            () => Click(doc, RadioB),
            () => { Click(doc, List); doc.FormKeyDown(0, 0x28, 0); }, // Down arrow
        })
        {
            edits.Clear();
            act();
            doc.FormKillFocus();
            var edit = Assert.Single(edits);
            Assert.True(PdfDocument.CanRestoreForm(edit.Before));
            doc.RestoreFormFields(edit.Before);
            doc.RestoreFormFields(edit.After);
            // Going back and forth again reports the same "after" it started from, so both writes took.
            doc.RestoreFormFields(edit.Before);
            edits.Clear();
            act();
            doc.FormKillFocus();
            Assert.Equal(edit.Before, Assert.Single(edits).Before);
            Assert.Equal(edit.After, edits[0].After);
        }
    }

    [Fact]
    public void Blank_dropdowns_and_radio_groups_are_recognised()
    {
        var (doc, _) = Open();
        using var __ = doc;
        Assert.True(doc.IsBlankChoiceAt(0, Combo));
        Assert.True(doc.IsBlankChoiceAt(0, RadioA));
        Assert.False(doc.IsBlankChoiceAt(0, Text));
        Assert.False(doc.IsBlankChoiceAt(0, Check));
        Assert.False(doc.IsBlankChoiceAt(0, new PointD(500, 100)));
        Click(doc, RadioA);
        doc.FormKillFocus();
        Assert.False(doc.IsBlankChoiceAt(0, RadioB));
    }
}
