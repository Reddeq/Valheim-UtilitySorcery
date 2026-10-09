using Jotunn.Entities;
namespace ReddeqsUtilitySorcery.Dreams
{
    internal sealed class DreamDebugCommands : ConsoleCommand
    {
        public override string Name => "sorcery";
        public override string Help => "dream enter | exit | status | list | recover | create (diagnostics in BepInEx LogOutput.log; enter/list require server DreamDebugMode).";
        public override void Run(string[] args)
        {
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
