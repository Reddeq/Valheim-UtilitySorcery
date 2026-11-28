using System;
using ReddeqsUtilitySorcery.Anomalies;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

internal static class AnomalyChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(AnomalyNetwork.DebugAllowed(true, true) && !AnomalyNetwork.DebugAllowed(false, true)
            && !AnomalyNetwork.DebugAllowed(true, false) && !AnomalyNetwork.DebugAllowed(false, false),
            "anomaly debug commands require both debug mode and administrator permission");
        check(AnomalySpawnService.IsNaturalPiece("RaspberryBush","$peRaspberryName",true)
            && AnomalySpawnService.IsNaturalPiece("Pickable_Mushroom","custom",false)
            && AnomalySpawnService.IsNaturalPiece("FirTree","$peFirName",false)
            && AnomalySpawnService.IsNaturalPiece("ModdedTree","custom",true)
            && !AnomalySpawnService.IsNaturalPiece("woodwall","$piece_woodwall",false),
            "anomaly exclusion recognizes natural vegetation and plantable resource metadata");
        check(!AnomalySpawnService.BlocksSite(true,true,0L)
            && AnomalySpawnService.BlocksSite(true,true,123L)
            && AnomalySpawnService.BlocksSite(true,false,0L)
            && AnomalySpawnService.BlocksSite(true,false,123L)
            && !AnomalySpawnService.BlocksSite(false,false,123L),
            "wild plantable resources do not block anomalies; planted pieces, buildings and ruins still do");
        var mode = AnomalyDetector.Mode(0);
        check(AnomalyDetector.Visual(mode) && AnomalyDetector.Audio(mode), "detector defaults to both channels");
        mode = AnomalyDetector.Next(mode);
        check(AnomalyDetector.Visual(mode) && !AnomalyDetector.Audio(mode), "visual-only detector");
        mode = AnomalyDetector.Next(mode);
        check(!AnomalyDetector.Visual(mode) && AnomalyDetector.Audio(mode), "audio-only detector");
        mode = AnomalyDetector.Next(mode);
        check(!AnomalyDetector.Visual(mode) && !AnomalyDetector.Audio(mode)
            && AnomalyDetector.Next(mode) == AnomalyDetectorMode.Both, "off and cycle back to both");
        check(AnomalyDetector.Interval(100) > AnomalyDetector.Interval(50)
            && AnomalyDetector.Interval(50) > AnomalyDetector.Interval(0)
            && AnomalyDetector.Ping().Length / 24000f < AnomalyDetector.Interval(0),
            "detector pings faster nearby, clip shorter than minimum interval");
        var tracker = new ExplorationTracker();
        tracker.Reset(Vector3.zero, 400f);
        for (int i = 0; i < 200; i++) tracker.Sample(Vector3.zero, 1f, true);
        check(tracker.Distance == 0f, "standing still gives no exploration credit");
        tracker.Sample(new Vector3(1000f, 0f, 0f), 1f, true);
        check(tracker.Distance == 0f, "large discontinuity gives no credit");
        tracker.Reset(Vector3.zero, 400f);
        for (int i = 0; i < 200; i++) tracker.Sample(new Vector3(i % 2 == 0 ? 10f : 0f, 0f, 0f), 1f, true);
        check(tracker.Distance <= 25f && !tracker.Ready(Vector3.zero, 200f), "repeated movement in one cell cannot farm anomalies");
        tracker.Reset(Vector3.zero, 400f);
        for (int i = 1; i <= 85; i++) tracker.Sample(new Vector3(i * 5f, 0f, 0f), 1f, true);
        check(tracker.Ready(new Vector3(425f, 0f, 0f), 200f), "exploration of new territory earns ticket eligibility");
        var data = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        SorceryProgression.AwakenFromOdin(data);
        check(AnomalyRegistry.Supports(AnomalyKind.Hidden, AnomalyRegistry.Learned(data)), "Odin's gift enables hidden anomaly independent of slots");
        check(AnomalyRewardService.Apply(data, "first", 123, out var reward) && reward.Kind == AnomalyRewardKind.Ability
            && data.anomaliesCompleted == 1, "first anomaly grants a missing ability");
        data.anomalyDetectorMode = (int)AnomalyDetectorMode.Audio;
        data = SorceryDataCodec.Copy(data);
        check(data.anomalyDetectorMode == (int)AnomalyDetectorMode.Audio, "detector preference persists in character save");
        check(!AnomalyRewardService.Apply(data, "first", 123, out _), "persisted receipt cannot grant twice");
        for (int i = 0; i < 500; i++)
            check(AnomalyRewardService.Apply(data, "receipt" + i, i, out _), "eligible reward or knowledge fallback " + i);
        check(data.learnedAbilities.Count == 3 && data.fragments > 0, "progression exhausts unique ability rewards and continues with knowledge");
    }
}
