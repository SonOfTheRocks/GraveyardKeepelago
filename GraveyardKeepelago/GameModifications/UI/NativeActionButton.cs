using System;
using UnityEngine;

namespace GraveyardKeepelago.GameModifications.UI;

internal sealed class NativeActionButton
{
    private readonly GameObject _root;
    private readonly UIBasicSprite _frame;
    private readonly UILabel _label;
    private readonly UIButton _button;
    private readonly BoxCollider2D _collider;
    internal GameObject GameObject => _frame.gameObject;
    internal NativeActionButton(NativeUiPrototypeCatalog prototypes, DialogGUI dialog, Transform parent, string text, Action clicked, int depth)
    {
        var source = dialog.GetComponentInChildren<DialogButtonGUI>(true).GetComponentInChildren<UIButton>(true);
        var background = source.tweenTarget.GetComponent<UIBasicSprite>();
        if (background == null) throw new InvalidOperationException("Native button background is missing.");
        _root = new GameObject("Native form action");
        _root.layer = parent.gameObject.layer; _root.transform.SetParent(parent, false);
        _root.SetActive(false);
        var go = NativeUiPrototypeCatalog.Clone(background.gameObject, _root.transform, text);
        go.transform.localScale = Vector3.one;
        foreach (var label in go.GetComponentsInChildren<UILabel>(true)) label.enabled = false;
        foreach (var collider in go.GetComponentsInChildren<Collider2D>(true)) UnityEngine.Object.DestroyImmediate(collider);
        var autoSize = go.GetComponent<PolygonColliderAutoSize>();
        if (autoSize != null) autoSize.enabled = false;
        _frame = go.GetComponent<UIBasicSprite>(); _frame.depth = depth;
        _collider = go.AddComponent<BoxCollider2D>();
        _button = go.AddComponent<UIButton>(); _button.tweenTarget = go;
        _button.defaultColor = source.defaultColor; _button.hover = source.hover;
        _button.pressed = source.pressed; _button.disabledColor = source.disabledColor; _button.duration = source.duration;
        _button.normalSprite = source.normalSprite; _button.hoverSprite = source.hoverSprite;
        _button.pressedSprite = source.pressedSprite; _button.disabledSprite = source.disabledSprite;
        _button.normalSprite2D = source.normalSprite2D; _button.hoverSprite2D = source.hoverSprite2D;
        _button.pressedSprite2D = source.pressedSprite2D; _button.disabledSprite2D = source.disabledSprite2D;
        _button.onClick.Add(new EventDelegate((EventDelegate.Callback)(() => clicked())));
        _label = prototypes.CloneLabel(_root.transform, text, depth + 1);
        _label.pivot = UIWidget.Pivot.Center; _label.alignment = NGUIText.Alignment.Center;
        _root.SetActive(true);
    }
    internal void SetEnabled(bool enabled)
    {
        _button.isEnabled = enabled; _collider.enabled = enabled;
        var navigation = GameObject.GetComponent<GamepadNavigationItem>();
        if (navigation != null) navigation.active = enabled;
    }
    internal void SetFocused(bool focused) => _button.SetState(focused ? UIButtonColor.State.Hover : UIButtonColor.State.Normal, false);
    internal void SetAction(Action clicked)
    {
        _button.onClick.Clear();
        _button.onClick.Add(new EventDelegate((EventDelegate.Callback)(() => clicked())));
    }
    internal void SetText(string text) => _label.text = text;
    internal void Place(float x, float y, float width, float height)
    {
        _root.transform.localPosition = new Vector3(x, y, 0);
        var center = new Vector2(width / 2, -height / 2);
        NativeSpriteFrame.Fit(_frame, width, height, center);
        _label.width = Mathf.RoundToInt(width); _label.height = Mathf.RoundToInt(height);
        _label.transform.localPosition = center;
        var drawn = _frame.drawingDimensions;
        _collider.size = new Vector2(drawn.z - drawn.x, drawn.w - drawn.y);
        _collider.offset = new Vector2((drawn.x + drawn.z) / 2, (drawn.y + drawn.w) / 2);
    }
}
