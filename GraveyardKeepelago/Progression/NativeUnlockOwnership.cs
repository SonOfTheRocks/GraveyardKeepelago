using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using static GraveyardKeepelago.GameModifications.PlayerUtilities;

namespace GraveyardKeepelago.Progression;

internal sealed class NativeUnlockOwnership : IDisposable
{
    internal UnlockOwnership Ownership { get; }
    private readonly Dictionary<CraftDefinition, bool> _crafts = new();
    private readonly Dictionary<ObjectDefinition, bool> _works = new();

    internal NativeUnlockOwnership(GameSave save, UnlockOwnership ownership) : this(ownership,
        GameBalance.me.craft_data.Cast<CraftDefinition>().Concat(GameBalance.me.craft_obj_data),
        GameBalance.me.objs_data.Select(work => (work, work.object_groups.FirstOrDefault()?.id)),
        save.unlocked_crafts, save.unlocked_works) { }

    internal NativeUnlockOwnership(UnlockOwnership ownership, IEnumerable<CraftDefinition> craftDefinitions,
        IEnumerable<(ObjectDefinition Definition, string Group)> workDefinitions, List<string> nativeCrafts, List<string> nativeWorks)
    {
        Ownership = ownership;
        var oldCrafts = nativeCrafts?.ToArray(); var oldWorks = nativeWorks?.ToArray();
        try
        {
            var crafts = new HashSet<string>(ownership.Controlled(UnlockType.Craft), StringComparer.Ordinal);
            var works = new HashSet<string>(ownership.Controlled(UnlockType.Work), StringComparer.Ordinal);
            foreach (var craft in craftDefinitions.Distinct())
                if (crafts.Contains(craft.id)) { _crafts.Add(craft, craft.needs_unlock); craft.needs_unlock = true; }
            foreach (var (work, group) in workDefinitions)
                if (works.Contains(group))
                { _works.Add(work, work.need_unlock_work); work.need_unlock_work = true; }
            ownership.Reconcile(nativeCrafts, nativeWorks);
        }
        catch (Exception ex)
        {
            if (oldCrafts != null) { nativeCrafts.Clear(); nativeCrafts.AddRange(oldCrafts); }
            if (oldWorks != null) { nativeWorks.Clear(); nativeWorks.AddRange(oldWorks); }
            Dispose();
            throw new InvalidDataException("AP unlock ownership setup failed: " + ex.Message, ex);
        }
    }

    public void Dispose()
    {
        foreach (var entry in _crafts) entry.Key.needs_unlock = entry.Value;
        foreach (var entry in _works) entry.Key.need_unlock_work = entry.Value;
        _crafts.Clear(); _works.Clear();
    }
}
