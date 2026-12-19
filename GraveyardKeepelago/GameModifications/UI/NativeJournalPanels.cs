using System;
using System.Linq;
using UnityEngine;

namespace GraveyardKeepelago.GameModifications.UI;

internal sealed class NativeJournalPanels
{
    private readonly Transform _parent;
    private readonly UIWidget _background;
    private readonly UIWidget _dividerSource;
    private readonly UIWidget _header, _middle;
    private readonly (UIWidget Source, UIWidget Clone)[] _headerCorners, _middleCorners;

    internal NativeJournalPanels(Transform parent, int depth)
    {
        _parent = parent;
        var inventory = GUIElements.me.inventory.transform;
        var technology = GUIElements.me.tech_tree.transform;
        _background = Copy(Source(inventory, "dark back"), parent, "Journal native background", 0);
        _background.rawPivot = UIWidget.Pivot.Center;
        _background.transform.localScale = Vector3.one;
        _background.transform.localPosition = Vector3.zero;
        if (_background is UI2DSprite sprite)
        {
            const string stoneName = "char_wndw_techtree_bg_1";
            var stone = technology.GetComponentsInChildren<UI2DSprite>(true)
                .Select(widget => widget.sprite2D).FirstOrDefault(asset => asset != null && asset.name == stoneName)
                ?? EasySpritesCollection.GetSprite(stoneName, not_found_is_valid: true);
            if (stone != null)
            {
                sprite.sprite2D = stone;
                sprite.type = UIBasicSprite.Type.Simple;
                sprite.fixedAspect = false;
                sprite.color = new Color(0.48f, 0.48f, 0.52f, 1);
            }
        }

        var trim = new GameObject("Journal unclipped trim") { layer = parent.gameObject.layer };
        trim.transform.SetParent(parent, false);
        trim.AddComponent<UIPanel>().depth = depth + 2;
        _dividerSource = Source(inventory, "top --------");
        _header = Copy(_dividerSource, trim.transform, "Journal top divider", 1);
        _middle = Copy(_dividerSource, trim.transform, "Journal footer divider", 1);
        const string middlePath = "back/inner frame (above scroll)/";
        var cornerNames = new[] { "triangle separator", "triangle separator (1)" };
        _headerCorners = cornerNames.Select(name => MakeCorner(inventory, name, trim.transform, false)).ToArray();
        _middleCorners = cornerNames.Select(name => MakeCorner(technology, middlePath + name, trim.transform, true)).ToArray();
    }

    internal void Place(float width, float height, float footerY)
    {
        _background.width = Mathf.RoundToInt(width);
        _background.height = Mathf.RoundToInt(height);
        var headerY = _parent.InverseTransformPoint(_dividerSource.transform.position).y;
        PlaceDivider(_header, width, headerY);
        PlaceDivider(_middle, width, footerY);

        var sourceBottomLeft = _parent.InverseTransformPoint(_dividerSource.worldCorners[0]);
        var sourceTopRight = _parent.InverseTransformPoint(_dividerSource.worldCorners[2]);
        var sourceCenterY = (sourceBottomLeft.y + sourceTopRight.y) / 2;
        foreach (var (source, corner) in _headerCorners)
        {
            var scale = RelativeScale(source.transform);
            scale.x = Mathf.Abs(scale.x) * Mathf.Sign(source.transform.localScale.x);
            corner.transform.localScale = scale;
            var position = _parent.InverseTransformPoint(source.transform.position);
            var side = Mathf.Sign(source.transform.localPosition.x);
            var sourceEdge = side < 0 ? Mathf.Min(sourceBottomLeft.x, sourceTopRight.x) :
                Mathf.Max(sourceBottomLeft.x, sourceTopRight.x);
            corner.transform.localPosition = new Vector3(
                side * width / 2 + position.x - sourceEdge, headerY + position.y - sourceCenterY, 0);
        }

        // The middle ornaments keep the Technologies panel's pivots, facing and rail positions.
        foreach (var (source, corner) in _middleCorners)
        {
            corner.transform.position = source.transform.position;
            corner.transform.localScale = RelativeScale(source.transform);
            var drawn = corner.drawingDimensions;
            var center = corner.transform.TransformPoint(new Vector3(
                (drawn.x + drawn.z) / 2, (drawn.y + drawn.w) / 2, 0));
            var position = corner.transform.localPosition;
            position.y += footerY - _parent.InverseTransformPoint(center).y;
            corner.transform.localPosition = position;
        }
    }

    private void PlaceDivider(UIWidget divider, float width, float y)
    {
        divider.transform.localScale = RelativeScale(_dividerSource.transform);
        divider.rawPivot = UIWidget.Pivot.Center;
        divider.width = Mathf.RoundToInt(width / Mathf.Abs(divider.transform.localScale.x));
        divider.transform.localPosition = new Vector3(0, y, 0);
    }

    private Vector3 RelativeScale(Transform source)
    {
        var native = source.lossyScale;
        var parent = _parent.lossyScale;
        return new Vector3(native.x / parent.x, native.y / parent.y, native.z / parent.z);
    }

    private static (UIWidget, UIWidget) MakeCorner(Transform sourceRoot, string path, Transform parent, bool preserveTransform)
    {
        var source = Source(sourceRoot, path);
        var clone = Copy(source, parent, "Journal divider ornament", 2, preserveTransform);
        if (!preserveTransform)
            clone.drawRegion = new Vector4(0, 0, 1, 1);
        return (source, clone);
    }

    private static UIWidget Source(Transform root, string path) =>
        root.Find(path)?.GetComponent<UIWidget>() ??
        throw new InvalidOperationException("Native journal panel prototype missing: " + path);

    private static UIWidget Copy(UIWidget source, Transform parent, string name, int depth, bool preserveTransform = false)
    {
        var clone = NativeUiPrototypeCatalog.Clone(source.gameObject, parent, name, preserveTransform).GetComponent<UIWidget>();
        foreach (var collider in clone.GetComponentsInChildren<Collider2D>(true))
            collider.enabled = false;
        clone.depth = depth;
        return clone;
    }
}
