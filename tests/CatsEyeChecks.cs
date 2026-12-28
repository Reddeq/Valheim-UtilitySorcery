using System;
using System.IO;
using System.Linq;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Clairvoyance;
using ReddeqsUtilitySorcery.Anomalies;
using ReddeqsUtilitySorcery.Concentration;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Effects;
using ReddeqsUtilitySorcery.Progression;
using ReddeqsUtilitySorcery.UI;

internal static class CatsEyeChecks
{
    private const string Modifier = "catsEye";

    internal static void Run(Action<bool, string> check)
    {
        check(new ClairvoyanceAbility().Definition.Parameters.Any(p => p.Id == Modifier),
            "Cat's Eye is registered under Clairvoyance");
        check(AbilityBalance.Supports(AbilityIds.Clairvoyance, Modifier), "Cat's Eye has a balance entry");
        var novice = AbilityBalance.Calculate(AbilityIds.Clairvoyance, Modifier, 0, 0);
        var master = AbilityBalance.Calculate(AbilityIds.Clairvoyance, Modifier, 0, 100);
        check(novice.Reserve == 6f && novice.Cost == 0f && novice.Drain == 0f,
            "Cat's Eye reserves six at zero skill and adds no activation or ongoing spend");
        check(Math.Abs(master.Reserve - 4.8f) < .0001f, "Clairvoyance skill discounts the reserve");
        var provider = new AbilityStatsProvider(null, null, null, null, null, null, null, null, null);
        var stats = provider.Calculate(AbilityIds.Clairvoyance, Modifier, 0);
        check(stats.Rows.Count == 1 && stats.Rows[0].Value == novice.Reserve,
            "Cat's Eye shows its reserve in the trance stats");

        var data = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        SorceryProgression.AwakenFromOdin(data);
        for (var i = 0; i < 30 && !SorceryProgression.ModifierLearned(data, AbilityIds.Clairvoyance, Modifier); ++i)
        {
            string receipt = "cats-eye-" + i;
            if (!AnomalyRewardService.Close(data, receipt, i, 42, UnityEngine.Vector3.up, UnityEngine.Vector3.right)
                || data.pendingAnomalyOffer == null) break;
            int selected = data.pendingAnomalyOffer.options.FindIndex(o => o.ability == AbilityIds.Clairvoyance && o.modifier == Modifier);
            AnomalyRewardService.Learn(data, receipt, selected >= 0 ? selected : 0, out _);
        }
        check(SorceryProgression.ModifierLearned(data, AbilityIds.Clairvoyance, Modifier),
            "Cat's Eye can be discovered through anomalies");
        check(CatsEyeReserve.Remaining(12, novice.Reserve, false, out var inactive) == 12 && inactive == 0,
            "An inactive Cat's Eye does not reduce available capacity");
        check(CatsEyeReserve.Remaining(5, novice.Reserve, true, out var unavailable) == 5 && unavailable == 1,
            "Cat's Eye is unavailable if earlier reservations leave less than six");
        check(CatsEyeReserve.Remaining(6, novice.Reserve, true, out var active) == 0 && active == 2,
            "Cat's Eye takes its reserve when exactly enough capacity remains");

        var pool = new ConcentrationPool(20);
        pool.Configure(20, 1, novice.Reserve);
        check(pool.AvailableMaximum == 14f && pool.TrySpend(1f), "The reserve reduces available capacity");
        pool.Tick(1f, false, false);
        check(pool.Current == 14f, "The reserve does not inhibit regeneration");
        pool.Configure(20, 1, 0);
        check(pool.AvailableMaximum == 20f && pool.Current == 14f,
            "Removing the reserve restores capacity without refilling it");

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "ReddeqsUtilitySorcery.csproj"))) root = root.Parent;
        using var embedded = typeof(CatsEyeScreen).Assembly.GetManifestResourceStream(CatsEyeScreen.BundleResource);
        check(root != null && embedded != null, "Cat's Eye shader bundle is embedded in the mod");
        using var bytes = new MemoryStream();
        embedded.CopyTo(bytes);
        check(bytes.ToArray().SequenceEqual(File.ReadAllBytes(Path.Combine(root.FullName, "assets", "vfx", "catseye"))),
            "The embedded bundle is byte-for-byte the asset tested in Unity");
    }
}
