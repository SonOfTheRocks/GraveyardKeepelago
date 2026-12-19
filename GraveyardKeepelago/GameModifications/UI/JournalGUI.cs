using System;
using System.Collections.Generic;
using System.Linq;
using GraveyardKeepelago.Journal;
using HarmonyLib;
using UnityEngine;

namespace GraveyardKeepelago.GameModifications.UI;

internal sealed class JournalGUI : BaseGameGUI
{
    private static readonly (JournalFilter Filter, string Caption)[] Filters =
    {
        (JournalFilter.All, "All"), (JournalFilter.Items, "My Items"),
        (JournalFilter.Chat, "Chat"), (JournalFilter.System, "System"),
    };
    private static readonly Color SelectedFilterColor = new(1f, 0.84f, 0.48f);
    private JournalHistory _history;
    private Func<JournalComposer> _createComposer;
    private JournalComposer _composer;
    private string _key;
    private long _revision;
    private NativeUiPrototypeCatalog _prototypes;
    private JournalScrollLayout _layout;
    private JournalScrollView _scroll;
    private readonly JournalCompletionState _completion = new();
    private readonly List<(UILabel Time, UILabel Body)> _pool = new();
    private readonly Dictionary<JournalEntry, float> _heights = new();
    private Transform _viewport, _staging;
    private UIPanel _clip;
    private NativeJournalPanels _panels;
    private UILabel _measure, _status, _empty;
    private NativeTextInput _input;
    private readonly NativeActionButton[] _filters = new NativeActionButton[Filters.Length];
    private NativeActionButton _send, _otherItems, _latest;
    private JournalCompletionPopup _popup;
    private object _popupToken;
    private int _completionFrame = -1;
    private KeyCode _completionKey;
    private UIScrollBar _bar;
    private bool _sync;
    private float _width, _height;
    private int _editFrame = -1;
    private readonly List<GamepadNavigationItem> _actions = new();
    private readonly List<(NativeActionButton Button, Action Action, GamepadNavigationItem Navigation)> _bindings = new();
    private static JournalGUI _current;
    internal static bool Editing => _current != null && _current.is_shown &&
        (UIInput.selection == _current._input?.Input || _current._editFrame == Time.frameCount);
    internal static bool CanUseGameCallbacks => MainGame.game_started && MainGame.me?.player != null && MainGame.me.player.components.character != null;

    internal void Build(JournalHistory history, Func<JournalComposer> composer, JournalPreferences preferences)
    {
        _scroll = new JournalScrollView(preferences: preferences);
        _history = history; _createComposer = composer;
        _prototypes = new NativeUiPrototypeCatalog(GUIElements.me.dialog);
        gameObject.AddComponent<NativeFormMarker>();
        var controller = gameObject.AddComponent<GamepadNavigationController>();
        controller.auto_select = true;
        controller.vertical_settings = new GamepadNavigationSettings(); controller.horizontal_settings = new GamepadNavigationSettings();
        var panel = gameObject.AddComponent<UIPanel>();
        panel.depth = GUIElements.me.map.GetComponentInChildren<UIScrollView>(true).panel.depth + 1;
        _staging = new GameObject("Journal staging") { layer = gameObject.layer }.transform;
        _staging.SetParent(transform, false); _staging.gameObject.SetActive(false);
        _panels = new NativeJournalPanels(transform, panel.depth);
        _measure = Label(transform, "", 10); _measure.gameObject.SetActive(false);
        var view = new GameObject("Journal history") { layer = gameObject.layer }; view.transform.SetParent(transform, false);
        _viewport = view.transform; _clip = view.AddComponent<UIPanel>(); _clip.depth = panel.depth + 1;
        _clip.clipping = UIDrawCall.Clipping.SoftClip; _clip.clipSoftness = Vector2.zero;
        var area = view.AddComponent<BoxCollider2D>(); area.isTrigger = true;
        UIEventListener.Get(view).onScroll = (_, amount) => Move(-amount * _layout.Line * 8);
        UIEventListener.Get(view).onDrag = (_, delta) => Move(delta.y * UIRoot.GetPixelSizeAdjustment(gameObject));
        _empty = Label(_viewport, "No messages in this view.", 11);
        _status = Label(transform, "", 10);
        _status.overflowMethod = UILabel.Overflow.ClampContent; _status.maxLineCount = 2;
        var help = Label(transform, "Wheel/drag: scroll · PgUp/PgDn · End: latest · Message Up/Down: recall", 10);
        help.overflowMethod = UILabel.Overflow.ClampContent; help.maxLineCount = 1;
        _input = new NativeTextInput(_prototypes, transform, false, 20);
        _input.Input.characterLimit = JournalComposer.Limit; _input.Input.selectAllTextOnFocus = false;
        UIEventListener.Get(_input.GameObject).onKey = (_, key) => { if (key == KeyCode.Escape || key == KeyCode.Tab) _editFrame = Time.frameCount; };
        _input.GameObject.AddComponent<JournalHistoryInput>();
        for (var index = 0; index < Filters.Length; index++)
        {
            var (filter, caption) = Filters[index];
            _filters[index] = Button(caption, () => { if (!Current()) return; _scroll.SelectFilter(filter); Rebuild(); });
        }
        _otherItems = Button("Other items: off", () => { if (!Current()) return; _scroll.ToggleOtherItems(); Rebuild(); });
        _latest = Button("Latest", () => { if (!Current()) return; _scroll.Latest(); DrawRows(); });
        _send = Button("Send", () => { if (!Current()) return; _composer.Draft = _input.Value; _composer.Send(); _input.Value = _composer.Draft; RefreshControls(); });
        var inputNav = _input.GameObject.AddComponent<UIKeyNavigation>(); inputNav.constraint = UIKeyNavigation.Constraint.Explicit;
        var controls = GetComponentsInChildren<UIKeyNavigation>(true);
        for (var index = 0; index < controls.Length; index++) controls[index].onTab = controls[(index + 1) % controls.Length].gameObject;
        BuildScrollbar();
        Align(help, true);
    }

