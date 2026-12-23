using FlowCanvas;
using GraveyardKeepelago.Items;
using GraveyardKeepelago.Locations;
using GraveyardKeepelago.Logic;
using Moq;

namespace GraveyardKeepelago.Tests;

public class QuestFlowChecksTests
{
    [Theory]
    [InlineData(215, "Flow_LockTeleports", true)]
    [InlineData(220, "Flow_TimeEnable", false)]
    public void FirstSermonRestrictionsContinueWithoutReportingTheSermonReward(int node, string type, bool enable)
    {
        var checks = new QuestFlowChecks();
        var (service, checker) = CreateSlot("First sermon", Trigger("flow_quest_reward", 26));
        checks.StartSlot(service);
        var continued = 0;
        FlowHandler vanilla = _ => throw new InvalidOperationException("The tutorial restriction should be skipped.");
        var output = checks.Wrap(vanilla, vanilla, null, "npc_bishop", node - 1, null, node, type,
            handleAccess: _ =>
            {
                if (!GameModifications.FirstSermonAccessPolicy.SkipTutorialRestriction(true, "npc_bishop", node, type, enable))
                    return false;
                continued++;
                return true;
            });
        output(Flow.New);
        Assert.Equal(1, continued);
        checker.VerifyNoOtherCalls();
    }

    [Fact]
    public void CallbackFallsBackToVanillaAfterItsSaveStopsBeingCurrent()
    {
        var checks = new QuestFlowChecks();
        var (service, checker) = CreateSlot("Reward", Trigger("flow_quest_reward", 12));
        var currentSave = true;
        checks.StartSlot(service, () => currentSave);
        var vanillaCalls = 0;
        var continuations = 0;
        FlowHandler vanilla = _ => vanillaCalls++;
        var output = checks.Wrap(vanilla, vanilla, _ => continuations++, "quest", 1, null, 12, "Flow_DropItem");

        output(Flow.New);
        currentSave = false;
        output(Flow.New);

        Assert.Equal(1, continuations);
        Assert.Equal(1, vanillaCalls);
        checker.Verify(c => c.AddCheckedLocations(new[] { "Reward" }), Times.Once);
    }

