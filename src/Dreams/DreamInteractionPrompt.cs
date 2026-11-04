using System;
using System.Collections.Generic;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamInteractionPrompt
    {
        internal const string UsePrefix="[<color=yellow><b>$KEY_Use</b></color>] ";
        // Localize the whole hint so Valheim resolves keyboard/gamepad bindings too.
        internal static string Action(string token) => global::Localization.instance.Localize(UsePrefix+token);

        internal static string ResumeBed(string hover,string action) => ReplaceBedUseAction(hover,
            global::Localization.instance.Localize(UsePrefix),action);

        internal static string ReplaceBedUseAction(string hover,string prefix,string action)
        {
            if(string.IsNullOrEmpty(hover))return prefix+action;
            var lines=new List<string>();bool replaced=false;
            foreach(var line in hover.Split('\n'))
            {
                if(line.StartsWith(prefix,StringComparison.Ordinal))
                {
                    if(!replaced)lines.Add(prefix+action);
                    replaced=true;
                }
                else lines.Add(line);
            }
            if(!replaced)lines.Add(prefix+action);
            return string.Join("\n",lines);
        }
    }
}