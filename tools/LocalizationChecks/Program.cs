using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

var root = Path.GetFullPath(args.Length == 0 ? "." : args[0]);
var errors = 0;
var warnings = 0;
void Error(string message) { Console.WriteLine("ERROR: " + message); errors++; }
void Warning(string message) { Console.WriteLine("WARNING: " + message); warnings++; }
var languages = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
var formats = new Dictionary<(string Language, string Key), HashSet<int>>();
var translations = Path.Combine(root, "Translations");
if (!Directory.Exists(translations)) { Error("Translations directory not found: " + translations); return 1; }
foreach (var directory in Directory.GetDirectories(translations).Order(StringComparer.Ordinal))
{
    var language = Path.GetFileName(directory);
    var values = new Dictionary<string, string>(StringComparer.Ordinal);
    languages.Add(language, values);
    foreach (var file in Directory.GetFiles(directory, "*.json").Order(StringComparer.Ordinal))
    {
        try
        {
            // Enumerate properties instead of deserializing a dictionary: duplicate JSON
            // properties must remain visible, including duplicates across category files.
            using var json = JsonDocument.Parse(File.ReadAllText(file, new UTF8Encoding(false, true)));
            if (json.RootElement.ValueKind != JsonValueKind.Object) { Error(file + ": expected a flat object."); continue; }
            foreach (var entry in json.RootElement.EnumerateObject())
            {
                var context = language + "/" + Path.GetFileName(file) + ": " + entry.Name;
                if (!Regex.IsMatch(entry.Name, "^(us_|rus_)[A-Za-z0-9_]+$")) Error(context + ": invalid key (no $, use us_; rus_ is retained for compatibility).");
                if (entry.Value.ValueKind != JsonValueKind.String) { Error(context + ": expected a string value."); continue; }
                var value = entry.Value.GetString()!;
                if (!values.TryAdd(entry.Name, value)) Error(context + ": duplicate key in this language.");
                if (string.IsNullOrWhiteSpace(value)) Error(context + ": empty translation.");
                try
                {
                    CompositeFormat.Parse(value);
                    var indices = new HashSet<int>();
                    for (var i = 0; i < value.Length; i++)
                    {
                        if (value[i] != '{') continue;
                        if (i + 1 < value.Length && value[i + 1] == '{') { i++; continue; }
                        var match = Regex.Match(value[(i + 1)..], @"^\s*(\d+)");
                        if (match.Success) indices.Add(int.Parse(match.Groups[1].Value));
                        i = value.IndexOf('}', i);
                    }
                    formats[(language, entry.Name)] = indices;
                }
                catch (FormatException exception) { Error(context + ": invalid format: " + exception.Message); }
            }
        }
        catch (Exception exception) when (exception is JsonException or IOException or DecoderFallbackException)
        { Error(file + ": " + exception.Message); }
    }
    Console.WriteLine(language + ": " + values.Count + " keys.");
}
if (!languages.TryGetValue("English", out var english) || english.Count == 0)
{ Error("English translations are required."); english ??= new Dictionary<string, string>(); }
if (!languages.ContainsKey("Russian")) Warning("Russian directory is missing.");
foreach (var (language, values) in languages)
{
    if (language == "English") continue;
    foreach (var (key, value) in values)
    {
        if (!english.ContainsKey(key)) Error(language + ": " + key + " has no English translation.");
        else if (formats.TryGetValue(("English", key), out var expected)
            && formats.TryGetValue((language, key), out var actual) && !expected.SetEquals(actual))
            Error(language + ": " + key + " uses different argument indices than English.");
    }
    if (language == "Russian")
        foreach (var key in english.Keys.Where(key => !values.ContainsKey(key))) Warning("Russian: missing " + key + " (English fallback).");
}
var source = Path.Combine(root, "src");
if (!Directory.Exists(source)) Error("Source directory not found: " + source);
else
    foreach (var file in Directory.GetFiles(source, "*.cs", SearchOption.AllDirectories))
        foreach (Match match in Regex.Matches(File.ReadAllText(file), @"\$(?:us_|rus_)[A-Za-z0-9_]+"))
        {
            var key = match.Value[1..];
            if (!english.ContainsKey(key)) Error(Path.GetRelativePath(root, file) + ": referenced " + key + " has no English translation.");
        }
Console.WriteLine($"Localization validation: {errors} error(s), {warnings} warning(s).");
return errors == 0 ? 0 : 1;
