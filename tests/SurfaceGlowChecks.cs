using System;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;

internal static class SurfaceGlowChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var hold = new object(); var suspension = new object(); var recall = new object();
        var first = new SurfaceGlowLifetime(); var second = new SurfaceGlowLifetime();
        first.Begin(hold); first.Begin(hold); first.Begin(suspension);
        second.Begin(recall);
        first.Tick(0.125f, 0.125f); second.Tick(0.125f, 0.125f);
        check(first.Reasons == 2 && first.Alpha == 0.5f, "Surface Glow: duplicate reason is idempotent; fade-in takes 0.25 s");
        first.Tick(0.25f, 0.125f); second.Tick(0.25f, 0.125f);
        check(first.Alpha == 1 && second.Alpha == 1, "Surface Glow: two simultaneous objects reach full strength independently");
        first.End(hold); first.Tick(0.3f, 0.05f);
        check(first.Alpha == 1 && first.Reasons == 1, "Surface Glow: ending hold retains suspension without flicker");
        first.End(suspension); first.Tick(0.45f, 0.15f);
        check(Math.Abs(first.Alpha - 0.5f) < 0.0001f && second.Alpha == 1 && !second.Finished,
            "Surface Glow: releasing one object cannot fade another object's Recall");
        var before = first.Alpha; first.Begin(hold);
        check(first.Alpha == before, "Surface Glow: reacquire during fade preserves current opacity");
        first.Tick(0.575f, 0.125f);
        check(first.Alpha == 1 && first.Reasons == 1, "Surface Glow: reacquire fades back in on the same lifetime");
        first.End(new object()); first.End(hold, true); first.End(hold);
        first.Tick(0.755f, 0.18f);
        check(first.Finished && first.Reasons == 0, "Surface Glow: throw fades quickly; stale/duplicate disposal cannot extend it");
        second.End(recall); second.Tick(0.9f, 0.3f);
        check(second.Finished, "Surface Glow: final catch/cancel ends remaining reason and releases the entry");
        var instant = new SurfaceGlowLifetime();
        instant.Flash(10);
        check(instant.Alpha == 1 && !instant.Finished && instant.Reasons == 0,
            "Surface Glow: instantaneous Quick Throw is visible without a held frame or physical target");
        instant.Tick(10.05f, 0.05f);
        check(instant.Alpha == 1, "Surface Glow: launch flash has a short visible plateau");
        instant.Tick(10.11f, 0.01f);
        check(instant.Alpha > 0 && instant.Alpha < 1, "Surface Glow: launch flash enters bounded fade");
        instant.Tick(10.4f, 0.29f);
        check(instant.Finished, "Surface Glow: detached launch flash expires automatically");
        for (var i = 0; i < 1000; i++)
        { first.Begin(hold); first.Tick(i + 20, 0.25f); first.End(hold); first.Tick(i + 21, 0.3f); }
        check(first.Finished && first.Reasons == 0, "Surface Glow: repeated captures leave no reasons behind");

        Config(check);
        using var module = ModuleDefinition.ReadModule(typeof(SurfaceGlowLifetime).Assembly.Location);
        TypeDefinition Type(string name) => module.Types.Single(t => t.Name == name);
        MethodReference[] Calls(TypeDefinition type) => type.Methods.Where(m => m.HasBody)
            .SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MethodReference>().ToArray();
        var old = Type("TelekinesisVFXController"); var oldCalls = Calls(old);
        check(!old.NestedTypes.Any(t => t.Name == "HighlightSlot")
            && !oldCalls.Any(m => m.Name is "GetPropertyBlock" or "SetPropertyBlock" or "SetColor")
            && !old.Fields.Any(f => f.FieldType.Name == "Light"),
            "Surface Glow: old emission, saved material blocks and fallback light are completely removed");
        var system = Type("SurfaceGlowSystem"); var entry = system.NestedTypes.Single(t => t.Name == "Entry");
        check(system.Methods.Single(m => m.IsConstructor && !m.IsStatic).Body.Instructions
                .Any(i => i.OpCode.Code == Mono.Cecil.Cil.Code.Stsfld && i.Operand is FieldReference f && f.Name == "onPreCull")
            && system.Methods.Single(m => m.Name == "Dispose").Body.Instructions
                .Any(i => i.OpCode.Code == Mono.Cecil.Cil.Code.Stsfld && i.Operand is FieldReference f && f.Name == "onPreCull")
            && !system.Methods.Single(m => m.Name == "TickCore").Body.Instructions
                .Any(i => i.Operand is MethodReference m && m.Name == "Draw")
            && system.Methods.Single(m => m.Name == "RenderCamera").Body.Instructions
                .Any(i => i.Operand is MethodReference m && m.Name == "Draw"),
            "Surface Glow: per-camera rendering samples the late pose and unsubscribes on shutdown");
        var calls = Calls(system).Concat(Calls(entry)).ToArray();
        check(calls.Any(m => m.Name == "DrawMesh") && calls.Any(m => m.Name == "BakeMesh")
            && !calls.Any(m => m.Name is "set_material" or "set_materials" or "SetPropertyBlock" or "AddComponent"),
            "Surface Glow: extra mesh passes support skinned meshes without original-material writes or physical components");
        check(!calls.Any(m => m.Name is "InvokeRoutedRPC" or "SetOwner" or "AddForce" or "MovePosition" or "UseEitr"),
            "Surface Glow: renderer never changes network ownership, physics or costs");
        check(Calls(Type("RecallItemVfx")).Any(m => m.DeclaringType.Name == "SurfaceGlowSystem" && m.Name == "Begin")
            && oldCalls.Any(m => m.DeclaringType.Name == "SurfaceGlowSystem" && m.Name == "Begin"),
            "Surface Glow: Recall and ordinary/preparing/instant throws share the same controller");
        check(Calls(Type("TelekinesisNetworkManager")).Any(m => m.DeclaringType.Name == "AbilityEffectEvents" && m.Name == "Emit")
            && Type("SorceryEffectSystem").Methods.Single(m => m.Name == "OnEvent").Body.Instructions
                .Any(i => i.Operand is MethodReference m && m.Name == "ObserveRemote"),
            "Surface Glow: authoritative lease delivery also triggers observation so a short remote throw is not lost between polls");
        check(system.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .Any(i => i.Operand is FieldReference field && field.Name == "Leases")
            && Calls(system).Any(m => m.Name == "get_DataRevision"),
            "Surface Glow: local and remote suspension observe actual replicated leases and revision/ownership checks");
        var dispose = system.Methods.Single(m => m.Name == "Dispose");
        check(dispose.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "Unload"
                && i.Previous?.OpCode.Code == Mono.Cecil.Cil.Code.Ldc_I4_1)
            && Calls(entry).Any(m => m.Name == "Destroy"),
            "Surface Glow: shared bundle and owned snapshot/skinned meshes have cleanup paths");
        using var resource = typeof(SurfaceGlowLifetime).Assembly.GetManifestResourceStream("ReddeqsUtilitySorcery.Assets.surfaceglow");
        var header = new byte[7];
        check(resource != null && resource.Read(header, 0, header.Length) == 7 && System.Text.Encoding.ASCII.GetString(header) == "UnityFS",
            "Surface Glow: compiled Unity AssetBundle is embedded in the shipped DLL");
    }

    private static void Config(Action<bool, string> check)
    {
        var directory = Path.Combine(Path.GetTempPath(), "SurfaceGlowChecks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            SorceryEffectConfig Read(string contents)
            {
                var path = Path.Combine(directory, Guid.NewGuid() + ".cfg");
                File.WriteAllText(path, "[SorceryEffects]\n" + contents);
                return new SorceryEffectConfig(new ConfigFile(path, false) { SaveOnConfigSet = false });
            }
            var defaults = Read("");
            check(defaults.ObjectOverlayEnabled.Value && Math.Abs(defaults.ObjectOverlayIntensity.Value - 0.8f) < 0.001f
                && defaults.ObjectOverlayOpacity.Value == 0.16f && defaults.ObjectOverlayPulse.Value == 0.08f,
                "Surface Glow: moderate independent intensity/opacity/pulse defaults");
            var disabled = Read("ObjectHighlight = 0");
            check(!disabled.ObjectOverlayEnabled.Value, "Surface Glow: old highlight-off configuration remains disabled");
            var old = Read("ObjectHighlight = 0.3");
            check(Math.Abs(old.ObjectOverlayIntensity.Value - 1.6f) < 0.001f,
                "Surface Glow: legacy custom brightness migrates to the new intensity");
            var explicitNew = Read("ObjectHighlight = 0\nObjectOverlayEnabled = true\nObjectOverlayIntensity = 1.2\nObjectOverlayOpacity = 0.1\nObjectOverlayPulse = 0");
            check(explicitNew.ObjectOverlayEnabled.Value && explicitNew.ObjectOverlayIntensity.Value == 1.2f
                && explicitNew.ObjectOverlayOpacity.Value == 0.1f && explicitNew.ObjectOverlayPulse.Value == 0,
                "Surface Glow: explicit new settings win over legacy keys without coupling intensity and opacity");
            check(ConfigReloadValidation.Timing(defaults.ObjectOverlayEnabled.Definition) == ConfigApplyTiming.Immediate
                && ConfigReloadValidation.Timing(defaults.ObjectOverlayOpacity.Definition) == ConfigApplyTiming.Immediate,
                "Surface Glow: client settings apply live");
            check(!ConfigReloadValidation.Valid(defaults.ObjectOverlayIntensity, float.NaN)
                && !ConfigReloadValidation.Valid(defaults.ObjectOverlayOpacity, float.PositiveInfinity),
                "Surface Glow: hot reload rejects invalid numeric settings");
        }
        finally { Directory.Delete(directory, true); }
    }
}
