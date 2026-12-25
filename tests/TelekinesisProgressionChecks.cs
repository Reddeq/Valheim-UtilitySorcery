using System;
using System.IO;
using BepInEx.Configuration;
using ReddeqsUtilitySorcery.Abilities;
using ReddeqsUtilitySorcery.Abilities.Telekinesis;
using ReddeqsUtilitySorcery.Core;
using UnityEngine;

internal static class TelekinesisProgressionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var config = new TelekinesisConfig(new ConfigFile(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".cfg"), false));
        foreach (var wire in new[] { 0, 1, 10, 50, 100 })
        {
            var values = AbilityBalance.Calculate(AbilityIds.Telekinesis, null, wire, 0, config.BaseThrowPower.Value);
            check(config.Range(wire) == 22 && values.ThrowPower == 25, "Fixed capture range and launch force");
            check(TelekinesisBalance.HoldDistance(2, -100, 1, 2, config.Range(wire)) == 22,
                "Scroll cannot exceed fixed range");
            var speed = config.ControlSpeed(wire); var acceleration = config.ControlAcceleration(wire);
            check(speed == 11 && acceleration == 27 && config.ThrowSpeedLimit(wire) == 40,
                "No selected-power bonuses to control physics");
            Vector3 Control(Vector3 velocity, float mass) => TelekinesisPhysicsMath.Acceleration(
                Vector3.right * 1000, velocity, mass, config.MassReference.Value, config.MassInfluence.Value,
                config.BaseControlForce.Value, config.Damping.Value, speed, acceleration, .02f);
            check(Math.Abs(Control(Vector3.zero,20).x-acceleration)<.0001f,
                "Reference-mass controller still obeys acceleration cap");
            foreach(var mass in new[] { 1f,20f,1000f })
            {
                var response=TelekinesisBalance.MassResponse(mass,20,.65f);
                var launch=TelekinesisThrowMath.ImpulseVelocity(Vector3.zero,Vector3.forward,values.ThrowPower*response,config.ThrowSpeedLimit(wire));
                check(Math.Abs(launch.magnitude-values.ThrowPower*response)<.001f,
                    "Fixed throw preserves heavy-body response");
            }
            var quick=AbilityBalance.Calculate(AbilityIds.Telekinesis,ModifierIds.QuickThrow,wire,100);
            var lease=new TelekinesisLease { Quick=true,QuickSpeed=quick.ThrowSpeed };
            check(quick.ThrowSpeed==45 && lease.SpeedLimit(config)==45, "Fixed Quick Throw bypasses ordinary limit");
        }
        check(TelekinesisPowerState.Valid(0,0) && !TelekinesisPowerState.Valid(1,1) && !TelekinesisPowerState.Valid(0,-1),
            "Remote authority accepts only published unlocked fixed-power state");
        config.MaximumMovementSpeed.Value=12;
        config.MaximumAcceleration.Value=30;
        check(config.ControlSpeed(0)==12 && config.ControlSpeed(100)==12 && config.ControlAcceleration(0)==30
            && config.ControlAcceleration(100)==30,"Live config edits do not reintroduce power scaling");
    }
}
