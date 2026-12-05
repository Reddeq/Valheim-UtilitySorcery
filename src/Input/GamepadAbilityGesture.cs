using System;
using ReddeqsUtilitySorcery.Core;

namespace ReddeqsUtilitySorcery.Input
{
    [Flags]
    internal enum GamepadAbilityButton { None = 0, Switch = 1, Use = 2, Alternate = 4 }

    internal sealed class GamepadAbilityGesture
    {
        private GamepadAbilityButton previous, commands;
        private string ability;
        private bool useAccepted, acceptsAlternate;

        internal GamepadAbilityButton Captured { get; private set; }
        internal bool ModifierHeld { get; private set; }
        internal bool UseHeld { get; private set; }
        internal bool AlternateAvailable => ModifierHeld && UseHeld && acceptsAlternate;

        internal void Sample(GamepadAbilityButton held, bool block, bool enabled, string selectedAbility)
        {
            var pressed = held & ~previous;
            previous = held;
            // Keep ownership through release, including a later vanilla read in the other update phase.
            Captured &= ~pressed;
            ModifierHeld = enabled && block;
            if (!enabled) commands = GamepadAbilityButton.None;
            if (!ModifierHeld || ability != selectedAbility) CancelUse();
            ability = selectedAbility;
            if (!ModifierHeld) return;

            if ((pressed & GamepadAbilityButton.Switch) != 0)
            {
                CancelUse();
                Captured |= pressed & (GamepadAbilityButton.Switch | GamepadAbilityButton.Use);
                commands |= GamepadAbilityButton.Switch;
                return;
            }
            if ((pressed & GamepadAbilityButton.Use) != 0)
            {
                useAccepted = true;
                acceptsAlternate = selectedAbility == AbilityIds.Shift || selectedAbility == AbilityIds.Telekinesis;
                Captured |= GamepadAbilityButton.Use;
                commands |= GamepadAbilityButton.Use;
            }
            UseHeld = useAccepted && (held & GamepadAbilityButton.Use) != 0;
            if (UseHeld && acceptsAlternate && (pressed & GamepadAbilityButton.Alternate) != 0)
            {
                CancelUse();
                Captured |= GamepadAbilityButton.Alternate;
                commands |= GamepadAbilityButton.Alternate;
            }
            if (!UseHeld) useAccepted = acceptsAlternate = false;
        }

        internal void CommitHold() => acceptsAlternate = false;

        internal void CancelUse()
        {
            useAccepted = acceptsAlternate = UseHeld = false;
            commands &= ~(GamepadAbilityButton.Use | GamepadAbilityButton.Alternate);
        }

        internal GamepadAbilityButton TakeCommands()
        {
            var result = commands;
            commands = GamepadAbilityButton.None;
            return result;
        }
    }
}
