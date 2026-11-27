using Jotunn.Entities;
using ReddeqsUtilitySorcery.Localization;

namespace ReddeqsUtilitySorcery.Core
{
    internal sealed class ConfigReloadCommand : ConsoleCommand
    {
        private readonly ConfigReloadService service;
        private readonly Creatures.RunicDeerDebug deer;
        private readonly Creatures.RunicBearDebug bear;
        public override string Name => ModConstants.ConfigCommand;
        public override string Help => SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.ConfigReloadHelp)
            + "\n" + SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.AwakeningPathHelp)
            + (deer && bear ? "\n" + SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.RunicDeerHelp)
                + "\n" + SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.RunicBearHelp) : string.Empty);
        internal ConfigReloadCommand(ConfigReloadService service, Creatures.RunicDeerDebug deer, Creatures.RunicBearDebug bear)
        { this.service = service; this.deer = deer; this.bear = bear; }
        public override void Run(string[] args)
        {
            if (args.Length == 2 && args[0] == "awakening" && args[1] == "path")
            {
                var encounter = Progression.OdinAwakeningEncounter.Current;
                var started = encounter && encounter.StartTestPath(Player.m_localPlayer);
                if (Console.instance) Console.instance.Print(SorceryLocalization.Translate(started
                    ? SorceryLocalizationKeys.Commands.AwakeningPathStarted
                    : SorceryLocalizationKeys.Commands.AwakeningPathDenied));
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
