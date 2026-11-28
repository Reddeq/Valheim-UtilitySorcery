using Jotunn.Entities;
using ReddeqsUtilitySorcery.Localization;

namespace ReddeqsUtilitySorcery.Core
{
    internal sealed class ConfigReloadCommand : ConsoleCommand
    {
        private readonly ConfigReloadService service;
        private readonly Progression.ProgressionService progression;
        private readonly Creatures.RunicDeerDebug deer;
        private readonly Creatures.RunicBearDebug bear;
        public override string Name => ModConstants.ConfigCommand;
        public override string Help => SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.ConfigReloadHelp)
            + "\n" + SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.AwakeningPathHelp)
            + "\n" + SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.AwakeningResetHelp)
            + "\n" + SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.AnomalyDebugHelp)
            + (deer && bear ? "\n" + SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.RunicDeerHelp)
                + "\n" + SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.RunicBearHelp) : string.Empty);
        internal ConfigReloadCommand(ConfigReloadService service, Creatures.RunicDeerDebug deer, Creatures.RunicBearDebug bear, Progression.ProgressionService progression)
        { this.service = service; this.deer = deer; this.bear = bear; this.progression = progression; }
        public override void Run(string[] args)
        {
            if (args.Length == 2 && args[0] == "awakening" && args[1] == "reset")
            {
                var player = Player.m_localPlayer;
                if (!progression.RequestDebug(player, Progression.DebugProgressionOperation.ResetAwakening))
                    if (Console.instance) Console.instance.Print(SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.AwakeningResetDenied));
                return;
            }
            if (args.Length == 2 && args[0] == "awakening" && args[1] == "path")
            {
                var encounter = Progression.OdinAwakeningEncounter.Current;
                var started = encounter && encounter.StartTestPath(Player.m_localPlayer);
                if (Console.instance) Console.instance.Print(SorceryLocalization.Translate(started
                    ? SorceryLocalizationKeys.Commands.AwakeningPathStarted
                    : SorceryLocalizationKeys.Commands.AwakeningPathDenied));
                return;
            }
            if (args.Length > 0 && args[0] == "anomaly")
            {
                string action = args.Length == 3 && args[1] == "spawn" && args[2] == "hidden" ? "spawn"
                    : args.Length == 3 && args[1] == "spawn" && args[2] == "spatial" ? "spatial"
                    : args.Length == 2 && (args[1] == "clear" || args[1] == "status") ? args[1] : null;
                if (action == null)
                {
                    if (Console.instance) Console.instance.Print(SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.AnomalyDebugHelp));
                    return;
                }
                var manager = Anomalies.AnomalyManager.Current;
                if (!manager || !manager.DebugCommand(Player.m_localPlayer, action))
                    if (Console.instance) Console.instance.Print(SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.AnomalyDebugDenied));
                return;
            }
            if (deer && args.Length > 0 && args[0] == "deer") { deer.Run(args); return; }
            if (bear && args.Length > 0 && args[0] == "bear") { bear.Run(args); return; }
            if (args.Length != 2 || args[0] != "config" || args[1] != "reload")
            {
                if (Console.instance) Console.instance.Print(Help);
                return;
            }
            var result = service.Reload(true) ? SorceryLocalizationKeys.Commands.ConfigReloadSuccess : SorceryLocalizationKeys.Commands.ConfigReloadFailure;
            if (Console.instance) Console.instance.Print(SorceryLocalization.Translate(result));
        }
    }
}