    private UILabel Label(Transform parent, string text, int depth)
    {
        // Runtime row growth still clones into an inactive staging parent.
        var label = _prototypes.CloneLabel(_staging ?? parent, text, depth);
        label.transform.SetParent(parent, false); label.transform.localScale = Vector3.one;
        _prototypes.ApplyInputTypography(label); label.fontSize = _prototypes.RegularText.fontSize;
        label.applyGradient = false; label.color = _prototypes.RegularText.color;
        label.supportEncoding = false; label.maxLineCount = 0; label.overflowMethod = UILabel.Overflow.ResizeHeight;
        return label;
    }
    private NativeActionButton Button(string text, Action action)
    {
        var button = new NativeActionButton(_prototypes, GUIElements.me.dialog, transform, text, () => { }, 20);
        button.GameObject.AddComponent<UIKeyNavigation>().constraint = UIKeyNavigation.Constraint.Explicit;
        var navigation = button.GameObject.AddComponent<GamepadNavigationItem>();
        navigation.SetCallbacks(() => button.SetFocused(true), () => button.SetFocused(false), () => { });
        _actions.Add(navigation);
        _bindings.Add((button, action, navigation));
        return button;
    }
    private UILabel _help;
    private void Align(UILabel help = null, bool force = false)
    {
        if (help != null) _help = help;
        var map = GUIElements.me.map.GetComponentInChildren<UIScrollView>(true).panel;
        var region = map.finalClipRegion; var native = _prototypes.RegularText.transform.lossyScale;
        var parent = transform.parent.lossyScale; var scale = map.transform.lossyScale;
        transform.position = map.transform.TransformPoint(new Vector3(region.x, region.y, 0));
        var width = region.z * Mathf.Abs(scale.x / native.x); var height = region.w * Mathf.Abs(scale.y / native.y);
        var fit = JournalScrollLayout.FitScale(width, height, _measure.fontSize);
        transform.localScale = new Vector3(native.x / parent.x * fit, native.y / parent.y * fit, 1);
        width /= fit; height /= fit;
        if (!force && Mathf.Approximately(width, _width) && Mathf.Approximately(height, _height)) return;
        _width = width; _height = height;
        var timeWidth = _layout?.TimeWidth ?? MeasureTimeWidth();
        _layout = new JournalScrollLayout(width, height, _measure.fontSize, timeWidth);
        _panels.Place(width, height, _layout.FooterDividerY);
        _measure.width = Mathf.FloorToInt(_layout.BodyWidth); _measure.overflowMethod = UILabel.Overflow.ResizeHeight;
        _viewport.localPosition = new Vector3(_layout.History.CenterX, _layout.History.CenterY, 0);
        _clip.baseClipRegion = new Vector4(0, 0, _layout.History.Width, _layout.History.Height);
        _viewport.GetComponent<BoxCollider2D>().size = new Vector2(_layout.History.Width, _layout.History.Height);
        Place(_empty, new JournalRect(-_layout.History.Width / 2, _layout.History.Height / 2, _layout.History.Width, _layout.Line));
        Place(_status, _layout.Status); Place(_help, _layout.Help);
        _input.Place(_layout.Input.X, _layout.Input.Top, _layout.Input.Width, _layout.Input.Height);
        Place(_send, _layout.Send); Place(_latest, _layout.Latest);
        for (var index = 0; index < _filters.Length; index++)
            Place(_filters[index], _layout.Filters[index]);
        Place(_otherItems, _layout.OtherItems);
        PlaceScrollbar(); _heights.Clear();
        RebuildPopup();
        if (_composer != null) Rebuild();
    }
    private float MeasureTimeWidth()
    {
        _measure.UpdateNGUIText();
        try { return JournalScrollLayout.MeasureTimeWidth(NGUIText.GetGlyphWidth, NGUIText.finalSpacingX); }
        finally { NGUIText.bitmapFont = null; NGUIText.dynamicFont = null; }
    }

