using GraveyardKeepelago.Archipelago;
using GraveyardKeepelago.Logic;
using KaitoKid.Utilities.Interfaces;
using Moq;

namespace GraveyardKeepelago.Tests;

public sealed class SlotContractTests
{
    private static Dictionary<string, object> Valid() => new()
    {
        [SlotData.DATA_VERSION_KEY] = ClientContractLoader.LoadDefault().DataVersion,
        ["client_version"] = "0.0.1",
        ["goal"] = 0,
        [SlotData.DLC_STRANGER_SINS_KEY] = 0,
        [SlotData.DLC_GAME_OF_CRONE_KEY] = 0,
        [SlotData.DLC_BETTER_SAVE_SOUL_KEY] = 0,
    };
    private static SlotData Read(Dictionary<string, object>? fields) => new("Keeper", fields!, Mock.Of<ILogger>());

    [Fact]
    public void MatchingLongVersionAllowsLoginAndReconnect()
    {
        var fields = Valid();
        fields[SlotData.DATA_VERSION_KEY] = (long)(int)fields[SlotData.DATA_VERSION_KEY];
        var slot = Read(fields);
        Assert.Null(slot.GetSlotDataRejection());
        Assert.Null(slot.GetDataVersionRejection());
        Assert.Null(GKArchipelagoClient.GetConnectionRejection(slot));
        Assert.Null(GKArchipelagoClient.GetConnectionRejection(slot, Read(Valid())));
    }

    [Fact]
    public void LargestInt32IsNotTruncatedOrCoercedToTheEmbeddedVersion()
    {
        var fields = Valid();
        fields[SlotData.DATA_VERSION_KEY] = (long)int.MaxValue;
        Assert.Contains($"data version {int.MaxValue}", Read(fields).GetSlotDataRejection().Message);
    }

    public static IEnumerable<object[]> DLCCombinations()
    {
        for (var mask = 0; mask < 8; mask++)
            yield return new object[] { (mask & 1) != 0, (mask & 2) != 0, (mask & 4) != 0 };
    }

    [Theory]
    [MemberData(nameof(DLCCombinations))]
    public void EveryDLCCombinationPreservesTheExactContentSelection(bool sins, bool crone, bool souls)
    {
        var fields = Valid();
        fields[SlotData.DLC_STRANGER_SINS_KEY] = sins ? 1 : 0;
        fields[SlotData.DLC_GAME_OF_CRONE_KEY] = crone ? 1L : 0L;
        fields[SlotData.DLC_BETTER_SAVE_SOUL_KEY] = souls;
        var slot = Read(fields);
        Assert.Null(slot.GetSlotDataRejection());
        Assert.True(slot.DLCs.IsContentEnabled("BASE_GAME"));
        Assert.Equal(sins, slot.DLCs.IsContentEnabled("STRANGER_SINS"));
        Assert.Equal(crone, slot.DLCs.IsContentEnabled("GAME_OF_CRONE"));
        Assert.Equal(souls, slot.DLCs.IsContentEnabled("BETTER_SAVE_SOUL"));
        Assert.Null(GKArchipelagoClient.GetConnectionRejection(slot));
    }

    public static IEnumerable<object?[]> InvalidDLCValues()
    {
        foreach (var key in new[] { SlotData.DLC_STRANGER_SINS_KEY, SlotData.DLC_GAME_OF_CRONE_KEY, SlotData.DLC_BETTER_SAVE_SOUL_KEY })
            foreach (var value in new object?[] { null, -1, 2, long.MinValue, long.MaxValue, "true", "1", 1.0, 0.0, new object() })
                yield return new[] { key, value };
    }

    [Theory]
    [MemberData(nameof(InvalidDLCValues))]
    public void InvalidDLCNeverFallsBackToEnabledOnLoginOrReconnect(string key, object? value)
    {
        var fields = Valid();
        fields[key] = value!;
        var slot = Read(fields);
        Assert.Contains(key, slot.GetSlotDataRejection().Message);
        Assert.Contains(key, GKArchipelagoClient.GetConnectionRejection(slot).Message);
        Assert.Contains(key, GKArchipelagoClient.GetConnectionRejection(slot, Read(Valid())).Message);
        var dlc = key switch
        {
            SlotData.DLC_STRANGER_SINS_KEY => "STRANGER_SINS",
            SlotData.DLC_GAME_OF_CRONE_KEY => "GAME_OF_CRONE",
            _ => "BETTER_SAVE_SOUL",
        };
        Assert.False(slot.DLCs.IsContentEnabled(dlc));
    }

