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
        private readonly LevelProgressionService upgrades;
        private readonly System.Func<Effects.CatsEyeScreen> catsEye;
        public override string Name => "rus_debug";
        public override string Help => Localization.SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.DebugSkillHelp)
            + "\nrus_debug catseye [on|off|toggle|auto|status]";

        public DebugSkillCommand(SkillService skills, ManualLogSource logger, SorceryPersistence progression, ProgressionService service, System.Func<bool> enabled, LevelProgressionService upgrades = null, System.Func<Effects.CatsEyeScreen> catsEye = null)
        {
            this.skills = skills;
            this.progression = progression;
            this.service = service;
            this.logger = logger;
            this.enabled = enabled;
            this.upgrades = upgrades;
            this.catsEye = catsEye;
        }

        public override void Run(string[] args)
        {
            if (args.Length > 0 && args[0] == "catseye")
            {
                string message;
                if (!enabled()) message = "Cat's Eye: debug commands disabled (Debug/EnableCommands).";
                else if (args.Length > 2) message = "Usage: rus_debug catseye [on|off|toggle|auto|status]";
                else
                {
                    var screen = catsEye?.Invoke();
                    message = screen ? screen.DebugCommand(args.Length == 1 ? "toggle" : args[1].ToLowerInvariant())
                        : "Cat's Eye: local graphics unavailable.";
                }
                if (Console.instance) Console.instance.Print(message);
                logger.LogInfo(message);
                return;
            }
            if (!enabled()) return;
            var player = Player.m_localPlayer;
            if (!player || !player.IsOwner())
            {
                logger.LogInfo("[DEBUG] No owned local player.");
                return;
            }

            // DebugMode is server-synced; local ownership alone is not admin permission.
            if (!service.CanDebug(player)) return;

            if (args.Length == 2 && args[0] == "fragments" && long.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var fragments))
            {
                logger.LogInfo("[DEBUG] Test fragments granted=" + (upgrades?.GrantDebugFragments(player, fragments) == true));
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
            if (TryParseSkillRequest(args, skills, out var abilityId, out var amount))
            {
                if (args[0] == "level")
                    logger.LogInfo("[DEBUG] " + abilityId + " level: " + skills.GetLevel(player, abilityId).ToString(CultureInfo.InvariantCulture));
                else if (args[0] == "progress")
                {
                    var native = skills.GetNativeProgress(player, abilityId);
                    if (native != null)
                        logger.LogInfo("[DEBUG] Native " + abilityId + ": level=" + native.m_level.ToString("R", CultureInfo.InvariantCulture)
                            + "; accumulator=" + native.m_accumulator.ToString("R", CultureInfo.InvariantCulture)
                            + "; totalProgress=" + skills.GetTotalProgress(native).ToString("R", CultureInfo.InvariantCulture));
                }
                else logger.LogInfo("[DEBUG] " + abilityId + " XP applied: " + skills.AddRawExperience(player, abilityId, amount));
                return;
            }
            logger.LogInfo(Help);
        }

        internal static bool TryParseSkillRequest(string[] args, SkillService skills, out string abilityId, out float amount)
        {
            abilityId = null;
            amount = 0;
            if (args == null || args.Length < 2 || skills.GetSkillType(args[1]) == global::Skills.SkillType.None) return false;
            if (args.Length == 2 && (args[0] == "level" || args[0] == "progress"))
            { abilityId = args[1]; return true; }
            if (args.Length != 3 || args[0] != "xp"
                || !float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out amount)
                || amount <= 0 || float.IsNaN(amount) || float.IsInfinity(amount)) return false;
            abilityId = args[1];
            return true;
        }
    }
}
