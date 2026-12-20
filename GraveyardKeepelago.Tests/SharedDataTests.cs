using GraveyardKeepelago.Archipelago;
using GraveyardKeepelago.Logic;
using GraveyardKeepelago.Technologies;
using KaitoKid.ArchipelagoUtilities.Net.Client.ConnectionResults;
using KaitoKid.Utilities.Interfaces;
using Moq;

namespace GraveyardKeepelago.Tests;

public class SharedDataTests
{
    [Fact]
    public void EmbeddedContractContainsExpectedGrantsAndTriggerTypes()
    {
        var contract = ClientContractLoader.LoadDefault();
        Assert.Equal(487, contract.Items.Count);
        Assert.Equal(
            new[] { ("Bats Trap", "bats"), ("Green Slime Trap", "green_slimes") },
            contract.Items.Values.Where(item => item.Grant.Type == "trap")
                .OrderBy(item => item.Name, StringComparer.Ordinal).Select(item => (item.Name, item.Grant.TrapID)));
        Assert.Equal(
            new[] { "craft_completion_reward", "craft_unlock_reward", "flow_quest_reward",
                "flow_relation_reward", "technology_reward", "world_item_reward" },
            contract.Locations.Values.SelectMany(location => location.Triggers)
                .Select(trigger => trigger.Type).Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ResearchLocationsAndQuestTechnologyRewardsUseTheirDeclaredSources()
    {
        var contract = ClientContractLoader.LoadDefault();
        var locationNames = contract.Locations.Values.Select(location => location.Name).ToHashSet();
        var technologies = TechnologyCatalog.LoadDefault().Definitions.Values;
        var researchChecks = technologies.SelectMany(technology => technology.Locations).ToArray();
        Assert.All(technologies, technology => Assert.Equal(3, technology.Locations.Length));
        Assert.Equal(552, researchChecks.Length);
        Assert.DoesNotContain(researchChecks, locationNames.Contains);
        var questTechnologies = technologies.Where(technology => technology.QuestReward != null).ToArray();
        Assert.Equal(3, questTechnologies.Length);
        Assert.All(questTechnologies, technology => Assert.Contains(technology.QuestReward, locationNames));
        Assert.Equal(26, technologies.Count(technology => technology.RecipeItem != null));
        Assert.Equal(31, technologies.Count(technology => technology.QuestUnlock));
        Assert.Equal(7, technologies.Count(technology => technology.QuestUnlock && technology.RecipeItem != null));
        Assert.Single(technologies, technology => technology.ManualResearch);
        Assert.Equal(22, technologies.Count(technology => technology.DLC == "GAME_OF_CRONE"));
    }

    [Fact]
    public void UnknownResourceFailsWithItsEmbeddedPath()
    {
        var exception = Assert.Throws<FileNotFoundException>(() => SharedGameData.ReadText("missing.json"));
        Assert.Equal("missing.json", exception.FileName);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void DeclaredVersionIsRejectedWhenItDiffersFromTheEmbeddedVersion(int versionOffset)
    {
        AssertRejectedVersion(ClientContractLoader.LoadDefault().DataVersion + versionOffset);
    }

    [Fact]
    public void MatchingEmbeddedVersionPassesVersionValidationButStillRequiresTheFullSlotContract()
    {
        var slot = new SlotData("Keeper", new()
            { [SlotData.DATA_VERSION_KEY] = ClientContractLoader.LoadDefault().DataVersion }, Mock.Of<ILogger>());
        Assert.Null(slot.GetDataVersionRejection());
        Assert.NotNull(GKArchipelagoClient.GetConnectionRejection(slot));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("invalid")]
    public void InvalidVersionDeclarationIsRejected(object? version)
    {
        AssertRejectedVersion(version);
    }

    private static void AssertRejectedVersion(object? version)
    {
        var slot = new SlotData("Keeper", new() { [SlotData.DATA_VERSION_KEY] = version! }, Mock.Of<ILogger>());

        var rejection = Assert.IsType<FailedConnectionResult>(slot.GetDataVersionRejection());
        Assert.False(rejection.Success);
        if (version is int integer && integer >= 1)
            Assert.Contains("does not match", rejection.Message);
        else
            Assert.Contains(SlotData.DATA_VERSION_KEY, rejection.Message);
    }

    [Fact]
    public void MissingDataVersionDoesNotEnableTheLegacyConnectionPath()
    {
        var slot = new SlotData("Keeper", new(), Mock.Of<ILogger>());

        Assert.NotNull(slot.GetDataVersionRejection());
        Assert.NotNull(GKArchipelagoClient.GetConnectionRejection(slot));
    }
}
