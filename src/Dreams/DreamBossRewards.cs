using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using ReddeqsUtilitySorcery.Progression;

namespace ReddeqsUtilitySorcery.Dreams
{
    [Serializable, DataContract]
    internal sealed class DreamBossReward
    {
        [DataMember] public string id, run, prefab;
        [DataMember] public long player;
        [DataMember] public int floor, revision, seed;
        [DataMember] public bool selected, unlock, acknowledged;
        [DataMember] public int skill;
        [DataMember] public float from, target;
        [DataMember(EmitDefaultValue = false)] public List<int> skippedSkills;
    }

    internal static class DreamBossRewards
    {
        internal static bool ValidId(string id)
        {
            var parts = id?.Split(':');
            return parts?.Length == 3 && Guid.TryParseExact(parts[0], "N", out _)
                && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int floor) && floor > 0 && floor % 10 == 0
                && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int revision) && revision > 0;
        }
        internal static bool Eikthyr(DreamBossReward reward) => reward.floor == 10 && reward.prefab == "Eikthyr";
        internal static void RecordVictory(DreamRun run)
        {
            var challenge = run.content?.challenge;
            if (!run.confirmed || run.state != DreamRunState.Active || run.layout?.kind != DreamFloorKind.Arena
                || run.layout.floor != run.floor || run.floor % 10 != 0 || challenge?.boss != true || !challenge.completed
                || challenge.activeWave != 1 || challenge.waves.Count != 1 || !challenge.waves[0]
                || run.content.enemies.Count != 1 || !run.content.enemies[0].dead || !run.content.enemies[0].spawned
                || run.content.enemies[0].prefab != challenge.bossPrefab) return;
            run.bossVictories ??= new List<DreamBossReward>();
            // A boss floor can reward this run only once, even if revisited at a new revision.
            if (run.bossVictories.Any(r => r.floor == run.floor)) return;
            run.bossVictories.Add(new DreamBossReward { id = run.id + ":" + run.floor + ":" + run.revision,
                run = run.id, player = run.player, floor = run.floor, revision = run.revision,
                prefab = challenge.bossPrefab, seed = run.seed });
        }
        internal static void Collect(DreamRunJournal journal)
        {
            foreach (var run in journal.runs)
            {
                Collect(run.bossVictories);
                Collect(run.previousFloor?.bossVictories);
            }
            void Collect(List<DreamBossReward> victories)
            {
                if (victories == null) return;
                journal.bossRewards ??= new List<DreamBossReward>();
                foreach (var victory in victories)
                    if (!journal.bossRewards.Any(r => r.id == victory.id)) journal.bossRewards.Add(DreamCodec.Copy(victory));
            }
        }
        internal static void Validate(DreamBossReward reward)
        {
            if (reward == null || !ValidId(reward.id) || reward.id != reward.run + ":" + reward.floor + ":" + reward.revision
                || reward.player == 0 || !DreamSpawnPointCatalog.Identifier(reward.prefab)
                || !DreamPoint.FiniteValue(reward.from) || !DreamPoint.FiniteValue(reward.target)
                || reward.from < 0 || reward.target < 0 || reward.target > global::Skills.c_MaxSkillLevel
                || reward.unlock && (!Eikthyr(reward) || reward.skill != 0)
                || reward.skill != 0 && !DreamSkillReward.Eligible((global::Skills.SkillType)reward.skill)
                || reward.skill == 0 && (reward.target != 0 || reward.from != 0)
                || reward.skill != 0 && (reward.target != Math.Min(global::Skills.c_MaxSkillLevel, reward.from + 1) || reward.from >= global::Skills.c_MaxSkillLevel)
                || !reward.selected && (reward.unlock || reward.skill != 0 || reward.acknowledged))
                throw new InvalidDataException("Invalid confirmed dream boss reward.");
            if (reward.skippedSkills != null && (reward.skippedSkills.Count > 4096
                || reward.skippedSkills.Distinct().Count() != reward.skippedSkills.Count
                || reward.skippedSkills.Any(s => !DreamSkillReward.Eligible((global::Skills.SkillType)s) || s == reward.skill)))
                throw new InvalidDataException("Invalid capped skill exclusions.");
        }
        internal static bool Select(DreamBossReward reward, bool unlock, int skill, float from)
        {
            if (reward.selected) return true;
            var candidate = DreamCodec.Copy(reward);
            candidate.selected = true; candidate.unlock = unlock; candidate.skill = skill; candidate.from = from;
            candidate.target = skill == 0 ? 0 : Math.Min(global::Skills.c_MaxSkillLevel, from + 1);
            Validate(candidate);
            reward.selected = true; reward.unlock = unlock; reward.skill = skill; reward.from = from; reward.target = candidate.target;
            return true;
        }
        internal static bool ReplaceMaxed(DreamBossReward reward, int expectedSkill, int replacement, float from)
        {
            if (!reward.selected || reward.acknowledged || reward.skill == 0 || reward.skill != expectedSkill) return false;
            var candidate = DreamCodec.Copy(reward);
            candidate.skippedSkills ??= new List<int>(); candidate.skippedSkills.Add(expectedSkill);
            candidate.selected = false; candidate.skill = 0; candidate.from = candidate.target = 0;
            Select(candidate, false, replacement, from);
            reward.skill = candidate.skill; reward.from = candidate.from; reward.target = candidate.target;
            reward.skippedSkills = candidate.skippedSkills;
            return true;
        }
    }
}
