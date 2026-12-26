using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    // One lease per player. Overlapping casts cannot stack or refresh its deadline.
    // Never alter persistent stats or velocity.
    internal sealed class CreatureSlowBindingsService : IDisposable
    {
        private static CreatureSlowBindingsService current;
        private sealed class Binding
        {
            internal Player Player;
            internal ZNetView View;
            internal long Until;
            internal CreatureSlowThreads Visual;
            internal CreatureSlowHum Hum;
            internal bool HumAttempted;
        }
        private readonly Dictionary<SEMan, Binding> leases = new Dictionary<SEMan, Binding>();
        private readonly List<SEMan> stale = new List<SEMan>();
        private readonly SorceryParticles particles;
        private readonly AbilityEffectDefinition palette;
        private readonly ManualLogSource log;
        private Harmony harmony;
        private bool visualFailed;
        internal bool Ready { get; private set; }

        internal CreatureSlowBindingsService(ManualLogSource log, AbilityEffectDefinition palette)
        {
            this.log = log; this.palette = palette; particles = new SorceryParticles(log);
            try
            {
                var walking = AccessTools.Method(typeof(Character), "UpdateWalking", new[] { typeof(float) });
                if (walking == null) throw new InvalidOperationException("Native walking routine missing.");
                harmony = new Harmony(ModConstants.PluginGuid + ".creatureslow");
                harmony.Patch(walking, transpiler: new HarmonyMethod(AccessTools.Method(
                    typeof(CreatureSlowBindingsService), nameof(Transpiler))) { priority = Priority.Low });
                current = this; Ready = true;
            }
            catch (Exception error)
            {
                harmony?.UnpatchSelf(); harmony = null;
                log.LogWarning("Creature slowing unavailable; native player movement remains active: " + error);
            }
        }

        // Same first-call boundary previously verified for Telekinetic Bindings.
        // Leave turn speed, dodge root motion, knockback and every other stat alone.
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var native = typeof(SEMan).GetMethod(nameof(SEMan.ApplyStatusEffectSpeedMods));
            var replacement = typeof(CreatureSlowBindingsService).GetMethod(nameof(WalkingSpeed),
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            if (native == null || replacement == null) throw new InvalidOperationException("Native speed signature missing.");
            int matches = 0;
            foreach (var instruction in code) if (instruction.Calls(native)) matches++;
            if (matches != 2) throw new InvalidOperationException("Expected native walking and rotation speed calls.");
            foreach (var instruction in code)
                if (instruction.Calls(native)) { instruction.opcode = OpCodes.Call; instruction.operand = replacement; break; }
            return code;
        }

        private static void WalkingSpeed(SEMan seman, ref float speed, Vector3 direction)
        {
            seman.ApplyStatusEffectSpeedMods(ref speed, direction);
            speed *= current?.Factor(seman) ?? 1f;
        }

        internal static long Now => ZNet.instance ? ZNet.instance.GetTime().Ticks : 0;
        private static bool Valid(Binding binding, long now) => now > 0 && now < binding.Until
            && binding.Player && binding.View && binding.View.IsValid() && !binding.Player.IsDead()
            && !binding.Player.IsTeleporting();

        private float Factor(SEMan seman)
        {
            if (!leases.TryGetValue(seman, out var binding) || !Valid(binding, Now)
                || !binding.View.IsOwner() || binding.Player.InDodge()) return 1f;
            return CreatureSlowRules.Factor;
        }

        internal bool IsBound(Player player, long now) => player && player.GetSEMan() is SEMan seman
            && leases.TryGetValue(seman, out var existing) && Valid(existing, now);

        internal void Apply(Player player, long stamp, long now)
        {
            long until = CreatureSlowRules.Deadline(stamp, now);
            if (!Ready || until == 0 || !player || player.IsDead() || player.IsTeleporting()) return;
            var view = player.GetComponent<ZNetView>();
            var seman = player.GetSEMan();
            if (!view || !view.IsValid() || seman == null) return;
            if (leases.TryGetValue(seman, out var binding) && !Valid(binding, now)) { Remove(seman); binding = null; }
            if (binding == null)
                leases[seman] = binding = new Binding { Player = player, View = view };
            binding.Until = CreatureSlowRules.AcceptDeadline(binding.Until, stamp, now);
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null
                || ZNet.instance && ZNet.instance.IsDedicated()) return;
            if (!binding.HumAttempted)
            {
                binding.HumAttempted = true;
                binding.Hum = CreatureSlowHum.Create(player, binding.Until, log);
            }
            if (binding.Hum) binding.Hum.Until = binding.Until;
            if (visualFailed || palette == null) return;
            try
            {
                if (!binding.Visual)
                {
                    var material = particles.TetherMaterial();
                    if (!material) return;
                    binding.Visual = player.gameObject.AddComponent<CreatureSlowThreads>();
                    binding.Visual.Initialize(player, material, palette);
                }
                binding.Visual.Until = binding.Until;
            }
            catch (Exception error)
            {
                if (binding.Visual) { binding.Visual.enabled = false; Object.Destroy(binding.Visual); }
                visualFailed = true;
                log.LogWarning("Creature slowing threads unavailable; slowdown remains active: " + error);
            }
        }

        internal void Prune(long now)
        {
            stale.Clear();
            foreach (var pair in leases) if (!Valid(pair.Value, now)) stale.Add(pair.Key);
            foreach (var key in stale) Remove(key);
        }
        private void Remove(SEMan key)
        {
            if (!leases.TryGetValue(key, out var binding)) return;
            leases.Remove(key);
            ReleasePresentation(binding);
        }
        private static void ReleasePresentation(Binding binding)
        {
            if (binding.Hum) binding.Hum.Close();
            if (binding.Visual) { binding.Visual.enabled = false; Object.Destroy(binding.Visual); }
        }
        internal void Clear()
        {
            foreach (var binding in leases.Values) ReleasePresentation(binding);
            leases.Clear(); stale.Clear();
        }
        public void Dispose()
        {
            Ready = false; if (current == this) current = null;
            Clear(); particles.Dispose(); harmony?.UnpatchSelf(); harmony = null;
        }
    }
}
