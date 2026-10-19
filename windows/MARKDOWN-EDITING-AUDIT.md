# Editable Markdown behavior audit

Reviewed on 2026-10-18 for the `wpf-net48` branch. This concerns the app's custom inline Markdown editor, not an AvalonEdit defect.

## Confirmed omissions and fixes

| Area | Finding | Change |
| --- | --- | --- |
| Caret scrolling | Handled text input skipped the native final scrolling step; wrapped layout could subsequently move the caret out of view. | Request a bounded visibility check after layout for custom edits and native text entry. |
| Tab | The custom key handler replaced a multiline selection with one tab, and single-line spaces did not follow tab stops. | Let native multiline indentation run; use visible-column tab stops for a single-line insertion. |
| Enter | Custom insertion skipped default auto-indentation and always used Windows newlines. | Preserve the document newline style and leading indentation. Enter/Shift+Enter use the shared text-input path. |
| Deletion | Whitespace-only word rules differed from native navigation; key-only handling missed alternative command gestures. | Use native word-boundary rules on visible text and intercept routed delete commands. Treat CRLF as one newline. |
| Overwrite | Native overwrite mode was skipped, so typed text was inserted instead of replacing the next character. | Replace the next visible character for typed input, while keeping paste behavior unchanged. |
| Cut | Only Ctrl+X had formatting-safe replacement; Shift+Delete and routed Cut used raw source deletion. | Handle the shared Cut command, preserve remaining formatting, honor cancelled copying, and delete only after successful clipboard writing. |
| Redo | A custom edit's final selection/caret was not stored; redo could leave the caret in the wrong place. | Store the final state in the same undo group while retaining native pre-edit selection restoration. |
| Numeric selection actions | Conversion read selected source text, including hidden formatting markers. | Read visible text and preserve formatting during replacement. |

## Features disabled after the audit

Column selection and text drag/drop are now disabled at the scratch editor level in both source and formatted modes. Alt-based selection uses ordinary selection, and clipboard column blocks are inserted as ordinary contiguous text. The findings below are retained as requirements if these features are reintroduced.

### Rectangular (column) selections — reproduced, feature now disabled

`MarkdownEditor.ReplaceSelection`, deletion and formatting currently treat the surrounding selection range as contiguous. A rectangular selection contains several disjoint segments.

A diagnostic on two lines of `abCDxy`, selecting the `CD` columns and typing `X`, produced one line `abXxy` instead of replacing each selected segment independently. This can remove intervening, unselected text. Normal source-view rectangular editing remains native.

The proper fix is segment-aware editing against visible offsets, applied from the last segment backwards in one undo group, with a reconstructed rectangular selection/caret. It must also cover paste, cut, deletion and formatting, including zero-width column selections and lines of different lengths. Do not simply pass these edits through native source replacement, since that can modify hidden markers.

### Text drag/drop — source-code risk, feature now disabled

AvalonEdit's drag source constructs source-offset anchors and removes those source segments on a move. These operations do not use the custom Markdown replacement path. Moving a selection across hidden delimiter boundaries can therefore leave unmatched markers. The clipboard-copy cancellation path is not sufficient to fix this.

This needs a visible-range move operation covering internal move/copy, cancelled drag, external text drops and one-step undo. It is separate from regular paste, which already uses formatting-aware replacement.

## Verification and limits

- 768 checks passed, including differential command tests against normal AvalonEdit for punctuation, spaces, Chinese text, emoji and Windows/Unix newlines.
- Verified undo/redo selection restoration, tab indentation, overwrite mode, formatted cut, clipboard cancellation, read-only behavior, and numeric conversion with hidden markers.
- Verified committed multi-character Chinese input. Full live Chinese/Japanese/Korean IME composition, candidate selection and cancellation still require interactive testing; no comprehensive IME compatibility claim is made.
- Backspace in formatted view intentionally treats a combining sequence as a whole visible character; native AvalonEdit can remove only the final code point. This is a behavior difference, not classified as data corruption.
- This audit does not claim full parity with every native editor feature. Re-enabling column selection or text drag/drop requires addressing the findings above first.
