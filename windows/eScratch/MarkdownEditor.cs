using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace eScratch;

public sealed class MarkdownEditor
{
    private readonly TextEditor editor;
    private object? version;
    private InlineMarkdown? parsed;
    private InlineStyle? pendingStyle;
    private object? pendingVersion;
    private bool applying;
    public bool Enabled { get; private set; }
    public InlineMarkdown Model
    {
        get
        {
            if (!ReferenceEquals(version, editor.Document.Version))
            { parsed = new InlineMarkdown(editor.Text); version = editor.Document.Version; }
            return parsed!;
        }
    }
    public MarkdownEditor(TextEditor editor)
    {
        this.editor = editor;
        editor.TextArea.TextEntered += (_, _) => CaretScrolling.Request(editor);
        editor.TextArea.Caret.PositionChanged += (_, _) => { if (!applying) pendingStyle = null; };
        editor.TextArea.TextView.ElementGenerators.Add(new MarkerGenerator(this));
        editor.TextArea.TextView.LineTransformers.Add(new StyleTransformer(this));
        editor.TextArea.TextEntering += (_, e) =>
        {
            if (!Enabled || editor.IsReadOnly || e.Handled) return;
            if (e.Text == "\r" || e.Text == "\n" || e.Text == "\r\n") InsertNewLine();
            else
            {
                ReplaceSelection(e.Text, editor.TextArea.OverstrikeMode);
            }
            e.Handled = true;
        };
        CommandManager.AddPreviewExecutedHandler(editor.TextArea, (_, e) =>
        {
            if (!Enabled || editor.IsReadOnly || e.Handled) return;
            if (e.Command == EditingCommands.Backspace || e.Command == EditingCommands.Delete ||
                e.Command == EditingCommands.DeletePreviousWord || e.Command == EditingCommands.DeleteNextWord)
            {
                Delete(e.Command == EditingCommands.Backspace || e.Command == EditingCommands.DeletePreviousWord,
                    e.Command == EditingCommands.DeletePreviousWord || e.Command == EditingCommands.DeleteNextWord);
                e.Handled = true;
            }
            else if (e.Command == ApplicationCommands.Delete && editor.SelectionLength > 0)
            { ReplaceSelection(""); e.Handled = true; }
            else if (e.Command == EditingCommands.TabForward && !editor.TextArea.Selection.IsMultiline)
            {
                var position = Model.VisibleOffset(editor.SelectionStart);
                var lineStart = position == 0 ? 0 : Model.Visible.LastIndexOf('\n', position - 1) + 1;
                ReplaceSelection(editor.Options.GetIndentationString(position - lineStart + 1)); e.Handled = true;
            }
            // Multiline Tab and Shift+Tab safely operate on leading indentation
            // through AvalonEdit, preserving selection and one-step undo.
        });
    }
    public void SetEnabled(bool value)
    {
        Enabled = value;
        pendingStyle = null;
        editor.TextArea.TextView.Redraw();
    }
    public string SelectedVisibleText()
    {
        var start = Model.VisibleOffset(editor.SelectionStart);
        var end = Model.VisibleOffset(editor.SelectionStart + editor.SelectionLength);
        return Model.Visible.Substring(start, end - start);
    }
    public bool Toggle(InlineStyle style)
    {
        if (editor.IsReadOnly) return false;
        var model = Model;
        if (editor.SelectionLength == 0)
        {
            var caret = model.VisibleOffset(editor.CaretOffset);
            if (caret == 0 || (model.Styles[caret - 1] & style) == 0) return false;
            var left = caret; var right = caret;
            while (left > 0 && (model.Styles[left - 1] & style) != 0) left--;
            while (right < model.Styles.Length && (model.Styles[right] & style) != 0) right++;
            Apply(model.Toggle(left, right - left, style), caret, 0);
            return true;
        }
        var start = model.VisibleOffset(editor.SelectionStart);
        var end = model.VisibleOffset(editor.SelectionStart + editor.SelectionLength);
        if (end == start) return false;
        Apply(model.Toggle(start, end - start, style), start, end - start);
        return true;
    }
    public void ReplaceSelection(string text)
        => ReplaceSelection(text, false);
    private void ReplaceSelection(string text, bool overwrite)
    {
        var model = Model;
        var start = model.VisibleOffset(editor.SelectionStart);
        var end = model.VisibleOffset(editor.SelectionStart + editor.SelectionLength);
        var inherit = end == start && ReferenceEquals(pendingVersion, editor.Document.Version) && pendingStyle.HasValue
            ? pendingStyle.Value : model.InsertionStyle(start, end - start);
        if (overwrite && end == start && start < model.Visible.Length && model.Visible[start] != '\r' && model.Visible[start] != '\n')
            end = NextCharacter(model.Visible, start, false);
        Apply(model.Replace(start, end - start, text, inherit), start + new InlineMarkdown(text).Visible.Length, 0);
        // Trailing whitespace cannot be wrapped by Markdown emphasis. Remember
        // the typing style until a subsequent character gives it visible content.
        if (text.Length > 0 && char.IsWhiteSpace(text[text.Length - 1]) && text[text.Length - 1] != '\n' && text[text.Length - 1] != '\r')
        { pendingStyle = inherit; pendingVersion = editor.Document.Version; }
    }
    public void ReplaceVisible(int start, int length, string text) =>
        Apply(Model.Replace(start, length, text), start + new InlineMarkdown(text).Visible.Length, 0);
    public bool CutSelection(Func<string, bool> copy)
    {
        if (editor.IsReadOnly || editor.SelectionLength == 0) return false;
        if (!copy(SelectedVisibleText())) return false;
        ReplaceSelection(""); return true;
    }
    private void InsertNewLine()
    {
        var start = Model.VisibleOffset(editor.SelectionStart);
        var lineStart = start == 0 ? 0 : Model.Visible.LastIndexOf('\n', start - 1) + 1;
        var indentEnd = lineStart;
        if (editor.TextArea.IndentationStrategy != null)
            while (indentEnd < start && (Model.Visible[indentEnd] == ' ' || Model.Visible[indentEnd] == '\t')) indentEnd++;
        ReplaceSelection(TextUtilities.GetNewLineFromDocument(editor.Document, editor.Document.GetLineByOffset(editor.SelectionStart).LineNumber)
            + Model.Visible.Substring(lineStart, indentEnd - lineStart));
    }
    private static int NextCharacter(string text, int position, bool backwards)
    {
        // Treat a Windows newline as one unit; never leave a lone CR or LF.
        if (backwards && position >= 2 && text[position - 2] == '\r' && text[position - 1] == '\n') return position - 2;
        if (!backwards && position + 1 < text.Length && text[position] == '\r' && text[position + 1] == '\n') return position + 2;
        var boundaries = StringInfo.ParseCombiningCharacters(text);
        return backwards ? boundaries.Where(p => p < position).DefaultIfEmpty(0).Last()
            : boundaries.Where(p => p > position).DefaultIfEmpty(text.Length).First();
    }
    public void Delete(bool backwards, bool word = false)
    {
        var model = Model;
        var start = model.VisibleOffset(editor.SelectionStart);
        var end = model.VisibleOffset(editor.SelectionStart + editor.SelectionLength);
        if (start == end)
        {
            var target = NextCharacter(model.Visible, start, backwards);
            if (word)
            {
                // Use the same word rules as normal editor navigation, restricted
                // to this line so Ctrl+Delete cannot skip across whole paragraphs.
                var lineStart = start == 0 ? 0 : model.Visible.LastIndexOf('\n', start - 1) + 1;
                var lineEnd = model.Visible.IndexOfAny(new[] { '\r', '\n' }, start);
                if (lineEnd < 0) lineEnd = model.Visible.Length;
                if ((backwards && start > lineStart) || (!backwards && start < lineEnd))
                {
                    var next = TextUtilities.GetNextCaretPosition(new StringTextSource(model.Visible.Substring(lineStart, lineEnd - lineStart)),
                        start - lineStart, backwards ? System.Windows.Documents.LogicalDirection.Backward : System.Windows.Documents.LogicalDirection.Forward, CaretPositioningMode.WordStart);
                    target = next < 0 ? (backwards ? lineStart : lineEnd) : lineStart + next;
                }
            }
            if (backwards) start = target; else end = target;
        }
        if (end > start) Apply(model.Replace(start, end - start, ""), start, 0);
    }
    private void Apply(string source, int visibleStart, int visibleLength)
    {
        pendingStyle = null;
        applying = true;
        try
        {
        using (editor.Document.RunUpdate())
        {
        var old = editor.Text;
        var prefix = 0; while (prefix < old.Length && prefix < source.Length && old[prefix] == source[prefix]) prefix++;
        var suffix = 0; while (suffix < old.Length - prefix && suffix < source.Length - prefix && old[old.Length - 1 - suffix] == source[source.Length - 1 - suffix]) suffix++;
        if (prefix != old.Length || prefix != source.Length)
            editor.Document.Replace(prefix, old.Length - prefix - suffix, source.Substring(prefix, source.Length - prefix - suffix));
        var model = Model;
        var start = model.SourceOffset(visibleStart);
        var end = model.SourceOffset(visibleStart + visibleLength);
        editor.Select(start, Math.Max(0, end - start));
        editor.CaretOffset = end;
        if (old != source) editor.Document.UndoStack.PushOptional(new RestoreRedoSelection(editor));
        }
        }
        finally { applying = false; }
        // Custom formatted edits bypass AvalonEdit's normal text-input scrolling.
        CaretScrolling.Request(editor);
    }
    private sealed class RestoreRedoSelection : IUndoableOperation
    {
        private readonly WeakReference editorReference;
        private readonly int start, length, caret;
        public RestoreRedoSelection(TextEditor editor)
        {
            editorReference = new WeakReference(editor);
            start = editor.SelectionStart; length = editor.SelectionLength; caret = editor.CaretOffset;
        }
        public void Undo() { } // AvalonEdit already stores the pre-edit selection.
        public void Redo()
        {
            if (editorReference.Target is TextEditor editor)
            { editor.Select(start, length); editor.CaretOffset = caret; CaretScrolling.Request(editor); }
        }
    }
    private sealed class MarkerGenerator : VisualLineElementGenerator
    {
        private readonly MarkdownEditor owner;
        public MarkerGenerator(MarkdownEditor owner) => this.owner = owner;
        public override int GetFirstInterestedOffset(int startOffset) => !owner.Enabled ? -1 :
            owner.Model.Markers.Where(m => m.Offset >= startOffset).Select(m => m.Offset).DefaultIfEmpty(-1).First();
        public override VisualLineElement? ConstructElement(int offset)
        {
            var marker = owner.Model.Markers.FirstOrDefault(m => m.Offset == offset);
            return marker == null ? null : new HiddenMarker(marker.Length);
        }
    }
    private sealed class HiddenMarker : FormattedTextElement
    {
        public HiddenMarker(int length) : base("\u200b", length) { }
        public override int GetNextCaretPosition(int visualColumn, System.Windows.Documents.LogicalDirection direction, CaretPositioningMode mode) => -1;
    }
    private sealed class StyleTransformer : DocumentColorizingTransformer
    {
        private readonly MarkdownEditor owner;
        public StyleTransformer(MarkdownEditor owner) => this.owner = owner;
        protected override void ColorizeLine(DocumentLine line)
        {
            if (!owner.Enabled) return;
            var model = owner.Model;
            var start = line.Offset;
            while (start < line.EndOffset)
            {
                var pos = model.VisibleOffset(start);
                var style = pos < model.Styles.Length ? model.Styles[pos] : InlineStyle.None;
                var end = start + 1;
                while (end < line.EndOffset)
                {
                    var next = model.VisibleOffset(end);
                    if ((next < model.Styles.Length ? model.Styles[next] : InlineStyle.None) != style) break;
                    end++;
                }
                if (style != InlineStyle.None)
                    ChangeLinePart(start, end, element =>
                    {
                        var face = element.TextRunProperties.Typeface;
                        element.TextRunProperties.SetTypeface(new Typeface(face.FontFamily,
                            (style & InlineStyle.Italic) != 0 ? FontStyles.Italic : face.Style,
                            (style & InlineStyle.Bold) != 0 ? FontWeights.Bold : face.Weight, face.Stretch));
                        if ((style & InlineStyle.Strike) != 0) element.TextRunProperties.SetTextDecorations(TextDecorations.Strikethrough);
                    });
                start = end;
            }
        }
    }
}
