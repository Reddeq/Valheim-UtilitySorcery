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
            "anomaly frequency changes new travel budgets without changing default balance");
        check(HiddenAnomalyRift.Opening(30f)<HiddenAnomalyRift.Opening(15f)
            && HiddenAnomalyRift.Opening(15f)<HiddenAnomalyRift.Opening(5f)
            && HiddenAnomalyRift.Opening(5f)==HiddenAnomalyRift.Opening(0f),
            "hidden aperture opens progressively as player approaches");
        check(HiddenAnomalyRift.CanRender(12f,.5f,.5f,4f)
            && !HiddenAnomalyRift.CanRender(31f,.5f,.5f,4f)
            && !HiddenAnomalyRift.CanRender(12f,.5f,.5f,-4f)
            && !HiddenAnomalyRift.CanRender(12f,1.5f,.5f,4f),
            "alternate view is rendered only inside distance and viewport limits");
        check(HiddenFractures.Stage(0,29f)==0 && HiddenFractures.Stage(0,26f)==1
            && HiddenFractures.Stage(1,21f)==2 && HiddenFractures.Stage(2,21.5f)==2
            && HiddenFractures.Stage(2,23f)==1 && HiddenFractures.Stage(0,2f)==6,
            "hidden cuts add one stage per threshold and resist boundary chatter");
        check(HiddenFractures.Repair(0f,2.8f,1f)==1f
            && HiddenFractures.Repair(1.4f,2.8f,1f)>.49f
            && HiddenFractures.Repair(1.4f,2.8f,1f)<.51f
            && HiddenFractures.Repair(2.8f,2.8f,1f)==0f
            && HiddenFractures.Repair(5f,2.8f,.5f)==0f,
            "hidden absorption continuously repairs screen before impact");
        check(HiddenFractures.RepairStage(1f)==6 && HiddenFractures.RepairStage(.84f)==6
            && HiddenFractures.RepairStage(5f/6f)==5 && HiddenFractures.RepairStage(.01f)==1
            && HiddenFractures.RepairStage(0f)==0,
            "glass mending emits one cue for each retracting cut");
        var glass=Enumerable.Range(0,1000).Select(i=>i/1000f).ToArray();
        var reversed=HiddenFractures.RepairSound(glass,1000,1);
        check(reversed.Length==310 && reversed[0]==0f && reversed[309]==0f
            && reversed[30]>reversed[200] && glass[309]==.309f,
            "glass mending reverses a short transient with endpoints faded");
        var pane=new Vector3[26];
        for(int i=0;i<13;i++){pane[i*2]=new Vector3(-.5f,i*.25f-1.5f,0);pane[i*2+1]=new Vector3(.5f,i*.25f-1.5f,0);}
        var web=new HiddenCrackWeb();web.Generate(pane,1f,0f);
        check(web.Vertices.Count>350 && web.Colors.Count==web.Vertices.Count
            && web.Triangles.All(i=>i>=0 && i<web.Vertices.Count)
            && web.Vertices.Any(v=>v.x>1f) && web.Vertices.Any(v=>v.x< -1f),
            "crack branches radiate from both edges with valid tapered mesh triangles");
        web.Generate(pane,1f,1f);
        check(web.Vertices.Count==0 && web.Triangles.Count==0,"crack web disappears when repaired");
        check(HiddenAnomalyRift.RetryDelay(1)==2f && HiddenAnomalyRift.RetryDelay(2)==4f
            && HiddenAnomalyRift.RetryDelay(4)==16f && HiddenAnomalyRift.RetryDelay(100)==30f,
            "viewpoint recovery retries with bounded increasing backoff");
        check(!HiddenAnomalyRift.RebuildWebTopology(880,880) && HiddenAnomalyRift.RebuildWebTopology(880,0)
            && HiddenAnomalyRift.RebuildWebTopology(0,880),
            "stable ribbon count reuses the native web mesh index buffer");
        web.Generate(pane,1f,0f);
        var indices=web.Triangles.ToArray();
        web.Generate(pane,1f,0f);
        check(indices.SequenceEqual(web.Triangles),"web reuses its index pattern across animated poses");
        var compiled=typeof(HiddenAnomalyRift).Assembly;
        foreach(string name in new[]{"anomalypressure","hiddenanomaly"})
        {
            using var stream=compiled.GetManifestResourceStream("ReddeqsUtilitySorcery.Assets."+name);
            var magic=new byte[7];
            check(stream!=null && stream.Read(magic,0,magic.Length)==magic.Length
                && System.Text.Encoding.ASCII.GetString(magic)=="UnityFS",
                "compiled plugin contains required Unity shader bundle "+name);
        }
        using(var audio=compiled.GetManifestResourceStream("ReddeqsUtilitySorcery.Assets.anomaly_glass.wav"))
        {
            check(audio!=null,"compiled plugin contains required glass audio");
            using var glassData=new System.IO.MemoryStream();audio.CopyTo(glassData);
            var pcm=ReddeqsUtilitySorcery.Audio.WavPcm16.Decode(glassData.ToArray());
            check(pcm.Channels==1 && pcm.SampleRate==44100 && pcm.Samples.Length>20000,
                "embedded glass audio is the expected mono waveform");
        }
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
                && call.DeclaringType.FullName==typeof(AnomalyAbsorption).FullName && call.Name=="HideRift");
            int wave=instructions.FindIndex(i=>i.Operand is MethodReference call
                && call.DeclaringType.FullName==typeof(OdinAwakeningShockwave).FullName && call.Name=="Start");
            int visible=instructions.FindIndex(i=>i.Operand is MethodReference call && call.Name=="RiftVisible");
            int tick=instructions.FindIndex(i=>i.Operand is MethodReference call
                && call.DeclaringType.FullName==typeof(AnomalyRiftVisual).FullName && call.Name=="Tick");
            int hiddenTick=instructions.FindIndex(i=>i.Operand is MethodReference call
                && call.DeclaringType.FullName==typeof(HiddenAnomalyRift).FullName && call.Name=="Tick");
            var hideCalls=absorptionMod.MainModule.GetType(typeof(AnomalyAbsorption).FullName)
                .Methods.Single(m=>m.Name=="HideRift").Body.Instructions;
            bool hidesBoth=hideCalls.Any(i=>i.Operand is MethodReference call && call.Name=="Hide"
                && call.DeclaringType.FullName==typeof(HiddenAnomalyRift).FullName)
                && hideCalls.Any(i=>i.Operand is MethodReference call && call.Name=="Hide"
                && call.DeclaringType.FullName==typeof(AnomalyRiftVisual).FullName);
            check(hide>=0 && wave>hide && visible>wave && tick>visible && hiddenTick>visible && hidesBoth,
                "absorption hides the rift before launching the wave and gates every later visual tick");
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
        var counts=new int[3];
        for(int roll=0;roll<100;roll++)
            counts[(int)AnomalyRewardService.RollKind(roll,true,true)]++;
        check(counts[(int)AnomalyRewardKind.Ability]==10
            && counts[(int)AnomalyRewardKind.Modifier]==10 && counts[(int)AnomalyRewardKind.Knowledge]==80,
            "exact fixed 10/10/80 reward percentile bands");
        for(int roll=0;roll<100;roll++)
        {
            check(AnomalyRewardService.RollKind(roll,false,false)==AnomalyRewardKind.Knowledge,
                "exhausted reward categories fall back to knowledge without reroll "+roll);
            check(AnomalyRewardService.RollKind(roll,false,true)==(roll>=10 && roll<20
                ?AnomalyRewardKind.Modifier:AnomalyRewardKind.Knowledge),
                "missing ability pool cannot inflate modifier chance "+roll);
        }
        var data = new PlayerSorceryData { version = PlayerSorceryData.CurrentVersion };
        SorceryProgression.AwakenFromOdin(data);
        check(AnomalyRegistry.Supports(AnomalyKind.Hidden, AnomalyRegistry.Learned(data)), "Odin's gift enables hidden anomaly independent of slots");
        check(AnomalyRewardService.Apply(data, "first", 123, out var reward) && reward.Kind == AnomalyRewardKind.Ability
            && data.anomaliesCompleted == 1, "first anomaly grants a missing ability");
        data.anomalyDetectorMode = (int)AnomalyDetectorMode.Audio;
        data = SorceryDataCodec.Copy(data);
        check(data.anomalyDetectorMode == (int)AnomalyDetectorMode.Audio, "detector preference persists in character save");
        check(!AnomalyRewardService.Apply(data, "first", 123, out _), "persisted receipt cannot grant twice");
        int purchasedSlots=data.slots.Count;
        long slotSpend=data.slotFragmentsSpent;
        for (int i = 0; i < 500; i++)
            check(AnomalyRewardService.Apply(data, "receipt" + i, i, out _), "eligible reward or knowledge fallback " + i);
        check(data.learnedAbilities.Count == 3 && data.learnedModifiers.Count == 12 && data.fragments > 0,
            "anomalies unlock all three abilities and twelve modifiers and continue with knowledge");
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
