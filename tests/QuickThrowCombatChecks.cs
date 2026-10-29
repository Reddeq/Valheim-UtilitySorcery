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
        check(QuickThrowPrediction.Aim(zero,zero,5,50,target,Vector3.right,zero,1)==target,"Quick combat: impossible/over-horizon intercept falls back safely");
        foreach(var invalid in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity})
            check(QuickThrowPrediction.Aim(zero,zero,50,50,target,new Vector3(invalid,0,0),zero,1)==target,"Quick combat: invalid target velocity does not create invalid aim");
        check(QuickThrowPrediction.Aim(zero,zero,0,50,target,Vector3.right,zero,1)==target,"Quick combat: unavailable launch speed falls back");
        check(QuickThrowPrediction.Aim(zero,zero,50,50,target,Vector3.right*4,zero,0.1f)==target,"Quick combat: configured prediction horizon is enforced");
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
        Inspect(check);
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
        foreach(var type in module.Types.Where(t=>t.Name.StartsWith("QuickThrow",StringComparison.Ordinal)))
        {
            var methods=type.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Select(i=>i.Operand).OfType<MethodReference>();
            check(!methods.Any(m=>m.Name=="UseEitr"||m.Name=="AddExperience"||m.Name=="Damage"),"Quick combat: auxiliary logic cannot add resource/XP/damage paths: "+type.Name);
        }
        var root=new DirectoryInfo(AppContext.BaseDirectory);while(root!=null&&!File.Exists(Path.Combine(root.FullName,"ReddeqsUtilitySorcery.csproj")))root=root.Parent;
        var config=new ConfigFile(Path.Combine(root.FullName,".tools/quick-combat-check.cfg"),false){SaveOnConfigSet=false};
        var configType=assembly.GetType("ReddeqsUtilitySorcery.Abilities.Telekinesis.QuickThrowConfig",true);
        var instance=Activator.CreateInstance(configType,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{config},null);
        foreach(var expected in new[]{("TargetAssistAngle",12f),("TargetAssistRange",30f),("MaxPredictionTime",1f),("SteeringDuration",0.5f),
            ("SteeringMaxTurnRate",30f),("SteeringMaxTargetDistance",30f),("PreLaunchLiftHeight",1.2f),("PreLaunchLiftDuration",0.18f)})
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
        var independent=new[]{("TargetAssistEnabled","Assist"),("SteeringEnabled","Steering"),("PreLaunchLiftEnabled","Lift"),("ImprovedLineOfSightEnabled","ImprovedLOS")};
        for(var mask=0;mask<16;mask++)
        {
            for(var bit=0;bit<4;bit++)config["QuickThrow",independent[bit].Item1].BoxedValue=(mask&(1<<bit))!=0;
            var combination=settingsType.GetMethod("Capture",flags).Invoke(null,new[]{instance});
            check(independent.Select((pair,bit)=>(bool)settingsType.GetField(pair.Item2,flags).GetValue(combination)==((mask&(1<<bit))!=0)).All(v=>v),
                "Quick combat: independently captured feature combination "+mask);
        }
    }
}
