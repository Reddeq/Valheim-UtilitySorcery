using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamArenaPedestalChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(DreamArenaPedestal.Prefab == "blackmarble_base_1", "Arena exits use the selected vanilla marble plinth");
        var min = DreamFloorPlanner.P(-1.3f, -.4f, .2f); var max = DreamFloorPlanner.P(.7f, 1.6f, 1.2f);
        var top = DreamFloorPlanner.P(-.8f, 1.6f, .7f);
        var size = DreamFloorPlanner.Sub(max, min); var scale = DreamArenaPedestal.Scale(size);
        float ground = -.1f; var offset = DreamArenaPedestal.Offset(min, top, scale, ground);
        check(Math.Abs(size.y * scale.y - .8f) < .00001f
            && Math.Abs(size.x * scale.x - 1.2f) < .00001f && size.z * scale.z <= 1.2f,
            "Offset native mesh fits an 0.8 m high pedestal with at most 1.2 m footprint");
        check(Math.Abs(top.x * scale.x + offset.x) < .00001f
            && Math.Abs(top.z * scale.z + offset.z) < .00001f
            && Math.Abs(min.y * scale.y + offset.y - ground) < .00001f,
            "Asymmetric plinth is centered by its usable top and its base rests on the arena surface");
        check(Math.Abs(DreamArenaPedestal.Lift(0, .1f) - .7f) < .00001f
            && Math.Abs(.1f + DreamArenaPedestal.Lift(0, .1f) - DreamArenaPedestal.Height) < .00001f
            && Math.Abs(2.3f + DreamArenaPedestal.Lift(2, 2.3f) - 2.8f) < .00001f,
            "Visual lift accounts for the existing anchor-to-ground offset without moving the saved anchor");
        foreach (var bad in new[] { DreamFloorPlanner.P(0, 1, 1), DreamFloorPlanner.P(1, -1, 1), DreamFloorPlanner.P(float.NaN, 1, 1) })
        {
            try { DreamArenaPedestal.Scale(bad); throw new Exception("Invalid pedestal bounds accepted"); }
            catch (ArgumentOutOfRangeException) { check(true, "Invalid native pedestal bounds fail closed"); }
        }
        try { DreamArenaPedestal.Lift(float.NaN, 0); throw new Exception("Invalid ground accepted"); }
        catch (ArgumentOutOfRangeException) { check(true, "Invalid pedestal ground fails closed"); }
        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamArenaPedestal).Assembly.Location);
        MethodReference[] Calls(MethodDefinition method) => method.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        var helper = mod.MainModule.Types.Single(t => t.Name == "DreamArenaPedestal");
        var mount = helper.Methods.Single(m => m.Name == "Mount");
        check(Calls(mount).Any(m => m.DeclaringType.Name == "DreamGeometry" && m.Name == "Project")
            && !helper.Methods.Where(m => m.HasBody).SelectMany(Calls).Any(m => m.Name == "Instantiate"
                || new[] { "ZDO", "ZNetView", "WearNTear", "Piece", "Rigidbody" }.Contains(m.DeclaringType.Name)),
            "Pedestal reuses script-free geometry and never creates a native gameplay/network piece");
        check(!helper.Methods.Any(m => m.Name == "Update" || m.Name == "LateUpdate")
            && !helper.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Select(i => i.Operand)
                .OfType<FieldReference>().Any(f => f.DeclaringType.Name == "DreamFloorLayout"),
            "Pedestal has no frame loop and does not change saved layout fields");
        var arena = mod.MainModule.Types.Single(t => t.Name == "DreamArenaGeometry");
        var builderCalls = arena.NestedTypes.SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(Calls).ToArray();
        check(builderCalls.Count(m => m.DeclaringType.Name == "DreamArenaPedestal" && m.Name == "Mount") == 2,
            "Arena construction mounts the descent candle and milestone wake totem separately");
        var dungeon = mod.MainModule.Types.Single(t => t.Name == "DreamRoom");
        check(!dungeon.Methods.Where(m => m.HasBody).SelectMany(Calls).Any(m => m.DeclaringType.Name == "DreamArenaPedestal"),
            "Dungeon marker presentation is unaffected");
        var spin = mod.MainModule.Types.Single(t => t.Name == "DreamWakeTotem").Methods.Single(m => m.Name == "Spin");
        check(spin.Body.Instructions.Select(i => i.Operand).OfType<FieldReference>().Any(f => f.Name == "visual")
            && !Calls(spin).Any(m => m.DeclaringType.Name == "DreamArenaPedestal"),
            "Wake spin still rotates only the totem visual, independently of the fixed pedestal");
    }
}
