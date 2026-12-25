using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Skills
{
    public sealed class SkillService
    {
        private readonly Dictionary<string, global::Skills.SkillType> skillTypes;
        public global::Skills.SkillType GetSkillType(string abilityId) =>
            abilityId != null && skillTypes.TryGetValue(abilityId, out var type) ? type : global::Skills.SkillType.None;
        internal bool IsSkillForAbility(global::Skills.SkillType type, string abilityId) =>
            type != global::Skills.SkillType.None && GetSkillType(abilityId) == type;
        // No public API exposes the accumulator or changes just one skill. These
        // verified native methods are accessed once through delegates, without patches.
        private static readonly Func<global::Skills, global::Skills.SkillType, global::Skills.Skill> NativeSkill =
            (Func<global::Skills, global::Skills.SkillType, global::Skills.Skill>)Delegate.CreateDelegate(
                typeof(Func<global::Skills, global::Skills.SkillType, global::Skills.Skill>),
                typeof(global::Skills).GetMethod("GetSkill", BindingFlags.Instance | BindingFlags.NonPublic));
        private static readonly Func<global::Skills.Skill, float> NativeRequirement =
            (Func<global::Skills.Skill, float>)Delegate.CreateDelegate(typeof(Func<global::Skills.Skill, float>),
                typeof(global::Skills.Skill).GetMethod("GetNextLevelRequirement", BindingFlags.Instance | BindingFlags.NonPublic));
        private static readonly double[] Requirements = BuildRequirements();
        private static double[] BuildRequirements()
        {
            var values = new double[100];
            var sample = new global::Skills.Skill(new global::Skills.SkillDef());
            for (var i = 0; i < values.Length; i++)
            {
                sample.m_level = i;
                values[i] = NativeRequirement(sample);
                if (values[i] <= 0 || double.IsNaN(values[i]) || double.IsInfinity(values[i]))
                    throw new InvalidOperationException("Invalid native skill progression curve.");
            }
            return values;
        }
        public global::Skills.Skill GetNativeProgress(Player player, string abilityId)
        {
            var type = GetSkillType(abilityId);
            return type != global::Skills.SkillType.None && PlayerAuthority.IsLocalOwner(player) && player.GetSkills() != null
                ? NativeSkill(player.GetSkills(), type) : null;
        }
        public double GetTotalProgress(global::Skills.Skill skill) =>
            SkillProgressMath.Total(skill.m_level, skill.m_accumulator, level => Requirements[level]);

        public SkillService(IReadOnlyDictionary<string, global::Skills.SkillType> types)
        {
            if (types == null) throw new ArgumentNullException(nameof(types));
            skillTypes = new Dictionary<string, global::Skills.SkillType>(StringComparer.Ordinal);
            var uniqueTypes = new HashSet<global::Skills.SkillType>();
            foreach (var entry in types)
            {
                if (string.IsNullOrWhiteSpace(entry.Key) || entry.Value == global::Skills.SkillType.None
                    || !uniqueTypes.Add(entry.Value))
                    throw new ArgumentException("Each ability requires a distinct registered skill type.", nameof(types));
                skillTypes.Add(entry.Key, entry.Value);
            }
        }

        internal void ResetSorcerySkills(Player player)
        {
            if (!PlayerAuthority.IsLocalOwner(player) || player.GetSkills() == null) return;
            foreach (var type in skillTypes.Values)
            {
                var native = NativeSkill(player.GetSkills(), type);
                if (native == null) continue;
                native.m_level = 0f;
                native.m_accumulator = 0f;
            }
        }

        public float GetLevel(Player player, string abilityId)
        {
            var type = GetSkillType(abilityId);
            if (type == global::Skills.SkillType.None || !player || player.GetSkills() == null) return 0f;
            // Read the native base level, not a duplicate or equipment-adjusted value.
            return Mathf.Clamp(player.GetSkills().GetSkillLevel(type), 0f, 100f);
        }

        internal Func<float> ExperienceMultiplier { get; set; } = () => 1f;

        internal static float ScaleExperience(float amount, float multiplier)
        {
            if (float.IsNaN(multiplier) || float.IsInfinity(multiplier) || multiplier <= 0f) multiplier = 1f;
            return amount * multiplier;
        }

        public bool AddExperience(Player player, string abilityId, float amount) =>
            AddRawExperience(player, abilityId, ScaleExperience(amount, ExperienceMultiplier()));

        // Explicit debug XP is an exact amount, independent of gameplay tuning.
        internal bool AddRawExperience(Player player, string abilityId, float amount)
        {
            var type = GetSkillType(abilityId);
            if (type == global::Skills.SkillType.None || !PlayerAuthority.IsLocalOwner(player)
                || player.IsDead() || player.GetSkills() == null
                || amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount))
                return false;

            // Preserve Valheim's progression curve, skill modifiers and character saving.
            player.RaiseSkill(type, amount);
            return true;
        }
    }
}
