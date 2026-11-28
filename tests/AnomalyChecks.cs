using System;
using ReddeqsUtilitySorcery.Anomalies;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

internal static class AnomalyChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(AnomalyAbsorption.PressureAt(0f,false)==1f
            && AnomalyAbsorption.PressureAt(1.5f,false)>1f
            && AnomalyAbsorption.PressureAt(AnomalyAbsorption.ImpactAt,false)>1f
            && AnomalyAbsorption.PressureAt(AnomalyAbsorption.DepartureAt,false)>1.4f
            && AnomalyAbsorption.PressureAt(AnomalyAbsorption.DepartureAt+.345f,true)==0f
            && AnomalyAbsorption.PressureAt(10f,true)==0f,
            "screen pressure builds through first impact and cuts only on synchronized departure");
        check(ReddeqsUtilitySorcery.Effects.AnomalyScreenEffects.NextPressure(1.48f,0f,true,false,0f)==0f
            && ReddeqsUtilitySorcery.Effects.AnomalyScreenEffects.NextPressure(.5f,1.3f,false,true,0f)==1.3f
            && ReddeqsUtilitySorcery.Effects.AnomalyScreenEffects.NextPressure(1f,0f,false,false,.1f)>.5f,
            "departure cut and ceremony handover are immediate; ordinary retreat eases");
        var link=new SpatialAnomalyLink();
        var playerOrigin=Vector3.zero;
        var spatialOrigin=new Vector3(0f,1f,8f);
        check(!link.TryBind(spatialOrigin+Vector3.forward*.01f,playerOrigin,10f)
            && link.TryBind(spatialOrigin,playerOrigin,10f)
            && !link.TryBind(spatialOrigin,playerOrigin,11f),
            "spatial bond begins exactly within eight metres and cannot reset its timer");
        var movement=new Vector3(-4f,2f,-6f);
        check((link.Position(movement)-(spatialOrigin+movement)).sqrMagnitude<.0001f
            && !link.CanCapture(11f,3f),"ordinary movement carries the anomaly in the same vector, including retreat and height");
        var from=movement;var to=from+Vector3.forward*8f;
        var beforeShift=link.Position(from);
        check(link.TryShift(from,to,1,11f) && (link.Position(to)-beforeShift).sqrMagnitude<.0001f
            && link.CanCapture(11f,3f) && !link.TryShift(from,to,1,11f),
            "only a committed Shift changes relative offset; duplicate Shift reports are rejected");
        var secondTo=to+Vector3.right*4f;
        var beforeSecond=link.Position(to);
        check(link.NearLastShift(to) && link.TryShift(to,secondTo,2,12f)
            && (link.Position(secondTo)-beforeSecond).sqrMagnitude<.0001f
            && !link.CanCapture(12f,3f)
            && !link.TryShift(secondTo,secondTo+Vector3.forward*14f,3,12f),
            "successive Shifts preserve the world-space anomaly and reject out-of-range reports");
        check(!link.Expired(69.99f) && link.Expired(70f) && !link.CanCapture(70f,3f),
            "spatial bond expires after exactly sixty seconds, without reward");
        link.Reset();
        check(!link.Bound && !link.CanCapture(71f,3f)
            && AnomalyRegistry.Supports(AnomalyKind.Spatial,AnomalyRegistry.Shift)
            && !AnomalyRegistry.Supports(AnomalyKind.Spatial,AnomalyRegistry.Clairvoyance)
            && AnomalyRegistry.Select(AnomalyRegistry.Shift|AnomalyRegistry.Clairvoyance,true)==AnomalyKind.Spatial
            && AnomalyRegistry.Select(AnomalyRegistry.Clairvoyance,true)==AnomalyKind.Hidden,
            "spatial anomaly requires learned Shift but never active clairvoyance");
        check(AnomalyNetwork.DebugAllowed(true, true) && !AnomalyNetwork.DebugAllowed(false, true)
            && !AnomalyNetwork.DebugAllowed(true, false) && !AnomalyNetwork.DebugAllowed(false, false),
            "anomaly debug commands require both debug mode and administrator permission");
        check(!AnomalySpawnService.BlocksSite(true,0L)
            && AnomalySpawnService.BlocksSite(true,123L)
            && AnomalySpawnService.BlocksSite(true,-123L)
            && !AnomalySpawnService.BlocksSite(false,0L)
            && !AnomalySpawnService.BlocksSite(false,123L),
            "only placed pieces with persistent creators block anomalies; generated ruins, rocks and plants do not");
        // The same native woodwall prefab can be found in an abandoned
        // village and a player's base. Origin is an instance property.
        check(!AnomalySpawnService.BlocksSite(true,0L)
            && AnomalySpawnService.BlocksSite(true,987L)
            && AnomalySpawnService.PlayerBuildingExclusion == 80f,
            "restoring an abandoned village with player-placed pieces protects it without excluding untouched ruins");
        check(HiddenAnomaly.VisibleAt(true,30f) && !HiddenAnomaly.VisibleAt(true,30.01f)
            && !HiddenAnomaly.VisibleAt(false,5f), "rift remains strictly local sight-only within the original radius");
        check(AnomalyRiftVisual.Height == 2.7f && AnomalyRiftVisual.Width == 1.8f
            && AnomalyRiftVisual.DistanceWeight(5f) == 0f
            && AnomalyRiftVisual.DistanceWeight(30f) == 1f
            && AnomalyRiftVisual.DistanceWeight(17.5f) > .4f
            && AnomalyRiftVisual.DistanceWeight(17.5f) < .6f,
            "rift has a readable human-scale silhouette with bounded distance compensation");
        // Noise is bounded and deterministic; animation never depends on frame RNG.
        for(int i=0;i<32;i++)
        {
            float t=i*.37f, y=-1f+2f*i/31f;
            float fracture=AnomalyRiftVisual.Fracture(y,t,2.1f);
            float surge=AnomalyRiftVisual.Surge(t);
            check(Math.Abs(fracture)<=1.0001f && surge>=0f && surge<=1f
                && fracture==AnomalyRiftVisual.Fracture(y,t,2.1f),
                "rift distortion and transient pulses remain bounded "+i);
        }
        check(Math.Abs(AnomalyRiftVisual.Fracture(.3f,1f,2.1f)
            -AnomalyRiftVisual.Fracture(.3f,2f,2.1f))>.001f,
            "rift contour changes over time rather than merely rotating");
        check(AnomalyAbsorption.FlowStrength(0f)==0f
            && AnomalyAbsorption.FlowStrength(1.7f)>.7f
            && AnomalyAbsorption.FlowStrength(AnomalyAbsorption.ImpactAt)==0f
            && AnomalyAbsorption.ImpactAt<AnomalyAbsorption.DepartureAt,
            "absorption energy rises before impact and stops before departure");
        check(AnomalyAbsorption.Drain(0f)==0f && AnomalyAbsorption.Drain(AnomalyAbsorption.ImpactAt)>.7f
            && AnomalyAbsorption.Drain(AnomalyAbsorption.DepartureAt)==1f,
            "anomaly drains progressively while awaiting synchronized departure");
        float hit=OdinRitual.DepartureImpactOffset;
        check(!AnomalyAbsorption.GlitchActive(false,false,0f,hit)
            && !AnomalyAbsorption.GlitchActive(true,false,-.06f,hit)
            && AnomalyAbsorption.GlitchActive(true,false,0f,hit)
            && AnomalyAbsorption.GlitchActive(true,false,hit-.001f,hit)
            && !AnomalyAbsorption.GlitchActive(true,false,hit,hit)
            && !AnomalyAbsorption.GlitchActive(true,true,.1f,hit),
            "player glitch is confined to the audible pre-impact departure cue");
        check(AnomalyAbsorption.GlitchSplit(0f,hit)>=.68f
            && AnomalyAbsorption.GlitchSplit(hit,hit)==1f,
            "spectral split starts abruptly at high intensity without a slow charge");
        check(AnomalyPlayerEchoes.Spread(0f,0f)==0f
            && AnomalyPlayerEchoes.Spread(1f,1f)>.7f
            && AnomalyPlayerEchoes.Spread(1f,1f)<=1.2f,
            "player shadows expand within a bounded local radius without moving the real character");
        check(AnomalyDetector.Active(AnomalyDetectorMode.Both,70f,true,false)
            && AnomalyDetector.Active(AnomalyDetectorMode.Visual,8f,true,false)
            && AnomalyDetector.Active(AnomalyDetectorMode.Audio,100f,true,false)
            && !AnomalyDetector.Active(AnomalyDetectorMode.Both,100.01f,true,false)
            && !AnomalyDetector.Active(AnomalyDetectorMode.Off,8f,true,false)
            && !AnomalyDetector.Active(AnomalyDetectorMode.Both,8f,false,false)
            && !AnomalyDetector.Active(AnomalyDetectorMode.Both,8f,true,true),
            "shared anomaly detector respects distance, channels, discovery and suppression regardless of type");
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
        var counts=new int[4];
        for(int roll=0;roll<100;roll++)
            counts[(int)AnomalyRewardService.RollKind(roll,true,true,true)]++;
        check(counts[(int)AnomalyRewardKind.Ability]==10 && counts[(int)AnomalyRewardKind.Slot]==5
            && counts[(int)AnomalyRewardKind.Modifier]==10 && counts[(int)AnomalyRewardKind.Knowledge]==75,
            "exact fixed 10/5/10/75 reward percentile bands");
        for(int roll=0;roll<100;roll++)
            check(AnomalyRewardService.RollKind(roll,false,false,false)==AnomalyRewardKind.Knowledge,
                "exhausted reward categories fall back to knowledge without reroll "+roll);
        var data = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        SorceryProgression.AwakenFromOdin(data);
        check(AnomalyRegistry.Supports(AnomalyKind.Hidden, AnomalyRegistry.Learned(data)), "Odin's gift enables hidden anomaly independent of slots");
        check(AnomalyRewardService.Apply(data, "first", 123, out var reward) && reward.Kind == AnomalyRewardKind.Ability
            && data.anomaliesCompleted == 1, "first anomaly grants a missing ability");
        var slotData=SorceryDataCodec.Copy(data);
        int slotSeed=0;
        while(slotSeed<10000 && AnomalyRewardService.Choose(slotData,slotSeed).Kind!=AnomalyRewardKind.Slot)slotSeed++;
        long oldKnowledge=slotData.fragments,oldSpent=slotData.slotFragmentsSpent;
        check(slotSeed<10000 && AnomalyRewardService.Apply(slotData,"slot",slotSeed,out var slotReward)
            && slotReward.Kind==AnomalyRewardKind.Slot && slotReward.Amount==2 && slotData.slots.Count==2
            && slotData.fragments==oldKnowledge && slotData.slotFragmentsSpent==oldSpent,
            "slot reward opens one empty slot without spending knowledge");
        check(!AnomalyRewardService.Apply(slotData,"slot",slotSeed,out _),"slot receipt cannot grant twice");
        check(AnomalyRewardService.Apply(slotData,"slot2",slotSeed,out _) && slotData.slots.Count==3
            && AnomalyRewardService.Choose(slotData,slotSeed).Kind==AnomalyRewardKind.Knowledge,
            "third slot is the limit and exhausted slot band becomes knowledge");
        data.anomalyDetectorMode = (int)AnomalyDetectorMode.Audio;
        data = SorceryDataCodec.Copy(data);
        check(data.anomalyDetectorMode == (int)AnomalyDetectorMode.Audio, "detector preference persists in character save");
        check(!AnomalyRewardService.Apply(data, "first", 123, out _), "persisted receipt cannot grant twice");
        for (int i = 0; i < 500; i++)
            check(AnomalyRewardService.Apply(data, "receipt" + i, i, out _), "eligible reward or knowledge fallback " + i);
        check(data.learnedAbilities.Count == 3 && data.fragments > 0, "progression exhausts unique ability rewards and continues with knowledge");
    }
}
