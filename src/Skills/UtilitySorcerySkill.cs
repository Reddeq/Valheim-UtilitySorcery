using System;
using Jotunn.Configs;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Skills
{
    internal static class UtilitySorcerySkill
    {
        public static SkillService Register()
        {
            var type = SkillManager.Instance.AddSkill(new SkillConfig
            {
                Identifier = ModConstants.SkillId,
                Name = ModConstants.SkillNameToken,
                Description = ModConstants.SkillDescriptionToken,
                IncreaseStep = 1f
            });
            if (type == global::Skills.SkillType.None)
                throw new InvalidOperationException("Utility Sorcery skill registration failed.");
            return new SkillService(type);
        }
    }
}
