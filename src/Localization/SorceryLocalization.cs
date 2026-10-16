using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using BepInEx.Logging;
using Jotunn.Entities;
using Jotunn.Managers;

namespace ReddeqsUtilitySorcery.Localization
{
    internal static class SorceryLocalization
    {
        private static CustomLocalization localization;
        private static ManualLogSource logger;
        private static readonly HashSet<string> reported = new HashSet<string>(StringComparer.Ordinal);
        // Valheim snapshots Help during command registration and exposes no public
        // description refresh API. Read only its verified registry, without patching help.
        private static readonly FieldInfo consoleCommands = typeof(Terminal).GetField("commands",
            BindingFlags.Static | BindingFlags.NonPublic);

        internal static void Initialize(ManualLogSource log)
        {
            logger = log;
            // Jotunn loads Translations/{Language}/*.json in its Start into this same
            // mod-owned instance. Do not parse or load the files a second time.
            localization = LocalizationManager.Instance.GetLocalization();
            LocalizationManager.OnLocalizationAdded += Refresh;
        }

        internal static void Refresh()
        {
            if (localization == null || localization.GetTranslations("English").Count == 0) return;
            if (consoleCommands?.GetValue(null) is Dictionary<string, Terminal.ConsoleCommand> commands)
            {
                foreach (var command in CommandManager.Instance.CustomCommands)
                    if (command.SourceMod.GUID == Core.ModConstants.PluginGuid
                        && commands.TryGetValue(command.Name, out var registered)) registered.Description = command.Help;
            }
            else Report("console-api", "Console command registry unavailable; localized help will refresh on console recreation.");

            // Inspect token constants once per language refresh, never in gameplay loops.
            foreach (var type in new[] { typeof(Core.ModConstants), typeof(Core.SorceryText), typeof(Dreams.DreamIds), typeof(Progression.EarlyProgressionIds) })
                foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    if (field.IsLiteral && field.FieldType == typeof(string)
                        && field.GetRawConstantValue() is string token && token.StartsWith("$", StringComparison.Ordinal)
                        && !localization.Contains("English", token))
                        Report("missing:" + token, "Missing English localization token: " + token);
        }

        internal static void Shutdown()
        {
            LocalizationManager.OnLocalizationAdded -= Refresh;
            localization = null;
            logger = null;
            reported.Clear();
        }

        internal static string Translate(string token)
        {
            if (string.IsNullOrEmpty(token)) return string.Empty;
            if (!token.StartsWith("$", StringComparison.Ordinal)) return token;
            var translated = localization?.TryTranslate(token);
            if (translated != null && translated != token && translated != "[" + token + "]"
                && translated != "[" + token.Substring(1) + "]") return translated;
            Report("missing:" + token, "Missing localization token: " + token);
            return "[" + token.Substring(1) + "]";
        }

        internal static string Format(string token, params object[] arguments)
        {
            var template = Translate(token);
            try { return string.Format(CultureInfo.CurrentCulture, template, arguments); }
            catch (FormatException error)
            {
                Report("format:" + token + ":" + template, "Invalid localization format for " + token + ": " + error.Message);
                // A user-edited translation must not break an item tooltip or UI action.
                if (localization != null
                    && localization.GetTranslations("English").TryGetValue(token.TrimStart('$'), out var fallback))
                {
                    try { return string.Format(CultureInfo.CurrentCulture, fallback, arguments); }
                    catch (FormatException fallbackError)
                    {
                        Report("fallback:" + token + ":" + fallback,
                            "Invalid English localization format for " + token + ": " + fallbackError.Message);
                    }
                }
                return "[" + token.TrimStart('$') + "]";
            }
        }

        private static void Report(string id, string message)
        {
            if (reported.Add(id)) logger?.LogWarning(message);
        }
    }
}