    [Theory]
    [InlineData("stranger_sins")]
    [InlineData("game_of_crone")]
    [InlineData("better_save_soul")]
    [InlineData("client_version")]
    [InlineData(SlotData.DATA_VERSION_KEY)]
    [InlineData("goal")]
    public void MissingRequiredFieldsRejectBothConnectionPaths(string key)
    {
        var fields = Valid();
        fields.Remove(key);
        var slot = Read(fields);
        Assert.Contains(key, slot.GetSlotDataRejection().Message);
        Assert.Contains(key, GKArchipelagoClient.GetConnectionRejection(slot).Message);
        Assert.Contains(key, GKArchipelagoClient.GetConnectionRejection(slot, Read(Valid())).Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(long.MinValue)]
    [InlineData(long.MaxValue)]
    [InlineData(4294967305L)]
    [InlineData("9")]
    [InlineData(9.0)]
    [InlineData(true)]
    public void DataVersionMustBeAPositiveInt32WithoutCoercion(object? value)
    {
        var fields = Valid();
        fields[SlotData.DATA_VERSION_KEY] = value!;
        var slot = Read(fields);
        Assert.Contains(SlotData.DATA_VERSION_KEY, slot.GetSlotDataRejection().Message);
        Assert.NotNull(GKArchipelagoClient.GetConnectionRejection(slot, Read(Valid())));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void DifferentDataVersionsNameBothTheSlotAndEmbeddedVersion(int offset)
    {
        var fields = Valid();
        var expected = (int)fields[SlotData.DATA_VERSION_KEY];
        fields[SlotData.DATA_VERSION_KEY] = (long)expected + offset;
        var slot = Read(fields);
        var rejection = slot.GetSlotDataRejection();
        Assert.Contains($"data version {expected + offset}", rejection.Message);
        Assert.Contains($"embedded data version {expected}", rejection.Message);
        Assert.NotNull(slot.GetDataVersionRejection());
        Assert.NotNull(GKArchipelagoClient.GetConnectionRejection(slot));
        Assert.NotNull(GKArchipelagoClient.GetConnectionRejection(slot, Read(Valid())));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    [InlineData(true)]
    [InlineData("")]
    [InlineData("   ")]
    public void APWorldPackageVersionRequiresItsOwnNonemptyTextField(object? value)
    {
        var fields = Valid();
        fields["client_version"] = value!;
        Assert.Contains("client_version", Read(fields).GetSlotDataRejection().Message);
    }

    [Fact]
    public void APWorldPackageVersionIsDiagnosticAndCannotOverrideDataCompatibility()
    {
        var fields = Valid();
        var previous = Read(fields);
        fields["client_version"] = "99.12.3-preview+build";
        var slot = Read(fields);
        Assert.Equal("99.12.3-preview+build", slot.MultiworldVersion);
        Assert.Null(slot.GetSlotDataRejection());
        Assert.Null(GKArchipelagoClient.GetConnectionRejection(slot, previous));
        fields[SlotData.DATA_VERSION_KEY] = (int)fields[SlotData.DATA_VERSION_KEY] + 1;
        Assert.Contains("does not match", Read(fields).GetSlotDataRejection().Message);
    }

    [Fact]
    public void NullSlotDataOrAnEmptyDictionaryCannotBypassTheContract()
    {
        Assert.NotNull(GKArchipelagoClient.GetConnectionRejection(null!));
        Assert.NotNull(Read(null).GetSlotDataRejection());
        Assert.NotNull(Read(new()).GetSlotDataRejection());
    }

    [Fact]
    public void ParsedSettingsAreASnapshotOfTheReceivedDictionary()
    {
        var fields = Valid();
        var slot = Read(fields);
        fields.Clear();
        Assert.True(slot.HasDataVersion);
        Assert.Null(slot.GetSlotDataRejection());
        Assert.False(slot.DLCs.IsContentEnabled("STRANGER_SINS"));
        Assert.Null(slot.GetConnectionRejection());
    }

    [Theory]
    [InlineData("stranger_sins", 1)]
    [InlineData("game_of_crone", 1)]
    [InlineData("better_save_soul", 1)]
    [InlineData("goal", 1)]
    [InlineData("graveyard_goal_rating", 501)]
    public void ReconnectRejectsChangedRuntimeSettingsEvenWithTheSameDataVersion(string key, int value)
    {
        var fields = Valid();
        fields["graveyard_goal_rating"] = 500;
        if (key == "graveyard_goal_rating") fields["goal"] = 1;
        var previous = Read(fields);
        fields[key] = value;
        var current = Read(fields);
        Assert.Null(current.GetSlotDataRejection());
        Assert.Contains("changed its goal, DLC settings or data version", current.GetConnectionRejection(previous).Message);
    }

    [Fact]
    public void EquivalentToggleEncodingsAndUnusedPortalRatingDoNotChangeRuntimeSettings()
    {
        var fields = Valid();
        var previous = Read(fields);
        fields[SlotData.DLC_STRANGER_SINS_KEY] = false;
        fields[SlotData.DLC_GAME_OF_CRONE_KEY] = 0L;
        fields["graveyard_goal_rating"] = "unused for Portal";
        Assert.Null(Read(fields).GetConnectionRejection(previous));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1)]
    [InlineData(2485)]
    [InlineData("500")]
    public void GraveyardGoalValidationIsPartOfTheConnectionContract(object? value)
    {
        var fields = Valid();
        fields["goal"] = 1;
        fields["graveyard_goal_rating"] = value!;
        Assert.Contains("graveyard_goal_rating", Read(fields).GetConnectionRejection().Message);
    }

    public static IEnumerable<object[]> ValidGoalAndDLCCases()
    {
        foreach (var dlcs in DLCCombinations())
            foreach (var (goal, rating) in new[] { (0, 0), (1, 0), (1, 500), (1, 2484) })
                yield return new[] { dlcs[0], dlcs[1], dlcs[2], goal, rating };
    }

    [Theory]
    [MemberData(nameof(ValidGoalAndDLCCases))]
    public void ValidGoalsAndDLCSettingsAllowInitialLoginAndUnchangedReconnect(
        bool sins, bool crone, bool souls, int goal, int rating)
    {
        var fields = Valid();
        fields[SlotData.DLC_STRANGER_SINS_KEY] = sins;
        fields[SlotData.DLC_GAME_OF_CRONE_KEY] = crone ? 1L : 0L;
        fields[SlotData.DLC_BETTER_SAVE_SOUL_KEY] = souls ? 1 : 0;
        fields["goal"] = goal;
        fields["graveyard_goal_rating"] = rating;
        var slot = Read(fields);
        Assert.Null(GKArchipelagoClient.GetConnectionRejection(slot));
        Assert.Null(GKArchipelagoClient.GetConnectionRejection(Read(new(fields)), slot));
        Assert.Equal(ClientContractLoader.LoadDefault().DataVersion, slot.DataVersion);
    }
}
