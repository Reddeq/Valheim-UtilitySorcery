using System;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using Mono.Cecil;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using UnityEngine;

internal static class QuickThrowCombatChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var zero=Vector3.zero;var front=new Vector3(0,0,20);var a=new ZDOID(1,1);var b=new ZDOID(1,2);
        check(QuickThrowPrediction.InCone(zero,Vector3.forward,front,12,30),"Quick combat: enemy centered in assist cone");
        check(QuickThrowPrediction.InCone(zero,Vector3.forward,new Vector3(3,0,20),12,30),"Quick combat: near-crosshair enemy accepted");
        check(!QuickThrowPrediction.InCone(zero,Vector3.forward,new Vector3(8,0,20),12,30)
            &&!QuickThrowPrediction.InCone(zero,Vector3.forward,new Vector3(0,0,31),12,30),"Quick combat: angle and range independently bounded");
        check(!QuickThrowPrediction.InCone(zero,Vector3.forward,-front,12,30),"Quick combat: enemies behind caster cannot replace crosshair target");
        check(QuickThrowCombatRules.Prefer(1,25,a,3,2,b),"Quick combat: angular proximity takes precedence over nearest enemy");
        check(QuickThrowCombatRules.Prefer(1.05f,4,a,1,20,b)&&!QuickThrowCombatRules.Prefer(4,1,a,1,20,b),"Quick combat: near-equal angles prefer distance; off-axis nearest target does not win");
        check(QuickThrowCombatRules.Prefer(1,10,a,1,10,b)&&!QuickThrowCombatRules.Prefer(1,10,b,1,10,a),"Quick combat: equal assist scores are stable by ID");
        check(!QuickThrowCombatRules.Prefer(1.15f,1,a,1,20,b),"Quick combat: near-angle tie policy cannot drift across bins toward an off-axis enemy");
        foreach(var reason in new[]{"self","dead","neutral","tamed","animal","ward","pvp"})
            check(!QuickThrowCombatRules.Eligible(reason=="self",reason=="dead",reason=="pvp",false,
                reason=="tamed",reason!="neutral",reason!="animal",reason!="ward"),"Quick combat: automatic target policy excludes "+reason);
        check(QuickThrowCombatRules.Eligible(false,false,true,true,false,false,false,true),"Quick combat: existing legal PvP can be assisted");
        check(QuickThrowCombatRules.Eligible(false,false,false,false,false,true,true,true),"Quick combat: hostile living monster can be assisted");
        var target=new Vector3(0,0,10);var gravity=new Vector3(0,-9.81f,0);
        check(QuickThrowPrediction.Aim(zero,zero,50,50,target,zero,zero,1)==target,"Quick combat: stationary target needs no horizontal lead");
        foreach(var x in new[]{-4f,4f})
        {
            var point=QuickThrowPrediction.Aim(zero,zero,50,50,target,new Vector3(x,0,0),gravity,1);
            check(Math.Sign(point.x)==Math.Sign(x)&&point.y>0,"Quick combat: lateral lead and ballistic compensation: "+x);
        }
        check(QuickThrowPrediction.Aim(zero,zero,50,50,target,new Vector3(0,0,-5),zero,1).z<10
            &&QuickThrowPrediction.Aim(zero,zero,50,50,target,new Vector3(0,0,5),zero,1).z>10,"Quick combat: approaching and retreating target lead differ");
        foreach(var y in new[]{-5f,5f})
        {
            var point=QuickThrowPrediction.Aim(zero,zero,50,50,new Vector3(0,y,10),Vector3.right,gravity,1);
            check(TelekinesisThrowMath.Finite(point)&&point.x>0&&point.y>y,"Quick combat: bounded above/below horizon prediction "+y);
        }
        var light=QuickThrowPrediction.Aim(zero,zero,50,50,target,Vector3.right*2,zero,1);
        var heavy=QuickThrowPrediction.Aim(zero,zero,15,50,target,Vector3.right*2,zero,1);
        check(heavy.x>light.x,"Quick combat: heavier slower launch uses longer lead, not fixed 50 m/s");
        var shortened=QuickThrowPrediction.Solve(zero,zero,5,50,target,Vector3.right,zero,1,true,out var shortenedTime,out var predictionReason);
        check(shortened.x>0&&shortened.x<=0.5f&&shortenedTime<=0.5f&&predictionReason=="PredictionShortened","Quick combat: over-horizon intercept uses a bounded shorter lead");
        foreach(var invalid in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity})
            check(QuickThrowPrediction.Aim(zero,zero,50,50,target,new Vector3(invalid,0,0),zero,1)==target,"Quick combat: invalid target velocity does not create invalid aim");
        check(QuickThrowPrediction.Aim(zero,zero,0,50,target,Vector3.right,zero,1)==target,"Quick combat: unavailable launch speed falls back");
        check(QuickThrowPrediction.Aim(zero,zero,50,50,target,Vector3.right*4,zero,0.1f).x<=0.2001f,"Quick combat: partial prediction respects the configured horizon");
        check(QuickThrowPrediction.Aim(zero,zero,50,50,target,new Vector3(0,0,-1000),zero,1)==target,"Quick combat: lead cannot reverse the initial direction");
        var velocity=Vector3.forward*50;
        for(var i=0;i<25;i++)
        {
            var delta=QuickThrowPrediction.Correction(velocity,new Vector3(1,0,1),30*0.02f,50);
            check(Vector3.Angle(velocity,velocity+delta)<=0.61f&&(velocity+delta).magnitude<=50.001f,"Quick combat: each physical steering step respects turn rate/speed");
            velocity+=delta;
        }
        check(Vector3.Angle(Vector3.forward,velocity)<=15.01f,"Quick combat: default half-second total correction is at most 15 degrees");
        check(QuickThrowPrediction.Correction(Vector3.forward*50,-Vector3.forward,30,50)==zero
            &&QuickThrowPrediction.Correction(zero,Vector3.forward,1,50)==zero,"Quick combat: no reverse turn or extra launch impulse from rest");
        var response=TelekinesisBalance.MassResponse(1000,20,0.65f);
        var heavyTurn=QuickThrowPrediction.Correction(Vector3.forward*10,new Vector3(1,0,1),15*response,50);
        check(Vector3.Angle(Vector3.forward,Vector3.forward*10+heavyTurn)<15*response+0.01f,"Quick combat: heavy objects also turn more slowly");
        check(QuickThrowPrediction.PreparationOffset(new Vector3(0,1.2f,0),1.2f)
            &&!QuickThrowPrediction.PreparationOffset(new Vector3(0,2,0),1.2f)
            &&!QuickThrowPrediction.PreparationOffset(new Vector3(0.3f,0,0),1.2f)
            &&!QuickThrowPrediction.PreparationOffset(new Vector3(0,-1,0),1.2f),"Quick combat: server lift envelope bounds height, lateral drift and downward movement");
        check(QuickThrowPrediction.PreparationTime(0.18f,0.18f)&&!QuickThrowPrediction.PreparationTime(2,0.18f)
            &&!QuickThrowPrediction.PreparationTime(float.NaN,0.18f),"Quick combat: preparation includes bounded network grace, never an indefinite hold");
        var straight=Vector3.forward*50;var ballistic=straight+gravity*0.2f;
        check(QuickThrowPrediction.Motion(straight,ballistic,gravity,0.2f,0,30,50),"Quick combat: ballistic gravity is not mistaken for steering");
        check(!QuickThrowPrediction.Motion(straight,Vector3.right*50,gravity,0.2f,0.2f,30,50),"Quick combat: server rejects unexplained 90-degree correction");
        check(!QuickThrowPrediction.Motion(straight,Vector3.forward*100,gravity,0.2f,0.2f,30,50),"Quick combat: server rejects arbitrary velocity gain");
        var eightDegrees=straight+QuickThrowPrediction.Correction(straight,new Vector3(1,0,1),8,50);
        check(!QuickThrowPrediction.Motion(straight,eightDegrees,zero,0.2f,0,30,50),"Quick combat: expired/unavailable steering has no new turn allowance");
        var state=new TelekinesisNetworkState();state.Transition(TelekinesisPhase.Held);
        check(state.Transition(TelekinesisPhase.Preparing)&&!state.AcceptImpact(1)&&!state.Transition(TelekinesisPhase.Preparing),"Quick combat: bounded preparation is not a projectile or repeatable preparation");
        check(state.Transition(TelekinesisPhase.Launching)&&state.Transition(TelekinesisPhase.Launched)&&!state.Transition(TelekinesisPhase.Preparing),"Quick combat: completed launch cannot re-enter preparation");
        var cancelled=new TelekinesisNetworkState();cancelled.Transition(TelekinesisPhase.Held);cancelled.Transition(TelekinesisPhase.Preparing);
        check(cancelled.Transition(TelekinesisPhase.Released)&&!cancelled.Transition(TelekinesisPhase.Launching)&&!cancelled.AcceptImpact(1),
            "Quick combat: death/disconnect/denied preparation cannot resume launch or damage");
        Stabilization(check);
        DeferredContactChecks(check);
        CreatureStopChecks(check);
        HealthAndGeometry(check);
        Inspect(check);
    }
    private static void CreatureStopChecks(Action<bool,string> check)
    {
        var previous=new Vector3(1,2,3);var current=new Vector3(1,2,4);
        check(TelekinesisThrowMath.ContactCenter(previous,current,0.25f)==new Vector3(1,2,3.25f),
            "Quick stop: swept contact places the body on the actual completed segment before the creature");
        check(TelekinesisThrowMath.ContactCenter(previous,current,0)==previous
            &&TelekinesisThrowMath.ContactCenter(previous,current,10)==current
            &&TelekinesisThrowMath.ContactCenter(previous,current,-1)==previous,
            "Quick stop: contact placement cannot rewind before the last pose or advance beyond the completed step");
        check(TelekinesisThrowMath.ContactCenter(previous,previous,1)==previous
            &&TelekinesisThrowMath.ContactCenter(previous,current,float.NaN)==current,
            "Quick stop: zero travel and invalid distance do not manufacture a remote collision position");
        var diagonal=new Vector3(2,4,5);var distance=Vector3.Distance(previous,diagonal);
        foreach(var fraction in new[]{0f,0.1f,0.5f,1f})
        {
            var point=TelekinesisThrowMath.ContactCenter(previous,diagonal,distance*fraction);
            check(Vector3.Distance(point,previous)<=distance+0.0001f&&Vector3.Distance(point,diagonal)<=distance+0.0001f,
                "Quick stop: diagonal/vertical stop remains within the recorded physics segment "+fraction);
        }
    }
    private static void DeferredContactChecks(Action<bool,string> check)
    {
        // Actual failures in Test: the directional filter treated separated CCD
        // predictions as completed impacts for these velocities and normals.
        foreach(var sample in new[]{
            (0.8190635f,new Vector3(-21.11f,-5.92f,-44.80f),new Vector3(0.05f,0.99f,-0.15f)),
            (0.9957194f,new Vector3(-15.49f,-5.87f,-46.48f),new Vector3(-0.21f,0.98f,0.02f)),
            (0.8002623f,new Vector3(-35.03f,-6.16f,-34.62f),new Vector3(0.09f,0.98f,-0.19f))})
        {
            var normalSpeed=Vector3.Dot(sample.Item2,sample.Item3);
            check(!TelekinesisThrowMath.SpeculativeDeparture(sample.Item1,normalSpeed)
                &&TelekinesisThrowMath.SpeculativeContact(sample.Item1,0.02f),"Quick contact: recorded approaching CCD prediction is deferred while surfaces remain apart");
        }
        check(!TelekinesisThrowMath.SpeculativeContact(0.015f,0.02f)&&!TelekinesisThrowMath.SpeculativeContact(0.02f,0.02f),
            "Quick contact: native skin contact is processed even with positive separation");
        check(!TelekinesisThrowMath.SpeculativeContact(0,0.02f)&&!TelekinesisThrowMath.SpeculativeContact(-0.01f,0.02f),
            "Quick contact: touching or penetrating floor/wall remains a real obstacle");
        check(TelekinesisThrowMath.SpeculativeContact(0.8f,1)&&!TelekinesisThrowMath.SpeculativeContact(float.NaN,0.02f)
            &&!TelekinesisThrowMath.SpeculativeContact(0.8f,float.PositiveInfinity),"Quick contact: skin is capped and invalid evidence fails conservatively");
        var ledger=new TelekinesisContactLedger();const long pair=100;
        check(ledger.Defer(pair)&&ledger.IsDeferred(pair)&&!ledger.Defer(pair),"Quick contact: speculative Enter records one pending pair without duplicate logging");
        for(var i=0;i<20;i++)check(ledger.IsDeferred(pair),"Quick contact: separated Stay retains pending state without consuming contact budget");
        check(ledger.EnterDeferred(10,pair,1,0.25f)&&!ledger.IsDeferred(pair),"Quick contact: later real Stay earns exactly one actual hit");
        check(!ledger.IsDeferred(pair),"Quick contact: accepted contact stops Stay forwarding before it can inflate pair counts");
        ledger.Exit(pair,1.1f);
        check(!ledger.EnterDeferred(10,pair,1.2f,0.25f),"Quick contact: ordinary Stay after first compound Exit cannot create another hit");
        ledger.Exit(pair,1.1f);
        check(ledger.Enter(10,pair,1.4f,0.25f),"Quick contact: two compound Exit events balance two native Enter events after many deferred Stay callbacks");
        var missed=new TelekinesisContactLedger();missed.Defer(pair);missed.Exit(pair,1);
        check(!missed.IsDeferred(pair)&&missed.Enter(10,pair,1,0.25f),"Quick contact: speculative exit clears pending pair without inventing a hit or cooldown");
        var independent=new TelekinesisContactLedger();independent.Defer(100);independent.Defer(101);independent.Exit(100,1);
        check(!independent.IsDeferred(100)&&independent.IsDeferred(101),"Quick contact: different obstacles have independent pending state");
        var mixed=new TelekinesisContactLedger();mixed.Defer(pair);mixed.EnterDeferred(10,pair,0,0.25f);mixed.Defer(pair);
        mixed.Exit(pair,0.1f);
        check(!mixed.IsDeferred(pair)&&!mixed.Enter(10,pair,0.5f,0.25f),"Quick contact: deferred compound exit does not release another shape's real contact");
        mixed.Exit(pair,0.6f);mixed.Exit(pair,0.6f);
        check(mixed.Enter(10,pair,1,0.25f),"Quick contact: mixed native entries still require all exits before a new impact");
    }
    private static void HealthAndGeometry(Action<bool,string> check)
    {
        check(TelekinesisThrowMath.SpeculativeDeparture(0.03f,0)&&TelekinesisThrowMath.SpeculativeDeparture(0.03f,3),
            "Quick legacy helper: separated tangent/departing directional classification is retained");
        check(!TelekinesisThrowMath.SpeculativeDeparture(0.03f,-5)&&!TelekinesisThrowMath.SpeculativeDeparture(-0.001f,3)
            &&!TelekinesisThrowMath.SpeculativeDeparture(0,0),"Quick legacy helper: directional API retains its previous results; actual processing uses the separation rule");
        check(!TelekinesisThrowMath.SpeculativeDeparture(float.NaN,0)&&!TelekinesisThrowMath.SpeculativeDeparture(1,float.NaN),
            "Quick legacy helper: invalid directional inputs retain conservative classification");
        check(QuickThrowTargetHealth.Decision(true,false,40,true,40)=="TargetConfirmed","Quick health: live character with native positive health confirmed");
        check(QuickThrowTargetHealth.Decision(true,false,40,false,0)=="TargetConfirmed","Quick health: full-health spawn with removed ZDO float uses live native health");
        check(QuickThrowTargetHealth.Decision(true,false,0,true,0)=="TargetDead","Quick health: explicit zero is not treated as transient missing data, matching GetHealth");
        check(QuickThrowTargetHealth.Decision(true,true,0,true,0)=="TargetDead","Quick health: dead live instance rejected");
        check(QuickThrowTargetHealth.Decision(true,true,40,false,0)=="TargetDead","Quick health: native death flag overrides positive/default health");
        check(QuickThrowTargetHealth.Decision(false,false,0,true,40)=="TargetConfirmed","Quick health: ZDO-only explicit positive health confirms life");
        check(QuickThrowTargetHealth.Decision(false,false,0,false,0)=="TargetHealthUnavailable","Quick health: missing ZDO health is unknown, not death or prefab health");
        check(QuickThrowTargetHealth.Decision(false,false,0,true,0)=="TargetDead","Quick health: ZDO-only explicit zero confirms death");
        foreach(var invalid in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity})
        {
            check(QuickThrowTargetHealth.Decision(false,false,0,true,invalid)=="TargetHealthUnavailable","Quick health: invalid ZDO health rejected");
            check(QuickThrowTargetHealth.Decision(true,false,invalid,true,40)=="TargetHealthUnavailable","Quick health: invalid live health cannot authorize via fallback");
        }
        foreach(var stage in new[]{"acquire","preparation","launch","steering"})
        {
            check(QuickThrowTargetHealth.Decision(true,false,40,false,0)=="TargetConfirmed","Quick health: full-health native decision stable at "+stage);
            check(QuickThrowTargetHealth.Decision(true,true,0,true,0)=="TargetDead","Quick health: death observed at "+stage+" blocks further assistance");
        }
        foreach(var type in new[]{typeof(BoxCollider),typeof(SphereCollider),typeof(CapsuleCollider)})
            check(TelekinesisGeometry.SupportedType(type,false),"Quick geometry: supported native ClosestPoint shape "+type.Name);
        check(TelekinesisGeometry.SupportedType(typeof(MeshCollider),true)&&!TelekinesisGeometry.SupportedType(typeof(MeshCollider),false),
            "Quick geometry: nonconvex mesh conservatively excluded without enlarged bounds");
        check(!TelekinesisGeometry.SupportedType(typeof(Collider),false)&&!TelekinesisGeometry.SupportedType(null,false),"Quick geometry: unknown collider types fail safely");
    }
    private static void Stabilization(Action<bool,string> check)
    {
        var motion=new QuickThrowTargetMotion();
        motion.Sample(Vector3.zero,Vector3.right*4,0);
        var v=motion.Sample(Vector3.right*0.4f,Vector3.right*5,0.1f);
        check(v.x>=4&&v.x<=5,"Quick 062: short motion buffer combines actual displacement with native velocity");
        check(motion.Sample(Vector3.right*0.4f,Vector3.right*40,0.1f)==v,"Quick 062: same-frame launch query preserves the preparation motion filter");
        v=motion.Sample(Vector3.right*0.2f,-Vector3.right*4,0.15f);
        check(v.x<0&&v.x>=-4,"Quick 062: reversal drops the old trajectory immediately with lower confidence");
        check(motion.Sample(Vector3.right*0.2f,Vector3.zero,0.2f).sqrMagnitude<0.1f,"Quick 062: a stopped target is not extrapolated along the old path");
        check(motion.Sample(new Vector3(float.NaN,0,0),Vector3.right,0.3f)==Vector3.zero,"Quick 062: invalid motion clears bounded history");
        check(!QuickThrowPrediction.OcclusionExpired(0.1f,0.12f)&&QuickThrowPrediction.OcclusionExpired(0.14f,0.12f),"Quick 062: short occlusion retains ID; long occlusion expires it");
        foreach(var response in new[]{1f,0.5f,0.05f})
        {
            var scale=QuickThrowPrediction.SteeringResponse(response,0.35f);
            check(scale>=response&&scale<=1&&QuickThrowPrediction.SteeringResponse(response,1)==response
                &&QuickThrowPrediction.SteeringResponse(response,0)==1,"Quick 062: steering mass exponent weakens mass penalty without altering launch response "+response);
            var spent=0f;var velocity=Vector3.forward*20;
            for(var i=0;i<35;i++)
            {
                var angle=QuickThrowPrediction.TurnAllowance(50*scale*1.25f,0.02f,0.7f-i*0.02f,spent,35);
                var delta=QuickThrowPrediction.Correction(velocity,new Vector3(1,0,1),angle,50);
                var actual=Vector3.Angle(velocity,velocity+delta);spent+=actual;
                check(actual<=1.251f&&velocity.magnitude+0.001f>=(velocity+delta).magnitude,"Quick 062: close correction remains rate-limited without adding speed");
                velocity+=delta;
            }
            check(spent<=35.02f&&QuickThrowPrediction.TurnAllowance(100,0.02f,0.02f,35,35)==0
                &&QuickThrowPrediction.TurnAllowance(50,0.02f,0,0,35)==0,"Quick 062: cumulative angle and original 0.7-second window independently bound steering");
        }
        var a=new Vector3(0,-0.5f,0);var b=new Vector3(0,0.5f,0);
        foreach(var expected in new[]{0.1f,0.25f,0.4f})
        {
            var x=0.3f+0.1f+expected;
            var gap=QuickThrowNearMissGeometry.Gap(new Vector3(x,0,-1),new Vector3(x,0,1),a,b,0.1f,0.3f,out var t,out _,out _);
            check(Math.Abs(gap-expected)<0.0001f&&Math.Abs(t-0.5f)<0.001f,"Quick 062: swept real source radius against full target capsule, gap "+expected);
            check(QuickThrowNearMissGeometry.Permitted(gap,0.3f,0.35f,0.3f,true,0.7f)==(expected<=0.3f),"Quick 062: only requested 0.30m surface tolerance authorizes gap "+expected);
            if(expected<0.3f)
            {
                var begin=new Vector3(x,0,-1);var end=new Vector3(x,0,1);
                var entry=QuickThrowNearMissGeometry.EntryFraction(begin,end,a,b,0.1f,0.3f,0.3f,t);
                var p=begin+(end-begin)*entry;
                var entryGap=QuickThrowNearMissGeometry.Gap(p,p,a,b,0.1f,0.3f,out _,out _,out var onAxis);
                check(entry<t&&entryGap<=0.30001f&&Vector3.Dot(end-begin,p-onAxis)<0,"Quick 062: earliest tolerance entry supplies incoming contact normal, never tangential fake energy");
            }
        }
        check(!QuickThrowNearMissGeometry.Permitted(0.1f,0.3f,0.35f,1,true,0.7f)
            &&QuickThrowNearMissGeometry.Permitted(0.1f,0.3f,0.35f,1,false,0.7f),"Quick 062: actual large target capsule is excluded by default");
        check(!QuickThrowNearMissGeometry.Permitted(0.4f,1,1,0.3f,false,1)&&!QuickThrowNearMissGeometry.Permitted(float.NaN,0.3f,0.35f,0.3f,true,0.7f),"Quick 062: hard geometric cap and invalid data cannot authorize contact");
        var crossing=QuickThrowNearMissGeometry.Gap(new Vector3(1,0,-1),new Vector3(-1,0,1),a,b,0.1f,0.3f,out _,out _,out _);
        check(crossing==0,"Quick 062: relative segment includes transverse target motion within the same time interval");
        var wide=QuickThrowNearMissGeometry.Gap(new Vector3(1,0,-1),new Vector3(1,0,1),a,b,0.7f,0.3f,out _,out _,out _);
        check(wide<0.001f,"Quick 062: actual large source radius is accounted for independently of small target size");
        var ledger=new TelekinesisNetworkState();ledger.Transition(TelekinesisPhase.Held);ledger.Transition(TelekinesisPhase.Launching);ledger.Transition(TelekinesisPhase.Launched);
        check(ledger.AcceptImpact(1)&&!ledger.AcceptImpact(1)&&ledger.Transition(TelekinesisPhase.Settling)&&!ledger.AcceptImpact(2),"Quick 062: physical and near contacts share replay/settlement protection");
    }
    private static void Inspect(Action<bool,string> check)
    {
        var assembly=typeof(QuickThrowPrediction).Assembly;
        using var module=ModuleDefinition.ReadModule(assembly.Location);
        TypeDefinition Type(string name)=>module.Types.Single(t=>t.Name==name);
        MethodDefinition Method(string type,string method)=>Type(type).Methods.Single(m=>m.Name==method);
        bool Calls(MethodDefinition method,string owner,string name)=>method.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name==owner&&m.Name==name);
        check(Calls(Method("QuickThrowCombatTargeting","Legal"),"BaseAI","IsEnemy")&&Calls(Method("QuickThrowCombatTargeting","Legal"),"Character","IsTamed"),"Quick combat: native hostility and tame APIs actually used");
        check(Calls(Method("TelekinesisServer","Acquire"),"QuickThrowCombatTargeting","ServerTarget")
            &&Calls(Method("QuickThrowCombatTargeting","ServerTarget"),"QuickThrowPrediction","InCone"),"Quick combat: target identity/cone validation is wired on actual server acquire");
        check(Calls(Method("TelekinesisServer","Tick"),"TelekinesisServer","TryQuickLaunch")
            &&Method("TelekinesisServer","TryQuickLaunch").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="QuickPrepareOrigin"),
            "Quick combat: launch waits for native prepared position, not arbitrary RPC coordinates");
        check(Calls(Method("QuickThrowLift","Plan"),"Rigidbody","SweepTestAll")&&Calls(Method("QuickThrowLift","Tick"),"Rigidbody","MovePosition"),"Quick combat: full Rigidbody shape sweep precedes preparation movement");
        check(Calls(Method("QuickThrowLift","FreeEndpoints"),"Physics","OverlapBoxNonAlloc")
            &&Calls(Method("QuickThrowLift","FreeEndpoints"),"Physics","ComputePenetration")
            &&Calls(Method("QuickThrowLift","FreeEndpoints"),"Collider","Raycast"),"Quick combat: initial wall/rock embedding and occupied lift endpoint are checked with actual collider geometry");
        check(Calls(Method("QuickThrowLift","Dispose"),"Rigidbody","set_isKinematic")&&Calls(Method("QuickThrowSession","End"),"QuickThrowLift","Dispose"),"Quick combat: interrupted preparation always restores dynamic physics");
        check(Method("QuickThrowSession","End").Body.ExceptionHandlers.Any(h=>h.HandlerType==Mono.Cecil.Cil.ExceptionHandlerType.Finally)
            &&Calls(Method("QuickThrowSession","End"),"TelekinesisNetworkManager","Release"),"Quick combat: lease release remains in finally even when preparation cleanup fails");
        check(Calls(Method("QuickThrowTargeting","Spatial"),"QuickThrowLift","Plan")&&Method("QuickThrowTargeting","Spatial").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="ImprovedLOS"),"Quick combat: improved LOS requires actual visible surfaces or verified lift corridor");
        check(Calls(Method("TelekinesisImpactHandler","FixedUpdate"),"QuickThrowSteering","Tick")
            &&Calls(Method("TelekinesisServer","Valid"),"TelekinesisServer","QuickMotion"),"Quick combat: steering shares existing impact lifecycle and server motion validation");
        check(Calls(Method("TelekinesisImpactHandler","FixedUpdate"),"Time","get_fixedTime")
            &&Method("QuickThrowSteering","Tick").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="warmup"),
            "Quick combat: launch integration is not counted twice or mistaken for a zero-speed flight");
        check(Calls(Method("QuickThrowSteering","Tick"),"Rigidbody","AddForce")&&!Calls(Method("QuickThrowSteering","Tick"),"Transform","set_position")
            &&!Calls(Method("QuickThrowSteering","Tick"),"Rigidbody","set_linearVelocity"),"Quick combat: homing applies limited physical correction without teleport/velocity overwrite");
        check(Method("TelekinesisNetworkManager","Prepare").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="Phase"),"Quick combat: post-impact item settlement keeps separate preparation policy");
        check(Calls(Method("QuickThrowCombatTargeting","VisibleTarget"),"Character","GetCollider")
            &&Calls(Method("QuickThrowCombatTargeting","VisibleTarget"),"Collider","ClosestPoint")
            &&Calls(Method("QuickThrowCombatTargeting","Center"),"Collider","get_bounds"),"Quick 062: actual main combat collider center, upper region and closest surface are used for LOS");
        check(Calls(Method("QuickThrowSteering","Tick"),"QuickThrowPrediction","OcclusionExpired")
            &&Calls(Method("QuickThrowSteering","Tick"),"QuickThrowCombatTargeting","VisibleTarget")
            &&Calls(Method("QuickThrowSteering","Tick"),"QuickThrowPrediction","TurnAllowance"),"Quick 062: real steering wires LOS grace and applied-angle budget without a new target selection");
        check(!Calls(Method("QuickThrowSteering","Tick"),"QuickThrowCombatTargeting","Select")
            &&Calls(Method("QuickThrowCombatTargeting","PredictVisible"),"QuickThrowCombatTargeting","Visible"),"Quick 062: prediction retries remain geometry checked; steering never retargets");
        check(Calls(Method("TelekinesisServer","TryNearImpact"),"TelekinesisServer","RecordNearPath")
            &&Calls(Method("TelekinesisServer","TryNearImpact"),"QuickThrowNearMiss","Contact")
            &&Calls(Method("TelekinesisServer","TryNearImpact"),"TelekinesisServer","Authorize")
            &&Calls(Method("TelekinesisServer","Authorize"),"TelekinesisNetworkState","AcceptImpact"),"Quick 062: server uses its native path and geometry, then the existing shared damage sequence ledger");
        check(Calls(Method("QuickThrowNearMiss","Contact"),"QuickThrowNearMissGeometry","Gap")
            &&Calls(Method("QuickThrowNearMiss","Contact"),"QuickThrowNearMiss","Clear")
            &&Calls(Method("QuickThrowNearMiss","Clear"),"Physics","SphereCastNonAlloc"),"Quick 062: near contact includes completed capsule geometry and full-object obstruction checks");
        check(Calls(Method("TelekinesisImpactHandler","Sweep"),"TelekinesisImpactHandler","CheckNearContact")
            &&Calls(Method("TelekinesisImpactHandler","CheckNearContact"),"TelekinesisNetworkManager","NearImpact"),"Quick 062: real obstacles truncate the completed segment before assisted contact is requested");
        check(Calls(Method("TelekinesisServer","TryNearImpact"),"TelekinesisPermissions","Allowed")
            &&Calls(Method("TelekinesisServer","TryNearImpact"),"QuickThrowCombatTargeting","ServerTarget")
            &&Calls(Method("TelekinesisNetworkManager","ApplyDamage"),"TelekinesisDamagePolicy","TryDamage")
            &&Calls(Method("TelekinesisServer","CompleteLaunch"),"TelekinesisServer","ItemResult"),"Quick 062: current hostility/PvP/wards, native damage recipient and stack/wear settlement remain in force");
        check(Method("TelekinesisServer","Receive").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="NearAttempted")
            &&Method("QuickThrowNearMiss","Contact").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="TargetOwner"),"Quick 062: duplicate near requests and target ownership discontinuities are explicitly rejected");
        check(Calls(Method("TelekinesisNetworkManager","Update"),"QuickThrowService","Publish"),"Quick 062: availability flag is republished periodically, not only at the first throw");
        check(Calls(Method("TelekinesisImpactHandler","Sweep"),"TelekinesisThrowMath","ContactCenter")
            &&Calls(Method("TelekinesisImpactHandler","Impact"),"TelekinesisImpactHandler","StopAtCreature")
            &&Calls(Method("TelekinesisImpactHandler","StopAtCreature"),"TelekinesisImpactStop","Apply"),
            "Quick stop: real swept and native contacts use scoped collision response");
        check(Calls(Method("TelekinesisServer","Receipt"),"TelekinesisImpactStop","Apply")
            &&Calls(Method("TelekinesisNetworkManager","ReceiveReply"),"TelekinesisImpactStop","Apply")
            &&!Calls(Method("TelekinesisImpactHandler","CheckNearContact"),"TelekinesisImpactStop","Apply"),
            "Quick stop: assisted contact is stopped only after the existing successful receipt, keeping its motion witness intact");
        var impactInstructions=Method("TelekinesisImpactHandler","Impact").Body.Instructions;
        var requestIndex=impactInstructions.ToList().FindIndex(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="TelekinesisNetworkManager"&&m.Name=="Impact");
        check(requestIndex>=0&&impactInstructions.Skip(requestIndex+1).Any(i=>i.Operand is MethodReference m&&m.Name=="StopAtCreature"),
            "Quick stop: original impact velocity is submitted before the body is stopped");
        var stop=Method("TelekinesisImpactStop","Apply");
        check(Calls(stop,"ZNetView","IsOwner")&&Calls(stop,"Rigidbody","set_position")
            &&Calls(stop,"Rigidbody","set_linearVelocity")&&Calls(stop,"Rigidbody","set_angularVelocity")
            &&Calls(stop,"ZDO","SetPosition")&&Calls(stop,"ZDOMan","ForceSendZDO"),
            "Quick stop: only the native owner stops and synchronizes the existing physics body");
        check(!Calls(stop,"Transform","set_position")&&!Calls(stop,"Rigidbody","set_isKinematic")
            &&!Calls(stop,"Rigidbody","set_useGravity")&&!Calls(stop,"TelekinesisNetworkManager","Impact")
            &&Method("TelekinesisImpactHandler","StopAtCreature").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="creatureStopped"),
            "Quick stop: response is idempotent, preserves gravity/dynamic mode, and cannot submit another hit");
        var collisionInstructions=Method("TelekinesisImpactHandler","Collide").Body.Instructions;
        var sweepIndex=collisionInstructions.ToList().FindIndex(i=>i.Operand is MethodReference m&&m.Name=="Sweep");
        var filterIndex=collisionInstructions.ToList().FindIndex(i=>i.Operand is MethodReference m&&m.Name=="IsSpeculative");
        check(sweepIndex>=0&&filterIndex>sweepIndex&&Calls(Method("TelekinesisImpactHandler","IsSpeculative"),"Collider","get_contactOffset"),
            "Quick contact: completed sweep precedes native-skin filtering in the compiled handler");
        check(Calls(Method("TelekinesisCollisionRelay","OnCollisionStay"),"TelekinesisImpactHandler","ContinueDeferred")
            &&Calls(Method("TelekinesisImpactHandler","ContinueDeferred"),"TelekinesisContactLedger","IsDeferred")
            &&Calls(Method("TelekinesisImpactHandler","Collide"),"TelekinesisContactLedger","EnterDeferred"),
            "Quick contact: actual Stay callback rechecks only pending pairs, including native ImpactEffect bodies");
        check(!Calls(Method("TelekinesisImpactHandler","CheckNearContact"),"QuickThrowDiagnostics","Log")
            &&!Calls(Method("QuickThrowSteering","Tick"),"QuickThrowDiagnostics","Log")
            &&Method("QuickThrowDiagnostics","ActualLaunch").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="launchLogged"),
            "Quick 062: diagnostics aggregate per operation and guard the one launch record");
        foreach(var type in module.Types.Where(t=>t.Name.StartsWith("QuickThrow",StringComparison.Ordinal)))
        {
            var methods=type.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>();
            check(!methods.Any(m=>m.Name=="UseEitr"||m.Name=="AddExperience"||m.Name=="Damage"),"Quick combat: auxiliary logic cannot add resource/XP/damage paths: "+type.Name);
        }
        var root=new DirectoryInfo(AppContext.BaseDirectory);while(root!=null&&!File.Exists(Path.Combine(root.FullName,"ReddeqsUtilitySorcery.csproj")))root=root.Parent;
        var config=new ConfigFile(Path.Combine(root.FullName,".tools/quick-combat-check.cfg"),false){SaveOnConfigSet=false};
        var configType=assembly.GetType("ReddeqsUtilitySorcery.Abilities.Telekinesis.QuickThrowConfig",true);
        var instance=Activator.CreateInstance(configType,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{config},null);
        foreach(var expected in new[]{("TargetAssistAngle",12f),("TargetAssistRange",30f),("MaxPredictionTime",1f),("SteeringDuration",0.7f),
            ("SteeringMaxTurnRate",50f),("SteeringMaxTargetDistance",30f),("PreLaunchLiftHeight",1.2f),("PreLaunchLiftDuration",0.18f),
            ("SteeringMassInfluence",0.35f),("SteeringMaximumTotalAngle",35f),("CloseRangeSteeringDistance",6f),("CloseRangeSteeringMultiplier",1.25f),
            ("TargetOcclusionGrace",0.12f),("NearMissTolerance",0.3f),("NearMissMaxTolerance",0.35f),("SmallTargetMaxRadius",0.7f)})
        {
            var entry=config["QuickThrow",expected.Item1];
            check(entry.DefaultValue.Equals(expected.Item2)&&!entry.Description.AcceptableValues.IsValid(float.NaN)
                &&!entry.Description.AcceptableValues.IsValid(float.PositiveInfinity),"Quick combat: finite server defaults "+expected.Item1);
        }
        foreach(var key in new[]{"TargetAssistEnabled","PredictionEnabled","SteeringEnabled","PreLaunchLiftEnabled","ImprovedLineOfSightEnabled"})
            check(config["QuickThrow",key].DefaultValue.Equals(true),"Quick combat: independently enabled option "+key);
        var settingsType=assembly.GetType("ReddeqsUtilitySorcery.Abilities.Telekinesis.QuickThrowCombatSettings",true);
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic;
        var snapshot=settingsType.GetMethod("Capture",flags).Invoke(null,new[]{instance});
        config["QuickThrow","PreLaunchLiftHeight"].BoxedValue=0.5f;
        check((float)settingsType.GetField("LiftHeight",flags).GetValue(snapshot)==1.2f,"Quick combat: hot reload cannot change already captured preparation");
        var package=new ZPackage();settingsType.GetMethod("Write",flags).Invoke(snapshot,new object[]{package});
        package.SetPos(0);var read=settingsType.GetMethod("Read",flags).Invoke(null,new object[]{package});
        check(settingsType.GetFields(flags).All(f=>Equals(f.GetValue(snapshot),f.GetValue(read))),"Quick combat: actual native ZPackage roundtrip retains all server combat limits");
        var independent=new[]{("TargetAssistEnabled","Assist"),("SteeringEnabled","Steering"),("PreLaunchLiftEnabled","Lift"),("ImprovedLineOfSightEnabled","ImprovedLOS"),
            ("NearMissAssistEnabled","NearMiss"),("PredictionEnabled","Prediction")};
        var leaseType=assembly.GetType("ReddeqsUtilitySorcery.Abilities.Telekinesis.TelekinesisLease",true);
        var wireLease=Activator.CreateInstance(leaseType,true);
        leaseType.GetField("Id",flags).SetValue(wireLease,"health-wire-check");
        leaseType.GetField("Power",flags).SetValue(wireLease,100);
        leaseType.GetField("Quick",flags).SetValue(wireLease,true);leaseType.GetField("Combat",flags).SetValue(wireLease,read);
        leaseType.GetField("QuickTarget",flags).SetValue(wireLease,new ZDOID(1,8517));
        leaseType.GetField("QuickTargetReason",flags).SetValue(wireLease,"TargetConfirmed");
        var leasePacket=new ZPackage();leaseType.GetMethod("Write",flags).Invoke(wireLease,new object[]{leasePacket});leasePacket.SetPos(0);
        // The production Read also touches native Unity Time, unavailable in this
        // managed harness. Inspect the actual Write payload with real ZPackage;
        // the compiled decoder field assignments are checked separately below.
        leasePacket.ReadString();leasePacket.ReadZDOID();leasePacket.ReadZDOID();leasePacket.ReadLong();leasePacket.ReadLong();
        check(leasePacket.ReadInt()==100,"Network: lease packet transmits validated power before phase");
        leasePacket.ReadInt();leasePacket.ReadInt();leasePacket.ReadSingle();leasePacket.ReadSingle();leasePacket.ReadBool();
        leasePacket.ReadSingle();leasePacket.ReadSingle();leasePacket.ReadLong();
        leasePacket.ReadBool();leasePacket.ReadInt();leasePacket.ReadSingle();leasePacket.ReadBool();
        for(var i=0;i<4;i++)leasePacket.ReadSingle();leasePacket.ReadVector3();
        settingsType.GetMethod("Read",flags).Invoke(null,new object[]{leasePacket});
        var wireId=leasePacket.ReadZDOID();leasePacket.ReadVector3();var wireReason=leasePacket.ReadString();
        check(wireId==new ZDOID(1,8517)&&wireReason=="TargetConfirmed","Quick health: actual native lease payload preserves confirmed original ID and reason");
        check(Method("TelekinesisLease","Read").Body.Instructions.Any(i=>i.OpCode==Mono.Cecil.Cil.OpCodes.Stfld&&i.Operand is FieldReference f&&f.Name=="QuickTarget"),
            "Quick health: production decoder assigns the transmitted original target");
        check(Calls(Method("QuickThrowCombatTargeting","ServerTarget"),"QuickThrowTargetHealth","Decision")
            &&Calls(Method("QuickThrowCombatTargeting","ServerTarget"),"Character","GetHealth")
            &&Calls(Method("QuickThrowCombatTargeting","ServerTarget"),"Character","IsDead"),"Quick health: real server invokes tested health decision with native live methods");
        var nearType=assembly.GetType("ReddeqsUtilitySorcery.Abilities.Telekinesis.QuickThrowNearMiss",true);
        for(var mask=0;mask<64;mask++)
        {
            for(var bit=0;bit<independent.Length;bit++)config["QuickThrow",independent[bit].Item1].BoxedValue=(mask&(1<<bit))!=0;
            var combination=settingsType.GetMethod("Capture",flags).Invoke(null,new[]{instance});
            check(independent.Select((pair,bit)=>(bool)settingsType.GetField(pair.Item2,flags).GetValue(combination)==((mask&(1<<bit))!=0)).All(v=>v),
                "Quick combat: independently captured feature combination "+mask);
            var lease=Activator.CreateInstance(leaseType,true);
            leaseType.GetField("Quick",flags).SetValue(lease,true);leaseType.GetField("Combat",flags).SetValue(lease,combination);
            leaseType.GetField("QuickTarget",flags).SetValue(lease,new ZDOID(10,1));
            check((bool)nearType.GetMethod("Enabled",flags).Invoke(null,new[]{lease})==((mask&1)!=0&&(mask&16)!=0),
                "Quick 062: actual near-assist gate requires both assist and near option "+mask);
        }
    }
}
