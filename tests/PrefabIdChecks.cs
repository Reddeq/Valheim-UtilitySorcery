using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ReddeqsUtilitySorcery.Core;

internal static class PrefabIdChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var groups = typeof(SorceryPrefabIds).GetNestedTypes(BindingFlags.Public);
        var ids = groups.SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()).ToArray();
        check(ids.Length == 12,
            "content catalog covers six items, three creatures, one status effect and two world/visual objects");
        check(typeof(SorceryPrefabIds.Items).GetFields().Length == 6,
            "exactly six inventory item IDs");
        check(ids.All(id => Regex.IsMatch(id, @"^ReddeqUS_(?:SE_)?[A-Z][A-Za-z0-9]*$")), "content IDs follow the approved naming convention");
        check(ids.Distinct(StringComparer.Ordinal).Count() == ids.Length, "content IDs are unique");
        check(ids.Select(id => id.GetStableHashCode()).Distinct().Count() == ids.Length, "content IDs have distinct real Valheim stable hashes");

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "ReddeqsUtilitySorcery.csproj"))) root = root.Parent;
        if (root == null) throw new InvalidOperationException("Run prefab source audit from the repository build output.");
        // Git does not track empty directories. A reused checkout may retain
        // directory shells after the dungeon files have been removed.
        var dungeonFiles = new[] { Path.Combine(root.FullName, "src", "Dreams"),
                Path.Combine(root.FullName, "assets", "dreams") }
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            .Select(file => Path.GetRelativePath(root.FullName, file))
            .OrderBy(file => file, StringComparer.Ordinal).ToArray();
        check(dungeonFiles.Length == 0,
            "standalone source and content trees contain no dungeon subsystem"
            + (dungeonFiles.Length == 0 ? "" : ": " + string.Join(", ", dungeonFiles)));
        check(!typeof(SorceryPrefabIds).Assembly.GetManifestResourceNames().Any(name =>
            name.IndexOf("Dream", StringComparison.OrdinalIgnoreCase) >= 0),
            "standalone DLL embeds no dungeon resources");
        var sources = Directory.GetFiles(Path.Combine(root.FullName, "src"), "*.cs", SearchOption.AllDirectories);
        var catalog = Path.GetFullPath(Path.Combine(root.FullName, "src", "Core", "SorceryPrefabIds.cs"));
        foreach (var file in sources)
        {
            var text = File.ReadAllText(file);
            if (!string.Equals(Path.GetFullPath(file), catalog, StringComparison.OrdinalIgnoreCase))
                check(!Regex.IsMatch(text, "\"ReddeqUS_[^\"]+\""), "content literals have one authoritative source: " + Path.GetRelativePath(root.FullName, file));
            // Match whole literals; protocol IDs are audited separately.
            check(!Regex.IsMatch(text, "\"(?:US_(?:EnchantedAntler|RunicClaw|RunicDeer|RunicBear|RunicBear_sleeping|RunicBearStone)|Reddeq_(?:SorcerersMark|SorcerersMark_Visual)|SorceryDreamPotion|RUS_DreamRoom_v1|SE_SorceryDreaming|ReddeqUS_EnchantedAntler)\""),
                "no obsolete content literals: " + Path.GetRelativePath(root.FullName, file));
        }
    }
}
