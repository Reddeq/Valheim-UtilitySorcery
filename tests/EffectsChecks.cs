using System;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

internal static class EffectsChecks
{
    private static void CheckTether(Action<bool, string> check)
    {
        var count = TelekinesisTetherMotion.PointCount;
        var motion = new TelekinesisTetherMotion();
        var a = Vector3.zero; var b = new Vector3(10, 0, 0);
        motion.Step(a, b, 0.016f);
        check(motion.Initialized && motion.Point(0) == a && motion.Point(count - 1) == b
            && Math.Abs(motion.Point(count / 2).y) < 0.001f, "Energy tether: capture initializes straight, with pinned endpoints");
        b.y = 4;
        motion.Step(a, b, 1f / 60f);
        var midpoint = motion.Point(count / 2);
        check(motion.Point(0) == a && motion.Point(count - 1) == b
            && midpoint.y < b.y * (count / 2f) / (count - 1),
            "Energy tether: moving endpoint is pinned while the center lags");
        var crossed = false;
        var target = b * ((count / 2) / (float)(count - 1));
        for (var i = 0; i < 240; i++)
        {
            motion.Step(a, b, 1f / 120f);
            if (motion.Point(count / 2).y > target.y + 0.01f) crossed = true;
        }
        check(crossed && (motion.Point(count / 2) - target).magnitude < 0.06f,
            "Energy tether: inertial overshoot settles after movement stops");
        foreach (var dt in new[] { 1f / 144f, 1f / 60f, 1f / 30f, 0.5f })
        {
            motion.Reset(); motion.Step(a, b, dt);
            for (var i = 0; i < 100; i++)
            {
                var end = new Vector3(10, (float)Math.Sin(i * 0.21) * 4f, 2);
                motion.Step(a, end, dt);
            }
            var bounded = true;
            for (var i = 0; i < count; i++)
            {
                var p = motion.Point(i);
                bounded &= TelekinesisTetherMotion.Valid(a, p);
            }
            check(bounded, "Energy tether: finite bounded points at frame dt=" + dt);
        }
        motion.Step(new Vector3(500, 0, 0), new Vector3(510, 0, 0), 0.016f);
        check(Math.Abs(motion.Point(count / 2).y) < 0.001f
            && motion.Point(0).x == 500, "Energy tether: teleport resets the shape");
        motion.Step(a, new Vector3(81, 0, 0), 0.016f);
        check(!motion.Initialized && !TelekinesisTetherMotion.Valid(a, new Vector3(float.NaN, 0, 0)),
            "Energy tether: invalid or distant endpoints hide and reset");
    }

    private static void CheckWrap(Action<bool, string> check)
    {
        var radii = TelekinesisWrapGeometry.Radii(new Vector3(3f, 0.25f, 0.06f));
        var axis = TelekinesisWrapGeometry.LongAxis(radii);
        var contact = TelekinesisWrapGeometry.ContactDirection(new Vector3(5, 2, 1), radii);
        var anchor = TelekinesisWrapGeometry.Surface(contact, radii);
        check(axis == Vector3.right && radii.x > radii.y && radii.y > radii.z,
            "Object wrap: long, thin geometry keeps distinct radii and chooses its long axis");
        var common = true; var onSurface = true;
        for (var s = 0; s < TelekinesisWrapGeometry.StrandCount; s++)
        {
            common &= (TelekinesisWrapGeometry.Surface(TelekinesisWrapGeometry.StrandDirection(contact, axis, s, 0, 7), radii) - anchor).magnitude < 0.0001f;
            for (var i = 0; i < TelekinesisWrapGeometry.PointCount; i++)
            {
                var d = TelekinesisWrapGeometry.StrandDirection(contact, axis, s, i / (float)(TelekinesisWrapGeometry.PointCount - 1), 3);
                var p = TelekinesisWrapGeometry.Surface(d, radii);
                var norm = System.Math.Pow(p.x / radii.x, 4) + System.Math.Pow(p.y / radii.y, 4) + System.Math.Pow(p.z / radii.z, 4);
                onSurface &= System.Math.Abs(norm - 1) < 0.001;
            }
        }
        check(common, "Object wrap: all three strands start at the same tether anchor");
        check(onSurface, "Object wrap: strands remain on the rounded envelope, including animation");
        var first = TelekinesisWrapGeometry.StrandDirection(contact, axis, 0, 1, 0);
        var second = TelekinesisWrapGeometry.StrandDirection(contact, axis, 1, 1, 0);
        check(Vector3.Dot(first, axis) > 0.8f && Vector3.Dot(second, axis) < -0.8f,
            "Object wrap: counter-wound strands reach opposite ends of elongated targets");
        var tiny = TelekinesisWrapGeometry.Radii(Vector3.zero);
        var pole = TelekinesisWrapGeometry.StrandDirection(Vector3.up, Vector3.up, 2, 0.5f, 0);
        check(tiny.x >= 0.065f && TelekinesisTetherMotion.Valid(Vector3.zero, pole) && pole.sqrMagnitude > 0.9f,
            "Object wrap: degenerate bounds and pole contact remain finite");
    }

