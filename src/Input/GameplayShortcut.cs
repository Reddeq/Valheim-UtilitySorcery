using System;
using BepInEx.Configuration;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Input
{
    public static class GameplayShortcut
    {
        public static bool ModifiersHeld(KeyboardShortcut shortcut,Func<KeyCode,bool> keyHeld)
        { foreach(var modifier in shortcut.Modifiers)if(!keyHeld(modifier))return false;return true; }
        // KeyboardShortcut.IsDown rejects unrelated held keys, including movement.
        // Gameplay actions require their own keys but allow other inputs concurrently.
        public static bool IsDown(KeyboardShortcut shortcut, Func<KeyCode, bool> keyDown, Func<KeyCode, bool> keyHeld)
        {
            if (shortcut.MainKey == KeyCode.None || !keyDown(shortcut.MainKey)) return false;
            foreach (var modifier in shortcut.Modifiers)
                if (!keyHeld(modifier)) return false;
            return true;
        }
    }
}
