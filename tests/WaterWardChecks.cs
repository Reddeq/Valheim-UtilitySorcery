using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;

internal static class WaterWardChecks
{
    internal static void Run(Action<bool, string> check)
    {
        const string id = "waterWard";
        const string tele = AbilityIds.Telekinesis;
        check(AbilityBalance.Supports(tele, id) && !AbilityBalance.Supports(AbilityIds.Shift, id)
            && !AbilityBalance.Supports(AbilityIds.Clairvoyance, id), "Ward: Telekinesis only");
        foreach (var (skill, expected) in new[] { (0f, 17f), (50f, 15.3f), (100f, 13.6f) })
        {
            var v = AbilityBalance.Calculate(tele, id, 0, skill);
            check(v.BaseReserve == 17 && Math.Abs(v.Reserve - expected) < .0001f && v.Cost == 0 && v.Drain == 0
                && v.Cooldown == 0, "Ward: skill-discounted reserve at " + skill);
        }
        var character = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        var oldSave = SorceryDataCodec.Serialize(character);
        check(!oldSave.Contains("waterWardVisual") && SorceryDataCodec.Deserialize(oldSave, out _).ShowWaterWardVisual,
            "Ward: legacy saves default to visible");
        character.waterWardVisual = false;
        check(!SorceryDataCodec.Copy(character).ShowWaterWardVisual, "Ward: disabled visuals persist per character");
        character.waterWardVisual = true;
        check(SorceryDataCodec.Copy(character).ShowWaterWardVisual, "Ward: visuals can be restored");
        WaterWardRuntimeChecks.Run(check);
        check(new TelekinesisAbility(null).Definition.Parameters.Count(p => p.Id == id) == 1,
            "Ward: one Telekinesis seal");
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "ReddeqsUtilitySorcery.csproj"))) root = root.Parent;
        check(root != null, "Ward: repository root");
        using var ru = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "Translations", "Russian", "abilities.json")));
        check(ru.RootElement.TryGetProperty("reddequs_modifier_water_ward_name", out var name)
            && name.GetString() == "Утиное перо"
            && ru.RootElement.TryGetProperty("reddequs_modifier_water_ward_description", out var description)
            && description.GetString() == "Магическое поле, постоянно отталкивающее влагу", "Ward: approved Russian copy");
        foreach (var (language, label) in new[] {
            ("Russian", "Показывать визуальный эффект"), ("English", "Show visual effect") })
        {
            using var ui = JsonDocument.Parse(File.ReadAllText(Path.Combine(root.FullName, "Translations", language, "ui.json")));
            check(ui.RootElement.GetProperty("reddequs_ui_water_ward_visual").GetString() == label,
                "Ward: localized visual switch " + language);
        }
        foreach (var (resource, file) in new[] {
            ("ReddeqsUtilitySorcery.Assets.surfaceglow", "assets/vfx/surfaceglow"),
            ("ReddeqsUtilitySorcery.Trance.modifiers.telekinesis.water_ward.png", "assets/ui/trance/modifiers/telekinesis/water_ward.png") })
        {
            using var stream = typeof(TelekinesisAbility).Assembly.GetManifestResourceStream(resource);
            check(stream != null, "Ward: embedded " + resource);
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            check(bytes.ToArray().SequenceEqual(File.ReadAllBytes(Path.Combine(root.FullName, file))),
                "Ward: exact payload " + resource);
        }
    }
}
