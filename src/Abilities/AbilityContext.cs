using System;
using ReddeqsUtilitySorcery.Skills;

namespace ReddeqsUtilitySorcery.Abilities
{
    public sealed class AbilityContext
    {
        public Player Player { get; }
        public SkillService Skills { get; }
        internal Func<AbilityResult> PreparedExecution { get; set; }
        internal Action<IAbilitySession> StartSession { get; set; }

        public AbilityContext(Player player, SkillService skills)
        {
            if (!player) throw new ArgumentNullException(nameof(player));
            Player = player;
            Skills = skills ?? throw new ArgumentNullException(nameof(skills));
        }
    }
}
