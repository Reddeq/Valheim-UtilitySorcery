using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Localization;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamFragments
    {
        internal const string Prefab = SorceryPrefabIds.Items.DreamFragment;
        internal const string WaveRewardId = "reward-waves";
        internal static void Register()
        {
            var item = new CustomItem(Prefab, "Crystal", new ItemConfig {
                Name = SorceryLocalizationKeys.Dreams.FragmentName,
                Description = SorceryLocalizationKeys.Dreams.FragmentDescription, Enabled = false });
            var shared = item.ItemDrop.m_itemData.m_shared;
            shared.m_maxStackSize = 1000; shared.m_weight = 0; shared.m_value = 0;
            shared.m_questItem = false; shared.m_useDurability = false;
            if (!ItemManager.Instance.AddItem(item)) throw new InvalidOperationException("Dream fragment registration rejected.");
        }
        internal static IEnumerable<DreamFind> Drops(DreamFloorContent content)
            => content?.fragmentDrops ?? Enumerable.Empty<DreamFind>();
        internal static int Chance(int floor) => floor < 1 ? 0 : Math.Min(100, floor / 10 + 1);
        // A separate deterministic stream makes retry after a failed journal write
        // reproduce the same result. The death tombstone and drop commit together.
        internal static int Roll(DreamRun run, DreamEnemy enemy)
        {
            var rng = new DreamRandom(unchecked((ulong)(uint)run.seed ^ ((ulong)(uint)run.floor << 32)
                ^ (ulong)(uint)enemy.id.GetStableHashCode() ^ 0x81B392D65F44AC27UL));
            return rng.Next(100) < Chance(run.floor) ? 1 : 0;
        }
        internal static long Count(Inventory inventory)
        {
            long count = 0;
            foreach (var item in inventory.GetAllItems())
                if (item.m_dropPrefab && item.m_dropPrefab.name == Prefab) count = checked(count + item.m_stack);
            return count;
        }
        internal static void ValidateInventory(DreamRun run, DreamCharacterState state)
        {
            long accepted = run.character == null ? 0 : Count(DreamContentTransactions.Decode(run.character, run.id));
            if (Count(DreamContentTransactions.Decode(state, run.id)) != accepted)
                throw new InvalidDataException("Dream fragment inventory differs from the accepted server checkpoint.");
        }
        internal static void Validate(DreamFloorContent content, DreamFloorLayout layout)
        {
            var drops = Drops(content).ToArray();
            if (drops.Length > 4096 || drops.Any(d => d == null || d.prefab != Prefab || d.amount < 1 || d.amount > 1000
                || !d.position.Finite || !layout.bounds.Contains(d.position, 1)
                || (d.id == WaveRewardId
                    ? content.challenge?.completed != true || content.challenge.boss || d.amount != content.challenge.waveFragments
                    : !content.enemies.Any(e => e.dead && d.id == "drop-" + e.id)))
                || drops.Select(d => d.id).Distinct().Count() != drops.Length)
                throw new InvalidDataException("Invalid dream fragment death ledger.");
        }
    }
}