    [Fact]
    public void BindingDoesNotStackAndCanBeRestoredAfterVanillaRebinds()
    {
        var checks = new QuestFlowChecks();
        var (service, checker) = CreateSlot("Reward", Trigger("flow_quest_reward", 12));
        checks.StartSlot(service);
        FlowHandler vanilla = _ => throw new InvalidOperationException("Expected the reward to be replaced.");
        var continuations = 0;
        FlowHandler next = _ => continuations++;

        var bound = checks.Wrap(vanilla, vanilla, next, "quest", 1, null, 12, "Flow_DropItem");
        var boundAgain = checks.Wrap(bound, vanilla, next, "quest", 1, null, 12, "Flow_DropItem");
        Assert.Same(bound, boundAgain);
        boundAgain(Flow.New);
        var rebound = checks.Wrap(vanilla, vanilla, next, "quest", 1, null, 12, "Flow_DropItem");
        rebound(Flow.New);

        Assert.Equal(2, continuations);
        checker.Verify(c => c.AddCheckedLocations(new[] { "Reward" }), Times.Exactly(2));
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void VanillaRewardRunsWhenAnyReplacementConditionIsMissing(
        bool hasSlot, bool locationActive, bool canContinue)
    {
        var checks = new QuestFlowChecks();
        var (service, checker) = CreateSlot("Reward", Trigger("flow_quest_reward", 12), locationActive);
        if (hasSlot)
            checks.StartSlot(service);
        var vanillaCalls = 0;
        FlowHandler vanilla = _ => vanillaCalls++;
        FlowHandler? continuation = canContinue
            ? _ => throw new InvalidOperationException("Expected the vanilla node to run.")
            : null;

        var output = checks.Wrap(vanilla, vanilla, continuation, "quest", 1, null, 12, "Flow_DropItem");
        output(Flow.New);

        Assert.Equal(1, vanillaCalls);
        checker.VerifyNoOtherCalls();
    }

    [Fact]
    public void ChoiceSuppressionFollowsItsRouteAndOnlyAffectsTheMatchingRewardType()
    {
        var checks = new QuestFlowChecks();
        var (service, checker) = CreateSlot("Relation reward", Trigger("flow_relation_reward", 7, 2));
        checks.StartSlot(service);
        var route = ChooseAnswer(checks, 2);
        var vanillaCalls = 0;
        var continuations = 0;
        FlowHandler vanilla = _ => vanillaCalls++;
        var itemOutput = checks.Wrap(vanilla, vanilla, _ => continuations++, "callback", 1, null, 12, "Flow_DropItem");
        var relationOutput = checks.Wrap(vanilla, vanilla, _ => continuations++, "callback", 1, null, 12, "Flow_AddRelation");

        itemOutput(route);
        relationOutput(route);
        relationOutput(ChooseAnswer(checks, 3));

        Assert.Equal(2, vanillaCalls);
        Assert.Equal(1, continuations);
        checker.Verify(c => c.AddCheckedLocations(new[] { "Relation reward" }), Times.Once);
        checker.VerifyNoOtherCalls();
    }

    [Fact]
    public void BoundOutputsUseTheNewSlotAndIgnoreCallbacksFromThePreviousSlot()
    {
        var checks = new QuestFlowChecks();
        var (first, firstChecker) = CreateSlot("First", Trigger("flow_relation_reward", 7, 2));
        var (second, secondChecker) = CreateSlot("Second", Trigger("flow_relation_reward", 12));
        checks.StartSlot(first);
        var oldRoute = ChooseAnswer(checks, 2);
        var vanillaCalls = 0;
        var continuations = 0;
        FlowHandler vanilla = _ => vanillaCalls++;
        var output = checks.Wrap(vanilla, vanilla, _ => continuations++, "quest", 1, null, 12, "Flow_AddRelation");

        checks.Clear();
        output(oldRoute);
        checks.StartSlot(second);
        output(oldRoute);
        output(Flow.New);

        Assert.Equal(2, vanillaCalls);
        Assert.Equal(1, continuations);
        firstChecker.Verify(c => c.AddCheckedLocations(new[] { "First" }), Times.Once);
        secondChecker.Verify(c => c.AddCheckedLocations(new[] { "Second" }), Times.Once);
        firstChecker.VerifyNoOtherCalls();
        secondChecker.VerifyNoOtherCalls();
    }

    [Fact]
    public void TechnologyCraftSuppressionContinuesTheScriptOnlyForTheCurrentSlot()
    {
        var checks = new QuestFlowChecks();
        var (service, checker) = CreateSlot("Reward", Trigger("flow_quest_reward", 12));
        var currentSave = true;
        checks.StartSlot(service, () => currentSave);
        var vanillaCalls = 0;
        var continuations = 0;
        var controlled = true;
        FlowHandler vanilla = _ => vanillaCalls++;
        var output = checks.Wrap(vanilla, vanilla, _ => continuations++, "unlock_totems", 1, null,
            12, "Flow_UnlockCraft", () => controlled);

        output(Flow.New);
        controlled = false;
        output(Flow.New);
        controlled = true;
        currentSave = false;
        output(Flow.New);

        Assert.Equal(1, continuations);
        Assert.Equal(2, vanillaCalls);
        checker.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GrantFlowSkipsTheCheckAndRetainsTechnologyCraftSuppression(bool controlled)
    {
        var checks = new QuestFlowChecks();
        var (service, checker) = CreateSlot("Reward", Trigger("flow_quest_reward", 12));
        checks.StartSlot(service);
        var vanillaCalls = 0;
        var continuations = 0;
        FlowHandler vanilla = _ => vanillaCalls++;
        var output = checks.Wrap(vanilla, vanilla, _ => continuations++, "quest", 1, null,
            12, "Flow_UnlockCraft", () => controlled);

        ItemProcessor.ApplyItem(() => output(Flow.New));

        checker.VerifyNoOtherCalls();
        Assert.Equal(controlled ? 0 : 1, vanillaCalls);
        Assert.Equal(controlled ? 1 : 0, continuations);
    }

    private static Flow ChooseAnswer(QuestFlowChecks checks, int answer)
    {
        var result = Flow.New;
        FlowHandler vanilla = flow => result = flow;
        var output = checks.Wrap(vanilla, vanilla, null, "quest", 7, answer, 8, "Flow_ShowPhrase");
        output(Flow.New);
        return result;
    }

    [Fact]
    public void AccessOverrideUsesCurrentSlotAndPropagatesItsTokenWithoutReportingRewards()
    {
        var checks = new QuestFlowChecks(); var current = true;
        var (first, firstChecker) = CreateSlot("First", Trigger("flow_quest_reward", 12));
        var (second, secondChecker) = CreateSlot("Second", Trigger("flow_quest_reward", 12));
        checks.StartSlot(first, () => current);
        var vanillaCalls = 0; var accessCalls = 0; var continuation = Flow.New;
        FlowHandler vanilla = _ => vanillaCalls++;
        var output = checks.Wrap(vanilla, vanilla, null, "quest", 1, null, 12, "Flow_DropItem",
            handleAccess: flow => { accessCalls++; continuation = flow; return true; });
        output(Flow.New); var oldRoute = continuation;
        current = false; output(Flow.New);
        checks.Clear(); output(oldRoute);
        checks.StartSlot(second); output(oldRoute);
        output(Flow.New);
        ItemProcessor.ApplyItem(() => output(Flow.New));
        Assert.Equal(2, accessCalls); Assert.Equal(4, vanillaCalls);
        firstChecker.VerifyNoOtherCalls(); secondChecker.VerifyNoOtherCalls();
    }

    [Fact]
    public void UnhandledAccessReadKeepsNormalLocationChecks()
    {
        var checks = new QuestFlowChecks(); var (service, checker) = CreateSlot("Reward", Trigger("flow_quest_reward", 12));
        checks.StartSlot(service);
        var vanillaCalls = 0; var nextCalls = 0;
        FlowHandler vanilla = _ => vanillaCalls++;
        var output = checks.Wrap(vanilla, vanilla, _ => nextCalls++, "quest", 1, null, 12, "Flow_DropItem", handleAccess: _ => false);
        output(Flow.New);
        Assert.Equal(0, vanillaCalls); Assert.Equal(1, nextCalls);
        checker.Verify(value => value.AddCheckedLocations(new[] { "Reward" }), Times.Once);
        checker.VerifyNoOtherCalls();
    }

    private static ClientContractLocationTrigger Trigger(string type, int nodeID, int? answer = null)
        => new() { Type = type, Graph = "quest", RuntimeNodeID = nodeID, AnswerIndex = answer };

    private static (LocationTriggerService, Mock<ILocationChecker>) CreateSlot(
        string name, ClientContractLocationTrigger trigger, bool active = true)
    {
        var checker = new Mock<ILocationChecker>();
        var contract = new ClientContract
        {
            Locations = new Dictionary<string, ClientContractLocation>
            {
                ["LOCATION_TEST"] = new() { Name = name, Triggers = [trigger] },
            },
        };
        var registry = new LocationTriggerRegistry(contract, active ? [name] : []);
        return (new LocationTriggerService(checker.Object, registry), checker);
    }
}
