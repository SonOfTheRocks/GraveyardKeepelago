using System;
using GraveyardKeepelago.GameModifications.UI;
using HarmonyLib;

namespace GraveyardKeepelago.Journal;

internal sealed class JournalWindow : IDisposable
{
    private readonly JournalHistory _history;
    private readonly Action<string> _warning;
    private NativePauseMenuEntry _entry;
    private InGameMenuGUI _menu;
    private DialogGUI _dialog;
    private ModalBackgroundLease _background;
    private readonly JournalFilterSnapshot _view = new();
    private long _viewRevision;
    private string _key, _header;
    private bool _open, _encoding;
    private UILabel.Overflow _overflow;
    private readonly Func<JournalComposer> _createComposer;
    private JournalComposer _composer;
    private NativeModalForm _form;
    private NativeTextInput _input;
    private NativeActionButton _send;
    private NativeActionButton _complete, _nextSuggestion;
    private NativeActionButton _filter;
    private NativeActionButton _latest;
    private readonly JournalCompletionState _completion = new();
    internal JournalWindow(JournalHistory history, Action<string> warning, Func<JournalComposer> createComposer)
    { _history = history; _warning = warning; _createComposer = createComposer; }
    internal void Update()
    {
        if (_open && (_dialog == null || !_dialog.is_shown || _dialog.label_3.text != _header)) { Restore(); DiscardDraft(); }
        if (_open && _history.Key != _key) Close();
        if (_open && _composer != null)
        {
            if (_viewRevision != _history.Revision)
            {
                _view.Refresh(_history.Entries); _viewRevision = _history.Revision;
                RefreshHeader();
            }
            _composer.Draft = _input.Value; _composer.Refresh();
            _input.Value = _composer.Draft;
            _input.SetEditable(_composer.CanEdit);
            _send.SetEnabled(_composer.CanSend);
            UpdateCompletion();
            _form.Reposition(); RenderText();
        }
        var menu = GUIElements.me?.ingame_menu;
        if (_history.Key == null) { _entry?.Dispose(); _entry = null; _menu = null; return; }
        if (menu == null || GUIElements.gui_is_initializing || _menu == menu) return;
        if (Traverse.Create(menu).Field("items").GetValue<MenuItemGUI[]>() == null) return;
        _entry?.Dispose(); _entry = null; _menu = menu;
        try { _entry = new NativePauseMenuEntry(menu, Open, "Journal"); }
        catch (Exception) { _warning("AP journal menu entry unavailable."); }
    }
    private void Open()
    {
        if (_history.Key == null) return;
        _key = _history.Key; _view.Open(_history.Entries);
        _viewRevision = _history.Revision;
        _composer = _createComposer();
        Show();
    }
    private void Show()
    {
        var dialog = GUIElements.me?.dialog;
        if (_history.Key != _key || dialog == null || dialog.is_shown) return;
        try
        {
            _dialog = dialog; _encoding = dialog.label_1.supportEncoding; _overflow = dialog.label_1.overflowMethod;
            if (_form == null)
            {
                _form = new NativeModalForm(dialog);
                _input = _form.AddTextInput("Message");
                _input.Input.characterLimit = JournalComposer.Limit;
                _input.Input.selectAllTextOnFocus = false;
                var composer = _composer;
                _input.GameObject.AddComponent<JournalHistoryInput>().Move = direction => Recall(composer, direction);
                _send = _form.AddActionButton("Send", () => Send(composer));
                _nextSuggestion = _form.AddActionButton("Next suggestion", () => Complete(composer, false));
                _complete = _form.AddActionButton("Use suggestion", () => Complete(composer, true));
                _filter = _form.AddActionButton("Filter: All", () => ChangeFilter(composer));
                _latest = _form.AddActionButton("Latest", () => Latest(composer));
            }
            _composer.Refresh();
            _input.Value = _composer.Draft;
            _input.SetEditable(_composer.CanEdit);
            UpdateCompletion();
            _form.Prepare();
            var menu = GUIElements.me.ingame_menu;
            if (menu != null && menu.is_shown_and_top)
                _background = new ModalBackgroundLease(() => menu.gameObject.SetActive(false),
                    () => { if (menu != null && menu.is_shown) menu.gameObject.SetActive(true); });
            _open = true;
            _header = _view.Header;
            dialog.Open(" ", "Next page", Next, "Close", DiscardDraft, Restore,
                text2: "Newest first. Latest returns to new messages. In Message: Up/Down recalls sent text.", text3: _header);
            // Bypass localization and rich-text processing for all network text.
            dialog.label_1.supportEncoding = false;
            dialog.label_1.overflowMethod = UILabel.Overflow.ResizeHeight;
            RenderText();
            dialog.GetComponentInChildren<DialogButtonsGUI>(true).SetEnabled(_view.PageCount > 1, true);
            dialog.table.Reposition(); dialog.UpdateAllAnchors();
            _filter.SetText("Filter: " + _view.Filter);
            _latest.SetEnabled(_view.Page > 0);
            _send.SetEnabled(_composer.CanSend); _form.Show();
        }
        catch (Exception) { Close(); _warning("AP journal window unavailable."); }
    }
    private void Next()
    {
        _view.NextPage();
        Show();
    }
    private void ChangeFilter(JournalComposer expected)
    {
        if (!_open || !ReferenceEquals(_composer, expected) || _history.Key != _key) return;
        _view.NextFilter(); RefreshHeader();
    }
    private void Latest(JournalComposer expected)
    {
        if (!_open || !ReferenceEquals(_composer, expected) || _history.Key != _key) return;
        _view.Latest(); RefreshHeader();
    }
    private void RefreshHeader()
    {
        _header = _view.Header;
        _dialog.label_3.text = _header; _filter.SetText("Filter: " + _view.Filter);
        _latest.SetEnabled(_view.Page > 0);
        _dialog.GetComponentInChildren<DialogButtonsGUI>(true).SetEnabled(_view.PageCount > 1, true);
        RenderText();
        _dialog.table.Reposition(); _dialog.UpdateAllAnchors();
    }
    private void Send(JournalComposer expected)
    {
        if (!_open || !ReferenceEquals(_composer, expected) || _input == null) return;
        _composer.Draft = _input.Value;
        _composer.Send(); _input.Value = _composer.Draft;
        _send.SetEnabled(_composer.CanSend); RenderText();
    }
    private void Recall(JournalComposer expected, int direction)
    {
        if (!_open || !ReferenceEquals(_composer, expected) || _history.Key != _key) return;
        _composer.Draft = _input.Value;
        _composer.Recall(direction); _input.Value = _composer.Draft;
        _input.MoveCaretToEnd(); UpdateCompletion();
        _send.SetEnabled(_composer.CanSend); RenderText();
    }
    private void RenderText()
    {
        var text = new string('\n', _form.ReservedLineCount) + _composer.Status + "\n" + _completion.Display + "\n\n" + _view.PositionNotice + _view.Text;
        if (_dialog.label_1.text == text) return;
        _dialog.label_1.text = text;
        _dialog.table.Reposition(); _dialog.UpdateAllAnchors();
    }
    private void UpdateCompletion()
    {
        var selection = _input.ReadSelection();
        if (_composer.CanEdit) _completion.Update(_composer.Completion, _input.Value, selection.Cursor, selection.Start, selection.End);
        else _completion.Clear();
        var enabled = _composer.CanEdit && _completion.Selected != null;
        _complete.SetEnabled(enabled); _nextSuggestion.SetEnabled(enabled);
    }
    private void Complete(JournalComposer expected, bool apply)
    {
        if (!_open || !ReferenceEquals(_composer, expected) || _input == null) return;
        var offered = _completion.Selected;
        _composer.Draft = _input.Value; _composer.Refresh();
        if (!_composer.CanEdit) { _input.Value = _composer.Draft; UpdateCompletion(); return; }
        UpdateCompletion();
        if (apply && ReferenceEquals(offered, _completion.Selected) && _composer.ApplyCompletion(_completion))
        {
            _input.Value = _composer.Draft;
            _input.MoveCaretToEnd();
        }
        else if (!apply) _completion.Next();
        _input.Value = _composer.Draft;
        UpdateCompletion(); _send.SetEnabled(_composer.CanSend); RenderText();
    }
    private void Restore()
    {
        if (_open && _composer != null)
        {
            _composer.Draft = _input.Value;
            _form?.Hide();
            // Native dialog buttons call on_hide before their action callback.
            // Next preserves this draft; Close discards it after on_hide has run.
        }
        if (_open && _dialog != null)
        { _dialog.label_1.supportEncoding = _encoding; _dialog.label_1.overflowMethod = _overflow; }
        _open = false; _background?.Dispose(); _background = null;
    }
    internal void Close()
    {
        if (_open && _dialog != null && _dialog.is_shown && _dialog.label_3.text == _header) _dialog.Hide();
        Restore(); DiscardDraft();
    }
    private void DiscardDraft()
    {
        _composer?.Close(); _composer = null;
        _form?.Dispose(); _form = null; _input = null; _send = null;
        _complete = _nextSuggestion = null; _completion.Clear();
        _filter = _latest = null; _view.Clear();
    }
    public void Dispose() { Close(); _entry?.Dispose(); _entry = null; }
}
