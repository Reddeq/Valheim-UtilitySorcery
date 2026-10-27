using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Localization;
using System.Globalization;
using BepInEx.Logging;
using Jotunn.Entities;
using ReddeqsUtilitySorcery.Skills;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;

namespace ReddeqsUtilitySorcery.Debugging
{
    internal sealed class DebugSkillCommand : ConsoleCommand
    {
        private readonly SorceryPersistence progression;
        private readonly ProgressionService service;
        private readonly SkillService skills;
        private readonly ManualLogSource logger;
        private readonly System.Func<bool> enabled;
        public override string Name => "rus_debug";
        public override string Help => Localization.SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.DebugSkillHelp);

        public DebugSkillCommand(SkillService skills, ManualLogSource logger, SorceryPersistence progression, ProgressionService service, System.Func<bool> enabled)
        {
            this.skills = skills;
            this.progression = progression;
            this.service = service;
            this.logger = logger;
            this.enabled = enabled;
        }

        public override void Run(string[] args)
        {
            if (!enabled()) return;
            var player = Player.m_localPlayer;
            if (!player || !player.IsOwner())
            {
                logger.LogInfo("[DEBUG] No owned local player.");
                return;
            }

            if (args.Length == 2 && args[0] == "learn" && args[1] == AbilityIds.Telekinesis)
            {
                var learned = service.RequestDebug(player, DebugProgressionOperation.UnlockAbility, AbilityIds.Telekinesis);
                logger.LogInfo("[DEBUG] Telekinesis learned=" + learned + "; assign it to a slot in trance.");
                return;
            }
            if (args.Length == 1 && args[0] == "progression")
            {
                logger.LogInfo("[DEBUG] Character Sorcery data: " + SorceryDataCodec.Serialize(progression.Snapshot(player)));
                return;
            }
            if (args.Length == 1 && args[0] == "progress")
            {
                var native = skills.GetNativeProgress(player);
                if (native != null)
                    logger.LogInfo("[DEBUG] Native Utility Sorcery: level=" + native.m_level.ToString("R", CultureInfo.InvariantCulture)
                        + "; accumulator=" + native.m_accumulator.ToString("R", CultureInfo.InvariantCulture)
                        + "; totalProgress=" + skills.GetTotalProgress(native).ToString("R", CultureInfo.InvariantCulture));
                return;
            }
            if (args.Length == 2 && args[0] == "air")
            {
                if (args[1] == "status")
                    logger.LogInfo("[DEBUG] Saved Air Shift: " + progression.AllowsAirShift(player));
                else if (args[1] == "on" || args[1] == "off")
                    logger.LogInfo("[DEBUG] Air Shift saved: " + (service.CanDebug(player)
                        && service.SetModifier(player, Core.AbilityIds.Shift, Core.ModifierIds.AirShift, args[1] == "on")));
                else logger.LogInfo(Help);
                return;
            }
            if (args.Length == 1 && args[0] == "level")
            {
                logger.LogInfo("[DEBUG] Utility Sorcery level: " + skills.GetLevel(player).ToString(CultureInfo.InvariantCulture));
                return;
            }
            if (args.Length == 2 && args[0] == "xp"
                && float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var amount))
            {
                logger.LogInfo("[DEBUG] XP applied: " + skills.AddExperience(player, amount));
                return;
            }
            logger.LogInfo(Help);
        }
    }
}
