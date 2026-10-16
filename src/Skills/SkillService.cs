using System;
using HarmonyLib;
using UnityEngine;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Skills
{
    public sealed class SkillService
    {
        private readonly global::Skills.SkillType skillType;
        internal bool IsSorcerySkill(global::Skills.SkillType type) => type == skillType;
        // No public API exposes the accumulator or changes just one skill. These
        // verified native methods are accessed once through delegates, without patches.
        private static readonly Func<global::Skills, global::Skills.SkillType, global::Skills.Skill> NativeSkill =
            (Func<global::Skills, global::Skills.SkillType, global::Skills.Skill>)Delegate.CreateDelegate(
                typeof(Func<global::Skills, global::Skills.SkillType, global::Skills.Skill>),
                AccessTools.Method(typeof(global::Skills), "GetSkill"));
        private static readonly Func<global::Skills.Skill, float> NativeRequirement =
            (Func<global::Skills.Skill, float>)Delegate.CreateDelegate(typeof(Func<global::Skills.Skill, float>),
                AccessTools.Method(typeof(global::Skills.Skill), "GetNextLevelRequirement"));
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
        public global::Skills.Skill GetNativeProgress(Player player) =>
            PlayerAuthority.IsLocalOwner(player) && player.GetSkills() != null
                ? NativeSkill(player.GetSkills(), skillType) : null;
        public double GetTotalProgress(global::Skills.Skill skill) =>
            SkillProgressMath.Total(skill.m_level, skill.m_accumulator, level => Requirements[level]);
        public void SetTotalProgress(global::Skills.Skill skill, double total)
        {
            SkillProgressMath.Decode(total, level => Requirements[level], out var levelValue, out var accumulator);
            skill.m_level = levelValue;
            skill.m_accumulator = accumulator;
        }

        public SkillService(global::Skills.SkillType skillType)
        {
            if (skillType == global::Skills.SkillType.None)
                throw new ArgumentException("A registered skill type is required.", nameof(skillType));
            this.skillType = skillType;
        }

        public float GetLevel(Player player)
        {
            if (!player || player.GetSkills() == null) return 0f;
            // Read the native base level, not a duplicate or equipment-adjusted value.
            return Mathf.Clamp(player.GetSkills().GetSkillLevel(skillType), 0f, 100f);
        }

        public bool AddExperience(Player player, float amount)
        {
            if (!PlayerAuthority.IsLocalOwner(player)
                || player.IsDead() || player.GetSkills() == null
                || amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount))
                return false;

            // Preserve Valheim's progression curve, skill modifiers and character saving.
            player.RaiseSkill(skillType, amount);
            return true;
        }
    }
}
