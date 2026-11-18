namespace ReddeqsUtilitySorcery.Core
{
    // Each key identifies one existing packet signature; changing IDs does not change authority or payloads.
    public static class SorceryRpcIds
    {
        public static class DreamRun
        {
            public const string Request = "reddeq.utilitysorcery.rpc.dream_run.request.v1";
            public const string Reply = "reddeq.utilitysorcery.rpc.dream_run.reply.v1";
            public const string EnemyDeath = "reddeq.utilitysorcery.rpc.dream_run.enemy_death.v1";
            public const string EnemyDeathAck = "reddeq.utilitysorcery.rpc.dream_run.enemy_death_ack.v1";
            public const string IsolationReturn = "reddeq.utilitysorcery.rpc.dream_run.isolation_return.v1";
        }
        public static class Recall
        {
            public const string VisualStart = "reddeq.utilitysorcery.rpc.recall.visual_start.v1";
        }
        public static class Shift
        {
            public const string Effects = "reddeq.utilitysorcery.rpc.shift.effects.v1";
            public const string Sound = "reddeq.utilitysorcery.rpc.shift.sound.v1";
        }
        public static class DefensiveShift
        {
            public const string Effects = "reddeq.utilitysorcery.rpc.defensive_shift.effects.v1";
        }
        public static class RunicDeer
        {
            public const string AttackBegin = "reddeq.utilitysorcery.rpc.runic_deer.attack_begin.v1";
            public const string Shift = "reddeq.utilitysorcery.rpc.runic_deer.shift.v1";
            public const string DebugRequest = "reddeq.utilitysorcery.rpc.runic_deer.debug_request.v1";
            public const string DebugReply = "reddeq.utilitysorcery.rpc.runic_deer.debug_reply.v1";
        }
        public static class RunicBear
        {
            public const string RingState = "reddeq.utilitysorcery.rpc.runic_bear.ring_state.v1";
            public const string RingAck = "reddeq.utilitysorcery.rpc.runic_bear.ring_ack.v1";
            public const string DebugRequest = "reddeq.utilitysorcery.rpc.runic_bear.debug_request.v1";
            public const string DebugReply = "reddeq.utilitysorcery.rpc.runic_bear.debug_reply.v1";
        }
        public static class Telekinesis
        {
            public const string Request = "reddeq.utilitysorcery.rpc.telekinesis.request.v1";
            public const string Reply = "reddeq.utilitysorcery.rpc.telekinesis.reply.v1";
        }
        public static class ProgressionDebug
        {
            public const string Request = "reddeq.utilitysorcery.rpc.progression_debug.request.v1";
            public const string Reply = "reddeq.utilitysorcery.rpc.progression_debug.reply.v1";
        }
    }
}
