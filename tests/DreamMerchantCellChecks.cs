using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamMerchantCellChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var data = DreamMerchantCellVisual.Geometry();
        check(data.vertices.Length == 6 * DreamMerchantCellVisual.Segments && data.colors.Length == data.vertices.Length
            && data.uv.Length == data.vertices.Length && data.triangles.Length % 3 == 0,
            "Cell geometry has matching vertex, colour, UV and triangle data");
        check(data.triangles.All(i => i >= 0 && i < data.vertices.Length)
            && data.vertices.All(p => p.z == 0 && ((DreamPoint)p).Finite),
            "Decorative circle is a finite plane with valid mesh indices");
        check(data.colors.Take(DreamMerchantCellVisual.Segments).All(c => c.a > 0 && c.a < .05f)
            && data.colors.Skip(3 * DreamMerchantCellVisual.Segments).Take(DreamMerchantCellVisual.Segments).All(c => c.a == .6f)
            && data.colors.Skip(5 * DreamMerchantCellVisual.Segments).All(c => c.a == 0),
            "Cells have a faint transparent centre, visible rim and fully fading outer halo");
        foreach (bool compact in new[] { false, true })
        {
            float spacing = DreamMerchantPresentation.Spacing(compact);
            check(2 * DreamMerchantCellVisual.OuterRadius * DreamMerchantCellVisual.Scale(spacing, 1, 0) < spacing,
                "Even highlighted circles fit inside neighbouring cell spacing: compact=" + compact);
            check(DreamMerchantCellVisual.Scale(spacing, 0, 1) == 0
                && DreamMerchantCellVisual.Scale(spacing, 1, 0) > DreamMerchantCellVisual.Scale(spacing, 0, 0),
                "Hover slightly expands the frame; confirmed disappearance shrinks it to zero");
        }
        var idle = DreamMerchantCellVisual.Tint(0, 0); var hover = DreamMerchantCellVisual.Tint(1, 0);
        check(idle.a < 1 && hover.a < 1 && hover.a > idle.a && hover.b > idle.b,
            "Normal and highlighted rings remain translucent while hover increases brightness");
        check(DreamMerchantCellVisual.Tint(1, 1).a == 0,
            "Confirmed purchase fades the decorative frame completely");
        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamMerchantCellVisual).Assembly.Location);
        var cells = mod.MainModule.Types.Single(t => t.Name == "DreamMerchantCellVisual");
        var calls = cells.Methods.Concat(cells.NestedTypes.SelectMany(t => t.Methods)).Where(m => m.HasBody)
            .SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(!calls.Any(m => m.Name == "Instantiate" || m.Name == "AddComponent" && m is GenericInstanceMethod generic
            && generic.GenericArguments.Any(a => new[] { "Collider", "BoxCollider", "SphereCollider", "Light", "Rigidbody", "ZNetView", "ItemDrop" }.Contains(a.Name))),
            "Cell decoration never adds physics, lights, pickups or network objects");
        check(cells.Methods.Single(m => m.Name == "Dispose").Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
            .Count(m => m.Name == "Destroy") == 2,
            "The shared cell mesh and material are both released by their display owner");
    }
}
