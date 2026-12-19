using System;
using System.Collections.Generic;
using GraveyardKeepelago.GameModifications.UI;
using HarmonyLib;
using UnityEngine;

namespace GraveyardKeepelago.Journal;

internal sealed class JournalWindow(JournalHistory history, Action<string> warning, Func<JournalComposer> composer,
    JournalPreferences preferences) : IDisposable
{
    private const float MountRetryDelay = 30;
    private JournalPlayerTab _tab;
    private GameGUI _menu, _failedMenu;
    private float _retryAfter;
    private string _key;
    internal void Update()
    {
        var menu = GUIElements.me?.game_gui;
        if (_tab != null && (history.Key != _key || _menu != menu)) Close();
        if (history.Key == null || menu == null || GUIElements.gui_is_initializing || _tab != null ||
            !JournalGUI.CanUseGameCallbacks || LoadingGUI.is_shown) return;
        if (_failedMenu == menu && Time.unscaledTime < _retryAfter) return;
        if (Traverse.Create(menu).Field("_tabs").GetValue<Dictionary<GameGUI.TabType, GameTabItemGUI>>() == null) return;
        try { _tab = new JournalPlayerTab(history, composer, preferences); _menu = menu; _key = history.Key; }
        catch (Exception ex)
        {
            _failedMenu = menu;
            _retryAfter = Time.unscaledTime + MountRetryDelay;
            warning($"Could not mount the AP journal tab. Retrying in {MountRetryDelay} seconds. {ex}");
        }
    }
    internal void Close() { _tab?.Dispose(); _tab = null; _menu = null; _failedMenu = null; }
    public void Dispose() => Close();
}