    private static void CheckRuneBraid(Action<bool, string> check)
    {
        var roots = new Vector3[TelekinesisRuneBraidGeometry.StrandCount];
        var mask = new Color32[100];
        mask[2 * 10 + 1] = mask[8 * 10 + 5] = mask[2 * 10 + 8] = new Color32(255, 255, 255, 255);
        check(TelekinesisRuneBraidGeometry.FindRoots(mask, 10, 10, roots)
            && roots[0].x < 0 && roots[1].y > 0 && roots[2].x > 0,
            "Rune braid: source anchors are selected on actual opaque rune texels");
        check(!TelekinesisRuneBraidGeometry.FindRoots(new Color32[100], 10, 10, roots),
            "Rune braid: transparent texture falls back to original center");
        var center = Vector3.zero;
        var merge = TelekinesisRuneBraidGeometry.Merge(center, Vector3.forward * 10f, 0.25f);
        check(merge.z > 0.2f && merge.z < 0.85f
            && TelekinesisRuneBraidGeometry.Merge(center, Vector3.forward * 0.1f, 0.25f).z <= 0.031f,
            "Rune braid: junction scales with rune size and never overshoots a close object");
        var pinned = true; var finite = true;
        for (var s = 0; s < roots.Length; s++)
        {
            pinned &= TelekinesisRuneBraidGeometry.Point(roots[s], center, merge, Vector3.right, Vector3.up, 0.25f, s, 0f, 3f) == roots[s]
                && TelekinesisRuneBraidGeometry.Point(roots[s], center, merge, Vector3.right, Vector3.up, 0.25f, s, 1f, 3f) == merge;
            for (var i = 0; i < 24; i++)
                finite &= TelekinesisTetherMotion.Valid(center, TelekinesisRuneBraidGeometry.Point(roots[s], center, merge,
                    Vector3.right, Vector3.up, 0.25f, s, i / 23f, 3f));
        }
        check(pinned && finite, "Rune braid: all animated strands pin to their glyph roots and a shared junction");
        check((TelekinesisRuneBraidGeometry.Point(roots[0], center, merge, Vector3.right, Vector3.up, 0.25f, 0, 0.5f, 0f)
            - TelekinesisRuneBraidGeometry.Point(roots[0], center, merge, Vector3.right, Vector3.up, 0.25f, 0, 0.5f, 0.5f)).sqrMagnitude > 0.0001f,
            "Rune braid: animated interior winds while endpoints stay fixed");
    }

