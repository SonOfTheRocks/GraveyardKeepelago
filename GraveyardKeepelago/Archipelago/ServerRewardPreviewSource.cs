using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Helpers;
using GraveyardKeepelago.Technologies;

namespace GraveyardKeepelago.Archipelago;

internal static class ServerRewardPreviewSource
{
    // Capture this session's helper; never resolve a newer session after awaiting.
    internal static async Task<IReadOnlyDictionary<long, RewardPlacement>> Read(ILocationCheckHelper helper, long[] ids)
    {
        var placements = await helper.ScoutLocationsAsync(HintCreationPolicy.None, ids).ConfigureAwait(false);
        return placements.ToDictionary(pair => pair.Key, pair => new RewardPlacement
        {
            Item = pair.Value.ItemName,
            Recipient = string.IsNullOrWhiteSpace(pair.Value.Player.Alias) ? pair.Value.Player.Name : pair.Value.Player.Alias,
            Game = pair.Value.ItemGame,
            Flags = pair.Value.Flags,
        });
    }
}
