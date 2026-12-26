using GraveyardKeepelago.GameModifications;
using GraveyardKeepelago.Items.Traps;

namespace GraveyardKeepelago.Tests;

public class TrapMonsterLifetimeTests
{
    private sealed class Monster
    {
        internal float HP = 10;
        internal bool Exists = true;
        internal int Despawns;
        internal void Despawn() { Exists = false; Despawns++; }
    }

    private readonly TrapMonsterLifetime<Monster> _monsters = new();
    private void Advance(float scaledSeconds, bool paused = false)
        => _monsters.Update(scaledSeconds, paused, m => m.Exists && m.HP > 0,
            m => m.HP >= 10, m => m.Despawn());

    [Fact]
    public void FullHealthMonsterDespawnsExactlyAfterFiveMinutes()
    {
        var monster = new Monster();
        _monsters.Register(1, monster);
        Advance(299);
        Assert.True(monster.Exists);
        Advance(1);
        Assert.False(monster.Exists);
        Assert.Equal(0, _monsters.Count);
        Advance(300);
        Assert.Equal(1, monster.Despawns);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void CutscenesAndConversationsDoNotConsumeRemainingTime(bool dialogue, bool cinematic)
    {
        var monster = new Monster();
        _monsters.Register(1, monster);
        Advance(299);
        Advance(1000, new CombatSafetyState(dialogue, cinematic, true, false, false).PauseMonsterLifetime);
        Assert.True(monster.Exists);
        Advance(1);
        Assert.False(monster.Exists);
    }

    [Theory]
    [InlineData(true, false, 10)]
    [InlineData(false, true, 40)]
    public void AcceleratedRestCountsScaledSecondsDespiteDisabledControls(bool sleeping, bool meditating, int scale)
    {
        var monster = new Monster();
        _monsters.Register(1, monster);
        var state = new CombatSafetyState(false, false, true, sleeping, meditating);
        var realSeconds = 300f / scale;
        Advance((realSeconds - 1) * scale, state.PauseMonsterLifetime);
        Assert.True(monster.Exists);
        Advance(scale, state.PauseMonsterLifetime);
        Assert.False(monster.Exists);
    }

    [Fact]
    public void WoundedSurvivorKeepsLivingEvenIfHealedAfterTheDeadline()
    {
        var monster = new Monster { HP = 9 };
        _monsters.Register(1, monster);
        Advance(300);
        Assert.True(monster.Exists);
        monster.HP = 10;
        Advance(1000);
        Assert.True(monster.Exists);
        // Still temporary: survivors must be excluded from saves and cleaned up on death.
        Assert.Equal(1, _monsters.Count);
    }

    [Fact]
    public void MonsterHealedBeforeTheDeadlineCountsAsFullHealth()
    {
        var monster = new Monster { HP = 9 };
        _monsters.Register(1, monster);
        Advance(299);
        monster.HP = 10;
        Advance(1);
        Assert.False(monster.Exists);
    }

    [Fact]
    public void PlayerDeathRemovesFullAndWoundedMonstersIncludingExpiredSurvivors()
    {
        var full = new Monster();
        var wounded = new Monster { HP = 9 };
        var vanilla = new Monster();
        _monsters.Register(1, wounded);
        Advance(300);
        _monsters.Register(2, full);
        _monsters.RemoveAll(m => m.Despawn());
        _monsters.RemoveAll(m => m.Despawn());
        Assert.Equal(1, full.Despawns);
        Assert.Equal(1, wounded.Despawns);
        Assert.True(vanilla.Exists);
        Assert.Equal(0, _monsters.Count);
    }

    [Fact]
    public void SavingExcludesOnlyRegisteredMonstersWithoutChangingTheLiveWorldOrTimer()
    {
        var monster = new Monster();
        var wounded = new Monster { HP = 9 };
        _monsters.Register(101, wounded);
        Advance(300);
        _monsters.Register(102, monster);
        Advance(299);
        // The native serializer records identity, not just the monster type.
        var records = new List<SerializableWGO>
        {
            new() { unique_id = 101, obj_id = "bat_test" },
            new() { unique_id = 102, obj_id = "slime_test" },
            new() { unique_id = 103, obj_id = "bat_test" }, // Vanilla bat.
            new() { unique_id = 104, obj_id = "chest" },
        };
        _monsters.ExcludeFromSave(records, record => record.unique_id);
        Assert.Equal(new long[] { 103, 104 }, records.Select(record => record.unique_id));
        Assert.True(monster.Exists);
        Assert.True(wounded.Exists);
        Assert.Equal(2, _monsters.Count);
        _monsters.ExcludeFromSave(records, record => record.unique_id);
        Assert.Equal(2, records.Count);
        Advance(1);
        Assert.False(monster.Exists);
        Assert.True(wounded.Exists);
    }

    [Fact]
    public void RemovedAndDeadMonstersAreForgottenWithoutAnotherDespawn()
    {
        var removed = new Monster { Exists = false };
        var dead = new Monster { HP = 0 };
        _monsters.Register(1, removed);
        _monsters.Register(2, dead);
        Advance(300);
        Assert.Equal(0, _monsters.Count);
        Assert.Equal(0, removed.Despawns);
        Assert.Equal(0, dead.Despawns);
    }

    [Fact]
    public void EachSpawnHasItsOwnDeadlineAndNegativeDeltaDoesNotExtendIt()
    {
        var first = new Monster();
        var second = new Monster();
        _monsters.Register(1, first);
        Advance(150);
        _monsters.Register(2, second);
        Advance(-100);
        Advance(150);
        Assert.False(first.Exists);
        Assert.True(second.Exists);
        Advance(150);
        Assert.False(second.Exists);
    }

    [Fact]
    public void LoadingAnotherWorldClearsIdentityAndDoesNotFilterReusedNativeIds()
    {
        _monsters.Register(1, new Monster());
        _monsters.Clear();
        var records = new List<SerializableWGO> { new() { unique_id = 1, obj_id = "bat_test" } };
        _monsters.ExcludeFromSave(records, record => record.unique_id);
        Assert.Single(records);
        Assert.Equal(0, _monsters.Count);
    }
}
