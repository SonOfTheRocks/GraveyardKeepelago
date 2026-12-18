using System;
using System.Collections.Generic;
using System.Linq;
using GraveyardKeepelago.Items;
using GraveyardKeepelago.Logic;
using GraveyardKeepelago.Technologies;
using GraveyardKeepelago.Utilities;
using static GraveyardKeepelago.GameModifications.PlayerUtilities;

namespace GraveyardKeepelago.Progression;

// PR #2's controlled/owned distinction, rebuilt from the current confirmed receipt ledger.
internal sealed class UnlockOwnership
{
    private readonly Dictionary<string, ClientContractGrant> _grants;
    private readonly IReadOnlyList<ItemReceipt> _receipts;
    private readonly Dictionary<UnlockType, HashSet<string>> _controlled = Sets(), _owned = Sets();
    private int _knownCount = -1;
    private readonly DiagnosticLog _diagnostics;

    internal UnlockOwnership(IEnumerable<ClientContractItem> enabledItems, IReadOnlyList<ItemReceipt> receipts, Action<string> logInfo = null)
    {
        _diagnostics = new DiagnosticLog(logInfo);
        _grants = enabledItems.ToDictionary(item => item.Name, item => item.Grant, StringComparer.Ordinal);
        _receipts = receipts;
        foreach (var grant in _grants.Values)
            foreach (var (type, id) in ItemGrantFactory.AllUnlocks(grant))
                if (!string.IsNullOrEmpty(id)) _controlled[type].Add(TechnologyGameChecks.Canonical(id));
    }

    private static Dictionary<UnlockType, HashSet<string>> Sets() => new()
    {
        [UnlockType.Craft] = new(StringComparer.Ordinal), [UnlockType.Work] = new(StringComparer.Ordinal),
        [UnlockType.Perk] = new(StringComparer.Ordinal),
    };
    internal IEnumerable<string> Controlled(UnlockType type) => _controlled[type];
    internal bool CanUnlock(UnlockType type, string id, bool applyingItem)
    {
        if (applyingItem || !Locked(type, id)) return true;
        _diagnostics.State(type + ":" + id, "unlock-blocked", new { type = type.ToString(), id, reason = "AP-item-not-received" });
        return false;
    }
    internal bool Locked(UnlockType type, string id)
    {
        Refresh();
        id = TechnologyGameChecks.Canonical(id);
        return id != null && _controlled[type].Contains(id) && !_owned[type].Contains(id);
    }

    private void Refresh()
    {
        if (_knownCount == _receipts.Count) return;
        foreach (var set in _owned.Values) set.Clear();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var receipt in _receipts)
        {
            counts.TryGetValue(receipt.Name, out var previous);
            if (_grants.TryGetValue(receipt.Name, out var grant))
                foreach (var (type, id) in ItemGrantFactory.Unlocks(grant, previous))
                    if (!string.IsNullOrEmpty(id)) _owned[type].Add(TechnologyGameChecks.Canonical(id));
            counts[receipt.Name] = previous + 1;
        }
        _knownCount = _receipts.Count;
    }

    internal void Reconcile(List<string> crafts, List<string> works)
    {
        Refresh();
        var oldCrafts = crafts.ToArray(); var oldWorks = works.ToArray();
        Reconcile(UnlockType.Craft, crafts); Reconcile(UnlockType.Work, works);
        _diagnostics.Write("ownership-reconciled", new { removedCrafts = oldCrafts.Except(crafts).ToArray(),
            removedWorks = oldWorks.Except(works).ToArray(), restoredCrafts = crafts.Except(oldCrafts).ToArray(),
            restoredWorks = works.Except(oldWorks).ToArray(), receipts = _receipts.Count });
    }
    private void Reconcile(UnlockType type, List<string> native)
    {
        native.RemoveAll(id => Locked(type, id));
        foreach (var id in _owned[type]) if (!native.Contains(id)) native.Add(id);
    }
}
