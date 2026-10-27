using ReddeqsUtilitySorcery.Localization;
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
                Name = SorceryLocalizationKeys.Skills.UtilitySorceryName,
                Description = SorceryLocalizationKeys.Skills.UtilitySorceryDescription,
                IncreaseStep = 1f
            });
            if (type == global::Skills.SkillType.None)
                throw new InvalidOperationException("Utility Sorcery skill registration failed.");
            return new SkillService(type);
        }
    }
}
