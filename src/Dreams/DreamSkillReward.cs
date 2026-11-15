using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Jotunn.Managers;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamSkillReward
    {
        private static readonly Func<global::Skills, global::Skills.SkillType, global::Skills.Skill> GetSkill =
            (Func<global::Skills, global::Skills.SkillType, global::Skills.Skill>)Delegate.CreateDelegate(
                typeof(Func<global::Skills, global::Skills.SkillType, global::Skills.Skill>),
                typeof(global::Skills).GetMethod("GetSkill", BindingFlags.Instance | BindingFlags.NonPublic));
        internal static bool Eligible(global::Skills.SkillType type) => type != global::Skills.SkillType.None && type != global::Skills.SkillType.All;
        // m_skills is the live native definition registry, including Jotunn/mod registrations.
        // GetSkillList only includes already-used skills and would bias the reward.
        private static ISet<global::Skills.SkillType> Excluded()
        {
            var excluded = new HashSet<global::Skills.SkillType>();
            foreach (var id in new[] { SkillIds.Shift, SkillIds.Telekinesis })
            {
                var definition = SkillManager.Instance.GetSkill(id);
                if (definition != null) excluded.Add(definition.m_skill);
            }
            return excluded;
        }
        internal static global::Skills.Skill Choose(global::Skills skills, int seed) => Choose(skills, seed, Excluded());
        internal static global::Skills.Skill Choose(global::Skills skills, int seed, IEnumerable<int> skipped)
        {
            var excluded = Excluded();
            foreach (int type in skipped ?? Enumerable.Empty<int>()) excluded.Add((global::Skills.SkillType)type);
            return Choose(skills, seed, excluded);
        }
        internal static global::Skills.Skill Choose(global::Skills skills, int seed, ISet<global::Skills.SkillType> excluded)
        {
            var candidates = skills.m_skills.Where(d => d != null && Eligible(d.m_skill) && !excluded.Contains(d.m_skill))
                .Select(d => d.m_skill).Distinct().OrderBy(t => (int)t).Select(t => GetSkill(skills, t))
                .Where(s => DreamPoint.FiniteValue(s.m_level) && s.m_level >= 0 && s.m_level < global::Skills.c_MaxSkillLevel).ToArray();
            return candidates.Length == 0 ? null : candidates[new DreamRandom(unchecked((ulong)(uint)seed) ^ 0x74DA492E7C614933UL).Next(candidates.Length)];
        }
        internal static bool Apply(global::Skills skills, int type, float target)
        {
            if (!skills.m_skills.Any(d => d != null && (int)d.m_skill == type)) return false;
            var skill = GetSkill(skills, (global::Skills.SkillType)type);
            // Absolute target is safe after a crash between application and profile flush.
            skill.m_level = Math.Max(skill.m_level, Math.Min(global::Skills.c_MaxSkillLevel, target));
            return true;
        }
        internal static bool AtMaximum(global::Skills skills, int type) => skills.m_skills.Any(d => d != null && (int)d.m_skill == type)
            && GetSkill(skills, (global::Skills.SkillType)type).m_level >= global::Skills.c_MaxSkillLevel;
        internal static bool TryTarget(global::Skills skills, int type, out float from, out float target) =>
            TryTarget(skills, type, Excluded(), out from, out target);
        internal static bool TryTarget(global::Skills skills, int type, ISet<global::Skills.SkillType> excluded, out float from, out float target)
        {
            from = target = 0;
            var skillType = (global::Skills.SkillType)type;
            if (!Eligible(skillType) || excluded.Contains(skillType) || !skills.m_skills.Any(d => d != null && d.m_skill == skillType)) return false;
            var skill = GetSkill(skills, skillType);
            if (!DreamPoint.FiniteValue(skill.m_level) || skill.m_level < 0 || skill.m_level >= global::Skills.c_MaxSkillLevel) return false;
            from = skill.m_level; target = Math.Min(global::Skills.c_MaxSkillLevel, from + 1);
            return true;
        }
    }
}
