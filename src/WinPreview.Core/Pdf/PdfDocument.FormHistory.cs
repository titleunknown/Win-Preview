using static WinPreview.Core.Pdf.PdfiumNative;

namespace WinPreview.Core.Pdf;

/// <summary>
/// What one form widget holds. <see cref="Annot"/> is its position among the page's annotations, and
/// <see cref="Selected"/> lists the chosen option numbers of a dropdown or list box ("0,2").
/// </summary>
public sealed record PdfFormFieldState(int Page, int Annot, int Type, string Value, bool IsChecked, string Selected, bool IsEditable);

/// <summary>The widgets one change to the form altered, as they were and as they are now.</summary>
public sealed record PdfFormEdit(IReadOnlyList<PdfFormFieldState> Before, IReadOnlyList<PdfFormFieldState> After);

// Form edit history. PDFium only says that "something changed", so the document remembers what the fields of each page
// the user has worked on held, and compares when told of a change. Undo writes old values back the way a user would.
public sealed unsafe partial class PdfDocument
{
    private readonly Dictionary<int, List<PdfFormFieldState>> _formStates = [];
    private bool _restoringForm;

    /// <summary>Raised when the user changes form values (not when <see cref="RestoreFormFields"/> does).</summary>
    public event Action<PdfFormEdit>? FormEdited;

    /// <summary>
    /// Whether <see cref="RestoreFormFields"/> can put widgets back into these states. Two can't be reached by input:
    /// a radio button group with nothing selected, and a dropdown (that doesn't take typing) with nothing chosen.
    /// </summary>
    public static bool CanRestoreForm(IReadOnlyList<PdfFormFieldState> states) => states.All(s => s.Type switch
    {
        FPDF_FORMFIELD_RADIOBUTTON => s.IsChecked || states.Any(o => o.Type == FPDF_FORMFIELD_RADIOBUTTON && o.IsChecked),
        FPDF_FORMFIELD_COMBOBOX => s.Selected.Length > 0 || s.IsEditable,
        _ => true,
    });

    /// <summary>
    /// True when the widget under a point is a radio button or dropdown that is still blank, which is a state only a
    /// copy of the document taken now can bring back.
    /// </summary>
    public bool IsBlankChoiceAt(int index, PointD user)
    {
        if (_form == 0) return false;
        lock (Pdfium.Lock)
        {
            var point = new FS_POINTF { X = (float)user.X, Y = (float)user.Y };
            var annot = FPDFAnnot_GetFormFieldAtPoint(_form, GetPage(index), &point);
            if (annot == 0) return false;
            try
            {
                var s = ReadFormField(index, 0, annot);
                return s.Type switch
                {
                    FPDF_FORMFIELD_RADIOBUTTON => !s.IsChecked && s.Value is "" or "Off",
                    FPDF_FORMFIELD_COMBOBOX => s.Selected.Length == 0 && !s.IsEditable,
                    _ => false,
                };
            }
            finally { FPDFPage_CloseAnnot(annot); }
        }
    }

    /// <summary>Writes widgets back to earlier states (see <see cref="CanRestoreForm"/>).</summary>
    public void RestoreFormFields(IReadOnlyList<PdfFormFieldState> states)
    {
        if (_form == 0) return;
        lock (Pdfium.Lock)
        {
            FORM_ForceToKillFocus(_form); // anything still being typed is a change of its own
            foreach (int p in states.Select(s => s.Page).Distinct()) TrackForm(p);
            _restoringForm = true;
            try
            {
                foreach (var state in states) RestoreFormField(state);
            }
            finally { _restoringForm = false; }
        }
    }

