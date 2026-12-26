using System.Collections.Generic;
using GraveyardKeepelago.GameModifications;
using UnityEngine;

namespace GraveyardKeepelago.Items.Traps;

internal static class NativeTrapMonsters
{
    private static readonly TrapMonsterLifetime<WorldGameObject> Monsters = new();
    private static GameSave _save;

    private static void ObserveSave()
    {
        var save = MainGame.me?.save;
        if (ReferenceEquals(save, _save)) return;
        Monsters.Clear();
        _save = save;
    }

    internal static void Register(WorldGameObject monster)
    {
        ObserveSave();
        Monsters.Register(monster.unique_id, monster);
    }

    internal static void Update()
    {
        ObserveSave();
        if (Monsters.Count == 0) return;
        var ready = MainGame.game_started && !MainGame.game_starting && !MainGame.disable_all_game &&
            !MainGame.paused && !LoadingGUI.is_shown && MainGame.me?.player != null &&
            !MainGame.me.player.is_dead;
        Monsters.Update(ready ? Time.deltaTime : 0f,
            !ready || PlayerCombatSafety.ReadState().PauseMonsterLifetime,
            monster => monster != null && !monster.is_removed && !monster.is_dead && monster.hp > 0f,
            monster => monster.hp + 0.00001f >= monster.obj_def.hp.EvaluateFloat(monster), Despawn);
    }

    internal static void ExcludeFromSave(List<SerializableWGO> records)
    {
        ObserveSave();
        Monsters.ExcludeFromSave(records, record => record.unique_id);
    }

    internal static void RemoveAll()
    {
        ObserveSave();
        Monsters.RemoveAll(Despawn);
    }

    private static void Despawn(WorldGameObject monster)
    {
        if (monster == null || monster.is_removed || monster.is_dead) return;
        // DestroyMe handles native world/chunk/spawner cleanup. Clear only this
        // temporary monster's inventory so drop_inventory_after_remove cannot drop loot.
        monster.data.inventory.Clear();
        monster.DestroyMe();
    }
}
