using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Dreams;
using ReddeqsUtilitySorcery.Progression;

internal static class DreamWakeChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var markers = DreamSpawnPointCatalog.Current;
        var catalog = DreamExitPropCatalog.Current;
        foreach (int seed in new[] { 1, 195, 314159, -586851749, int.MinValue, int.MaxValue })
        {
            var layout = DreamFloorPlanner.GenerateAuthored(seed, 1, markers);
            DreamFloorPlanner.Validate(layout);
            check(layout.exitPropVersion == 2 && DreamExitPropCatalog.IsTotem(layout.wakeProp),
                "New authored floor uses saved wake totem: seed=" + seed);
            // Reproduce the old first draw independently: replacing wake must not
            // alter the next-floor prop, its random stream, or either authored pose.
            var random = markers.Random(layout, 0xC6BC279692B5CC83UL, catalog.version);
            int ticket = random.Next(catalog.entries.Sum(e => e.weight));
            var expected = catalog.entries.OrderBy(e => e.id, StringComparer.Ordinal).First(e => (ticket -= e.weight) < 0);
            check(DreamCodec.Encode(layout.nextProp) == DreamCodec.Encode(expected), "Next-floor weighted choice is unchanged: seed=" + seed);
            var before = DreamCodec.Encode(layout);
            catalog.Plan(layout, markers);
            check(before == DreamCodec.Encode(layout), "Totem planning is deterministic and preserves marker poses: seed=" + seed);
            var invalid = DreamCodec.Copy(layout); invalid.wakeProp = DreamCodec.Copy(layout.nextProp);
            try { DreamExitPropCatalog.ValidateSaved(invalid); throw new Exception("Invalid v2 wake prop accepted"); }
            catch (InvalidDataException) { check(true, "New presentation revision refuses a random wake prop"); }
        }
        foreach (int version in new[] { 10, 11, 12 })
        {
            var saved = DreamPopulationChecks.Fixture<DreamRun>("DreamRun-v" + version);
            var before = DreamCodec.Encode(saved.layout);
            DreamRunRules.RecoverAfterRestart(saved); DreamContentPlacement.Resolve(saved); DreamPersistence.ValidateRun(saved);
            check(saved.layout.exitPropVersion == 1 && !DreamExitPropCatalog.IsTotem(saved.layout.wakeProp)
                && before == DreamCodec.Encode(saved.layout), "Restart preserves historical prop metadata and entire layout v" + version);
        }
        var previousPresentation = DreamFloorPlanner.GenerateAuthored(195, 1, markers);
        previousPresentation.exitPropVersion = 1; previousPresentation.wakeProp = DreamCodec.Copy(catalog.entries[0]);
        string previousLayout = DreamCodec.Encode(previousPresentation);
        previousPresentation = DreamCodec.Copy(previousPresentation); DreamFloorPlanner.Validate(previousPresentation);
        check(DreamCodec.Encode(previousPresentation) == previousLayout
            && DreamFloorPlanner.SeedCheck(previousPresentation).StartsWith("Saved layout is valid;"),
            "Pre-totem current-generator layout retains its saved metadata and remains valid");
        var interrupted = DreamPopulationChecks.Fixture<DreamRun>("DreamRun-v12");
        interrupted.state = DreamRunState.RewardPending; interrupted.fragments = 17;
        string inventory = interrupted.character.inventory;
        interrupted = DreamCodec.Copy(interrupted); DreamRunRules.RecoverAfterRestart(interrupted);
        DreamPersistence.ValidateRun(interrupted);
        check(interrupted.state == DreamRunState.RewardPending && interrupted.fragments == 17
            && interrupted.character.inventory == inventory && interrupted.peer == 0,
            "Disconnect during animation retains authorized settlement, fragments and the recoverable inventory");
        var rewards = new PlayerSorceryData();
        DreamRewardService.Credit(rewards, interrupted.id, interrupted.fragments);
        DreamRewardService.Credit(rewards, interrupted.id, interrupted.fragments);
        check(rewards.fragments == 17 && rewards.dreamRewardReceipts.Count == 1,
            "Settlement recovery credits the existing reward receipt exactly once");
        var sequence = new DreamWakeSequence();
        check(!sequence.Ready(100, true) && !sequence.Active, "Unconfirmed/rejected wake cannot animate or settle through the sequence");
        check(sequence.Begin(10) && !sequence.Begin(11), "One confirmed wake owns the animation; repeated activation is rejected");
        check(!sequence.Ready(11.49f, true) && sequence.Ready(11.5f, true) && sequence.Ready(20, true),
            "Wake waits 1.5 seconds and completes after a skipped frame");
        check(sequence.Ready(10.01f, false), "Destroyed or disabled visual completes the transition immediately");
        check(sequence.Elapsed(9) == 0 && DreamWakeSequence.Angle(-1) == 0,
            "Clock boundaries cannot reverse the spin");
        float first = DreamWakeSequence.Angle(.5f), second = DreamWakeSequence.Angle(1) - first;
        check(second > first && DreamWakeSequence.Angle(20) == DreamWakeSequence.Angle(1.5f),
            "Spin accelerates smoothly and clamps at the transition boundary");
        sequence.Clear(); check(!sequence.Active && !sequence.Ready(100,false) && sequence.Begin(100),
            "Teardown releases sequence state and permits a later dream wake");
        using var assembly = AssemblyDefinition.ReadAssembly(typeof(DreamWakeSequence).Assembly.Location);
        var types = assembly.MainModule.Types;
        MethodReference[] Calls(MethodDefinition method) => method.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        var manager = types.Single(t => t.Name == "DreamRunManager");
        var presentation = types.Single(t => t.Name == "DreamExitPresentation");
        var propCalls = Calls(presentation.Methods.Single(m => m.Name == "Prop"));
        check(propCalls.Any(m => m.DeclaringType.Name == "DreamWakeTotem" && m.Name == "Create")
            && !propCalls.Any(m => m.Name == "IsTotem"),
            "Wake rendering routes to the totem regardless of the saved prop identity");
        System.Collections.Generic.IEnumerable<TypeDefinition> Descendants(TypeDefinition type)
            => new[] { type }.Concat(type.NestedTypes.SelectMany(Descendants));
        var exitCreators = types.SelectMany(Descendants).SelectMany(t => t.Methods).Where(m => m.HasBody)
            .Where(m => Calls(m).OfType<GenericInstanceMethod>().Any(c => c.Name == "AddComponent"
                && c.GenericArguments.Any(a => a.Name == "DreamExit"))).ToArray();
        check(exitCreators.Length == 1 && exitCreators[0].DeclaringType.Name == "DreamWakeTotem",
            "Only the totem creates a wake interaction; old dungeon and arena cube paths are removed");
        check(!Calls(manager.Methods.Single(m => m.Name == "Receive")).Any(m => m.Name == "IsTotem"),
            "Confirmed wake animation also applies to legacy layouts and arenas without totem metadata");
        check(Calls(manager.Methods.Single(m => m.Name == "Receive")).Any(m => m.DeclaringType.Name == "DreamWakeSequence" && m.Name == "Begin")
            && !Calls(manager.Methods.Single(m => m.Name == "Action")).Any(m => m.DeclaringType.Name == "DreamWakeSequence" && m.Name == "Begin"),
            "Only the server reply path starts the wake sequence; requesting an exit never starts it");
        var totem = types.Single(t => t.Name == "DreamWakeTotem");
        check(Calls(totem.Methods.Single(m => m.Name == "Create")).Any(m => m.Name == "IsDedicated"),
            "Dedicated server omits graphical bundle loading and model instantiation");
        check(!totem.Methods.Where(m => m.HasBody).SelectMany(Calls).Any(m => m.DeclaringType.Name == "ZNetView" || m.DeclaringType.Name == "Rigidbody"),
            "Totem presentation creates neither network views nor rigidbodies");
        using var bundle = typeof(DreamWakeSequence).Assembly.GetManifestResourceStream("UtilitySorcery.Dreams.WakeTotem");
        check(bundle != null && bundle.Length > 10000 && bundle.Length < 2000000, "Shipped DLL embeds the compact wake totem bundle");
    }
}
