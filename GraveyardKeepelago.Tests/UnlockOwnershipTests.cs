using System.Runtime.CompilerServices;
using GraveyardKeepelago.Items;
using GraveyardKeepelago.Logic;
using GraveyardKeepelago.Progression;
using static GraveyardKeepelago.GameModifications.PlayerUtilities;

namespace GraveyardKeepelago.Tests;

public class UnlockOwnershipTests
{
    private static ClientContractItem[] Items() =>
    [
        new() { Name = "Flesh", Grant = new() { Type = "craft_unlock", CraftIDs = ["flesh"] } },
        new() { Name = "Gathering", Grant = new() { Type = "work_unlock", WorkIDs = ["wood"], PerkIDs = ["gather"] } },
        new() { Name = "Composite", Grant = new() { Type = "perk_unlock", PerkID = "perk", CraftIDs = ["recipe"], WorkIDs = ["work"] } },
        new() { Name = "Progressive", Grant = new() { Type = "progressive_craft_unlock", Stages = [["first"], ["@second"]] } },
    ];
    private static ItemReceipt Receipt(string name, int index = 0) => new() { Name = name, Index = index, ItemID = index + 1, LocationID = 10, PlayerID = 1 };

    [Fact]
    public void ControlledContentRequiresConfirmedReceiptAndUncontrolledContentStaysNative()
    {
        var receipts = new List<ItemReceipt>(); var ownership = new UnlockOwnership(Items(), receipts);
        Assert.True(ownership.Locked(UnlockType.Craft, "flesh"));
        Assert.True(ownership.Locked(UnlockType.Work, "wood")); Assert.True(ownership.Locked(UnlockType.Perk, "gather"));
        Assert.True(ownership.CanUnlock(UnlockType.Craft, "flesh", applyingItem: true));
        Assert.False(ownership.CanUnlock(UnlockType.Craft, "flesh", applyingItem: false));
        Assert.False(ownership.CanUnlock(UnlockType.Perk, "perk", applyingItem: false));
        Assert.False(ownership.Locked(UnlockType.Craft, "vanilla")); Assert.False(ownership.Locked(UnlockType.Work, null!));
        receipts.Add(Receipt("Flesh")); receipts.Add(Receipt("Gathering", 1));
        Assert.False(ownership.Locked(UnlockType.Craft, "flesh")); Assert.False(ownership.Locked(UnlockType.Work, "wood"));
        Assert.False(ownership.Locked(UnlockType.Perk, "gather")); Assert.True(ownership.Locked(UnlockType.Perk, "perk"));
    }

    [Fact]
    public void ProgressiveAndCompositeOwnershipFollowsExactConfirmedStages()
    {
        var receipts = new List<ItemReceipt> { Receipt("Progressive") };
        var ownership = new UnlockOwnership(Items(), receipts);
        Assert.False(ownership.Locked(UnlockType.Craft, "first")); Assert.True(ownership.Locked(UnlockType.Craft, "@second"));
        receipts.Add(Receipt("Composite", 1));
        Assert.False(ownership.Locked(UnlockType.Craft, "recipe")); Assert.False(ownership.Locked(UnlockType.Work, "work"));
        Assert.False(ownership.Locked(UnlockType.Perk, "perk")); Assert.True(ownership.Locked(UnlockType.Craft, "second"));
        receipts.Add(Receipt("Progressive", 2)); receipts.Add(Receipt("Progressive", 3));
        Assert.False(ownership.Locked(UnlockType.Craft, "second"));
        Assert.False(new UnlockOwnership(Items(), receipts).Locked(UnlockType.Craft, "second"));
        Assert.True(new UnlockOwnership(Items(), []).Locked(UnlockType.Craft, "second"));
    }

    [Fact]
    public void ReconcileRemovesUnreceivedPreUnlocksAndRestoresOnlyConfirmedRecipesAndWorks()
    {
        var ownership = new UnlockOwnership(Items(), [Receipt("Gathering")]);
        var crafts = new List<string> { "vanilla", "flesh", "@second" }; var works = new List<string> { "vanilla" };
        ownership.Reconcile(crafts, works);
        Assert.Equal(["vanilla"], crafts); Assert.Equal(["vanilla", "wood"], works);
        ownership.Reconcile(crafts, works); Assert.Equal(["vanilla", "wood"], works);
    }

