using BepInEx.Configuration;

namespace GraveyardKeepelago.Journal;

internal sealed class JournalPreferences
{
    private readonly ConfigEntry<bool> _otherItems;
    internal JournalPreferences(ConfigFile config) => _otherItems = config.Bind(
        "Journal", "IncludeOtherPlayersItems", false,
        "Include item transfers between other players in the journal's All and Items filters.");
    internal bool IncludeOtherItems { get => _otherItems.Value; set => _otherItems.Value = value; }
}