    private static void CheckShiftVisualCollector(Action<bool, string> check)
    {
        check(PlayerVisualCollector.IsEffectShaderName("Particles/Standard Unlit")
            && PlayerVisualCollector.IsEffectShaderName("Custom/Trail")
            && PlayerVisualCollector.IsEffectShaderName("Custom/Additive")
            && !PlayerVisualCollector.IsEffectShaderName("Custom/Armor")
            && !PlayerVisualCollector.IsEffectShaderName("Standard")
            && !PlayerVisualCollector.IsEffectShaderName(null),
            "Shift visuals: exclude effect shaders without discarding ordinary armor materials");
        check(PlayerVisualCollector.AcceptSourceBounds(true, float.PositiveInfinity)
            && !PlayerVisualCollector.AcceptSourceBounds(false, float.PositiveInfinity)
            && PlayerVisualCollector.AcceptSourceBounds(false, 0f),
            "Shift visuals: actor-rigged garments are not rejected by stale culling bounds");
        var actorCenter = Vector3.up;
        check(ShiftPoseBaker.ValidEquipmentPose(new Bounds(new Vector3(0f, .4f, 0f), new Vector3(.8f, 1.2f, .4f)), actorCenter)
            && ShiftPoseBaker.ValidEquipmentPose(new Bounds(new Vector3(0f, 1.1f, -.3f), new Vector3(1.2f, 1.6f, .4f)), actorCenter)
            && !ShiftPoseBaker.ValidEquipmentPose(new Bounds(Vector3.one * 100f, Vector3.one), actorCenter)
            && !ShiftPoseBaker.ValidEquipmentPose(new Bounds(actorCenter, Vector3.one * 20f), actorCenter),
            "Shift visuals: partial leg and cape poses are accepted, remote or huge poses are rejected");
        using var mod = AssemblyDefinition.ReadAssembly(typeof(SpectralShiftVfx).Assembly.Location);
        bool Calls(Type type, string method, string target, string declaring = null) =>
            mod.MainModule.GetType(type.FullName).Methods.Single(m => m.Name == method)
                .Body.Instructions.Any(i => i.Operand is MethodReference call && call.Name == target
                    && (declaring == null || call.DeclaringType.FullName == declaring));
        string collector = typeof(PlayerVisualCollector).FullName;
        check(Calls(typeof(SpectralShiftVfx), "Play", "Collect", collector)
            && Calls(typeof(SpectralShiftVfx), "BakeDepartureEcho", "Collect", collector)
            && Calls(typeof(OffensiveShiftPhantom), "Rebuild", "Collect", collector),
            "Shift visuals: departure/arrival, motion trail and targeting phantom use the same equipment collector");
        check(Calls(typeof(PlayerVisualCollector), "Collect", "GetComponentsInChildren")
            && Calls(typeof(PlayerVisualCollector), "Collect", "GetLODs")
            && Calls(typeof(PlayerVisualCollector), "Collect", "OwnedVisual")
            && Calls(typeof(PlayerVisualCollector), "Collect", "SourceMesh")
            && Calls(typeof(PlayerVisualCollector), "Collect", "IsEffect")
            && Calls(typeof(PlayerVisualCollector), "Collect", "AcceptSourceBounds")
            && Calls(typeof(PlayerVisualCollector), "Collect", "FirstVisibleLod"),
            "Shift visuals: nested geometry, LODs, ownership and effect exclusions are wired into the live collector");
        check(Calls(typeof(SpectralShiftVfx), "LateUpdate", "UpdateArrivalVisibility")
            && Calls(typeof(SpectralShiftVfx), "UpdateArrivalVisibility", "Visible", collector),
            "Shift visuals: moving shells follow the source visibility");
    }

    internal static void Run(Action<bool, string> check)
    {
        CheckShiftVisualCollector(check);
        CheckTether(check);
        CheckWrap(check);
        CheckRuneBraid(check);
        var origin = new Vector3(100f, 2f, -30f);
        var arrival = new Vector3(112f, 8f, -30f);
        check(ShiftEffectsValidation.Accept(10, 10, origin, origin, origin, 20f),
            "stationary defensive flicker is accepted by the existing owner-validated effects event");
        check(ShiftEffectsValidation.Accept(10, 10, origin, arrival, arrival, 20f),
            "combined Shift effects accept owner and actual ground/air positions");
        check(ShiftEffectsValidation.Accept(10, 10, origin, arrival, origin, 20f),
            "combined Shift effects tolerate character replication preceding teleport");
        check(!ShiftEffectsValidation.Accept(11, 10, origin, arrival, arrival, 20f),
            "combined Shift effects reject a different character owner");
        check(!ShiftEffectsValidation.Accept(10, 10, origin, new Vector3(float.NaN, 0, 0), arrival, 20f),
            "combined Shift effects reject non-finite arrival");
        check(!ShiftEffectsValidation.Accept(10, 10, origin, new Vector3(125f, 2f, -30f), arrival, 20f),
            "combined Shift effects reject pair exceeding Shift range");
        check(!ShiftEffectsValidation.Accept(10, 10, origin, arrival, new Vector3(1000, 0, 0), 20f),
            "combined Shift effects reject positions remote from character ZDO");
        foreach (var height in new[] { 3f, 6f, 9f, 12f, 15f })
        {
            var vertical = origin + Vector3.up * height;
            check(ShiftEffectsValidation.Accept(10, 10, origin, vertical, origin, 55)
                && ShiftEffectsValidation.Accept(10, 10, origin, vertical, vertical, 55),
                "vertical effects accept all progression heights before and after native position replication " + height);
        }
    }
}
