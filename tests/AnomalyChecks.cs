using System;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Anomalies;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

internal static class AnomalyChecks
{
    private static void Repulsion(Action<bool, string> check)
    {
        check(!AnomalyRepulsionAI.CanRepel(Character.Faction.Boss)
            && Enum.GetValues(typeof(Character.Faction)).Cast<Character.Faction>()
                .Where(faction => faction != Character.Faction.Boss).All(AnomalyRepulsionAI.CanRepel),
            "anomaly repulsion excludes the native boss faction only");
        var zones = new AnomalyRepulsionZones();
        var origin = Vector3.zero;
        var east = new Vector3(40f, 0f, 0f);
        zones.Refresh(new[] { origin }, 10f);
        check(zones.TryThreat(new Vector3(18f, 24f, 0f), 10f, out var threat) && threat == origin
            && !zones.TryThreat(new Vector3(18f, 24.01f, 0f), 10f, out _),
            "repulsion includes 30 metres but not greater 3D distances");
        check(!zones.TryThreat(new Vector3(1f, 0f, 0f), 12f, out _),
            "repulsion expires without a fresh server snapshot");
        check(zones.TryThreat(new Vector3(0f, 1f, 0f), 10f, out threat)
            && (threat.x != 0f || threat.z != 0f),
            "a creature directly above or on an anomaly still has a horizontal direction to flee");

        var snapshot = AnomalyRepulsionZones.Snapshot(123L, new[] { origin, east });
        snapshot.SetPos(0);
        check(!zones.ApplySnapshot(snapshot, 124L, 12f), "repulsion ignores snapshots for another world");
        snapshot.SetPos(0);
        check(zones.ApplySnapshot(snapshot, 123L, 12f), "repulsion accepts a snapshot with overlapping zones");
        foreach (float x in new[] { 19f, 21f })
        {
            var point = new Vector3(x, 0f, 0f);
            check(zones.TryThreat(point, 12f, out threat) && point - threat == Vector3.forward,
                "repulsion steers out of both zones without reversing across their midpoint: " + x);
        }

        var invalid = AnomalyRepulsionZones.Snapshot(123L, new[] { new Vector3(float.NaN, 0f, 0f) });
        invalid.SetPos(0);
        check(!zones.ApplySnapshot(invalid, 123L, 12f)
            && zones.TryThreat(new Vector3(50f, 0f, 0f), 12f, out threat) && threat == east,
            "malformed snapshots do not replace valid zone centers");

        var moved = AnomalyRepulsionZones.Snapshot(123L, new[] { east });
        moved.SetPos(0);
        check(zones.ApplySnapshot(moved, 123L, 12.25f)
            && !zones.TryThreat(origin, 12.25f, out _)
            && zones.TryThreat(new Vector3(39f, 0f, 0f), 12.25f, out threat) && threat == east,
            "a moved or removed anomaly leaves no zone at its previous location");
        var empty = AnomalyRepulsionZones.Snapshot(123L, Array.Empty<Vector3>());
        empty.SetPos(0);
        check(zones.ApplySnapshot(empty, 123L, 12.5f) && !zones.TryThreat(east, 12.5f, out _),
            "an empty authoritative snapshot ends repulsion immediately");

        var link = new SpatialAnomalyLink();
        var rift = new Vector3(3f, 1f, 0f);
        var firstJump = new Vector3(10f, 0f, 0f);
        var secondJump = firstJump * 2f;
        check(link.TryBind(rift, origin, 0f), "spatial repulsion test binds the rift");
        link.BeginRepulsion(origin);
        check(link.TryShift(origin, firstJump, 1, 1f) && link.TryShift(firstJump, secondJump, 2, 2f)
            && link.RepulsionPosition(origin) == rift, "unreplicated Shift reports cannot move the shared zone");
        check(link.RepulsionPosition(firstJump) == rift && link.RepulsionPosition(secondJump) == rift
            && link.RepulsionPosition(secondJump + Vector3.right) == rift + Vector3.right,
            "the bound zone follows walking but stays in place through replicated Shifts");

        RuntimeHelpers.RunClassConstructor(typeof(AnomalyRepulsionAI).TypeHandle);
        var patch = typeof(AnomalyRepulsionAI).GetCustomAttributes(typeof(HarmonyPatch), false).OfType<HarmonyPatch>().Single();
        check(patch.info.declaringType == typeof(BaseAI) && patch.info.methodName == nameof(BaseAI.UpdateAI)
            && ReddeqsUtilitySorcery.Creatures.RunicCreatureFeature.ShouldPatch(typeof(AnomalyRepulsionAI)),
            "repulsion installs the shared AI hook and binds the installed flee and wake methods");
        using var native = ModuleDefinition.ReadModule(typeof(BaseAI).Assembly.Location);
        foreach (var type in new[] { nameof(MonsterAI), nameof(AnimalAI) })
        {
            var update = native.Types.Single(t => t.Name == type).Methods.Single(m => m.Name == "UpdateAI");
            check(update.Body.Instructions.Any(i => i.Operand is MethodReference method
                && method.DeclaringType.Name == nameof(BaseAI) && method.Name == nameof(BaseAI.UpdateAI)),
                "installed " + type + " uses the shared repulsion hook");
        }
    }

