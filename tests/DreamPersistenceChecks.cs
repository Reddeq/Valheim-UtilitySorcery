using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;

internal static class DreamPersistenceChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var run = new DreamRun { id = Guid.NewGuid().ToString("N"), world = 100, player = 200, slot = 0,
            character = new DreamCharacterState { inventory = "AQID", health = 25, maxHealth = 25, stamina = 50, maxStamina = 50 } };
        DreamPersistence.ValidateRun(run);
        var encoded = DreamCodec.Encode(run);
        var restored = DreamCodec.Decode<DreamRun>(encoded);
        check(restored.id == run.id && restored.character.inventory == run.character.inventory, "Dream checkpoint round trip keeps identity and separate inventory");
        restored.character.health = 10;
        check(run.character.health == 25, "Dream checkpoint copy has no mutable character alias");
        ExpectFailure(() => DreamCodec.Decode<DreamRun>(encoded.Replace("1|", "9|")), check, "Unknown dream envelope version rejected");
        var damaged = encoded.Substring(0, encoded.Length - 4) + "AAAA";
        ExpectFailure(() => DreamCodec.Decode<DreamRun>(damaged), check, "Dream checksum rejects changed bytes");
        run.version = 99;
        ExpectFailure(() => DreamPersistence.ValidateRun(run), check, "Future dream schema rejected"); run.version = 1;
        run.character.health = float.NaN;
        ExpectFailure(() => DreamPersistence.ValidateRun(run), check, "Nonfinite dream resources rejected"); run.character.health = 25;
        var directory = Path.Combine(Path.GetTempPath(), "UtilitySorcery-DreamChecks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "run");
        try
        {
            DreamCodec.AtomicWrite(path, run, DreamPersistence.ValidateRun);
            run.checkpoint++;
            DreamCodec.AtomicWrite(path, run, DreamPersistence.ValidateRun);
            check(DreamCodec.Decode<DreamRun>(File.ReadAllText(path + ".bak")).checkpoint == 0, "Atomic dream replacement retains previous checkpoint");
            run.character.health = -1;
            ExpectFailure(() => DreamCodec.AtomicWrite(path, run, DreamPersistence.ValidateRun), check, "Invalid state cannot overwrite committed dream data");
            check(DreamCodec.Decode<DreamRun>(File.ReadAllText(path)).checkpoint == 1, "Rejected write leaves committed dream checkpoint unchanged");
            File.WriteAllText(path, "corrupt diagnostic data"); run.character.health = 25;
            ExpectFailure(() => DreamCodec.AtomicWrite(path, run, DreamPersistence.ValidateRun), check, "Corrupt committed dream data preserved for diagnosis");
            check(File.ReadAllText(path) == "corrupt diagnostic data", "Recovery never silently replaces corrupt data");
        }
        finally { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
        using var native = AssemblyDefinition.ReadAssembly(typeof(Player).Assembly.Location);
        var player = native.MainModule.Types.Single(t => t.Name == "Player");
        var save = player.Methods.Single(m => m.Name == "Save");
        var operands = save.Body.Instructions.Select(i => i.Operand).OfType<MemberReference>().ToArray();
        check(operands.OfType<FieldReference>().Count(f => f.Name == "m_inventory") == 1
            && operands.OfType<FieldReference>().Count(f => f.Name == "m_foods") == 2, "Installed Player.Save matches validated inventory and food projection");
        check(operands.OfType<MethodReference>().Count(m => new[] {"GetHealth", "GetMaxHealth", "GetStamina", "GetMaxStamina", "GetEitr", "GetMaxEitr"}.Contains(m.Name)) == 6,
            "Installed Player.Save matches all six resource projections");
        check(operands.OfType<MethodReference>().Any(m => m.DeclaringType.Name == "Skills" && m.Name == "Save"), "Native skills remain part of ordinary character serialization");
        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamCodec).Assembly.Location);
        var context = mod.MainModule.Types.Single(t => t.Name == "DreamCharacterContext");
        check(!context.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MethodReference>()
            .Any(m => m.DeclaringType.Name == "Player" && m.Name == "Load"), "Dream context never restores an old full Player.Load snapshot");
        var progression = new ReddeqsUtilitySorcery.Progression.PlayerSorceryData { version = 5, fragments = 7 };
        DreamRewardService.Credit(progression, run.id, 3);
        check(progression.fragments == 10 && progression.dreamRewardReceipts.Single() == run.id, "Dream balance and receipt commit in the same progression value");
        progression = ReddeqsUtilitySorcery.Progression.SorceryDataCodec.Copy(progression);
        DreamRewardService.Credit(progression, run.id, 3);
        check(progression.fragments == 10 && progression.dreamRewardReceipts.Count == 1, "Payout retry after serialization does not duplicate Fragments");
        DreamRewardService.Credit(progression, Guid.NewGuid().ToString("N"), 2);
        check(progression.fragments == 12 && progression.dreamRewardReceipts.Count == 2, "Different RunId can settle independently");
        var settlement = mod.MainModule.Types.Single(t => t.Name == "DreamRewardService").Methods.Single(m => m.Name == "Settle");
        var calls = settlement.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(calls.Any(m => m.DeclaringType.Name == "Skills" && m.Name == "OnDeath") && calls.Any(m => m.DeclaringType.Name == "Skills" && m.Name == "Clear"),
            "Dream death uses native skill penalty and native reset difficulty branch");
        check(!calls.Any(m => m.DeclaringType.Name == "Player" && m.Name == "OnDeath" || m.Name.Contains("TombStone") || m.Name == "RequestRespawn"),
            "Dream settlement does not invoke ordinary death, tombstone or respawn pipeline");
        var hardDeath = player.Methods.Single(m => m.Name == "HardDeath");
        check(hardDeath.Body.Instructions.Select(i => i.Operand).OfType<FieldReference>().Any(f => f.Name == "m_hardDeathCooldown"),
            "Installed native death protection uses the same cooldown tested by dream settlement");
        run.state = DreamRunState.Active; run.fragments = 0; run.character.health = 25;
        DreamRunRules.ClaimFloor(run); DreamRunRules.ClaimFloor(run);
        check(run.fragments == 1 && run.floorClaimed, "Repeated exit interaction claims a floor reward once");
        var nextState = DreamCodec.Copy(run.character); var oldSeed = run.seed;
        DreamRunRules.Advance(run, nextState, run.checkpoint + 1);
        check(run.floor == 2 && run.revision == 2 && !run.floorClaimed && run.fragments == 1,
            "Next floor advances its revision and preserves unclaimed run Fragments");
        check(run.character.inventory == nextState.inventory && run.seed != oldSeed && run.state == DreamRunState.Entering,
            "Next floor preserves embodiment inventory and has its own seed");
        var journal = new DreamRunJournal { world = 100 };
        journal.assignments.Add(new DreamAssignment { player = 1, slot = 0, position = new DreamPoint { y = 5000 }, size = 16 });
        journal.assignments.Add(new DreamAssignment { player = 2, slot = 1, position = new DreamPoint { x = 1024, y = 5000 }, size = 16 });
        DreamWorldStore.Validate(journal); check(true, "Distinct assignments at 1024m are valid");
        journal.assignments[1].position = new DreamPoint { x = 256, y = 5000 };
        ExpectFailure(() => DreamWorldStore.Validate(journal), check, "Legacy 256m spacing is rejected for independent runs");
    }
    private static void ExpectFailure(Action action, Action<bool,string> check, string description)
    {
        try { action(); } catch (Exception e) when (e is FormatException || e is InvalidDataException || e is IOException || e is System.Runtime.Serialization.SerializationException)
        { check(true, description); return; }
        throw new Exception("Expected failure: " + description);
    }
}
