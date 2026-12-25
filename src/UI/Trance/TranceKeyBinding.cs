using System;
using System.Collections.Generic;
using System.Linq;
using ReddeqsUtilitySorcery.Input;
using ReddeqsUtilitySorcery.Localization;
using BepInEx.Configuration;
using UnityEngine;

namespace ReddeqsUtilitySorcery.UI
{
    // Only poll physical keys and optional mouse buttons while rebinding is armed.
    // Escape, standalone modifiers and the menu's left/right clicks remain reserved.
    internal static class TranceKeyBinding
    {
        private static readonly KeyCode[] Modifiers =
        {
            KeyCode.LeftControl, KeyCode.RightControl, KeyCode.LeftShift, KeyCode.RightShift,
            KeyCode.LeftAlt, KeyCode.RightAlt
        };
        private static readonly KeyCode[] MainKeys = BuildMainKeys();

        private static KeyCode[] BuildMainKeys()
        {
            var keys = new List<KeyCode>();
            void AddRange(KeyCode first, KeyCode last)
            {
                for (int i = (int)first; i <= (int)last; i++) keys.Add((KeyCode)i);
            }
            AddRange(KeyCode.A, KeyCode.Z);
            AddRange(KeyCode.Alpha0, KeyCode.Alpha9);
            AddRange(KeyCode.F1, KeyCode.F12);
            AddRange(KeyCode.Keypad0, KeyCode.KeypadEquals);
            AddRange(KeyCode.UpArrow, KeyCode.PageDown);
            keys.AddRange(new[] { KeyCode.Space, KeyCode.Tab, KeyCode.Return, KeyCode.Backspace,
                KeyCode.Delete, KeyCode.BackQuote, KeyCode.Minus, KeyCode.Equals, KeyCode.LeftBracket,
                KeyCode.RightBracket, KeyCode.Backslash, KeyCode.Semicolon, KeyCode.Quote,
                KeyCode.Comma, KeyCode.Period, KeyCode.Slash,
                KeyCode.Mouse2, KeyCode.Mouse3, KeyCode.Mouse4 });
            return keys.ToArray();
        }

        internal static bool TryCapture(Func<KeyCode, bool> down, Func<KeyCode, bool> held,
            out KeyboardShortcut shortcut)
        {
            foreach (var key in MainKeys)
            {
                if (!down(key)) continue;
                var modifiers = new List<KeyCode>();
                foreach (var modifier in Modifiers)
                    if (held(modifier)) modifiers.Add(modifier);
                shortcut = new KeyboardShortcut(key, modifiers.ToArray());
                return true;
            }
            shortcut = KeyboardShortcut.Empty;
            return false;
        }

        internal static string Display(KeyboardShortcut shortcut)
        {
            int button = GameplayShortcut.MouseButtonIndex(shortcut.MainKey);
            if (button < 0) return shortcut.ToString();
            // Show the physical, one-based mouse button number in cards and tutorials.
            var name = SorceryLocalization.Format(SorceryLocalizationKeys.UI.MarkMouseButton, button + 1);
            return string.Join(" + ", shortcut.Modifiers.Select(modifier => modifier.ToString()).Concat(new[] { name }));
        }

        // The permissive gameplay shortcut matcher can fire both bindings even when
        // their required modifiers differ. Require different physical main keys.
        internal static bool Conflicts(KeyboardShortcut candidate, KeyboardShortcut other) =>
            candidate.MainKey == other.MainKey;
    }
}
