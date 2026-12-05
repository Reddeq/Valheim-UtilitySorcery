using System;
using System.Linq;
using BepInEx.Configuration;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;

internal static class ShockwaveChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var state = new ShockwaveState();
        ShockwaveEvent Event(ShockwaveAction action, Vector3 position = default, Guid operation = default) =>
            new ShockwaveEvent(operation == Guid.Empty ? Guid.NewGuid() : operation, position, Vector3.forward, action);
        foreach (var action in new[] { ShockwaveAction.ImpulseProjectile, ShockwaveAction.TelekinesisThrow, ShockwaveAction.QuickThrow })
        {
            var message = Event(action); state.Clear();
            check(state.Admit(message, Vector3.zero, 0) == 0 && state.Admit(message, Vector3.zero, 0.05f) == -1
                && state.Slots.Count(s => s.Active) == 1, "Shockwave: one " + action + "; repeated local/network callback cannot duplicate it");
            state.Tick(0.3f);
            check(state.Slots.All(s => !s.Active) && state.Admit(message, Vector3.zero, 0.31f) == -1,
                "Shockwave: " + action + " expires, but repeated phase/revision cannot reopen it");
        }
        foreach (var action in new[] { ShockwaveAction.CreaturePush, ShockwaveAction.CreaturePull })
        {
            state.Clear(); var message = Event(action); var profile = ShockwaveProfile.For(action);
            check(state.Admit(message, Vector3.zero, 0) == 0 && state.Admit(message, Vector3.zero, .1f) == -1,
                "Creature force: confirmed " + action + " wave is admitted once");
            check(profile.Radius > 2 && profile.Travel(action, profile.Duration, 22) == 5
                && profile.Travel(action, profile.Duration, 2) == 2,
                "Creature force: broad, directional wave moves within bounded separation");
            check(action == ShockwaveAction.CreaturePush
                ? profile.RadiusFactor(action, 0) < profile.RadiusFactor(action, profile.Duration)
                : profile.RadiusFactor(action, 0) > profile.RadiusFactor(action, profile.Duration),
                "Creature force: Push expands, Pull contracts");
            state.Tick(profile.Duration + .01f);
            check(state.Slots.All(s => !s.Active), "Creature force: wave expires");
        }
        var payment = new ImpulsePayment(); var concentration = 20f; var messageId = Guid.NewGuid(); var committedWaves = 0;
        void Enhance(ImpulsePayment receipt, bool fail = false)
        {
            var committed = receipt.TryApply(10, () => concentration, cost => concentration -= cost, cost => concentration += cost,
                () => { if (fail) throw new InvalidOperationException("test rollback"); }, () => { });
            if (committed && state.Admit(Event(ShockwaveAction.ImpulseProjectile, operation: messageId), Vector3.zero, 1) >= 0) committedWaves++;
        }
        state.Clear(); Enhance(payment); Enhance(payment);
        check(committedWaves == 1 && concentration == 10, "Shockwave: real Impulse payment confirms exactly one launch, including repeated Setup");
        concentration = 9; Enhance(new ImpulsePayment());
        check(committedWaves == 1 && concentration == 9, "Shockwave: insufficient Concentration does not produce a wave");
        concentration = 20; try { Enhance(new ImpulsePayment(), true); } catch (InvalidOperationException) { }
        check(committedWaves == 1 && concentration == 20, "Shockwave: failed enhancement/refund does not produce a wave");

        var now = TimeSpan.FromDays(40).Ticks;
        check(ShockwaveState.Fresh(now, now) && ShockwaveState.Fresh(now - TimeSpan.FromMilliseconds(650).Ticks, now),
            "Shockwave: current and bounded delayed launch receipts can be observed");
        check(!ShockwaveState.Fresh(now - TimeSpan.FromSeconds(1).Ticks, now)
            && !ShockwaveState.Fresh(now - TimeSpan.FromHours(1).Ticks, now)
            && !ShockwaveState.Fresh(now + TimeSpan.FromSeconds(1).Ticks, now)
            && !ShockwaveState.Fresh(0, now) && !ShockwaveState.Fresh(now, 0),
            "Shockwave: old flight, late join/reconnect, missing and future receipts cannot create a delayed wave");
        var operationId = Guid.NewGuid().ToString("N");
        check(ShockwaveLaunch.Matches(operationId, operationId, ShockwaveAction.TelekinesisThrow, 1, now, now, out _)
            && !ShockwaveLaunch.Matches(Guid.NewGuid().ToString("N"), operationId, ShockwaveAction.TelekinesisThrow, 1, now, now, out _)
            && !ShockwaveLaunch.Matches(operationId, operationId, ShockwaveAction.QuickThrow, 1, now, now, out _)
            && !ShockwaveLaunch.Matches(operationId, operationId, ShockwaveAction.TelekinesisThrow, 1, now - TimeSpan.FromSeconds(1).Ticks, now, out _),
            "Shockwave: actual receipt validation binds remote object launch to exact lease, action and fresh timestamp");
        check(ShockwaveLaunch.Matches(null, operationId, ShockwaveAction.ImpulseProjectile, 0, now, now, out _)
            && !ShockwaveLaunch.Matches(null, Guid.Empty.ToString("N"), ShockwaveAction.ImpulseProjectile, 0, now, now, out _),
            "Shockwave: Impulse observes its object receipt without accepting an empty operation ID");
        state.Clear();
        for (var i = 0; i < ShockwaveState.Capacity; i++) state.Admit(Event(ShockwaveAction.QuickThrow, new Vector3(i + 2, 0, 0)), Vector3.zero, 0);
        check(state.Slots.Count(s => s.Active) == 16 && state.Admit(Event(ShockwaveAction.QuickThrow, new Vector3(30, 0, 0)), Vector3.zero, 0) == -1,
            "Shockwave: full pool rejects a farther wave and stays at 16 slots");
        var farthest = state.Slots[15].Event;
        check(state.Admit(Event(ShockwaveAction.TelekinesisThrow, new Vector3(1, 0, 0)), Vector3.zero, 0) == 15
            && state.Admit(farthest, Vector3.zero, 0.1f) == -1,
            "Shockwave: nearest event replaces the farthest; an evicted operation cannot replay");
        check(state.Admit(Event(ShockwaveAction.QuickThrow, new Vector3(61, 0, 0)), Vector3.zero, 0) == -1,
            "Shockwave: events beyond 60 m have no visual slot");
        state.Tick(0.3f);
        var slots = state.Slots.ToArray();
        for (var i = 1; i <= 500; i++)
        { state.Admit(Event(ShockwaveAction.TelekinesisThrow), Vector3.zero, i); state.Tick(i + 0.3f); }
        check(state.Slots.All(s => !s.Active) && state.Slots.SequenceEqual(slots),
            "Shockwave: 500 sequential launches reuse the same slots without accumulating active effects");
        var old = Event(ShockwaveAction.QuickThrow); state.Admit(old, Vector3.zero, 501); state.Cancel();
        check(state.Slots.All(s => !s.Active) && state.Admit(old, Vector3.zero, 501.1f) == -1,
            "Shockwave: live Off cancels active waves without replaying the same fresh receipt after re-enable");
        state.Clear();
        check(state.Slots.All(s => !s.Active) && state.Admit(old, Vector3.zero, 0) == 0,
            "Shockwave: world/character/shutdown reset clears slots and replay state");
        check(!ShockwaveState.Valid(default) && !ShockwaveState.Valid(new ShockwaveEvent(Guid.NewGuid(), Vector3.zero, Vector3.zero, ShockwaveAction.QuickThrow))
            && !ShockwaveState.Valid(new ShockwaveEvent(Guid.NewGuid(), new Vector3(float.NaN, 0, 0), Vector3.forward, ShockwaveAction.QuickThrow))
            && !ShockwaveState.Valid(new ShockwaveEvent(Guid.NewGuid(), Vector3.zero, Vector3.forward, (ShockwaveAction)50)),
            "Shockwave: absent identity, direction, non-finite coordinates and invalid action are rejected");
        foreach (var value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f, 0f })
            check(!ShockwaveState.Enabled(true, ShockwaveQuality.High, value) && ShockwaveState.Clamp(value, 0, 2) == 0,
                "Shockwave: invisible/invalid intensity has no visual resources: " + value);
        check(!ShockwaveState.Enabled(false, ShockwaveQuality.High, 1) && !ShockwaveState.Enabled(true, ShockwaveQuality.Off, 1)
            && ShockwaveState.Enabled(true, ShockwaveQuality.Low, 1) && ShockwaveState.Clamp(float.MaxValue, 0, 2) == 2,
            "Shockwave: master/Off gates and bounded live intensity are independent of action");
        check(ShockwaveState.Mode(ShockwaveQuality.High, false) == ShockwaveQuality.Low
            && ShockwaveState.Mode(ShockwaveQuality.High, true) == ShockwaveQuality.High
            && ShockwaveState.Mode(ShockwaveQuality.Low, true) == ShockwaveQuality.Low
            && ShockwaveState.Mode(ShockwaveQuality.Off, true) == ShockwaveQuality.Off,
            "Shockwave: missing shader falls back explicitly; Low/Off never force distortion");
        var normal = ShockwaveProfile.For(ShockwaveAction.TelekinesisThrow); var quick = ShockwaveProfile.For(ShockwaveAction.QuickThrow);
        check(quick.Radius < normal.Radius && quick.Compression < normal.Compression && quick.Strength > normal.Strength,
            "Shockwave: Quick Throw is smaller, sharper and stronger than the ordinary throw");
        foreach (var action in new[] { ShockwaveAction.ImpulseProjectile, ShockwaveAction.TelekinesisThrow, ShockwaveAction.QuickThrow })
        {
            var profile = ShockwaveProfile.For(action);
            check(profile.Gain(profile.Duration) == 0 && profile.Gain(float.NaN) == 0 && profile.Gain(float.PositiveInfinity) == 0,
                "Shockwave: " + action + " envelope ends at zero and never emits NaN/Infinity");
            check(profile.Expansion(0) < profile.Expansion(profile.Duration / 2) && profile.Expansion(profile.Duration) == 1,
                "Shockwave: " + action + " expands monotonically to its profile radius");
        }
        var file = new ConfigFile(System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid() + ".cfg"), false) { SaveOnConfigSet = false };
        var settings = new SorceryEffectConfig(file);
        ConfigBindings.EffectsVolume(file).Value = 0; settings.Particles.Value = 0;
        check(settings.ShockwaveEnabled.Value && settings.ShockwaveIntensity.Value == 1 && settings.ShockwaveQuality.Value == ShockwaveQuality.High
            && ShockwaveState.Enabled(settings.ShockwaveEnabled.Value, settings.ShockwaveQuality.Value, settings.ShockwaveIntensity.Value),
            "Shockwave: defaults enabled/1/High; muted SFX and disabled particles do not disable shockwaves");
        ConfigBindings.ReduceScreenEffects(file).Value = true;
        check(settings.ShockwaveQuality.Value == ShockwaveQuality.Low, "Shockwave: reduced screen effects select non-refractive presentation");
        settings.ShockwaveQuality.Value = ShockwaveQuality.Off;
        check(!ShockwaveState.Enabled(settings.ShockwaveEnabled.Value, settings.ShockwaveQuality.Value, settings.ShockwaveIntensity.Value),
            "Shockwave: internal Off remains honored with reduced screen effects");
        Integration(check);
    }
    private static void Integration(Action<bool, string> check)
    {
        using var module = ModuleDefinition.ReadModule(typeof(ModConstants).Assembly.Location);
        TypeDefinition Type(string name) => module.Types.Single(t => t.Name == name);
        MethodDefinition Method(string type, string name) => Type(type).Methods.Single(m => m.Name == name);
        MethodReference[] Calls(MethodDefinition method) => method.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        var launch = Calls(Method("TelekinesisThrowController", "Launch"));
        var publish = Array.FindIndex(launch, c => c.DeclaringType.Name == "ShockwaveLaunch" && c.Name == "Publish");
        check(publish > Array.FindIndex(launch, c => c.Name == "ApplyImpulse")
            && launch.Count(c => c.DeclaringType.Name == "ShockwaveLaunch") == 1,
            "Shockwave: actual compiled throw publishes once after physical application, shared by normal and Quick Throw");
        check(!Calls(Method("QuickThrowSession", "FixedTick")).Any(c => c.DeclaringType.Name == "ShockwaveLaunch")
            && !Calls(Method("SorceryEffectSystem", "OnEvent")).Any(c => c.DeclaringType.Name == "ShockwaveLaunch"),
            "Shockwave: QuickThrown/Thrown/preparation events are not second local launch sites");
        var impulse = Calls(Method("ImpulseService", "TryEnhance"));
        check(Array.FindIndex(impulse, c => c.DeclaringType.Name == "ShockwaveLaunch") > Array.FindIndex(impulse, c => c.Name == "TryApply")
            && impulse.Count(c => c.DeclaringType.Name == "ShockwaveLaunch") == 1,
            "Shockwave: actual Impulse service publishes only from its existing committed branch after payment");
        var observer = Calls(Method("ShockwaveLaunch", "Observe"));
        check(observer.Any(c => c.Name == "Matches") && !observer.Any(c => c.Name == "get_transform"),
            "Shockwave: remote observation requires timestamp and reads saved launch pose rather than a flying object's transform");
        var play = Calls(Method("TelekinesisShockwaveVfx", "Play"));
        check(Array.FindIndex(play, c => c.Name == "Enabled") < Array.FindIndex(play, c => c.Name == "EnsureResources")
            && !play.Any(c => c.DeclaringType.Name is "Material" or "Mesh" or "Texture2D"),
            "Shockwave: disabled settings are checked before lazy visual allocation; individual launches allocate no material/mesh/texture");
        var all = Type("TelekinesisShockwaveVfx").Methods.Where(m => m.HasBody).SelectMany(Calls).ToArray();
        check(all.Count(c => c.DeclaringType.Name == "GameObject" && c.Name == ".ctor") == 1
            && all.OfType<GenericInstanceMethod>().Count(c => c.Name == "AddComponent" && c.GenericArguments.Any(a => a.Name == "MeshRenderer")) == 1
            && !all.Any(c => c.DeclaringType.Name == "Shader" && c.Name == "Find")
            && !all.Any(c => c.Name is "Render" or "ReadPixels" or "FindObjectsOfType" or "SetGlobalFloat"),
            "Shockwave: native material clone and batched mesh need no Shader.Find, scene search or custom screen copies/global parameters");
        check(!all.Any(c => c.DeclaringType.Namespace == "ReddeqsUtilitySorcery.Audio" || c.DeclaringType.Name == "AbilityEffectEvents"),
            "Shockwave: VFX playback has no SFX/audio event dependency");
        check(Calls(Method("TelekinesisShockwaveVfx", "Shutdown")).Any(c => c.Name == "Clear")
            && Calls(Method("TelekinesisShockwaveVfx", "Clear")).Count(c => c.Name == "Destroy") == 6
            && Calls(Method("TelekinesisShockwaveVfx", "Clear")).Any(c => c.DeclaringType.Name == "ShockwaveState" && c.Name == "Clear"),
            "Shockwave: actual shutdown clears slots and destroys batch, mesh, both cloned materials and both textures");
        check(Method("ShockwaveLaunch", "Publish").Body.ExceptionHandlers.Any(h => h.CatchType?.FullName == "System.Exception"),
            "Shockwave: cosmetic publication failures cannot reject/roll back successful gameplay");
    }
}
