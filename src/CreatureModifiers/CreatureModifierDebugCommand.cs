using System;
using Jotunn.Entities;
using UnityEngine;

namespace ReddeqsUtilitySorcery.CreatureModifiers
{
    internal sealed class CreatureModifierDebugCommand : ConsoleCommand
    {
        private readonly Func<bool> enabled;
        internal CreatureModifierDebugCommand(Func<bool> enabled) { this.enabled = enabled; }
        public override string Name => "us_creature_modifier";
        public override string Help => "us_creature_modifier <add|remove|status> <shifted|slowing> (aim at a creature; debug mode)";
        public override void Run(string[] args)
        {
            if (enabled?.Invoke() != true) return;
            if (args.Length != 2 || (args[1] != "shifted" && args[1] != "slowing") || args[0] != "add" && args[0] != "remove" && args[0] != "status")
            { Print(Help); return; }
            var modifier = args[1] == "shifted" ? CreatureModifier.Shifted : CreatureModifier.Slowing;
            var player = Player.m_localPlayer; var camera = Utils.GetMainCamera();
            if (!player || !camera) return;
            var ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f));
            var hits = Physics.RaycastAll(ray.origin, ray.direction, 30f, Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Water"), QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            Character target = null;
            foreach (var hit in hits)
            {
                var character = hit.collider.GetComponentInParent<Character>();
                if (character == player) continue;
                target = character; break; // No assignment through walls.
            }
            if (!CreatureModifierSystem.ValidCharacter(target) || Vector3.Distance(player.transform.position, target.transform.position) > 30f)
            { Print("No creature in range."); return; }
            if (args[0] != "status" && !CreatureModifierSystem.TrySet(target, modifier, args[0] == "add"))
            { Print("Creature modifier: local network ownership required."); return; }
            Print(target.gameObject.name + ": " + args[1] + "=" + CreatureModifierRules.Has(CreatureModifierSystem.Flags(target), modifier));
        }
        private static void Print(string message) { if (Console.instance) Console.instance.Print(message); }
    }
}
