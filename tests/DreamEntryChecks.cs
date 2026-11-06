using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamEntryChecks
{
    internal static void Run(Action<bool,string> check)
    {
        // Reproduce the floor reported by both timed-out entries in LogOutput.log.
        var saved = DreamPopulationChecks.Fixture<DreamRun>("DreamRun-v12");
        var layout = saved.layout;
        var content = saved.content;
        check(layout.rooms.Count == 22 && layout.rooms[0].room == "forestcrypt_room1",
            "Reported seed reproduces the 22-room floor with the new room start");
        // The smallest supported player radius is enough to intersect this loot's
        // .3m interaction sphere (.32m above its authored anchor).
        var nearby = content.finds.Where(f => f.room == 0).ToArray();
        bool overlaps = nearby.Any(f => {
            double dx=f.position.x-layout.spawn.x, dz=f.position.z-layout.spawn.z;
            double dy=f.position.y+.32-Math.Max(layout.spawn.y+.3,Math.Min(layout.spawn.y+1.5,f.position.y+.32));
            return dx*dx+dy*dy+dz*dz < .6*.6;
        });
        check(overlaps,"Reported seed places authored starting-room loot inside the spawn capsule");
        check(DreamCodec.Encode(content) == DreamCodec.Encode(DreamCodec.Copy(content)),
            "The saved floor content preserves its original loot positions");

        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamFloorPlanner).Assembly.Location);
        var update = mod.MainModule.Types.Single(t=>t.Name=="DreamContentView").Methods.Single(m=>m.Name=="Update");
        var layers = update.Body.Instructions.Where(i=>i.Operand is MethodReference m && m.Name=="NameToLayer")
            .Select(i=>i.Previous.Operand as string).ToArray();
        check(layers.SequenceEqual(new[]{"piece_nonsolid"}),
            "Loot uses non-solid interaction colliders, including previously saved finds near the spawn");
        var clearance = mod.MainModule.Types.Single(t=>t.Name=="DreamTeleportService").Methods.Single(m=>m.Name=="Clear");
        check(!clearance.Body.Instructions.Any(i=>Equals(i.Operand,"piece_nonsolid"))
            && clearance.Body.Instructions.Any(i=>Equals(i.Operand,"piece")),
            "Clearance excludes loot interactions while retaining structural collision checks");

        using var game = AssemblyDefinition.ReadAssembly(typeof(Player).Assembly.Location);
        var awake = game.MainModule.Types.Single(t=>t.Name=="Player").Methods.Single(m=>m.Name=="Awake");
        var maskEnd = awake.Body.Instructions.Single(i=>i.OpCode.Code==Mono.Cecil.Cil.Code.Stfld
            && i.Operand is FieldReference f && f.Name=="m_interactMask");
        var mask = awake.Body.Instructions.TakeWhile(i=>i!=maskEnd).Reverse()
            .TakeWhile(i=>i.OpCode.Code!=Mono.Cecil.Cil.Code.Stfld).Select(i=>i.Operand);
        check(mask.Contains("piece_nonsolid"),"Installed Valheim includes non-solid objects in the player's interaction mask");
    }
}
