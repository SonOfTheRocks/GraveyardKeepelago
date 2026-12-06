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
    private string[] _pages;
    private int _page;
    private string _key, _header;
    private bool _open, _encoding;
    private UILabel.Overflow _overflow;
    internal JournalWindow(JournalHistory history, Action<string> warning) { _history = history; _warning = warning; }
    internal void Update()
    {
        if (_open && (_dialog == null || !_dialog.is_shown || _dialog.label_3.text != _header)) Restore();
        if (_open && _history.Key != _key) Close();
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
        _key = _history.Key; _pages = JournalPages.Create(_history.Entries); _page = 0;
        Show();
    }
    private void Show()
    {
        var dialog = GUIElements.me?.dialog;
        if (_history.Key != _key || dialog == null || dialog.is_shown) return;
        try
        {
            _dialog = dialog; _encoding = dialog.label_1.supportEncoding; _overflow = dialog.label_1.overflowMethod;
            var menu = GUIElements.me.ingame_menu;
            if (menu != null && menu.is_shown_and_top)
                _background = new ModalBackgroundLease(() => menu.gameObject.SetActive(false),
                    () => { if (menu != null && menu.is_shown) menu.gameObject.SetActive(true); });
            _open = true;
            _header = $"Archipelago journal · {_page + 1}/{_pages.Length}";
            dialog.Open(" ", "Next page", Next, "Close", null, Restore,
                text2: "Newest first. Next page cycles through the history.", text3: _header);
            // Bypass localization and rich-text processing for all network text.
            dialog.label_1.supportEncoding = false;
            dialog.label_1.overflowMethod = UILabel.Overflow.ResizeHeight;
            dialog.label_1.text = _pages[_page];
            dialog.GetComponentInChildren<DialogButtonsGUI>(true).SetEnabled(_pages.Length > 1, true);
            dialog.table.Reposition(); dialog.UpdateAllAnchors();
        }
        catch (Exception) { Close(); _warning("AP journal window unavailable."); }
    }
    private void Next() { _page = (_page + 1) % _pages.Length; Show(); }
    private void Restore()
    {
        if (_open && _dialog != null)
        { _dialog.label_1.supportEncoding = _encoding; _dialog.label_1.overflowMethod = _overflow; }
        _open = false; _background?.Dispose(); _background = null;
    }
    internal void Close() { if (_open && _dialog != null && _dialog.is_shown && _dialog.label_3.text == _header) _dialog.Hide(); Restore(); }
    public void Dispose() { Close(); _entry?.Dispose(); _entry = null; }
}
