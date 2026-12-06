using System;
using System.Collections.Generic;
using System.Linq;
using GraveyardKeepelago.Logic;

namespace GraveyardKeepelago.Technologies;

// Shared-data pairs, never guessed suffix replacements in native craft IDs.
internal sealed class RecipeIconFallbacks
{
    private readonly Dictionary<string, string[]> _normalCrafts = new(StringComparer.Ordinal);
    internal RecipeIconFallbacks(ClientContract contract)
    {
        const string suffix = "_ORGAN_WORKBENCH";
        foreach (var entry in contract.Items)
        {
            if (!entry.Key.StartsWith("ITEM_LEARN_", StringComparison.Ordinal) || !entry.Key.EndsWith(suffix, StringComparison.Ordinal) ||
                !contract.Items.TryGetValue(entry.Key.Substring(0, entry.Key.Length - suffix.Length), out var normal) ||
                entry.Value.Grant.Type != "craft_unlock" || normal.Grant.Type != "craft_unlock") continue;
            var candidates = (normal.Grant.CraftIDs ?? new List<string>()).Where(id => !string.IsNullOrEmpty(id) && id[0] != '@').ToArray();
            foreach (var id in entry.Value.Grant.CraftIDs ?? new List<string>())
                if (!string.IsNullOrEmpty(id)) _normalCrafts[id.TrimStart('@')] = candidates;
        }
    }
    internal bool IsOrgan(string id) => id != null && _normalCrafts.ContainsKey(id.TrimStart('@'));
    internal IEnumerable<string> Candidates(string id) => IsOrgan(id)
        ? new[] { id.TrimStart('@') }.Concat(_normalCrafts[id.TrimStart('@')]).Distinct() : new[] { id };
}
