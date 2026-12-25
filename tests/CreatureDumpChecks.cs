using System;
using System.Globalization;
using ReddeqsUtilitySorcery.Debugging;

internal static class CreatureDumpChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(CreatureDumpCommand.Row("Greyling", "a,b", "a\"b", null) == "\"Greyling\",\"a,b\",\"a\"\"b\",\"\"",
            "Creature dump: CSV quoting handles commas, quotes and empty fields");
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
            check(CreatureDumpCommand.Number(1.5f) == "1.5" && CreatureDumpCommand.Number(float.NaN) == "",
                "Creature dump: invariant numeric fields and missing invalid numbers");
        }
        finally { CultureInfo.CurrentCulture = old; }
        check(CreatureDumpCommand.Exclusion(false, false, true, true, false, 50) == ""
            && CreatureDumpCommand.Exclusion(false, true, true, true, false, 50) == "boss_faction"
            && CreatureDumpCommand.Exclusion(true, false, true, true, false, 10) == "player"
            && CreatureDumpCommand.Exclusion(false, false, false, true, false, 10) == "no_monster_ai"
            && CreatureDumpCommand.Exclusion(false, false, true, false, false, 10) == "no_root_rigidbody"
            && CreatureDumpCommand.Exclusion(false, false, true, true, true, 10) == "kinematic_prefab"
            && CreatureDumpCommand.Exclusion(false, false, true, true, false, 0) == "invalid_mass"
            && CreatureDumpCommand.Exclusion(false, false, true, true, false, 15000, "piece_TrainingDummy") == "training_dummy",
            "Creature dump: structural exclusion reasons distinguish eligible creatures");
    }
}
