# Roadmap

Planned work, roughly in priority order. [FEATURES.md](FEATURES.md) tracks parity with macOS Preview.

## Released in v0.7.1

- Arrange markups: Bring to Front, Bring Forward, Send Backward and Send to Back (right-click, or Ctrl+Shift+],
  Ctrl+], Ctrl+[ and Ctrl+Shift+[), so text can go over a white box or pen stroke that covers old text
- Fixes: Share works in the published app; after clicking a markup, Delete and the arrow keys reach it

## Released in v0.7

- PDF form fixes: Backspace and Enter work; dragging and double-clicking select text; each form change is its own
  Undo step, so undoing a page change no longer discards what was typed after it
- Text box fixes: the right-click menu works while editing; Polish, Greek, Cyrillic and similar text in Helvetica,
  Times or Courier is saved with an embedded Windows font instead of coming out wrong
- Text in an open sticky note is no longer lost when the window is closed

## Released in v0.6

- Text boxes can use any installed font; the font is embedded in the saved PDF. The font list has a search field and
  shows each name in its own font
- Text box fixes: lines no longer disappear after clicking off, editing again, resizing or changing the font; boxes
  keep their width when edited again; text boxes on rotated PDF pages are saved upright
- Sticky notes keep all their lines when opened again

## Released in v0.5

- Reliability fixes: Remove Background only changes the image it started on; closing the window with unsaved changes
  no longer fails when clicked twice or over another dialog; a page edit that fails part-way is fully undone; typed
  text and form entries are committed before page commands, exports and sharing; shape drags keep the shape they
  started with

## Released in v0.4

- About half the download size (~55 MB instead of 111 MB): trimmed .NET and Windows SDK, and only the Windows App SDK
  components the app uses (no Windows ML/DirectML, Windows AI or Widgets)

## Released in v0.3

- Better crop: adjustable selection with handles, dimmed surroundings, thirds grid and size readout, a floating
  Crop button, an Aspect ratio bar (1:1, 4:5, 2:3, 3:2, 16:9, 9:16 and more, with a portrait/landscape swap), crop all PDF pages, and Reset Crop
- Optional tabs: open files as tabs in one window (More → Open Files in Tabs), move a tab to its own window
- **C** is now the shortcut for crop
- Zoom tool: press **Z** (or the magnifier button), then double-click to jump between 100% and fit-to-window, zoomed around the point you clicked. When the picture is bigger than the window the cursor becomes a hand and dragging pans in the Zoom tool (Select keeps the standard arrow). Custom magnifier and hand cursors.
- The whole window accepts dropped files (not just the middle), with a highlight while dragging
- The window can't be made smaller than 780 × 480
- Fix: a leftover empty message bar could stay on screen after a notice closed

Known gap: opening a file from File Explorer while Win-Preview is already running starts a second window rather
than adding a tab (each launch is its own process). Single-instance handling would fix that.

## Later

### Code signing
Signing releases through SignPath Foundation to remove the SmartScreen warning. The build pipeline and
configuration are in place; the application to SignPath will happen once the app has an active user base
(SignPath requires an actively maintained, released project). See [docs/CODE_SIGNING.md](docs/CODE_SIGNING.md).

## To do

### Text boxes
Installed fonts are done (v0.6). Still to do:

- Subset embedded fonts. PDFium's `FPDFText_LoadFont` embeds the whole font file, which is large for CJK fonts.
- Scaling: dragging a corner handle scales the text with the box (Shift keeps proportions), in addition to
  today's resize-and-rewrap.
- Bold, italic and alignment options.

### Redaction (permanent black-out)
A black "redact" mode for the highlighter that permanently removes what's underneath.

- Select text (or drag a rectangle over any area) to mark it for redaction; marks are reviewable before applying.
- Applying **deletes** the underlying content rather than covering it: text characters and vector paths inside
  the area are removed from the page, and image pixels are blacked out. The black box is then drawn into the
  page content.
- Also strip the redacted text from the document's metadata, bookmarks and annotations, and save
  non-incrementally so earlier versions of the file can't be recovered.
- Clear warning that redaction can't be undone after saving.