    internal static void Run(Action<bool, string> check)
    {
        check(AnomalyConfig.RequiredTravel(1000f, 1f) == 1000f && AnomalyConfig.RequiredTravel(3000f, 2f) == 1500f
            && AnomalyConfig.RequiredTravel(1000f, 0.5f) == 2000f && AnomalyConfig.RequiredTravel(1000f, float.NaN) == 1000f,
            "anomaly frequency changes new travel budgets without changing introductory balance");
        check(AnomalyConfig.RequiredTravel(1000f, 1f, 0) == 1000f
            && AnomalyConfig.RequiredTravel(3000f, 1f, 1) == 3000f
            && AnomalyConfig.RequiredTravel(1000f, 1f, 2) == 2000f
            && AnomalyConfig.RequiredTravel(3000f, 1f, 2) == 6000f
            && AnomalyConfig.RequiredTravel(3000f, 2f, 2) == 3000f,
            "only third and later anomaly exploration cycles require twice the travel, retaining server multiplier");
        check(AnomalyConfig.ProgressionStage(0) == 0 && AnomalyConfig.ProgressionStage(1) == 1
            && AnomalyConfig.ProgressionStage(2) == 2 && AnomalyConfig.ProgressionStage(long.MaxValue) == 2
            && AnomalyConfig.MergeReportedStage(-1, 0) == 0 && AnomalyConfig.MergeReportedStage(-1, 2) == 2
            && AnomalyConfig.MergeReportedStage(2, 1) == 2 && AnomalyConfig.MergeReportedStage(0, -1) == 2
            && AnomalyConfig.AdvanceStage(0) == 1 && AnomalyConfig.AdvanceStage(1) == 2
            && AnomalyConfig.AdvanceStage(2) == 2 && AnomalyConfig.AdvanceStage(-1) == 2,
            "persisted character stage restores on reconnect and accepted closure cannot be reversed by stale heartbeat");
        Repulsion(check);
        check(AnomalyCollapse.PulseFrequency(60f)<AnomalyCollapse.PulseFrequency(10f)
            && AnomalyCollapse.PulseFrequency(10f)<AnomalyCollapse.PulseFrequency(1f)
            && Math.Abs(AnomalyCollapse.PulseFrequency(0f)-.8f)<.001f
            && AnomalyCollapse.PulseAmplitude(60f)<AnomalyCollapse.PulseAmplitude(1f),
            "spatial expiry pulses grow faster and deeper");
        bool validPulses=true;
        for(int i=0;i<=600;i++)
        {
            float remaining=i*.1f,scale=AnomalyCollapse.PulseScale(remaining);
            validPulses &= scale>=.64f && scale<=1.36f && scale==AnomalyCollapse.PulseScale(remaining);
        }
        check(validPulses,"spatial pulse is bounded and deterministic");
        var stereo=new float[2000];
        for(int i=0;i<1000;i++){stereo[i*2]=i;stereo[i*2+1]=-i;}
        var reverse=AnomalyCollapse.ReverseImpact(stereo,2,1000);
        check(reverse.Length==1700 && reverse[200]==749f && reverse[201]==-749f
            && reverse[0]==0f && reverse[reverse.Length-1]==0f && stereo[1498]==749f,
            "implosion reverses complete PCM frames without changing channel order or original samples");
        var quietImpact=new[]{-.2f,.2f,-1f,1f};
        var louderImpact=OdinRitual.BoostCue(quietImpact,AnomalyCollapse.ImpactPcmGain);
        check(Math.Abs(louderImpact[0]+.5f)<.001f && Math.Abs(louderImpact[1]-.5f)<.001f
            && Math.Abs(louderImpact[2])<.96f && Math.Abs(louderImpact[3])<.96f
            && quietImpact[0]==-.2f && quietImpact[3]==1f,
            "implosion PCM boost raises quiet samples and soft limits peaks without mutating the source");
        check(AnomalyCollapse.ScaleAt(0f,.8f)==.8f
            && AnomalyCollapse.ScaleAt(AnomalyCollapse.ExpandTime,.8f)==AnomalyCollapse.PeakScale
            && AnomalyCollapse.ScaleAt(AnomalyCollapse.ImpactAt,.8f)==AnomalyCollapse.PeakScale
            && AnomalyCollapse.ScaleAt(AnomalyCollapse.EndAt,.8f)==0f,
            "collapse expands, holds and shrinks to zero");
        check(OdinAwakeningShockwave.InwardFrontRadius(0f)==OdinAwakeningShockwave.MaxRadius
            && OdinAwakeningShockwave.InwardFrontRadius(.2f)<OdinAwakeningShockwave.MaxRadius
            && OdinAwakeningShockwave.InwardFrontRadius(OdinAwakeningShockwave.ImplosionTravelTime)==0f
            && OdinAwakeningShockwave.FrontRadius(0f)==0f,
            "implosion contracts while existing awakening shockwave still expands");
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
        var sync=new SpatialSyncQueue();
        sync.Begin(Vector3.zero,0f);
        sync.Enqueue(1,Vector3.zero,Vector3.forward*8f,.1f);
        sync.Enqueue(2,Vector3.forward*8f,Vector3.forward*8f+Vector3.right,.2f);
        check(sync.Pending && sync.TryNext(0f,out var bind) && bind.Ordinal==0
            && !sync.TryNext(.2f,out _) && sync.TryNext(.5f,out bind) && bind.Ordinal==0,
            "spatial bind retries with a bounded rate before sending any Shift");
        sync.Acknowledge(2,.6f);
        check(sync.Pending && sync.TryNext(1f,out bind) && bind.Ordinal==0,
            "unsent ordinal cannot acknowledge predicted shifts");
        sync.Acknowledge(0,1.1f);
        check(sync.TryNext(1.1f,out var firstShift) && firstShift.Ordinal==1
            && firstShift.Destination==Vector3.forward*8f,
            "binding ACK releases the first queued Shift only");
        sync.Acknowledge(1,1.2f);
        sync.Acknowledge(0,1.3f);
        check(sync.TryNext(1.3f,out var secondShift) && secondShift.Ordinal==2
            && sync.TryNext(2f,out secondShift) && secondShift.Ordinal==2,
            "duplicate ACK does not remove a later Shift and lost ACK triggers retry");
        sync.Acknowledge(2,2.1f);
        check(!sync.Pending && !sync.TryNext(3f,out _),"all spatial operations acknowledged");
        sync.Begin(Vector3.zero,10f);
        check(!sync.Expired(17.9f) && sync.Expired(18f) && !sync.TryNext(18f,out _),
            "unconfirmed spatial links fail closed after bounded retries");
        sync.Reset();check(!sync.Pending,"ticket reset discards old queued operations");
        check(AnomalyNetwork.ReceiptLifetime==120f,"accepted reward retry window is two minutes");
        check(SpatialAnomalyLink.NearRecentPoint(Vector3.zero,10f,Vector3.forward*8f,12.5f)
            && !SpatialAnomalyLink.NearRecentPoint(Vector3.zero,10f,Vector3.forward*8.01f,12f)
            && !SpatialAnomalyLink.NearRecentPoint(Vector3.zero,10f,Vector3.zero,12.51f),
            "replication tolerance accepts recent server samples only, with unchanged distance bounds");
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
        // Simulate an arbitrarily long real-time pause: the game clock does not advance.
        check(!link.Expired(28f) && link.Remaining(28f)==42f
            && !link.Expired(28f) && link.Remaining(28f)==42f
            && link.Remaining(38f)==32f,
            "spatial lifetime retains 42 seconds across a paused simulation and resumes normally");
        using (var mod=Mono.Cecil.AssemblyDefinition.ReadAssembly(typeof(SpatialAnomalyLink).Assembly.Location))
        {
            var clock=mod.MainModule.GetType(typeof(SpatialAnomalyLink).FullName).Methods.Single(m=>m.Name=="get_GameplayNow");
            check(clock.Body.Instructions.Any(i=>i.Operand is Mono.Cecil.MethodReference call
                && call.DeclaringType.FullName=="UnityEngine.Time" && call.Name=="get_time"),
                "spatial lifetime uses scaled Unity gameplay time, not wall time");
            foreach(var type in new[]{typeof(AnomalyManager),typeof(AnomalyNetwork)})
            {
                var methods=mod.MainModule.GetType(type.FullName).Methods.Where(m=>m.HasBody).ToArray();
                var linkCalls=methods.SelectMany(m=>m.Body.Instructions).Count(i=>i.Operand is Mono.Cecil.MethodReference call
                    && call.DeclaringType.FullName==typeof(SpatialAnomalyLink).FullName
                    && (call.Name=="TryBind" || call.Name=="TryShift" || call.Name=="Expired" || call.Name=="Remaining" || call.Name=="CanCapture"));
                var clockReads=methods.SelectMany(m=>m.Body.Instructions).Count(i=>i.Operand is Mono.Cecil.MethodReference call
                    && call.DeclaringType.FullName==typeof(SpatialAnomalyLink).FullName && call.Name=="get_GameplayNow");
                check(linkCalls>0 && linkCalls==clockReads, type.Name+": every spatial lifetime operation samples the gameplay clock");
            }
        }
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
        check(AnomalyAbsorption.Drain(0f)==0f
            && AnomalyAbsorption.Drain(AnomalyAbsorption.ImpactAt-.1f)<1f
            && AnomalyAbsorption.Drain(AnomalyAbsorption.ImpactAt)==1f
            && AnomalyAbsorption.Drain(AnomalyAbsorption.DepartureAt)==1f,
            "anomaly finishes draining at the first impact, not the later departure cue");
        check(AnomalyAbsorption.RiftVisible(false) && !AnomalyAbsorption.RiftVisible(true),
            "anomaly rift is visible before impact and cannot reactivate during the departure tail");
        using(var absorptionMod=AssemblyDefinition.ReadAssembly(typeof(AnomalyAbsorption).Assembly.Location))
        {
            var instructions=absorptionMod.MainModule.GetType(typeof(AnomalyAbsorption).FullName)
                .Methods.Single(m=>m.Name=="Tick").Body.Instructions.ToList();
            int hide=instructions.FindIndex(i=>i.Operand is MethodReference call
                && call.DeclaringType.FullName==typeof(AnomalyRiftVisual).FullName && call.Name=="Hide");
            int wave=instructions.FindIndex(i=>i.Operand is MethodReference call
                && call.DeclaringType.FullName==typeof(OdinAwakeningShockwave).FullName && call.Name=="Start");
            int visible=instructions.FindIndex(i=>i.Operand is MethodReference call && call.Name=="RiftVisible");
            int tick=instructions.FindIndex(i=>i.Operand is MethodReference call
                && call.DeclaringType.FullName==typeof(AnomalyRiftVisual).FullName && call.Name=="Tick");
            check(hide>=0 && wave>hide && visible>wave && tick>visible,
                "absorption hides the rift before launching the wave and gates every later visual tick");
        }
        check(!AnomalyAbsorption.CanRevealChoice(true,true,false)
            && AnomalyAbsorption.CanRevealChoice(true,true,true)
            && AnomalyAbsorption.CanRevealChoice(false,true,false)
            && !AnomalyAbsorption.CanRevealChoice(true,false,true),
            "rune visibility and interaction each use their own phase and recover after interruption");
        using(var absorptionMod=AssemblyDefinition.ReadAssembly(typeof(AnomalyAbsorption).Assembly.Location))
        {
            var type=absorptionMod.MainModule.GetType(typeof(AnomalyAbsorption).FullName);
            var visible=type.Methods.Single(m=>m.Name=="get_ChoiceVisible").Body.Instructions;
            var ready=type.Methods.Single(m=>m.Name=="get_ChoiceReady").Body.Instructions;
            check(visible.Any(i=>i.Operand is FieldReference f && f.Name=="struck")
                && ready.Any(i=>i.Operand is FieldReference f && f.Name=="departed"),
                "runes are visible at the shockwave but selection waits for the spectral finale");
        }
        check(!AnomalyAbsorption.ShouldBeginDeparture(false,AnomalyAbsorption.DepartureAt-.01f)
            && AnomalyAbsorption.ShouldBeginDeparture(false,AnomalyAbsorption.DepartureAt)
            && !AnomalyAbsorption.ShouldBeginDeparture(true,AnomalyAbsorption.DepartureAt+1f),
            "both absorption modes start the same final departure exactly once");
        using(var absorptionMod=AssemblyDefinition.ReadAssembly(typeof(AnomalyAbsorption).Assembly.Location))
        {
            var type=absorptionMod.MainModule.GetType(typeof(AnomalyAbsorption).FullName);
            var late=type.Methods.Single(m=>m.Name=="LateTick").Body.Instructions;
            check(!late.Any(i=>i.Operand is FieldReference field && field.Name=="choiceMode")
                && late.Any(i=>i.Operand is MethodReference call && call.Name=="Tick" && call.DeclaringType.Name=="AnomalyPlayerEchoes"),
                "rune choice mode no longer suppresses the final spectral player echoes");
        }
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
        var data = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        SorceryProgression.AwakenFromOdin(data);
        check(AnomalyRegistry.Supports(AnomalyKind.Hidden, AnomalyRegistry.Learned(data)), "Odin's gift enables hidden anomaly independent of slots");
        check(AnomalyRewardService.Close(data, "first", 123, 42, Vector3.up, Vector3.right)
            && data.anomaliesCompleted == 1 && data.learnedAbilities.Count == 1
            && data.learnedModifiers.Count == 0 && data.fragments == 0 && data.pendingAnomalyOffer.options.Count == 2,
            "closing an anomaly saves two choices rather than granting an ability or currency");
        var firstOffer = data.pendingAnomalyOffer;
        check(firstOffer.options.Count(o => o.modifier == null) == 1
            && firstOffer.options.Count(o => o.modifier != null) == 1,
            "first offer contains one available ability and one eligible modifier");
        check(!AnomalyRewardService.Learn(data, "wrong", 0, out _)
            && !AnomalyRewardService.Learn(data, "first", 2, out _)
            && !AnomalyRewardService.Close(data, "first", 123, 42, Vector3.up, Vector3.right)
            && !AnomalyRewardService.Close(data, "next", 456, 42, Vector3.up, Vector3.right),
            "invalid choices, retries and another closure cannot reroll an outstanding offer");
        string options = string.Join("|", firstOffer.options.Select(o => o.ability + "/" + o.modifier));
        data.anomalyDetectorMode = (int)AnomalyDetectorMode.Audio;
        data = SorceryDataCodec.Copy(data);
        SorceryPersistence.Validate(data);
        check(data.anomalyDetectorMode == (int)AnomalyDetectorMode.Audio
            && data.pendingAnomalyOffer.receipt == "first"
            && string.Join("|",data.pendingAnomalyOffer.options.Select(o=>o.ability+"/"+o.modifier)) == options,
            "detector preference and exact rune offer survive character save");
        check(AnomalyRewardService.Relocate(data,"first",84,new Vector3(12,2,7),Vector3.forward)
            && data.pendingAnomalyOffer.world==84 && data.pendingAnomalyOffer.x==12
            && string.Join("|",data.pendingAnomalyOffer.options.Select(o=>o.ability+"/"+o.modifier)) == options,
            "recovery moves the same offer across worlds without reroll");
        int selected = data.pendingAnomalyOffer.options.FindIndex(o => o.modifier == null);
        check(AnomalyRewardService.Learn(data, "first", selected, out var learnedRune)
            && SorceryProgression.FindAbility(data,learnedRune.ability)!=null
            && data.pendingAnomalyOffer == null && data.learnedAbilities.Count==2 && data.learnedModifiers.Count==0,
            "studying one rune unlocks exactly that ability and removes both options");
        check(!AnomalyRewardService.Learn(data,"first",1-selected,out _)
            && !AnomalyRewardService.Close(data,"first",123,42,Vector3.up,Vector3.right),
            "duplicate study and closure cannot learn the unselected rune");
        int purchasedSlots=data.slots.Count;
        long slotSpend=data.slotFragmentsSpent;
        bool sawSingle=false, exhausted=false;
        for (int i=0;i<30;i++)
        {
            string receipt="receipt"+i;
            check(AnomalyRewardService.Close(data,receipt,i,42,Vector3.up,Vector3.right),
                "accepted unique closure "+i);
            var offer=data.pendingAnomalyOffer;
            if(offer==null) { exhausted=true; break; }
            check(offer.options.All(o=>AnomalyRewardService.Eligible(data,o))
                && offer.options.Select(o=>o.ability+"/"+o.modifier).Distinct().Count()==offer.options.Count,
                "only distinct currently unlearned options are offered");
            sawSingle |= offer.options.Count==1;
            int ability=offer.options.FindIndex(o=>o.modifier==null);
            check(AnomalyRewardService.Learn(data,receipt,ability>=0?ability:0,out _)
                && data.pendingAnomalyOffer==null,"one successful study consumes choice");
        }
        check(sawSingle && exhausted && data.learnedAbilities.Count == 3 && data.learnedModifiers.Count == 12 && data.fragments == 0,
            "last remaining option is offered alone; all learned means hunt-only without direct currency");
        var invalidated=new PlayerSorceryData { version=PlayerSorceryData.CurrentVersion };
        SorceryProgression.AwakenFromOdin(invalidated);
        AnomalyRewardService.Close(invalidated,"external-learn",3,42,Vector3.up,Vector3.right);
        var invalidChoices = invalidated.pendingAnomalyOffer.options.ToArray();
        foreach(var option in invalidChoices)
            if(option.modifier==null) SorceryProgression.Learn(invalidated,option.ability);
            else SorceryProgression.LearnModifier(invalidated,option.ability,option.modifier);
        check(!AnomalyRewardService.Learn(invalidated,"external-learn",0,out _)
            && AnomalyRewardService.ClearUnavailable(invalidated,"external-learn")
            && invalidated.pendingAnomalyOffer==null,
            "debug/catalog changes cannot allow duplicate study or strand an unavailable offer");
        var stoneA=AnomalyRewardStone.Outline(0);var stoneB=AnomalyRewardStone.Outline(1);
        bool closedShape=stoneA.Length==stoneB.Length && !stoneA.SequenceEqual(stoneB);
        foreach(var outline in new[]{stoneA,stoneB})
        {
            float signedArea=0;
            for(int i=0;i<outline.Length;i++)
            {
                Vector2 a=outline[i],b=outline[(i+1)%outline.Length];
                signedArea+=a.x*b.y-b.x*a.y;
                for(int ring=0;ring<4;ring++)
                {
                    var v=AnomalyRewardStone.RingPoint(a,i,ring,0);
                    closedShape &= v.magnitude+.10f<AnomalyRewardStone.Clearance;
                    if(ring==0)closedShape &= v.z==AnomalyRewardStone.FaceDepth;
                }
            }
            closedShape &= signedArea>.55f && outline.Min(v=>v.y)<-.40f
                && outline.Count(v=>v.y==outline.Min(p=>p.y))==1;
        }
        check(closedShape,"reward stones have asymmetric chipped outlines, planar inscription faces and clearance for bobbing");
        var studyOrigin = new Vector3(3, 1, 4);
        var rejectedOrigin = new Vector3(5, 1, 4);
        var markTarget = new Vector3(3, 1.5f, 1);
        bool converge = true, dissolve = true, spread = true;
        for(int i=0;i<AnomalyRuneStudyFx.StrandCount;i++)
        {
            var start = AnomalyRuneStudyFx.StudyPath(studyOrigin,markTarget,0,i,false);
            var arrival = AnomalyRuneStudyFx.StudyPath(studyOrigin,markTarget,1,i,false);
            var scatterEnd = AnomalyRuneStudyFx.ScatterPath(rejectedOrigin,Vector3.forward,1,i,false);
            converge &= arrival==markTarget && (start-studyOrigin).magnitude > .2f;
            dissolve &= OdinCircleSelection.Finite(scatterEnd) && scatterEnd.y > rejectedOrigin.y+.8f
                && (scatterEnd-rejectedOrigin).magnitude > .9f && (scatterEnd-markTarget).magnitude > 1f;
            if(i>0) spread &= (scatterEnd-AnomalyRuneStudyFx.ScatterPath(rejectedOrigin,Vector3.forward,1,i-1,false)).magnitude > .25f;
        }
        check(converge && dissolve && spread,"chosen rune strands reach the mark while rejected strands spread into the air");
        check(AnomalyRuneStudyFx.StrandCount==9 && AnomalyRuneStudyFx.ActivePackets(true)==3
            && AnomalyRuneStudyFx.ThreadWidth(0,false)>AnomalyRuneStudyFx.ThreadWidth(0,true),
            "rune study has a stronger multi-strand effect and retains reduced-effects presentation");
        bool shortTails = true, moved = true, staggered = false;
        int previousVisible = -1;
        var heads = new float[AnomalyRuneStudyFx.PacketCount];
        for(int frame=0;frame<=85;frame++)
        {
            int visible=0;
            for(int packet=0;packet<heads.Length;packet++)
                if(AnomalyRuneStudyFx.PacketWindow(frame*.01f,.85f,packet,false,out var tail,out var head,out var alpha))
                {
                    visible++;
                    shortTails &= head>tail && head-tail<=.226f && alpha>0f && alpha<=1f;
                    moved &= head>=heads[packet]; heads[packet]=head;
                }
            if(previousVisible>=0 && visible!=previousVisible) staggered=true;
            previousVisible=visible;
        }
        check(shortTails && moved && staggered && heads.All(h=>h>.85f)
            && !AnomalyRuneStudyFx.PacketWindow(.85f,.85f,0,false,out _,out _,out _),
            "rune energy packets move in staggered short trails and finish without leaving drawn lines");
        check(AnomalyRuneStudyFx.ActivePackets(false)==15 && AnomalyRuneStudyFx.ActivePackets(true)==3,
            "rune effect bounds luminous packets and retains the reduced effect setting");
        check(AnomalyRuneVision.WorldStrength(0,false)==0 && AnomalyRuneVision.WorldStrength(.5f,false)>.99f
            && AnomalyRuneVision.WorldStrength(1.7f,false)==0 && AnomalyRuneVision.WorldStrength(.5f,true)<.35f,
            "Odin rune vision grades the world only for a bounded, accessibility-aware interval");
        check(AnomalyRuneVision.EyeStrength(.01f,false)==0 && AnomalyRuneVision.EyeStrength(.25f,false)>.6f
            && AnomalyRuneVision.EyeStrength(.94f,false)==0 && AnomalyRuneVision.EyeStrength(.25f,true)<.2f,
            "spectral eyes appear once and fade without repeated flashes");
        using(var ravenStream=typeof(AnomalyRuneVision).Assembly.GetManifestResourceStream("ReddeqsUtilitySorcery.Assets.odin_rune_crow.wav"))
        {
            check(ravenStream!=null,"short recorded crow warning is embedded in the mod");
            if(ravenStream!=null)
            {
                using(var buffer=new System.IO.MemoryStream())
                {
                    ravenStream.CopyTo(buffer);
                    var raven=ReddeqsUtilitySorcery.Audio.WavPcm16.Decode(buffer.ToArray());
                    float peak=raven.Samples.Max(v=>Math.Abs(v));
                    check(raven.Channels==1 && raven.SampleRate==44100 && raven.Samples.Length>22000
                        && raven.Samples.Length<36000 && peak>.90f && peak<.95f
                        && Math.Abs(raven.Samples[0])<.001f && Math.Abs(raven.Samples[raven.Samples.Length-1])<.001f,
                        "inner crow warning is short, clearly audible, peak-bounded and fade-safe");
                }
            }
        }
        using(var stoneStream=typeof(AnomalyRuneStudyFx).Assembly.GetManifestResourceStream("ReddeqsUtilitySorcery.Assets.odin_rune_stone_break.wav"))
        {
            check(stoneStream!=null,"real stone fracture cue is embedded");
            if(stoneStream!=null)
            {
                using(var buffer=new System.IO.MemoryStream())
                {
                    stoneStream.CopyTo(buffer);
                    var crack=ReddeqsUtilitySorcery.Audio.WavPcm16.Decode(buffer.ToArray());
                    float peak=crack.Samples.Max(v=>Math.Abs(v));
                    check(crack.Channels==1 && crack.SampleRate==44100 && crack.Samples.Length>42000
                        && crack.Samples.Length<50000 && peak>.85f && peak<.9f
                        && Math.Abs(crack.Samples[0])<.001f && Math.Abs(crack.Samples[crack.Samples.Length-1])<.001f,
                        "stone break is a short monophonic impact with headroom and an edited tail");
                }
            }
        }
        var sound=AnomalyRuneStudyFx.StudySound();
        check(sound.Length==29760 && sound.All(v=>!float.IsNaN(v)&&!float.IsInfinity(v)&&Math.Abs(v)<=1f)
            && sound.Any(v=>Math.Abs(v)>.05f) && Math.Abs(sound[0])<.001f && Math.Abs(sound[sound.Length-1])<.001f,
            "original rune study cue is finite, audible, normalized and smoothly bounded");
        check(SorceryProgression.ModifierLearned(data, AbilityIds.Clairvoyance, ModifierIds.Afterimage)
            && !SorceryProgression.Parameter(data, AbilityIds.Clairvoyance, ModifierIds.Afterimage),
            "Afterimage is discoverable through anomalies but must be enabled in Trance");
        check(data.learnedModifiers.TrueForAll(m => m.fragmentsSpent == 0),
            "anomaly modifier discoveries never spend Arcane Knowledge");
        check(data.slots.Count==purchasedSlots && data.slotFragmentsSpent==slotSpend,
            "anomaly rewards never unlock or charge ability slots");
        check(SorceryProgressionEconomy.SlotCost(1)==50 && SorceryProgressionEconomy.SlotCost(2)==250,
            "slots retain purchase-only progression at updated prices");
    }
}
