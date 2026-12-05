using GraveyardKeepelago.GameModifications.UI;

namespace GraveyardKeepelago.Tests;

public class ConnectionInputTests
{
    [Theory]
    [InlineData("Inventory")]
    [InlineData("Techs")]
    [InlineData("KnownNPCs")]
    [InlineData("Map")]
    [InlineData("GameGUI")]
    [InlineData("PrevTab")]
    [InlineData("NextTab")]
    [InlineData("PrevSubTab")]
    [InlineData("NextSubTub")]
    public void EditingBlocksGameShortcutsWithoutChangingTheirNormalBehavior(string key)
    {
        Assert.True(TextInputShortcutPolicy.Block(true, key));
        Assert.False(TextInputShortcutPolicy.Block(false, key));
    }

    [Theory]
    [InlineData("Select")]
    [InlineData("Escape")]
    [InlineData("unknown")]
    public void OtherKeysRemainAvailableToNativeControls(string key)
        => Assert.False(TextInputShortcutPolicy.Block(true, key));

    [Fact]
    public void PauseMenuEntryIsBetweenContinueAndOptions()
        => Assert.Equal(1, PauseMenuPlacement.ConnectionIndex(["OnPressedContinue", "OnPressedOptions", "OnPressedQuit"]));

    [Fact]
    public void MissingNativePauseMenuStructureFailsClearly()
        => Assert.Throws<InvalidOperationException>(() => PauseMenuPlacement.ConnectionIndex(["OnPressedOptions"]));
}