    private void RestoreFormField(PdfFormFieldState target)
    {
        var page = GetPage(target.Page);
        var annot = FPDFPage_GetAnnot(page, target.Annot);
        if (annot == 0) return;
        try
        {
            var now = ReadFormField(target.Page, target.Annot, annot);
            if (now == target || now.Type != target.Type) return;
            // A radio button is only ever switched on; that switches the rest of its group off.
            if (target.Type == FPDF_FORMFIELD_RADIOBUTTON && (!target.IsChecked || now.IsChecked)) return;
            if (target.Type == FPDF_FORMFIELD_CHECKBOX && target.IsChecked == now.IsChecked) return;
            if (FORM_SetFocusedAnnot(_form, annot) == 0) return;

            var selected = target.Selected.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToHashSet();
            switch (target.Type)
            {
                case FPDF_FORMFIELD_CHECKBOX or FPDF_FORMFIELD_RADIOBUTTON:
                    FORM_OnChar(_form, page, VirtualKeyReturn, 0); // Enter presses the focused button
                    break;
                case FPDF_FORMFIELD_LISTBOX:
                    for (int i = 0, n = FPDFAnnot_GetOptionCount(_form, annot); i < n; i++)
                        FORM_SetIndexSelected(_form, page, i, selected.Contains(i) ? 1 : 0);
                    break;
                case FPDF_FORMFIELD_COMBOBOX when selected.Count > 0:
                    FORM_SetIndexSelected(_form, page, selected.First(), 1);
                    break;
                default: // text fields, and dropdowns that take typing
                    FORM_SelectAllText(_form, page);
                    FORM_ReplaceSelection(_form, page, target.Value);
                    break;
            }
            FORM_ForceToKillFocus(_form); // stores the value
        }
        finally { FPDFPage_CloseAnnot(annot); }
    }

    /// <summary>Notes what a page's fields hold before the user's input can change them. Call under the lock.</summary>
    private void TrackForm(int index)
    {
        if (!_formStates.ContainsKey(index)) _formStates[index] = ReadFormFields(index);
    }

    private List<PdfFormFieldState> ReadFormFields(int index)
    {
        var page = GetPage(index);
        var fields = new List<PdfFormFieldState>();
        for (int i = 0, n = FPDFPage_GetAnnotCount(page); i < n; i++)
        {
            var annot = FPDFPage_GetAnnot(page, i);
            if (annot == 0) continue;
            try
            {
                if (FPDFAnnot_GetSubtype(annot) == FPDF_ANNOT_WIDGET) fields.Add(ReadFormField(index, i, annot));
            }
            finally { FPDFPage_CloseAnnot(annot); }
        }
        return fields;
    }

    private PdfFormFieldState ReadFormField(int index, int annotIndex, nint annot)
    {
        string value = "";
        uint len = FPDFAnnot_GetFormFieldValue(_form, annot, null, 0);
        if (len > 2)
        {
            var buf = new char[len / 2];
            fixed (char* p = buf) FPDFAnnot_GetFormFieldValue(_form, annot, p, len);
            value = new string(buf).TrimEnd('\0');
        }
        int type = FPDFAnnot_GetFormFieldType(_form, annot);
        var selected = new List<int>();
        for (int i = 0, n = FPDFAnnot_GetOptionCount(_form, annot); i < n; i++)
            if (FPDFAnnot_IsOptionSelected(_form, annot, i) != 0) selected.Add(i);
        bool editable = type == FPDF_FORMFIELD_COMBOBOX && (FPDFAnnot_GetFormFieldFlags(_form, annot) & FPDF_FORMFLAG_CHOICE_EDIT) != 0;
        bool isChecked = type is FPDF_FORMFIELD_CHECKBOX or FPDF_FORMFIELD_RADIOBUTTON && FPDFAnnot_IsChecked(_form, annot) != 0;
        return new PdfFormFieldState(index, annotIndex, type, value, isChecked, string.Join(',', selected), editable);
    }

    /// <summary>PDFium's change notice: work out which widgets changed. Runs inside a PDFium call, under the lock.</summary>
    private void OnFormValueChanged()
    {
        var before = new List<PdfFormFieldState>();
        var after = new List<PdfFormFieldState>();
        foreach (int index in _formStates.Keys.ToList())
        {
            var old = _formStates[index];
            var now = _formStates[index] = ReadFormFields(index);
            foreach (var (was, @is) in old.Join(now, o => o.Annot, n => n.Annot, (o, n) => (o, n)))
            {
                if (was == @is) continue;
                before.Add(was);
                after.Add(@is);
            }
        }
        FormChanged?.Invoke();
        if (!_restoringForm && before.Count > 0) FormEdited?.Invoke(new PdfFormEdit(before, after));
    }
}
