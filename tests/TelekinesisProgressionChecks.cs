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
        foreach (var power in new[] { 0, 1, 9, 10, 11, 19, 20, 50, 99, 100 })
        {
            var values = AbilityBalance.Calculate(AbilityIds.Telekinesis, null, power, 0, config.BaseThrowPower.Value);
            check(config.Range(power) == values.Range && values.ThrowPower == 18 + power,
                "Telekinesis: client/server range and base impulse at " + power);
            check(TelekinesisBalance.HoldDistance(2, -100, 1, 2, config.Range(power)) == values.Range,
                "Telekinesis: scroll reaches effective range at " + power);
            check(new TelekinesisLease { Power = power }.SpeedLimit(config) == 30 + power,
                "Network: ordinary launch ceiling follows validated lease power " + power);
            var speed = config.ControlSpeed(power);
            var acceleration = config.ControlAcceleration(power);
            var skilled = AbilityBalance.Calculate(AbilityIds.Telekinesis, null, power, 100);
            check(Math.Abs(speed - (10 + 0.05f * power)) < 0.0001f
                && Math.Abs(acceleration - (25 + 0.1f * power)) < 0.0001f
                && values.ControlSpeedBonus == skilled.ControlSpeedBonus
                && values.ControlAccelerationBonus == skilled.ControlAccelerationBonus,
                "Telekinesis: control speed and acceleration scale with power only " + power);
            Vector3 Control(Vector3 velocity, float mass) => TelekinesisPhysicsMath.Acceleration(
                Vector3.right * 1000, velocity, mass, config.MassReference.Value, config.MassInfluence.Value,
                config.BaseControlForce.Value, config.Damping.Value, speed, acceleration, 0.02f);
            check(Math.Abs(Control(Vector3.zero, 20).x - acceleration) < 0.0001f
                && Control(Vector3.right * speed, 20).sqrMagnitude < 0.0001f,
                "Telekinesis: PD controller enforces the upgraded acceleration and commanded speed " + power);
            var heavyControl = Control(Vector3.zero, 1000).magnitude;
            check(heavyControl > 0 && heavyControl <= acceleration * TelekinesisBalance.MassResponse(1000, 20, 0.65f) + 0.0001f,
                "Telekinesis: control upgrades preserve the heavy-body mass response " + power);
            foreach (var mass in new[] { 1f, 20, 1000, 1200, 5000 })
            {
                var response = TelekinesisBalance.MassResponse(mass, 20, 0.65f);
                var impulse = TelekinesisThrowMath.ImpulseVelocity(Vector3.zero, Vector3.forward,
                    values.ThrowPower * response, config.ThrowSpeedLimit(power));
                check(Math.Abs(impulse.magnitude - values.ThrowPower * response) < 0.001f,
                    "Telekinesis: level impulse preserves mass response without clipping " + (power, mass));
            }
            var quick = AbilityBalance.Calculate(AbilityIds.Telekinesis, ModifierIds.QuickThrow, power, 100);
            var lease = new TelekinesisLease { Power = power, Quick = true, QuickSpeed = quick.ThrowSpeed };
            check(lease.SpeedLimit(config) == 30 + power
                && TelekinesisThrowMath.ImpulseVelocity(Vector3.zero, Vector3.forward, quick.ThrowSpeed, lease.SpeedLimit(config)).magnitude == quick.ThrowSpeed,
                "Telekinesis: Quick Throw speed is permitted through 130 m/s " + power);
        }
        check(TelekinesisPowerState.Valid(0, 0) && TelekinesisPowerState.Valid(0, 100) && TelekinesisPowerState.Valid(100, 100),
            "Network: owned zero and maximum selected power accepted");
        foreach (var pair in new[] { (-1, 0), (0, -1), (101, 101), (100, 99), (1, 1000), (int.MaxValue, int.MaxValue) })
            check(!TelekinesisPowerState.Valid(pair.Item1, pair.Item2), "Network: invalid published power rejected " + pair);
        config.MaximumMovementSpeed.Value = 12;
        config.MaximumAcceleration.Value = 30;
        check(config.ControlSpeed(0) == 12 && config.ControlSpeed(100) == 17
            && config.ControlAcceleration(0) == 30 && config.ControlAcceleration(100) == 40,
            "Telekinesis: control upgrades add to configured level-zero limits");
        foreach (var invalid in new[] { -1, 101 })
        {
            var speedRejected = false; var accelerationRejected = false;
            try { config.ControlSpeed(invalid); } catch (ArgumentOutOfRangeException) { speedRejected = true; }
            try { config.ControlAcceleration(invalid); } catch (ArgumentOutOfRangeException) { accelerationRejected = true; }
            check(speedRejected && accelerationRejected, "Telekinesis: control limits reject invalid selected power " + invalid);
        }
    }
}
