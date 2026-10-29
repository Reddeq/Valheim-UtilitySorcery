using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ReddeqsUtilitySorcery.Core;

internal static class ShiftNamingChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var previousName = string.Concat("bl", "ink");
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "ReddeqsUtilitySorcery.csproj"))) root = root.Parent;
        if (root == null) throw new InvalidOperationException("Repository root not found for naming audit.");
        var files = Directory.GetFiles(root.FullName, "*", SearchOption.TopDirectoryOnly)
            .Where(file => Path.GetFileName(file) != "Build.local.props").ToList();
        foreach (var folder in new[] { "src", "tests", "assets", "docs", "Translations", "tools" })
            files.AddRange(Directory.GetFiles(Path.Combine(root.FullName, folder), "*", SearchOption.AllDirectories)
                .Where(file => !Path.GetRelativePath(root.FullName, file).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj")));
        var textExtensions = new HashSet<string>(new[] { ".cs", ".csproj", ".md", ".json", ".ps1", ".cfg", ".props", ".example", ".txt", ".xml", ".meta" }, StringComparer.OrdinalIgnoreCase);
        var oldPaths = files.Where(file => Path.GetRelativePath(root.FullName, file).Contains(previousName, StringComparison.OrdinalIgnoreCase)).ToArray();
        check(oldPaths.Length == 0, "all maintained filenames and folders use the current teleport name");
        var oldText = files.Where(file => textExtensions.Contains(Path.GetExtension(file))
            && File.ReadAllText(file).Contains(previousName, StringComparison.OrdinalIgnoreCase)).ToArray();
        check(oldText.Length == 0, "all maintained source, translations, generators and documentation use the current teleport name: "
            + string.Join(", ", oldText.Select(file => Path.GetRelativePath(root.FullName, file))));
        check(AbilityIds.Shift == "shift" && ModifierIds.AirShift == "airShift"
            && SorceryPrefabIds.Items.TremblingDust == "ReddeqUS_TremblingDust", "ability, modifier and Trembling Dust identities use the current catalog");
        check(!typeof(ModConstants).Assembly.GetManifestResourceNames().Any(name => name.Contains(previousName, StringComparison.OrdinalIgnoreCase)),
            "compiled mod contains no resources with the previous teleport name");
    }
}
