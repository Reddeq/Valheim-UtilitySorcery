using System;
using System.Collections.Generic;
using Jotunn.Configs;
using Jotunn.Managers;
using UnityEngine;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Localization;

namespace ReddeqsUtilitySorcery.Skills
{
    internal static class AbilitySkills
    {
        // Add each independent ability here; levels and XP remain native character data.
        internal static IReadOnlyDictionary<string, SkillConfig> CreateConfigs() =>
            new Dictionary<string, SkillConfig>(StringComparer.Ordinal)
            {
                [AbilityIds.Clairvoyance] = new SkillConfig
                {
                    Identifier = SkillIds.Clairvoyance,
                    Name = SorceryLocalizationKeys.Skills.ClairvoyanceName,
                    Description = SorceryLocalizationKeys.Skills.ClairvoyanceDescription,
                    IncreaseStep = 1f
                },
                [AbilityIds.Shift] = new SkillConfig
                {
                    Identifier = SkillIds.Shift,
                    Name = SorceryLocalizationKeys.Skills.ShiftName,
                    Description = SorceryLocalizationKeys.Skills.ShiftDescription,
                    IncreaseStep = 1f
                },
                [AbilityIds.Telekinesis] = new SkillConfig
                {
                    Identifier = SkillIds.Telekinesis,
                    Name = SorceryLocalizationKeys.Skills.TelekinesisName,
                    Description = SorceryLocalizationKeys.Skills.TelekinesisDescription,
                    IncreaseStep = 1f
                },
                [AbilityIds.Entanglement] = new SkillConfig
                {
                    Identifier = SkillIds.Entanglement,
                    Name = SorceryLocalizationKeys.Skills.EntanglementName,
                    Description = SorceryLocalizationKeys.Skills.EntanglementDescription,
                    IncreaseStep = 1f
                }
            };

        internal static SkillService Register(Func<string, Sprite> resolveIcon = null)
        {
            var types = new Dictionary<string, global::Skills.SkillType>(StringComparer.Ordinal);
            foreach (var entry in CreateConfigs())
            {
                // Jotunn AddSkill throws on duplicate UID. Reuse registered definitions,
                // including after partial startup failure, without touching player saves.
                entry.Value.Icon = resolveIcon?.Invoke(entry.Key);
                var existing = SkillManager.Instance.GetSkill(entry.Value.Identifier);
                var type = existing != null ? existing.m_skill : SkillManager.Instance.AddSkill(entry.Value);
                if (type == global::Skills.SkillType.None)
                    throw new InvalidOperationException("Skill registration failed: " + entry.Value.Identifier);
                types.Add(entry.Key, type);
            }
            return new SkillService(types);
        }
    }
}
