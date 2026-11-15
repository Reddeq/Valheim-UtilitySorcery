using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using HarmonyLib;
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
        var load = player.Methods.Single(m => m.Name == "Load");
        var customDataRead = load.Body.Instructions.ToList().FindIndex(i => i.Operand is FieldReference f && f.Name == "m_customData");
        check(customDataRead >= 0 && load.Body.Instructions.Skip(customDataRead).Take(5).Any(i => i.Operand is MethodReference m && m.Name == "set_Item"),
            "Native Player.Load rehydrates customData entries from the profile package after load prefixes");
        using var mod = AssemblyDefinition.ReadAssembly(typeof(DreamCodec).Assembly.Location);
        var oldTypes = new[] { "DreamManager", "DreamServer", "DreamSession", "DreamInstanceManager", "DreamConfig", "DreamDebugCommands" };
        check(!mod.MainModule.Types.Any(t => oldTypes.Contains(t.Name)), "Legacy dream lifecycle and configuration types are absent from the built mod");
        var literals = mod.MainModule.Types.SelectMany(t => t.Methods).Where(m => m.HasBody)
            .SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<string>().ToArray();
        check(!literals.Any(s => s == "reddeq.utilitysorcery.save.dream" || s.StartsWith("reddeq.utilitysorcery.rpc.dream.")),
            "Legacy dream save marker and RPC handlers are absent from production");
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
        run.state = DreamRunState.Active; run.rewardFragments = 0; run.character.health = 25;
        run.rewardFragments=0; // Physical fragments remain solely in the encoded inventory until wake.
        check(!mod.MainModule.Types.Single(t=>t.Name=="DreamRunRules").Methods.Any(m=>m.Name=="ClaimFloor"), "Empty procedural floors cannot mint Fragments");
        var nextState = DreamCodec.Copy(run.character); var oldSeed = run.seed;
        DreamRunRules.Advance(run, nextState, run.checkpoint + 1);
        check(run.floor == 2 && run.revision == 2 && run.rewardFragments == 0,
            "Next floor advances its revision without minting a separate fragment balance");
        check(run.character.inventory == nextState.inventory && run.seed != oldSeed && run.state == DreamRunState.Entering,
            "Next floor preserves embodiment inventory and has its own seed");
        run.region=DreamFloorPlanner.P(0,5000,0);
        run.destination=DreamFloorPlanner.Add(run.region,run.layout.spawn);
        run.character.position=DreamFloorPlanner.Add(run.region,run.layout.next);
        check(DreamRunRules.AtEntry(run,run.character.position) && !DreamRunRules.AtEntry(run,run.destination),
            "Resume accepts the persisted exit checkpoint rather than waiting for a player at the original entrance");
        var fresh=DreamCodec.Copy(run);fresh.character=null;
        check(DreamRunRules.AtEntry(fresh,fresh.destination),"First entry without an embodiment checkpoint uses the assigned entrance");
        check(!DreamRunRules.AtEntry(run,DreamFloorPlanner.P(float.NaN,5000,0)),"Nonfinite ready positions fail closed");
        check(!DreamRunRules.AtEntry(run,DreamFloorPlanner.Add(run.character.position,DreamFloorPlanner.P(6,0,0))),
            "Ready rejects a character outside the accepted checkpoint range");
        run.character.position=run.destination;
        check(DreamRunRules.AtEntry(run,run.destination),"Next-floor ready accepts its new entrance checkpoint");
        var staleNetwork = DreamFloorPlanner.Add(run.destination, DreamFloorPlanner.P(12, 0, 0));
        var acceptedState = DreamCodec.Encode(run);
        check(DreamRunRules.AtEntry(run, run.character.position) && !DreamRunRules.AtEntry(run, staleNetwork),
            "An accelerated next-floor teleport can have a valid checkpoint while the previous network position is still outside entry");
        check(DreamRunRules.AtEntry(run, run.character.position) && DreamRunRules.AtEntry(run, run.destination)
            && DreamCodec.Encode(run) == acceptedState,
            "A repeated ready request becomes admissible when the network position catches up without changing the accepted checkpoint or entry radius");
        check(!DreamRunRules.BlocksRegion(200,200,"",run.id),"A region owner waiting in their old floor cannot block replacement geometry");
        check(DreamRunRules.BlocksRegion(200,201,"",run.id),"A different player still blocks reserved-region creation");
        check(DreamRunRules.BlocksRegion(200,0,"",run.id) && DreamRunRules.BlocksRegion(200,0,"other",run.id),
            "Untagged world objects and another run remain foreign occupancy");
        check(!DreamRunRules.BlocksRegion(200,0,run.id,run.id) && DreamRunRules.BlocksRegion(200,0,"",null),
            "Only this run's geometry is allowed when replacing an assigned floor");
        var journal = new DreamRunJournal { world = 100 };
        journal.assignments.Add(new DreamAssignment { player = 1, slot = 0, position = new DreamPoint { y = 5000 } });
        journal.assignments.Add(new DreamAssignment { player = 2, slot = 1, position = new DreamPoint { x = 1024, y = 5000 } });
        DreamWorldStore.Validate(journal); check(true, "Distinct assignments at 1024m are valid");
        journal.assignments[1].position = new DreamPoint { x = 256, y = 5000 };
        ExpectFailure(() => DreamWorldStore.Validate(journal), check, "Legacy 256m spacing is rejected for independent runs");
        check(DreamItemBoundary.SameScope(null, null) && DreamItemBoundary.SameScope(run.id, run.id)
            && !DreamItemBoundary.SameScope(run.id, null) && !DreamItemBoundary.SameScope(run.id, Guid.NewGuid().ToString("N")),
            "Item transfer permits ordinary inventories and one dream, rejecting crossings and other runs");
        check(!DreamItemBoundary.Accepts(null, run.id) && DreamItemBoundary.Accepts(run.id, run.id)
            && !DreamItemBoundary.Accepts("other", run.id), "Tagged item cannot enter an ordinary or another dream inventory");
        // Harmony's installed Mono detour bootstrap cannot execute on the .NET
        // runner. Read real native IL with Cecil, resolving its actual CLR tokens.
        var opcodes = typeof(System.Reflection.Emit.OpCodes).GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)
            .Where(f => f.FieldType == typeof(System.Reflection.Emit.OpCode)).Select(f => (System.Reflection.Emit.OpCode)f.GetValue(null)).ToDictionary(o => o.Value);
        var originalInstructions = save.Body.Instructions.Select(i =>
        {
            object operand = i.Operand;
            if (operand is MethodReference method) operand = typeof(Player).Module.ResolveMethod(method.MetadataToken.ToInt32());
            else if (operand is FieldReference field) operand = typeof(Player).Module.ResolveField(field.MetadataToken.ToInt32());
            return new CodeInstruction(opcodes[i.OpCode.Value], operand);
        }).ToArray();
        var projected = DreamSaveBoundary.Transpiler(originalInstructions).ToArray();
        check(DreamSaveBoundary.Ready && projected.Count(i => i.operand is System.Reflection.MethodInfo m && m.DeclaringType == typeof(DreamSaveBoundary)) == 10,
            "Actual Harmony transpiler projects all ten native inventory, food, resource and cooldown reads");
        check(!projected.Any(i => i.operand is System.Reflection.FieldInfo f && (f.Name == "m_inventory" || f.Name == "m_foods")),
            "Patched Player.Save cannot directly serialize live dream inventory or food");
        check(projected.Any(i => i.operand is System.Reflection.MethodInfo m && m.DeclaringType == typeof(Skills) && m.Name == "Save"),
            "Actual projection leaves native Skills.Save untouched");
        var futureInstructions = originalInstructions.Select(i => new CodeInstruction(i)).ToArray();
        futureInstructions[1].operand = (sbyte)(DreamSaveBoundary.SupportedPlayerVersion + 1);
        var future = DreamSaveBoundary.Transpiler(futureInstructions).ToArray();
        check(!DreamSaveBoundary.Ready && !future.Any(i => i.operand is System.Reflection.MethodInfo m && m.DeclaringType == typeof(DreamSaveBoundary)),
            "Future native save version disables dream entry and leaves ordinary serialization unchanged");
        DreamSaveBoundary.Transpiler(originalInstructions).ToArray();
        run.character.hiddenRight = new DreamSlot { present = true, x = 3, y = 0 };
        run.character.ammo = new DreamSlot { present = true, x = 5, y = 1 };
        var equipment = DreamCodec.Copy(run).character;
        check(equipment.hiddenRight.present && equipment.hiddenRight.x == 3 && equipment.ammo.present && equipment.ammo.y == 1,
            "Hidden weapon and selected ammo references persist as separate inventory slots");
        var pluginAwake = mod.MainModule.Types.Single(t => t.Name == "Plugin").Methods.Single(m => m.Name == "Awake");
        var constructors = pluginAwake.Body.Instructions.Where(i => i.OpCode.Code == Mono.Cecil.Cil.Code.Newobj).Select(i => i.Operand).OfType<MethodReference>().ToArray();
        check(!constructors.Any(m => m.DeclaringType.Name == "DreamDebugCommands") && constructors.Count(m => m.DeclaringType.Name == "ConfigReloadCommand") == 1,
            "Dream commands reuse the existing sorcery router without replacing config reload");
        var access = mod.MainModule.Types.Single(t => t.Name == "TranceAccessService").Methods.Single(m => m.Name == "CanOpenTrance");
        check(access.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Any(m => m.DeclaringType.Name == "DreamCharacterContext" && m.Name == "IsDreamInventory"),
            "Trance purchases reject the dream context; temporary materials cannot buy permanent magic");
        var defense = mod.MainModule.Types.Single(t => t.Name == "DefensiveShiftController");
        check(defense.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions).Select(i => i.Operand).OfType<MethodReference>()
            .Any(m => m.DeclaringType.Name == "DreamCharacterContext" && m.Name == "TrySetPassiveCooldown"),
            "Passive Shift routes temporary cooldown to the dream context instead of permanent progression");
        var clock = new ReddeqsUtilitySorcery.Abilities.AbilityCooldowns();
        clock.Start("shift", 10, 30); var ordinary = clock.Remaining(15);
        clock.Restore(new System.Collections.Generic.Dictionary<string, float>(), 15); clock.Start("shift", 15, 2);
        check(clock.IsReady("shift", 17) && ordinary["shift"] == 25, "Dream casts do not mutate the detached ordinary ability cooldown");
        clock.Restore(ordinary, 100);
        check(!clock.IsReady("shift", 124) && clock.IsReady("shift", 125), "Ordinary cooldown restores independently of elapsed dream/session time");
        var boundary = mod.MainModule.Types.Single(t => t.Name == "DreamItemBoundary");
        bool HasTransitionGuard(MethodDefinition method) => method.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
            .Any(m => m.Name == "TransitionProtected" || m.DeclaringType.Name == "DreamItemBoundary" && m.Name == "CanDrop"
                && boundary.Methods.Single(helper => helper.Name == "CanDrop").Body.Instructions.Select(i => i.Operand)
                    .OfType<MethodReference>().Any(guard => guard.Name == "TransitionProtected"));
        check(new[] { "Drop", "TransitionConsumption", "TransitionInventory" }.All(name => HasTransitionGuard(boundary.NestedTypes.Single(t => t.Name == name)
            .Methods.Single(m => m.Name == "Prefix"))),
            "Transition lock also guards inventory GUI, drops and consumption after ordinary items are restored");
        var prepared = DreamCodec.Copy(run); var missing = DreamCodec.Copy(run); missing.character = null; missing.confirmed = false;
        DreamRunManager.MergePreparedCheckpoint(missing, prepared);
        check(missing.character.inventory == prepared.character.inventory && !ReferenceEquals(missing.character, prepared.character),
            "Crash before first ready reuses the saved initial item copy rather than copying a second ordinary item");
        var canonical = DreamCodec.Copy(run); canonical.confirmed = true;
        prepared.character.inventory = "BAUG";
        DreamRunManager.MergePreparedCheckpoint(canonical, prepared);
        check(canonical.character.inventory != prepared.character.inventory, "Confirmed server checkpoint cannot be replaced by a different client temporary inventory");
        var savedScope = DreamSpawnScope.Begin(DreamSpawnScope.Stamp.FromRun(run));
        try
        {
            check(DreamSpawnScope.Current.Id == run.id, "Verified owned factory carries only its run receipt");
            var parentScope = DreamSpawnScope.Begin(default);
            try { check(!DreamSpawnScope.Current.Valid, "An unowned nested factory cannot inherit a dream receipt or claim foreign drops"); }
            finally { DreamSpawnScope.End(parentScope); }
            check(DreamSpawnScope.Current.Id == run.id, "Nested source finalization restores its parent receipt");
        }
        finally { DreamSpawnScope.End(savedScope); }
        check(!DreamSpawnScope.Current.Valid, "Factory completion never leaves a dream receipt in ordinary worldgen");
        var tracking = mod.MainModule.Types.Single(t => t.Name == "DreamRunServer").Methods.Single(m => m.Name == "Track");
        check(!tracking.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Any(m => m.DeclaringType.Name == "DreamFloorManager" && m.Name is "Contains" or "Tag"),
            "Server tracking never claims foreign world objects from their coordinates");
    }
    private static void ExpectFailure(Action action, Action<bool,string> check, string description)
    {
        try { action(); } catch (Exception e) when (e is FormatException || e is InvalidDataException || e is IOException || e is System.Runtime.Serialization.SerializationException)
        { check(true, description); return; }
        throw new Exception("Expected failure: " + description);
    }
}
