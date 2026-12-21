using GraveyardKeepelago.Logic;
using GraveyardKeepelago.Items;
using GraveyardKeepelago.Items.Grants;
using GraveyardKeepelago.GameModifications.Patches;
using HarmonyLib;
using KaitoKid.Utilities.Interfaces;
using Moq;
using System.Reflection;

namespace GraveyardKeepelago.Tests;

public sealed class PermanentBuffUpdateTests
{
    [Fact]
    public void BerserkHasOnlyItsPositiveGrantAndRestoringKeepsItsNativeDefinition()
    {
        var contract = ClientContractLoader.LoadDefault();
        Assert.False(contract.Items.ContainsKey("ITEM_PBUFF_BERSERK_POISON"));
        Assert.DoesNotContain(contract.Items.Values, item => item.Grant.BuffID == "buff_pot_berserk_poison");
        var factory = new ItemGrantFactory(contract.Items.Values, Mock.Of<ILogger>());
        Assert.Null(factory.Create("Permanent Buff: Berserk (Poison)", 0));
        Assert.Equal("buff_pot_berserk_damage", Assert.IsType<PermanentBuffGrant>(
            factory.Create("Permanent Buff: Berserk (Damage)", 0)).BuffID);
        Assert.Equal("buff_pot_heal_long", Assert.IsType<PermanentBuffGrant>(
            factory.Create("Permanent Buff: Restoring", 0)).BuffID);
    }

    [Fact]
    public void SavedPermanentLifetimeDoesNotInterceptNativePeriodicEffects()
    {
        // CustomUpdate executes healing. Expiry is handled separately by BuffsLogics.
        var patches = typeof(Plugin).Assembly.GetTypes()
            .SelectMany(type => type.GetCustomAttributes<HarmonyPatch>());
        Assert.DoesNotContain(patches, patch => patch.info.declaringType == typeof(PlayerBuff)
            && patch.info.methodName == nameof(PlayerBuff.CustomUpdate));
    }

    [Fact]
    public void OnlyTheSavedMarkerDesignatesAPermanentBuff()
    {
        Assert.False(PermanentBuffGrant.IsPermanent(120));
        Assert.True(PermanentBuffGrant.IsPermanent(float.MaxValue));
    }

    [Theory]
    [InlineData(float.MaxValue, true, "∞")]
    [InlineData(float.MaxValue, false, null)]
    [InlineData(120f, true, null)]
    public void BuffTimerUsesInfinityOnlyForVisiblePermanentTimers(float endTime, bool showTimer, string? expectedText)
    {
        var buff = new PlayerBuff { end_time = endTime };

        Assert.Equal(expectedText, PermanentBuffTimerPatch.GetTimerOverride(buff, showTimer));
    }
}