    private static void Place(UILabel label, JournalRect bounds)
    { label.transform.localPosition = new Vector3(bounds.X, bounds.Top, 0); label.width = Mathf.FloorToInt(bounds.Width); label.height = Mathf.CeilToInt(bounds.Height); }
    private static void Place(NativeActionButton button, JournalRect bounds) => button.Place(bounds.X, bounds.Top, bounds.Width, bounds.Height);
    private void BuildScrollbar()
    {
        var root = new GameObject("Journal scrollbar") { layer = gameObject.layer }; root.transform.SetParent(transform, false);
        UI2DSprite Part(string name, int depth)
        {
            var go = NativeUiPrototypeCatalog.Clone(_prototypes.SelectionBackground.gameObject, root.transform, name);
            foreach (var old in go.GetComponentsInChildren<Collider2D>(true)) old.enabled = false;
            var auto = go.GetComponent<PolygonColliderAutoSize>(); if (auto != null) auto.enabled = false;
            var sprite = go.GetComponent<UI2DSprite>(); sprite.transform.localScale = Vector3.one; sprite.depth = depth;
            var hit = go.GetComponent<BoxCollider2D>() ?? go.AddComponent<BoxCollider2D>(); hit.enabled = hit.isTrigger = true;
            UIEventListener.Get(go).onScroll = (_, amount) => Move(-amount * _layout.Line * 8);
            return sprite;
        }
        var track = Part("Track", 18); track.alpha = 0.4f; var handle = Part("Handle", 19);
        _bar = root.AddComponent<UIScrollBar>(); _bar.backgroundWidget = track; _bar.foregroundWidget = handle;
        _bar.fillDirection = UIProgressBar.FillDirection.TopToBottom;
        _bar.onChange.Add(new EventDelegate((EventDelegate.Callback)(() => { if (_sync || !Current()) return; _scroll.SetNormalized(_bar.value); DrawRows(); })));
    }
    private void PlaceScrollbar()
    {
        var bounds = _layout.Scrollbar; _bar.transform.localPosition = new Vector3(bounds.CenterX, bounds.CenterY, 0);
        foreach (var widget in new[] { _bar.backgroundWidget, _bar.foregroundWidget })
        { NativeSpriteFrame.Fit((UIBasicSprite)widget, bounds.Width, bounds.Height, Vector2.zero); NGUITools.UpdateWidgetCollider(widget.gameObject, true); }
    }
    private bool Current() => is_shown && _composer != null && _key != null && _history.Key == _key;
    public override void Open()
    {
        _key = _history.Key; _composer = _createComposer(); _scroll.Open(); _completion.Clear(); _input.Value = string.Empty;
        var expected = _composer;
        // The reference journal owns onSubmit; other native input forms keep their default.
        _input.Input.onSubmit.Clear();
        _input.Input.onSubmit.Add(new EventDelegate((EventDelegate.Callback)(() => SubmitInput(expected))));
        foreach (var binding in _bindings)
        {
            Action action = () => { if (Current() && ReferenceEquals(_composer, expected)) binding.Action(); };
            binding.Button.SetAction(action);
            binding.Navigation.SetCallbacks(() => binding.Button.SetFocused(true), () => binding.Button.SetFocused(false),
                () => { if (binding.Navigation.active) action(); });
        }
        _input.GameObject.GetComponent<JournalHistoryInput>().Move = direction =>
        {
            if (!Current() || !ReferenceEquals(_composer, expected)) return;
            _composer.Draft = _input.Value; _composer.Recall(direction); _input.Value = _composer.Draft;
            _input.MoveCaretToEnd(); RefreshControls(); _completion.Dismiss(); _popup.Hide();
        };
        RebuildPopup(); _completionFrame = -1;
        base.Open(); _current = this; Align(); Rebuild(); RefreshControls(); gamepad_controller.ReinitItems(true);
    }
    public override void Update()
    {
        if (!is_shown_and_top) return;
        if (!Current()) { Hide(false); return; }
        Align();
        if (_revision != _history.Revision) Rebuild();
        _composer.Draft = _input.Value; _composer.Refresh(); _input.Value = _composer.Draft;
        RefreshControls();
        if (Editing)
        {
            if (_input.Input.isSelected) _editFrame = Time.frameCount;
            if (for_gamepad)
            {
                foreach (var pair in new[] { (GameKey.Up, KeyCode.UpArrow), (GameKey.Down, KeyCode.DownArrow), (GameKey.Select, KeyCode.Return), (GameKey.Back, KeyCode.Escape) })
                {
                    if (!LazyInput.GetKeyDown(pair.Item1)) continue;
                    var handled = HandleCompletionKey(_input.GameObject, pair.Item2);
                    if (!handled && pair.Item1 == GameKey.Back) _input.Input.isSelected = false;
                    if (!handled && pair.Item1 == GameKey.Select) SubmitInput(_composer);
                    if (!handled && (pair.Item1 == GameKey.Up || pair.Item1 == GameKey.Down))
                        _input.GameObject.GetComponent<JournalHistoryInput>().Move(pair.Item1 == GameKey.Up ? -1 : 1);
                    LazyInput.ClearKeyDown(pair.Item1);
                }
            }
            LazyInput.ClearKeyDown(GameKey.Back);
            LazyInput.ClearKeyDown(GameKey.Select);
        }
        else
        {
            base.Update();
            if (!Current()) return;
            var direction = LazyInput.GetDirection();
            if (Mathf.Abs(direction.y) > 0.1f) Move(-direction.y * _layout.Line * 18 * Time.unscaledDeltaTime);
            if (UnityEngine.Input.GetKeyDown(KeyCode.PageUp)) Move(-_layout.History.Height * 0.8f);
            if (UnityEngine.Input.GetKeyDown(KeyCode.PageDown)) Move(_layout.History.Height * 0.8f);
            if (UnityEngine.Input.GetKeyDown(KeyCode.End)) { _scroll.Latest(); DrawRows(); }
        }
        RefreshControls();
    }
    private void RefreshControls()
    {
        _composer.Draft = _input.Value; _composer.Refresh(); _input.Value = _composer.Draft;
        _input.SetEditable(_composer.CanEdit); _send.SetEnabled(_composer.CanSend);
        var selection = _input.ReadSelection();
        if (_composer.CanEdit) _completion.Update(_composer.Completion, _input.Value, selection.Cursor, selection.Start, selection.End); else _completion.Clear();
        if (_completion.CanShow && (_input.Input.isSelected || _popup.ContainsPointer)) _popup.Show(_completion.Suggestions, _completion.Selection);
        else _popup.Hide();
        for (var index = 0; index < _filters.Length; index++)
            _filters[index].SetTextColor(_scroll.Filter == Filters[index].Filter ? SelectedFilterColor : _prototypes.RegularText.color);
        _latest.SetEnabled(!_scroll.AtLatest);
        _otherItems.SetText("Other items: " + (_scroll.IncludeOtherItems ? "on" : "off"));
        _status.text = _scroll.AnchorExpired ? "Earlier entry left history; showing oldest available." : _composer.Status;
        _help.text = for_gamepad ? "Up/Down: scroll · Left/Right: actions · " + GameKeyTip.GetIcon(GameKey.Option1) + " Message · " + GameKeyTip.GetIcon(GameKey.Option2) + " Latest" :
            "Wheel/drag: scroll · PgUp/PgDn · End: latest · Message Up/Down: recall";
        if (_popup.Visible) _help.text = for_gamepad ? "Up/Down: suggestions · Select: insert · Back: dismiss" : "Up/Down: suggestions · Tab/Enter: insert · Esc: dismiss";
    }
    private void RebuildPopup()
    {
        _popup?.Dispose(); var token = _popupToken = new object(); var expected = _composer;
        bool Valid() => Current() && ReferenceEquals(_composer, expected) && ReferenceEquals(_popupToken, token);
        _popup = new JournalCompletionPopup(_prototypes, transform, new JournalPopupLayout(_layout, _layout.Line),
            GetComponent<UIPanel>().depth + 3,
            offered => { if (!Valid()) return; RefreshControls(); if (_completion.Select(offered, _popup.VisibleRows)) RefreshControls(); },
            offered => { if (Valid()) AcceptCompletion(offered); },
            delta => { if (!Valid()) return; RefreshControls(); if (_completion.CanShow) _completion.Move(delta, _popup.VisibleRows); RefreshControls(); });
        _completion.Selection.Select(_completion.Selection.Index, _completion.Suggestions.Length, _popup.VisibleRows);
    }
    private void AcceptCompletion(JournalCompletionSuggestion offered)
    {
        if (!Current()) return;
        _composer.Draft = _input.Value; _composer.Refresh(); _input.Value = _composer.Draft; RefreshControls();
        if (!_popup.Visible || !_completion.Select(offered, _popup.VisibleRows) ||
            _composer.SubmitInput(_completion, true) != JournalSubmitResult.Completed) return;
        _input.Value = _composer.Draft; _input.Input.isSelected = true; _input.MoveCaretToEnd(); RefreshControls();
        if (!_composer.Completion.HasParameterSuggestions(_input.Value)) { _completion.Dismiss(); _popup.Hide(); }
        _editFrame = Time.frameCount;
    }
    private void SubmitInput(JournalComposer expected)
    {
        if (!Current() || !ReferenceEquals(_composer, expected) || _completionFrame == Time.frameCount) return;
        RefreshControls();
        if (_popup.Visible) AcceptCompletion(_completion.Selected);
        else
        {
            _composer.Draft = _input.Value; _composer.SubmitInput(_completion, false);
            _input.Value = _composer.Draft; RefreshControls();
        }
        _completionFrame = _editFrame = Time.frameCount; _completionKey = KeyCode.Return;
        LazyInput.ClearKeyDown(GameKey.Select);
    }
    internal static bool HandleCompletionKey(GameObject owner, KeyCode key, EventModifiers modifiers = EventModifiers.None)
    {
        if (key == KeyCode.KeypadEnter) key = KeyCode.Return;
        var view = _current;
        if (view == null || !view.Current() || owner != view._input.GameObject) return false;
        if (JournalCompletionKeyPolicy.Action(true, true, key, modifiers) == JournalCompletionKey.None) return false;
        if (view._completionFrame == Time.frameCount && view._completionKey == key) return true;
        view.RefreshControls();
        var action = JournalCompletionKeyPolicy.Action(view._input.Input.isSelected, view._popup.Visible, key, modifiers);
        if (action == JournalCompletionKey.None) return false;
        if (action == JournalCompletionKey.Accept) view.AcceptCompletion(view._completion.Selected);
        else if (action == JournalCompletionKey.Dismiss) { view._completion.Dismiss(); view._popup.Hide(); }
        else view._completion.Move(action == JournalCompletionKey.Previous ? -1 : 1, view._popup.VisibleRows);
        view._completionFrame = view._editFrame = Time.frameCount; view._completionKey = key;
        view.RefreshControls(); return true;
    }
    private void Rebuild()
    {
        _revision = _history.Revision;
        var retained = new HashSet<JournalEntry>(_history.Entries);
        foreach (var old in _heights.Keys.Where(entry => !retained.Contains(entry)).ToArray()) _heights.Remove(old);
        _scroll.Refresh(_history.Entries, _layout.History.Height, entry =>
        {
            if (_heights.TryGetValue(entry, out var height)) return height;
            _measure.supportEncoding = true; _measure.text = JournalPresentation.Format(entry); _measure.ProcessText();
            return _heights[entry] = Mathf.Max(_layout.Line, _measure.printedSize.y) + _layout.Gap;
        }, _layout.Line + _layout.Gap);
        DrawRows();
    }
    private void Move(float delta) { if (!Current()) return; _scroll.Move(delta); DrawRows(); }
    private void DrawRows()
    {
        var visible = _scroll.Rows.Where(row => row.Y + row.Height > _scroll.Offset && row.Y < _scroll.Offset + _scroll.Viewport).ToArray();
        while (_pool.Count < visible.Length)
        {
            var time = Label(_viewport, "", 11); time.rawPivot = UIWidget.Pivot.TopRight; time.alignment = NGUIText.Alignment.Right;
            time.overflowMethod = UILabel.Overflow.ClampContent; time.maxLineCount = 1;
            time.color = Color.Lerp(time.color, Color.gray, 0.4f);
            _pool.Add((time, Label(_viewport, "", 11)));
        }
        for (var index = 0; index < _pool.Count; index++)
        {
            var (time, body) = _pool[index]; var shown = index < visible.Length;
            time.gameObject.SetActive(shown); body.gameObject.SetActive(shown); if (!shown) continue;
            var row = visible[index]; var y = _layout.History.Height / 2 - row.Y + _scroll.Offset;
            body.alignment = row.IsDayHeader ? NGUIText.Alignment.Center : NGUIText.Alignment.Left;
            Place(body, new JournalRect(-_layout.History.Width / 2 + (row.IsDayHeader ? 0 : _layout.TimeWidth + _layout.Gap),
                y, row.IsDayHeader ? _layout.History.Width : _layout.BodyWidth, row.Height));
            Place(time, new JournalRect(-_layout.History.Width / 2 + _layout.TimeWidth, y, _layout.TimeWidth, _layout.Line));
            body.supportEncoding = !row.IsDayHeader;
            body.text = row.IsDayHeader ? row.Caption : JournalPresentation.Format(row.Entry);
            time.gameObject.SetActive(!row.IsDayHeader);
            time.text = row.IsDayHeader ? string.Empty : row.TimeCaption;
        }
        _empty.gameObject.SetActive(_scroll.Rows.Length == 0);
        _sync = true;
        try { _bar.gameObject.SetActive(_scroll.Maximum > 0); _bar.barSize = Mathf.Max(_scroll.VisibleFraction, Mathf.Min(1, _layout.Line * 1.5f / _scroll.Viewport)); _bar.Set(_scroll.Normalized, false); _bar.ForceUpdate(); }
        finally { _sync = false; }
    }
    protected override bool OnPressedOption1() { if (Current()) _input.Input.isSelected = _composer.CanEdit; return true; }
    protected override bool OnPressedOption2() { if (Current()) { _scroll.Latest(); DrawRows(); } return true; }
    private bool NavigateAction(int direction)
    {
        var index = _actions.FindIndex(item => item.is_focused);
        for (var count = 0; count < _actions.Count; count++)
        { index = (index + direction + _actions.Count) % _actions.Count; if (_actions[index].active) { gamepad_controller.SetFocusedItem(_actions[index], false); break; } }
        return true;
    }
    protected override bool OnPressedLeft() => NavigateAction(-1);
    protected override bool OnPressedRight() => NavigateAction(1);
    protected override bool OnPressedUp() => true;
    protected override bool OnPressedDown() => true;
    protected override bool OnPressedBack() { GUIElements.me.game_gui.Hide(); return true; }
    protected override void OnRightClick() => GUIElements.me.game_gui.Hide();
    public override void Hide(bool play_hide_sound = true)
    {
        _input.Input.isSelected = false; _composer?.Close(); _composer = null; _key = null; _input.Value = string.Empty;
        _completion.Clear(); _scroll.Clear(); _heights.Clear(); if (_current == this) _current = null;
        _popup?.Hide(); _popupToken = null;
        if (CanUseGameCallbacks) base.Hide(play_hide_sound);
        else
        {
            gameObject.SetActive(false); BaseGUI.opened_windows.Remove(this);
            Traverse.Create(this).Field("_is_shown").SetValue(false);
            if (BaseGUI.active_gui == this) Traverse.Create(typeof(BaseGUI)).Field("_active_gui").SetValue(BaseGUI.opened_windows.LastOrDefault());
            if (gamepad_controller != null) gamepad_controller.Disable();
        }
    }
    private void OnDestroy() { _popupToken = null; if (_current == this) _current = null; }
}
