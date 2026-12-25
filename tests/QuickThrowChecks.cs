using System;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using ReddeqsUtilitySorcery.Input;
using ReddeqsUtilitySorcery.Progression;
using UnityEngine;

internal static class QuickThrowChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var gesture=new AbilityHoldGesture();
        gesture.Press(0,0.7f);
        check(gesture.Tick(true,true,0.69f)==AbilityGestureAction.None,"Quick Throw: sub-threshold hold does not fire");
        check(gesture.Tick(false,true,0.69f)==AbilityGestureAction.Tap&&!gesture.Active,"Quick Throw: short release performs exactly one ordinary tap");
        gesture.Press(0,0.7f);
        check(gesture.Tick(false,true,0.701f)==AbilityGestureAction.Tap,"Quick Throw: release observed on a late threshold frame cannot manufacture a hold");
        gesture.Press(1,0.7f);
        check(gesture.Tick(true,true,1.7f)==AbilityGestureAction.Hold,"Quick Throw: exact threshold fires before release");
        for(var t=2;t<10;t++)check(gesture.Tick(true,true,t)==AbilityGestureAction.None,"Quick Throw: continued hold never repeats, including failed attempts");
        check(gesture.Tick(false,true,10)==AbilityGestureAction.None&&!gesture.Active,"Quick Throw: release after long hold does not capture");
        gesture.Press(0,0.7f,false);
        check(gesture.Tick(true,true,2)==AbilityGestureAction.None&&gesture.Tick(false,true,3)==AbilityGestureAction.Tap,
            "Quick Throw: already held object only releases on key-up, even after a long hold, without scanning");
        foreach(var reason in new[]{"menu","trance","focus","death","teleport","cutscene","disconnect","selection","modifier off","disable"})
        {
            gesture.Press(0,0.7f);gesture.Cancel();
            check(gesture.Tick(true,true,1)==AbilityGestureAction.None&&gesture.Tick(false,true,2)==AbilityGestureAction.None,"Quick Throw: cancellation cannot leave deferred action: "+reason);
        }
        gesture.Press(0,0.7f);
        check(gesture.Tick(true,false,0.2f)==AbilityGestureAction.None&&gesture.Tick(false,false,0.3f)==AbilityGestureAction.None,"Quick Throw: releasing required shortcut modifier cancels gesture");
        var shortcut=new KeyboardShortcut(KeyCode.F,KeyCode.LeftShift);
        check(GameplayShortcut.IsDown(shortcut,k=>k==KeyCode.F,k=>k==KeyCode.LeftShift||k==KeyCode.W)
            &&GameplayShortcut.ModifiersHeld(shortcut,k=>k==KeyCode.LeftShift||k==KeyCode.W),"Quick Throw: configured modifier chord tolerates movement keys");
        var a=new ZDOID(10,1);var b=new ZDOID(10,2);
        check(QuickThrowSelection.Prefer(1,a,2,b)&&!QuickThrowSelection.Prefer(2,a,1,b),"Quick Throw: closest surface distance wins");
        check(QuickThrowSelection.Prefer(1,a,1,b)&&!QuickThrowSelection.Prefer(1,b,1,a),"Quick Throw: equal-distance selection is stable by ZDOID");
        check(!QuickThrowSelection.Prefer(float.NaN,a,2,b)&&!QuickThrowSelection.Prefer(float.PositiveInfinity,a,2,b),"Quick Throw: invalid geometry cannot select a target");
        var position=new Vector3(-3,2,0);var aim=new Vector3(0,8,12);var direction=aim-position;
        var gain=TelekinesisThrowMath.ImpulseVelocity(Vector3.zero,direction,50,50);
        check(Math.Abs(gain.magnitude-50)<0.001f&&Vector3.Dot(gain.normalized,direction.normalized)>0.999f,"Quick Throw: impulse aims from object center toward crosshair point including vertical offset");
        var heavy=50*TelekinesisBalance.MassResponse(1000,20,0.65f);
        check(heavy>0&&heavy<50,"Quick Throw: heavy objects receive less acceleration");
        check((new Vector3(5,0,0)+TelekinesisThrowMath.ImpulseVelocity(new Vector3(5,0,0),Vector3.right,200,50)).magnitude<=50.001f,"Quick Throw: separate velocity cap bounds resulting speed");
        check(TelekinesisThrowMath.Damage(20,50,0.15f,0.5f,2,250)==250,"Quick Throw: existing impact damage cap remains effective at high speed");
        var book=new TelekinesisReservationBook();
        check(book.Reserve(10,"first","flight-a")&&!book.Reserve(20,"first","flight-b"),"Quick Throw: competing players cannot reserve the same object");
        book.ReleasePlayer(10,"flight-a");
        check(book.Reserve(10,"second","flight-c")&&!book.Reserve(20,"first","flight-b"),"Quick Throw: next gesture can reserve another object while prior flight retains its own lock");
        book.Release(10,"first","flight-a");
        check(!book.Reserve(10,"third","flight-d"),"Quick Throw: late previous flight cleanup cannot unlock newer pending request");
        var order=new TelekinesisRequestOrder();
        check(order.Accept(10,1)&&!order.Accept(10,1),"Quick Throw: existing replay order rejects duplicate acquire");
        var progression=new PlayerSorceryData{version=3};SorceryProgression.FirstAwakening(progression);SorceryProgression.Learn(progression,AbilityIds.Telekinesis);
        check(SorceryProgression.LearnModifier(progression,AbilityIds.Telekinesis,ModifierIds.QuickThrow)
            &&!SorceryProgression.LearnModifier(progression,AbilityIds.Telekinesis,ModifierIds.QuickThrow),"Quick Throw: existing progression learns once");
        SorceryProgression.SetParameter(progression,AbilityIds.Telekinesis,ModifierIds.QuickThrow,true);
        check(SorceryProgression.Parameter(SorceryDataCodec.Copy(progression),AbilityIds.Telekinesis,ModifierIds.QuickThrow),"Quick Throw: enabled state survives actual save codec");
        SorceryProgression.SetParameter(progression,AbilityIds.Telekinesis,ModifierIds.QuickThrow,false);
        check(!SorceryProgression.Parameter(SorceryDataCodec.Copy(progression),AbilityIds.Telekinesis,ModifierIds.QuickThrow),"Quick Throw: disabled state persists independently");
        Inspect(check);
    }
    private static void Inspect(Action<bool,string> check)
    {
        var assembly=typeof(QuickThrowSelection).Assembly;
        using var module=ModuleDefinition.ReadModule(assembly.Location);
        TypeDefinition Type(string name)=>module.Types.Single(t=>t.Name==name);
        MethodDefinition Method(string type,string name)=>Type(type).Methods.Single(m=>m.Name==name);
        bool Calls(MethodDefinition method,string owner,string name)=>method.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name==owner&&m.Name==name);
        var session=Type("QuickThrowSession");
        var allCalls=session.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>().ToArray();
        check(!allCalls.Any(m=>m.DeclaringType.Name=="TelekinesisPhysicsController"||m.Name=="UseEitr"||m.Name=="AddExperience"),"Quick Throw: quick session cannot apply holding physics, spend holding Concentration or grant holding XP");
        check(Calls(Method("QuickThrowTargeting","Aim"),"Physics","RaycastNonAlloc")
            &&Calls(Method("QuickThrowTargeting","Aim"),"Physics","RaycastAll")
            &&Calls(Method("QuickThrowTargeting","Aim"),"QuickThrowTargeting","NearestAim"),
            "Quick Throw: bounded reusable aim buffer with complete overflow fallback and nearest-hit selection");
        check(typeof(TelekinesisNetworkObject).GetField("radii",BindingFlags.Static|BindingFlags.NonPublic)
            .FieldType.GetGenericTypeDefinition()==typeof(System.Runtime.CompilerServices.ConditionalWeakTable<,>),
            "Telekinesis: radius cache cannot strongly retain live objects");
        check(Method("TelekinesisThrowController","Launch").Body.ExceptionHandlers.Any(h=>h.CatchType?.FullName=="System.Exception"),
            "Telekinesis: committed launch isolates optional XP callback failures");
        check(Calls(Method("QuickThrowDiagnostics","Rejected"),"ManualLogSource","LogDebug")
            &&!Calls(Method("QuickThrowDiagnostics","Rejected"),"ManualLogSource","LogWarning"),
            "Quick Throw: expected rejections use debug logging, not warnings");
        check(Calls(Method("QuickThrowSession","FixedTick"),"TelekinesisThrowController","Launch"),"Quick Throw: actual execution reuses the existing throw controller");
        check(Calls(Method("QuickThrowTargeting","Resolve"),"Physics","OverlapSphereNonAlloc")
            &&Calls(Method("QuickThrowTargeting","Resolve"),"TelekinesisTargets","Resolve")
            &&Calls(Method("QuickThrowTargeting","Spatial"),"TelekinesisTargetAdapter","DistanceTo"),"Quick Throw: production scan reuses adapters and closest surface distance");
        check(Calls(Method("QuickThrowTargeting","Spatial"),"TelekinesisPermissions","Allowed")
            &&Calls(Method("QuickThrowTargeting","Spatial"),"QuickThrowTargeting","Clear")
            &&Calls(Method("QuickThrowTargeting","Clear"),"Physics","RaycastAll"),"Quick Throw: selection checks wards and solid visibility");
        check(Calls(Method("QuickThrowTargeting","Suitable"),"Rigidbody","get_isKinematic")
            &&Calls(Method("QuickThrowTargeting","Suitable"),"ZNetView","IsValid"),"Quick Throw: adapter overrides cannot bypass kinematic or invalid network-object exclusion");
        check(Calls(Method("TelekinesisThrowController","Launch"),"TelekinesisTargetAdapter","ApplyImpulse")
            &&Calls(Method("TelekinesisThrowController","Launch"),"TelekinesisImpactHandler","Initialize"),"Quick Throw: physical launch retains native adapter and common impact lifecycle");
        check(Method("TelekinesisThrowController","Launch").Body.Instructions.Count(i=>i.Operand is MethodReference m&&m.Name=="AddExperience")==1,
            "Quick Throw: shared throw path has one successful throw XP grant");
        check(Calls(Method("TelekinesisServer","Acquire"),"QuickThrowTargeting","SupportedPrefab"),"Quick Throw: server validates type at acquire");
        check(Calls(Method("TelekinesisServer","Acquire"),"QuickThrowTargeting","NetworkDistance")
            &&Calls(Method("QuickThrowTargeting","NetworkDistance"),"Physics","ClosestPoint"),"Quick Throw: unsimulated server measures prefab collider surface at actual ZDO pose");
        check(Calls(Method("TelekinesisServer","QuickAllowed"),"TelekinesisServer","PlayerAllowed"),"Quick Throw: server checks native identity and published progression with server configuration");
        var available=Method("QuickThrowService","Available");
        foreach(var gate in new[]{"IsAwakened","AbilityAssigned","SelectedAbility","ModifierEnabled"})
            check(Calls(gate=="SelectedAbility"?available:Method("QuickThrowService","Enabled"),"SorceryPersistence",gate),"Quick Throw: actual availability retains progression gate "+gate);
        check(Method("SorceryInput","Update").Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="IsSitting")
            &&Calls(Method("SorceryInput","Update"),"SorceryUI","Open"),"Quick Throw: sitting retains immediate trance route");
        using(var native=ModuleDefinition.ReadModule(typeof(Player).Assembly.Location))
        {
            var use=native.Types.Single(t=>t.Name=="Player").Methods.Single(m=>m.Name=="UseEitr");
            check(use.Body.Instructions.Count(i=>i.Operand is FieldReference f&&f.Name=="m_eitrRate")==1,
                "Quick Throw: actual native UseEitr applies world rate once, callers pass unmultiplied cost");
        }
        check(Calls(Method("TelekinesisNetworkManager","Prepare"),"QuickThrowTargeting","Spatial"),"Quick Throw: existing owner validates geometry before yielding control");
        check(Calls(Method("TelekinesisServer","Receive"),"TelekinesisReservationBook","ReleasePlayer"),"Quick Throw: confirmed flight frees only player slot, retaining object reservation");
        check(Calls(Method("TelekinesisServer","Authorize"),"TelekinesisLease","SpeedLimit")&&Calls(Method("TelekinesisServer","Valid"),"TelekinesisLease","SpeedLimit"),
            "Quick Throw: existing server impact and motion bounds use authorized speed snapshot");
        check(Method("TelekinesisImpactHandler","FixedUpdate").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="forceSweep"),
            "Quick Throw: high-speed large objects also use existing completed-segment sweep");
        foreach(var field in new[]{"Quick","QuickRadius","QuickPower","QuickSpeed","QuickCost","QuickAim"})
            check(Method("TelekinesisLease","Write").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name==field)
                &&Method("TelekinesisLease","Read").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name==field),"Quick Throw: server-approved lease field roundtrip wired in compiled protocol: "+field);
        check(Calls(Method("SorceryInput","Update"),"AbilityHoldGesture","Tick")&&Calls(Method("SorceryInput","Update"),"AbilityController","UseSelectedAbility")
            &&Calls(Method("SorceryInput","Update"),"AbilityController","UseQuickThrow"),"Quick Throw: actual global input routes short/long actions without a keyboard patch");
        var inputInstructions = Method("SorceryInput", "Update").Body.Instructions;
        var creatureCasts = inputInstructions.Where(i => i.Operand is MethodReference m
            && m.DeclaringType.Name == "AbilityController" && m.Name == "TryCreatureForce").ToArray();
        var primaryTick = inputInstructions.Last(i => i.Operand is MethodReference m
            && m.DeclaringType.Name == "AbilityHoldGesture" && m.Name == "Tick");
        check(creatureCasts.Length == 2
            && creatureCasts[0].Previous.OpCode.Code == Mono.Cecil.Cil.Code.Ldc_I4_1
            && creatureCasts[0].Offset < primaryTick.Offset
            && creatureCasts[1].Previous.OpCode.Code == Mono.Cecil.Cil.Code.Ldc_I4_0
            && creatureCasts[1].Offset > primaryTick.Offset,
            "Creature Force: only Pull may cast before tap/hold classification; Push is routed after the primary gesture");
        var root=new DirectoryInfo(AppContext.BaseDirectory);while(root!=null&&!File.Exists(Path.Combine(root.FullName,"ReddeqsUtilitySorcery.csproj")))root=root.Parent;
        var file=new ConfigFile(Path.Combine(root.FullName,".tools/quick-throw-check.cfg"),false){SaveOnConfigSet=false};
        var tuning=new ReddeqsUtilitySorcery.Abilities.Telekinesis.QuickThrowConfig(file);
        check(tuning.HoldThreshold.Value==0.30f && tuning.SearchRadius.Value==10f && tuning.SkillGain.Value==1f
            && tuning.UnlockCost.Value==5,"Quick Throw: approved authored defaults");
        check(!file.Keys.Any(key=>key.Section=="QuickThrow"),"Quick Throw: no public tuning entries");
        var physics=new ReddeqsUtilitySorcery.Abilities.Telekinesis.TelekinesisConfig(file);
        var ordinaryPower = physics.BaseThrowPower.Value;
        var ordinaryLimit = physics.ThrowVelocityLimit.Value;
        check(ordinaryPower.Equals(25f) && ordinaryLimit.Equals(40f),
            "Quick Throw: ordinary throw retains the fixed balance (power 25, limit 40); actual "
            + ordinaryPower + "/" + ordinaryLimit);
        foreach (var power in new[] { 0, 25, 50, 75, 100 })
        {
            var ordinary = ReddeqsUtilitySorcery.Abilities.AbilityBalance.Calculate(AbilityIds.Telekinesis, null, power, 0, (float)ordinaryPower);
            var quick = ReddeqsUtilitySorcery.Abilities.AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.QuickThrow, power, 0);
            check(ordinary.ThrowPower == 25f && quick.ThrowSpeed == 45f && quick.ThrowSpeed > (float)ordinaryLimit,
                "Quick Throw: fixed launch speed remains separate from ordinary throw balance at legacy power " + power);
        }
        var loader=assembly.GetType("ReddeqsUtilitySorcery.UI.TranceAssetRegistry",true).GetMethod("ReadAssetBytes",BindingFlags.Static|BindingFlags.NonPublic);
        var png=File.ReadAllBytes(Path.Combine(root.FullName,"assets/ui/trance/modifiers/telekinesis/quick_throw.png"));
        foreach(var folder in new[]{"assets/ui/trance",".tools/missing-quick-assets"})
            check(((byte[])loader.Invoke(null,new object[]{Path.Combine(root.FullName,folder),"modifiers/telekinesis/quick_throw.png","ReddeqsUtilitySorcery.Trance.modifiers.telekinesis.quick_throw.png"})).SequenceEqual(png),"Quick Throw: actual icon loader resolves "+folder);
    }
}
