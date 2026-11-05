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
        public override string Help => SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.ConfigReloadHelp) + "\n"
            + SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.RunicDeerHelp) + "\n"
            + SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.DebugDreamHelp) + "\n" + SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.RunicBearHelp);
        internal ConfigReloadCommand(ConfigReloadService service, Creatures.RunicDeerDebug deer, Creatures.RunicBearDebug bear)
        { this.service = service; this.deer = deer; this.bear = bear; }
        public override void Run(string[] args)
        {
            if (args.Length > 0 && args[0] == "deer") { deer.Run(args); return; }
            if (args.Length > 0 && args[0] == "bear") { bear.Run(args); return; }
            if (args.Length > 0 && args[0] == "dream")
            {
                if (Dreams.DreamRoomShowroom.Current && Dreams.DreamRoomShowroom.Current.Command(args)) return;
                if (args.Length == 2) Dreams.DreamRunManager.Current?.DebugCommand(args[1]); return;
            }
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
