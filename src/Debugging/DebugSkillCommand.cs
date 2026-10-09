using System.Globalization;
using BepInEx.Logging;
using Jotunn.Entities;
using ReddeqsUtilitySorcery.Skills;
using ReddeqsUtilitySorcery.Progression;

namespace ReddeqsUtilitySorcery.Debugging
{
    internal sealed class DebugSkillCommand : ConsoleCommand
    {
        private readonly SorceryPersistence progression;
        private readonly SkillService skills;
        private readonly ManualLogSource logger;
        public override string Name => "rus_debug";
        public override string Help => "[DEBUG] rus_debug level | progress | progression | xp <positive amount> | air on | air off | air status; output in BepInEx log.";

        public DebugSkillCommand(SkillService skills, ManualLogSource logger, SorceryPersistence progression)
        {
            this.skills = skills;
            this.progression = progression;
            this.logger = logger;
        }

        public override void Run(string[] args)
        {
            var player = Player.m_localPlayer;
            if (!player || !player.IsOwner())
            {
                logger.LogInfo("[DEBUG] No owned local player.");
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
                    logger.LogInfo("[DEBUG] Saved Air Blink: " + progression.AllowsAirBlink(player));
                else if (args[1] == "on" || args[1] == "off")
                    logger.LogInfo("[DEBUG] Air Blink saved: " + progression.SetAirBlink(player, args[1] == "on"));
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
