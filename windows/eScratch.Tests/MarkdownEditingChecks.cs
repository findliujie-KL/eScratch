using System;
using System.Linq;
using System.Windows.Input;
using System.Windows.Documents;
using ICSharpCode.AvalonEdit;
using eScratch;

internal static class MarkdownEditingChecks
{
    public static void Run(Action<bool, string> check)
    {
        var normal = new TextEditor();
        var rendered = new TextEditor();
        var markdown = new MarkdownEditor(rendered); markdown.SetEnabled(true);
        void Reset(string text, int offset, int length = 0)
        {
            foreach (var editor in new[] { normal, rendered })
            {
                editor.Text = text; editor.Select(offset, length); editor.CaretOffset = offset + length;
                editor.Document.UndoStack.ClearAll();
            }
        }
        foreach (var command in new[] { EditingCommands.DeletePreviousWord, EditingCommands.DeleteNextWord, EditingCommands.Backspace, EditingCommands.Delete })
        foreach (var text in new[] { "one, two.three", "one   two", "one\r\ntwo", "one\ntwo", "中文 test", "a😀b", "ae\u0301b" })
        foreach (var offset in Enumerable.Range(0, text.Length + 1).Where(i => i == text.Length || !char.IsLowSurrogate(text[i])))
        {
            // Combining-character Backspace deliberately removes a whole visible
            // character in formatted view; AvalonEdit removes one code point.
            if (text.Contains("\u0301")) continue;
            Reset(text, offset);
            command.Execute(null, normal.TextArea); command.Execute(null, rendered.TextArea);
            check(normal.Text == rendered.Text, $"Formatted {command.Name} matches normal deletion at {offset} in {text.Replace("\r", "<CR>").Replace("\n", "<LF>")}");
        }
        foreach (var newline in new[] { "\n", "\r\n" })
        {
            Reset("  one" + newline + "  two", 5);
            normal.TextArea.PerformTextInput("\n"); rendered.TextArea.PerformTextInput("\n");
            check(rendered.Text == normal.Text, "Formatted Enter preserves newline style and automatic indentation");
        }
        Reset("**one**\r\n**two**", 9);
        EditingCommands.Backspace.Execute(null, rendered.TextArea);
        check(markdown.Model.Visible == "onetwo" && !rendered.Text.Contains("\r") && !rendered.Text.Contains("\n"), "Backspace joins formatted Windows lines without leaving half a newline");
        Reset("one\ntwo", 0, 7);
        EditingCommands.TabForward.Execute(null, normal.TextArea); EditingCommands.TabForward.Execute(null, rendered.TextArea);
        check(rendered.Text == normal.Text && markdown.Model.Visible.Contains("one") && markdown.Model.Visible.Contains("two"), "Multiline Tab indents rather than replacing selected text");
        EditingCommands.TabBackward.Execute(null, normal.TextArea); EditingCommands.TabBackward.Execute(null, rendered.TextArea);
        check(rendered.Text == normal.Text, "Shift+Tab retains normal unindent behavior");
        Reset("**abc**", 3);
        rendered.Options.ConvertTabsToSpaces = true; rendered.Options.IndentationSize = 4;
        EditingCommands.TabForward.Execute(null, rendered.TextArea);
        check(markdown.Model.Visible == "a   bc", "Tab uses visible tab stops rather than inserting a fixed number of spaces");
        Reset("**hello** tail", 3, 2);
        rendered.TextArea.PerformTextInput("XYZ");
        check(markdown.Model.Visible == "hXYZlo tail", "Replacing formatted selection preserves the surrounding text");
        rendered.Undo();
        check(rendered.Text == "**hello** tail" && rendered.SelectionStart == 3 && rendered.SelectionLength == 2, "Undo restores formatted source and original selection");
        rendered.Redo();
        check(markdown.Model.Visible == "hXYZlo tail" && rendered.SelectionLength == 0 && markdown.Model.VisibleOffset(rendered.CaretOffset) == 4, "Redo restores inserted text and final caret");
        Reset("**abc**", 3);
        rendered.TextArea.OverstrikeMode = true; rendered.TextArea.PerformTextInput("X"); rendered.TextArea.OverstrikeMode = false;
        check(rendered.Text == "**aXc**", "Formatted overwrite mode replaces the next visible character");
        rendered.Undo(); check(rendered.Text == "**abc**" && rendered.SelectionLength == 0, "Overwrite undo restores the original caret without a new selection");
        Reset("**hello** tail", 3, 2);
        string copied = "";
        markdown.CutSelection(text => { copied = text; return true; });
        check(copied == "el" && rendered.Text == "**hlo** tail", "Formatted cut copies visible text and keeps remaining markers balanced");
        rendered.Undo();
        check(rendered.Text == "**hello** tail" && rendered.SelectionLength == 2, "Formatted cut is one undoable action");
        check(!markdown.CutSelection(_ => false) && rendered.Text == "**hello** tail", "Cancelled clipboard copy never deletes selected text");
        rendered.IsReadOnly = true;
        rendered.TextArea.PerformTextInput("X"); EditingCommands.Delete.Execute(null, rendered.TextArea);
        check(rendered.Text == "**hello** tail", "Read-only mode blocks formatted typing and deletion");
        rendered.IsReadOnly = false;
        Reset("**你好**", 3); rendered.TextArea.PerformTextInput("世界");
        check(rendered.Text == "**你世界好**", "Committed multi-character Chinese input preserves formatting");
        Reset("**e\u0301😀**", 2); markdown.Delete(false);
        check(markdown.Model.Visible == "😀", "Formatted Delete keeps combining characters together");
    }
}
