using System;
using System.Collections.Generic;
using GraveyardKeepelago.GameModifications.UI;
using UnityEngine;

namespace GraveyardKeepelago.Items.Notifications;

// Reuse the game's bitmap font. No input, modal window or new artwork.
internal sealed class ItemNotificationHud : IDisposable
{
    private readonly GameObject _root;
    private readonly Vector3 _nativeScale;
    private readonly UILabel[] _labels = new UILabel[ItemNotificationQueue.Capacity];
    private readonly ItemNotificationMotion _motion = new();
    private readonly float[] _targets = new float[ItemNotificationQueue.Capacity];
    internal bool IsCurrent => _root != null && _root.transform.parent == GUIElements.me?.transform;

    internal ItemNotificationHud()
    {
        var gui = GUIElements.me;
        var hud = gui.hud;
        _root = new GameObject("AP received items");
        _root.SetActive(false);
        try
        {
            _root.layer = hud.gameObject.layer;
            // Cinematics can fade or deactivate the native HUD and its children.
            _root.transform.SetParent(gui.transform, false);
            _root.AddComponent<UIPanel>().depth = hud.panel.depth + 1;
            var source = hud.day_label;
            var scale = source.transform.lossyScale;
            var parent = gui.transform.lossyScale;
            _nativeScale = new Vector3(scale.x / parent.x, scale.y / parent.y, 1);
            for (var i = 0; i < _labels.Length; i++)
            {
                var go = NativeUiPrototypeCatalog.Clone(source.gameObject, _root.transform, "AP receipt " + i);
                foreach (var collider in go.GetComponentsInChildren<Collider2D>(true)) collider.enabled = false;
                var label = _labels[i] = go.GetComponent<UILabel>();
                label.transform.localScale = Vector3.one;
                label.transform.localRotation = Quaternion.identity;
                label.rawPivot = UIWidget.Pivot.BottomRight;
                label.alignment = NGUIText.Alignment.Right;
                label.overflowMethod = UILabel.Overflow.ResizeHeight;
                label.maxLineCount = 0;
                // Only locally generated scopes; all network text is escaped first.
                label.supportEncoding = true;
                label.color = Color.white;
                label.applyGradient = false;
                label.effectStyle = UILabel.Effect.Outline;
                label.effectColor = new Color(0, 0, 0, 0.9f);
                go.SetActive(false);
            }
        }
        catch { Dispose(); throw; }
    }

    internal void Hide() { if (_root != null) _root.SetActive(false); }

    internal void Draw(IReadOnlyList<ItemNotificationQueue.VisibleReceipt> visible, float elapsed)
    {
        var camera = GUIElements.me.GetComponentInChildren<Camera>();
        _root.transform.localScale = _nativeScale;
        var depth = Vector3.Dot(GUIElements.me.hud.transform.position - camera.transform.position, camera.transform.forward);
        _root.transform.position = camera.ViewportToWorldPoint(new Vector3(0.98f, 0.18f, depth));
        var left = _root.transform.InverseTransformPoint(camera.ViewportToWorldPoint(new Vector3(0.68f, 0.18f, depth)));
        var width = Mathf.Max(80, Mathf.RoundToInt(-left.x));
        _root.SetActive(visible.Count > 0);
        var y = 0f;
        for (var i = 0; i < _labels.Length; i++)
        {
            var label = _labels[i];
            var index = visible.Count - 1 - i;
            label.gameObject.SetActive(index >= 0);
            if (index < 0) continue;
            var receipt = visible[index];
            label.width = width;
            label.text = receipt.Notification.HudText;
            _targets[i] = y;
            label.alpha = receipt.Opacity;
            y += Mathf.Max(label.fontSize * 2, label.printedSize.y) + label.fontSize * 0.65f;
        }
        _motion.Update(visible, _targets, elapsed);
        for (var i = 0; i < visible.Count; i++)
            _labels[i].transform.localPosition = new Vector3(0, _motion.Position(i), 0);
        if (visible.Count == 0) return;
        var bottom = 1f;
        var top = 0f;
        for (var i = 0; i < visible.Count; i++)
        {
            var corners = _labels[i].worldCorners;
            bottom = Mathf.Min(bottom, camera.WorldToViewportPoint(corners[0]).y);
            top = Mathf.Max(top, camera.WorldToViewportPoint(corners[2]).y);
        }
        if (top - bottom > 0.74f) _root.transform.localScale *= 0.74f / (top - bottom);
    }

    public void Dispose()
    {
        if (_root != null) { _root.SetActive(false); UnityEngine.Object.Destroy(_root); }
    }
}
