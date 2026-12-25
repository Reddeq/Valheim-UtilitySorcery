using System;
using ReddeqsUtilitySorcery.Skills;

namespace ReddeqsUtilitySorcery.Abilities
{
    public sealed class AbilityContext
    {
        public Player Player { get; }
        public SkillService Skills { get; }
        public string AbilityId { get; }
        public float SkillLevel => Skills.GetLevel(Player, AbilityId);
        public bool AddExperience(float amount) => Skills.AddExperience(Player, AbilityId, amount);
        internal Func<AbilityResult> PreparedExecution { get; set; }
        internal bool PreparedOffensive { get; set; }
        // Set only by the aim-release commit; a plain tap never forces offensive targeting.
        internal bool OffensiveAimCommit { get; set; }
        internal bool? VerticalShiftRequested { get; set; } // Null retains the legacy crouch binding.
        internal float RefundedConcentration { get; set; }
        internal Action<IAbilitySession> StartSession { get; set; }

        public AbilityContext(Player player, SkillService skills, string abilityId)
        {
            if (!player) throw new ArgumentNullException(nameof(player));
            if (string.IsNullOrWhiteSpace(abilityId)) throw new ArgumentException("An ability ID is required.", nameof(abilityId));
            AbilityId = abilityId;
            Player = player;
            Skills = skills ?? throw new ArgumentNullException(nameof(skills));
        }
    }
}
