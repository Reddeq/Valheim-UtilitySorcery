using ReddeqsUtilitySorcery.Core;
using System;
using ReddeqsUtilitySorcery.Abilities.Shift;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Equipment
{
    // Reads owner-published facts only, including on remote characters. No food,
    // inventory, skill, or progression traversal in the rendering refresh.
    internal sealed class PassiveShiftIndicatorAdapter
    {
        private readonly Player player;
        private readonly ZNetView view;
        internal PassiveShiftIndicatorAdapter(Player player, ZNetView view)
        { this.player = player; this.view = view; }

        internal PassiveEffectState Read()
        {
            if (!player || player.IsDead() || !view || !view.IsValid()) return PassiveEffectState.Disabled;
            var zdo = view.GetZDO();
            return PassiveShiftIndicatorState.Resolve(
                zdo.GetInt(SorceryZdoKeys.DefensiveShift.PassiveIndicator, 0),
                zdo.GetLong(SorceryZdoKeys.DefensiveShift.Cooldown, 0) / (double)TimeSpan.TicksPerSecond,
                DefensiveShiftController.Now);
        }

        internal void Refresh(PassiveEffectOrbitController orbit)
        {
            if (orbit == null) return;
            orbit.SetState(ModifierIds.PassiveDefensiveShift, new Color(164f / 255f, 117f / 255f, 1f), Read());
            var state = player && !player.IsDead() && view && view.IsValid()
                ? view.GetZDO().GetInt(SorceryZdoKeys.Recall.Indicator) : 0;
            orbit.SetState(ModifierIds.Recall, new Color(85f / 255f, 207f / 255f, 1f), state == 2
                ? PassiveEffectState.Ready : state == 1 ? PassiveEffectState.Unavailable : PassiveEffectState.Disabled);
        }
    }
}
