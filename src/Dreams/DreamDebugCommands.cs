using ReddeqsUtilitySorcery.Localization;
using Jotunn.Entities;
namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamDebugCommands : ConsoleCommand
    {
        public override string Name => "sorcery";
        public override string Help => Localization.SorceryLocalization.Translate(SorceryLocalizationKeys.Commands.DebugDreamHelp);
        public override void Run(string[] args)
        {
            if (DreamRunManager.Current && args.Length == 2 && args[0] == "dream")
            { DreamRunManager.Current.DebugCommand(args[1]); return; }
            var manager = DreamManager.Current;
            if (!manager || args.Length != 2 || args[0] != "dream") return;
            switch (args[1])
            {
                case "create": manager.CreateRooms(); break;
                case "enter": manager.RequestEnter(default, true); break;
                case "exit": manager.RequestExit(); break;
                case "recover": manager.Recover(); break;
                case "status": manager.Diagnostics(false); break;
                case "list": manager.Diagnostics(true); break;
            }
        }
    }
}
