using System.Runtime.CompilerServices;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;

namespace eScratch;

internal static class CaretScrolling
{
    private sealed class RequestState { public bool Pending; }
    private static readonly ConditionalWeakTable<TextEditor, RequestState> requests = new();
    public static void Request(TextEditor editor)
    {
        var state = requests.GetOrCreateValue(editor);
        if (state.Pending) return;
        state.Pending = true;
        // Wrapping, hidden markers and result spacers must finish layout first.
        editor.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new System.Action(() =>
        {
            state.Pending = false;
            if (editor.Dispatcher.HasShutdownStarted) return;
            // Scrolling can measure previously unseen wrapped rows, changing the
            // estimated line heights. Recheck within a bounded layout pass.
            for (var pass = 0; pass < 3; pass++)
            {
                editor.UpdateLayout();
                editor.TextArea.Caret.BringCaretToView();
                editor.UpdateLayout();
                var caret = editor.TextArea.Caret.CalculateCaretRectangle();
                var view = editor.TextArea.TextView;
                if (caret.Top >= view.VerticalOffset && caret.Bottom <= view.VerticalOffset + view.ActualHeight) break;
            }
        }));
    }
}
