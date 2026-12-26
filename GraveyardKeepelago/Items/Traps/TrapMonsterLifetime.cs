using System;
using System.Collections.Generic;

namespace GraveyardKeepelago.Items.Traps;

// Keep wounded survivors registered too: death cleanup and save filtering still apply.
internal sealed class TrapMonsterLifetime<T>
{
    internal const float LifetimeSeconds = 300f;
    private sealed class Entry
    {
        internal T Monster;
        internal float Remaining = LifetimeSeconds;
        internal bool Checked;
    }

    private readonly Dictionary<long, Entry> _monsters = new();
    internal int Count => _monsters.Count;

    internal void Register(long id, T monster) => _monsters.Add(id, new Entry { Monster = monster });

    internal void Update(float scaledDeltaTime, bool paused, Func<T, bool> alive,
        Func<T, bool> fullHealth, Action<T> despawn)
    {
        // Destruction may trigger callbacks, so don't enumerate the live dictionary.
        foreach (var pair in new List<KeyValuePair<long, Entry>>(_monsters))
        {
            var entry = pair.Value;
            if (!alive(entry.Monster)) { _monsters.Remove(pair.Key); continue; }
            if (paused || entry.Checked) continue;
            entry.Remaining -= Math.Max(0f, scaledDeltaTime);
            if (entry.Remaining > 0f) continue;
            entry.Checked = true;
            if (!fullHealth(entry.Monster)) continue;
            despawn(entry.Monster);
            _monsters.Remove(pair.Key);
        }
    }

    internal void RemoveAll(Action<T> despawn)
    {
        var entries = new List<Entry>(_monsters.Values);
        _monsters.Clear();
        foreach (var entry in entries) despawn(entry.Monster);
    }

    internal void ExcludeFromSave<TRecord>(List<TRecord> records, Func<TRecord, long> id)
        => records.RemoveAll(record => _monsters.ContainsKey(id(record)));

    internal void Clear() => _monsters.Clear();
}
