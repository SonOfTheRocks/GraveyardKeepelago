using GraveyardKeepelago.Archipelago;
using KaitoKid.Utilities.Interfaces;
using Moq;

namespace GraveyardKeepelago.Tests;

public sealed class DLCContractTests
{
    private static readonly (string Key, string Content, DLCEngine.DLCVersion Native)[] DLCs =
    [
        (SlotData.DLC_STRANGER_SINS_KEY, "STRANGER_SINS", DLCEngine.DLCVersion.Stories),
        (SlotData.DLC_GAME_OF_CRONE_KEY, "GAME_OF_CRONE", DLCEngine.DLCVersion.Refugees),
        (SlotData.DLC_BETTER_SAVE_SOUL_KEY, "BETTER_SAVE_SOUL", DLCEngine.DLCVersion.Souls),
    ];

    public static IEnumerable<object[]> AvailabilityCases()
    {
        for (var enabled = 0; enabled < 8; enabled++)
            for (var installed = 0; installed < 8; installed++)
                yield return new object[] { enabled, installed };
    }

    [Theory]
    [MemberData(nameof(AvailabilityCases))]
    public void OnlyEnabledDLCsMustBeInstalled(int enabled, int installed)
    {
        var active = DLCs.Where((_, i) => (enabled & (1 << i)) != 0).ToArray();
        var available = DLCs.Where((_, i) => (installed & (1 << i)) != 0).Select(dlc => dlc.Native).ToHashSet();
        var manager = new DLCManager(Mock.Of<ILogger>(), active.Select(dlc => dlc.Key).ToList());
        var probed = new List<DLCEngine.DLCVersion>();
        bool IsInstalled(DLCEngine.DLCVersion dlc) { probed.Add(dlc); return available.Contains(dlc); }
        var expectedMissing = active.Where(dlc => !available.Contains(dlc.Native)).Select(dlc => dlc.Key).ToArray();
        Assert.Equal(expectedMissing.Length == 0, manager.IsDLCStateCorrect(IsInstalled, out var missing));
        Assert.Equal(expectedMissing, missing);
        Assert.Equal(active.Select(dlc => dlc.Native), probed);
    }

    [Fact]
    public void RecheckingAvailabilityDetectsChangedInstallationState()
    {
        var manager = new DLCManager(Mock.Of<ILogger>(), [SlotData.DLC_STRANGER_SINS_KEY]);
        Assert.True(manager.IsDLCStateCorrect(_ => true, out var missing));
        Assert.Empty(missing);
        Assert.False(manager.IsDLCStateCorrect(_ => false, out missing));
        Assert.Equal([SlotData.DLC_STRANGER_SINS_KEY], missing);
    }

    [Fact]
    public void MutatingTheConstructorListCannotChangeValidatedContent()
    {
        var active = new List<string> { SlotData.DLC_GAME_OF_CRONE_KEY };
        var manager = new DLCManager(Mock.Of<ILogger>(), active);
        active.Clear();
        Assert.True(manager.IsContentEnabled("GAME_OF_CRONE"));
        Assert.False(manager.IsDLCStateCorrect(_ => false, out var missing));
        Assert.Equal([SlotData.DLC_GAME_OF_CRONE_KEY], missing);
    }

    [Fact]
    public void UnknownDLCIsRejectedInsteadOfLoggingAndPassing()
    {
        var manager = new DLCManager(Mock.Of<ILogger>(), ["unknown"]);
        Assert.False(manager.IsDLCStateCorrect(_ => throw new Exception("Unknown must not reach native API"), out var missing));
        Assert.Equal(["unknown"], missing);
        Assert.Throws<ArgumentException>(() => manager.IsContentEnabled("UNKNOWN"));
    }
}