    [Fact]
    public void ReceiptLedgerReloadKeepsOwnershipButInterruptedAttemptsDoNotGrantIt()
    {
        var records = new List<string>(); var progress = SaveProgress.Bind(records, ("seed", 0, 1), true);
        progress.Data.InterruptedReceipt = 0; progress.Store();
        var interrupted = SaveProgress.Bind(records, ("seed", 0, 1), false);
        Assert.True(new UnlockOwnership(Items(), interrupted.Data.Receipts).Locked(UnlockType.Craft, "flesh"));
        progress.Data.InterruptedReceipt = null; progress.Data.Receipts.Add(Receipt("Flesh")); progress.Store();
        var reloaded = SaveProgress.Bind(records, ("seed", 0, 1), false);
        Assert.False(new UnlockOwnership(Items(), reloaded.Data.Receipts).Locked(UnlockType.Craft, "flesh"));
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)]
    public void DisabledDlcCannotAcquireLocksOrOwnership(int mask)
    {
        var items = Items();
        for (var index = 0; index < items.Length; index++) items[index].DLC = index.ToString();
        var enabled = items.Where((_, index) => index == 0 || (mask & 1 << (index - 1)) != 0).ToArray();
        var ownership = new UnlockOwnership(enabled, []);
        Assert.True(ownership.Locked(UnlockType.Craft, "flesh"));
        Assert.Equal((mask & 1) != 0, ownership.Locked(UnlockType.Work, "wood"));
        Assert.Equal((mask & 2) != 0, ownership.Locked(UnlockType.Perk, "perk"));
        Assert.Equal((mask & 4) != 0, ownership.Locked(UnlockType.Craft, "second"));
        var received = new UnlockOwnership(enabled, items.Select((item, index) => Receipt(item.Name, index)).ToArray());
        Assert.False(received.Locked(UnlockType.Work, "wood")); Assert.False(received.Locked(UnlockType.Perk, "perk"));
        Assert.Equal((mask & 4) != 0, received.Locked(UnlockType.Craft, "second"));
    }

    [Fact]
    public void RealFleshRecipesRequireTheirActualSharedReceipt()
    {
        const string id = "ex:mf_preparation_1:flesh";
        var items = ClientContractLoader.LoadDefault().Items.Values.ToArray();
        var item = items.First(item => item.Grant.Type == "craft_unlock" && item.Grant.CraftIDs.Contains(id));
        var receipts = new List<ItemReceipt>(); var ownership = new UnlockOwnership(items, receipts);
        Assert.True(ownership.Locked(UnlockType.Craft, id)); receipts.Add(Receipt(item.Name));
        Assert.False(ownership.Locked(UnlockType.Craft, id));
    }

    [Fact]
    public void NativeFlagsRestoreExactlyAndRebindingDoesNotLeakAcrossSaves()
    {
        var craft = Blank<CraftDefinition>(); craft.id = "flesh";
        var vanilla = Blank<CraftDefinition>(); vanilla.id = "vanilla";
        var work = Blank<ObjectDefinition>();
        var alreadyLocked = Blank<ObjectDefinition>(); alreadyLocked.need_unlock_work = true;
        var scope = new NativeUnlockOwnership(new UnlockOwnership(Items(), []), [craft, vanilla], [(work, "wood"), (alreadyLocked, "work")], [], []);
        Assert.True(craft.needs_unlock); Assert.False(vanilla.needs_unlock); Assert.True(work.need_unlock_work);
        scope.Dispose(); scope.Dispose(); Assert.False(craft.needs_unlock); Assert.False(work.need_unlock_work);
        Assert.True(alreadyLocked.need_unlock_work);
        using (new NativeUnlockOwnership(new UnlockOwnership([], []), [craft], [(work, "wood")], [], []))
            Assert.False(craft.needs_unlock);
    }

    [Fact]
    public void PartialNativeSetupFailureRestoresAlreadyModifiedDefinitions()
    {
        var craft = Blank<CraftDefinition>(); craft.id = "flesh";
        IEnumerable<(ObjectDefinition, string)> Broken() { yield return (null!, "not-controlled"); throw new IOException(); }
        var error = Assert.Throws<InvalidDataException>(() => new NativeUnlockOwnership(new UnlockOwnership(Items(), []), [craft], Broken(), [], []));
        Assert.IsType<IOException>(error.InnerException);
        Assert.False(craft.needs_unlock);
    }

    [Fact]
    public void DeniedUnlockDiagnosticsAreDeduplicatedAndLoggerErrorsCannotAllowTheUnlock()
    {
        var lines = new List<string>(); var ownership = new UnlockOwnership(Items(), [], lines.Add);
        for (var index = 0; index < 100; index++) Assert.False(ownership.CanUnlock(UnlockType.Perk, "perk", false));
        Assert.Contains("unlock-blocked", Assert.Single(lines));
        Assert.False(new UnlockOwnership(Items(), [], _ => throw new IOException()).CanUnlock(UnlockType.Perk, "perk", false));
    }

    private static T Blank<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
}
