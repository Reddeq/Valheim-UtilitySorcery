namespace ReddeqsUtilitySorcery.Core
{
    public static class SorceryZdoKeys
    {
        public static class Concentration
        {
            public const string Current = "reddeq.utilitysorcery.zdo.concentration.current";
            public const string Maximum = "reddeq.utilitysorcery.zdo.concentration.maximum";
            public const string Reserved = "reddeq.utilitysorcery.zdo.concentration.reserved";
        }
        public static class Recall
        {
            public const string Indicator = "reddeq.utilitysorcery.zdo.recall.indicator";
            public const string ReturningUntil = "reddeq.utilitysorcery.zdo.recall.returning_until";
            public const string KeepAliveUntil = "reddeq.utilitysorcery.zdo.recall.keep_alive_until";
            public const string OwnershipLease = "reddeq.utilitysorcery.zdo.recall.ownership_lease.v1";
        }
        // Cosmetic launch receipt v1; the actual object's native ZDO replicates it.
        public static class Shockwave
        {
            public const string Operation = "reddeq.utilitysorcery.zdo.shockwave.operation.v1";
            public const string Timestamp = "reddeq.utilitysorcery.zdo.shockwave.timestamp.v1";
            public const string Position = "reddeq.utilitysorcery.zdo.shockwave.position.v1";
            public const string Direction = "reddeq.utilitysorcery.zdo.shockwave.direction.v1";
            public const string Action = "reddeq.utilitysorcery.zdo.shockwave.action.v1";
        }
        public static class Impulse
        {
            public const string Applied = "reddeq.utilitysorcery.zdo.impulse.applied";
        }
        public static class Telekinesis
        {
            public const string Power = "reddeq.utilitysorcery.zdo.telekinesis.power";
            public const string LearnedLevel = "reddeq.utilitysorcery.zdo.telekinesis.learned_level";
            public const string QuickThrowLearnedLevel = "reddeq.utilitysorcery.zdo.telekinesis.quick_throw_learned_level";
            public const string SuspensionPower = "reddeq.utilitysorcery.zdo.telekinesis.suspension_power";
            public const string SuspensionLearnedLevel = "reddeq.utilitysorcery.zdo.telekinesis.suspension_learned_level";
            public const string QuickThrowPower = "reddeq.utilitysorcery.zdo.telekinesis.quick_throw_power";
            public const string SuspensionReserve = "reddeq.utilitysorcery.zdo.telekinesis.suspension_reserve";
            public const string SuspensionLimit = "reddeq.utilitysorcery.zdo.telekinesis.suspension_limit";
            public const string PushAvailable = "reddeq.utilitysorcery.zdo.telekinesis.push_available";
            public const string PullAvailable = "reddeq.utilitysorcery.zdo.telekinesis.pull_available";
            public const string QuickThrowAvailable = "reddeq.utilitysorcery.zdo.telekinesis.quick_throw_available";
            public const string SuspensionAvailable = "reddeq.utilitysorcery.zdo.telekinesis.suspension_available";
            public const string SuspensionCapacity = "reddeq.utilitysorcery.zdo.telekinesis.suspension_capacity";
            public const string CommittedLease = "reddeq.utilitysorcery.zdo.telekinesis.committed_lease";
            public const string Spent = "reddeq.utilitysorcery.zdo.telekinesis.spent";
            public const string InventoryOperation = "reddeq.utilitysorcery.zdo.telekinesis.inventory_operation.v1";
        }
        public static class RunicDeer
        {
            public const string DebugSpawn = "reddeq.utilitysorcery.zdo.runic_deer.debug_spawn";
        }
        public static class RunicBear
        {
            public const string SpawnRoll = "reddeq.utilitysorcery.zdo.runic_bear.spawn_roll";
            public const string DebugSpawn = "reddeq.utilitysorcery.zdo.runic_bear.debug_spawn";
            public const string RingState = "reddeq.utilitysorcery.zdo.runic_bear.ring_state.v1";
            public const string RingSerial = "reddeq.utilitysorcery.zdo.runic_bear.ring_serial";
            public const string Cooldown = "reddeq.utilitysorcery.zdo.runic_bear.cooldown";
        }
        public static class DefensiveShift
        {
            public const string PassiveIndicator = "reddeq.utilitysorcery.zdo.defensive_shift.passive_indicator";
            public const string Cooldown = "reddeq.utilitysorcery.zdo.defensive_shift.cooldown";
            public const string ImmunityUntil = "reddeq.utilitysorcery.zdo.defensive_shift.immunity_until";
        }
        public static class SorcerersMark
        {
            public const string SelectedVisual = "reddeq.utilitysorcery.zdo.sorcerers_mark.selected_visual";
            public const string Awakened = "reddeq.utilitysorcery.zdo.sorcerers_mark.awakened";
            public const string Visible = "reddeq.utilitysorcery.zdo.sorcerers_mark.visible";
        }
        public static class Dream
        {
            public const string Run = "reddeq.utilitysorcery.zdo.dream.run";
            public const string Floor = "reddeq.utilitysorcery.zdo.dream.floor";
            public const string Revision = "reddeq.utilitysorcery.zdo.dream.revision";
            public const string Complete = "reddeq.utilitysorcery.zdo.dream.complete";
            public const string Seed = "reddeq.utilitysorcery.zdo.dream.seed";
            public const string Origin = "reddeq.utilitysorcery.zdo.dream.origin";
            public const string Permit = "reddeq.utilitysorcery.zdo.dream.permit";
            public const string Layout = "reddeq.utilitysorcery.zdo.dream.layout";
            public const string Content = "reddeq.utilitysorcery.zdo.dream.content";
            public const string Enemy = "reddeq.utilitysorcery.zdo.dream.enemy.v1";
            public const string EnemyPlayer = "reddeq.utilitysorcery.zdo.dream.enemy_player.v1";
            public const string NoDrops = "reddeq.utilitysorcery.zdo.dream.no_drops.v1";
            public const string Arena = "reddeq.utilitysorcery.zdo.dream.arena.v1";
            public const string BoundsMin = "reddeq.utilitysorcery.zdo.dream.bounds_min";
            public const string BoundsMax = "reddeq.utilitysorcery.zdo.dream.bounds_max";
        }
    }

    public static class SorcerySaveKeys
    {
        // Schema versions live in the serialized documents (progression v5; dream run v1).
        public const string Progression = "reddeq.utilitysorcery.save.progression";
        public const string Concentration = "reddeq.utilitysorcery.save.concentration";
        public const string ProgressionBackup = "reddeq.utilitysorcery.save.progression_backup";
        public const string ProgressionV4Backup = "reddeq.utilitysorcery.save.progression_backup_vfour";
        public const string ProgressionV5Backup = "reddeq.utilitysorcery.save.progression_backup_vfive";
        public const string DreamRuns = "reddeq.utilitysorcery.save.dream_runs";
        public const string DreamDeaths = "reddeq.utilitysorcery.save.dream_deaths";
    }
}
