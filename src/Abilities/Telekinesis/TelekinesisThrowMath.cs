using System;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    public static class TelekinesisThrowMath
    {
        // Keep the old directional helper for compiled callers. Production
        // collision processing now uses SpeculativeContact for either direction.
        public static bool SpeculativeDeparture(float separation,float normalSpeed)=>
            TelekinesisBalance.Finite(separation)&&TelekinesisBalance.Finite(normalSpeed)&&separation>0.01f&&normalSpeed>=-0.01f;
        // Speed/normal sign cannot turn a still-separated CCD prediction into a
        // completed impact. Respect native contact skin, capped to five cm so a
        // custom inflated contact offset cannot authorize a hit at a distance.
        public static bool SpeculativeContact(float separation,float contactSkin)=>
            TelekinesisBalance.Finite(separation)&&TelekinesisBalance.Finite(contactSkin)&&contactSkin>=0
            &&separation>Mathf.Clamp(contactSkin,0.01f,0.05f);
        public static bool Finite(Vector3 value) => TelekinesisBalance.Finite(value.x)
            && TelekinesisBalance.Finite(value.y) && TelekinesisBalance.Finite(value.z);

        public static bool NeedsSweep(bool isItem, bool isLarge) => isItem || !isLarge;
        public static Vector3 ContactCenter(Vector3 previous,Vector3 current,float hitDistance)
        {
            var delta=current-previous;
            if(!Finite(previous)||!Finite(current)||!TelekinesisBalance.Finite(hitDistance)||delta.sqrMagnitude<0.000001f)return current;
            return previous+delta.normalized*Mathf.Clamp(hitDistance,0,delta.magnitude);
        }

        // Use the smallest half-extent instead of a bounding sphere that could hit around walls.
        public static float SweepRadius(Vector3 extents) => Finite(extents)
            ? Mathf.Max(0.03f, Mathf.Min(Mathf.Abs(extents.x), Mathf.Abs(extents.y), Mathf.Abs(extents.z))) : 0.03f;

        public static Vector3 ImpulseVelocity(Vector3 velocity, Vector3 direction, float power, float limit)
        {
            if (!Finite(velocity) || !Finite(direction) || direction.sqrMagnitude < 0.01f
                || !TelekinesisBalance.Finite(power) || power <= 0 || !TelekinesisBalance.Finite(limit) || limit <= 0) return Vector3.zero;
            direction = direction.normalized;
            var parallel = Vector3.Dot(velocity, direction);
            var discriminant = parallel * parallel + limit * limit - velocity.sqrMagnitude;
            if (!TelekinesisBalance.Finite(discriminant) || discriminant <= 0) return Vector3.zero;
            // Solve the speed sphere along the aiming direction. Never inject lateral impulses
            // or forcibly replace the velocity inherited from holding/collisions.
            var available = -parallel + (float)Math.Sqrt(discriminant);
            return direction * Math.Max(0, Math.Min(power, available));
        }

        // Compatibility helpers for previously compiled callers. The production
        // damage/expense pipeline uses TelekinesisThrowDamage and LaunchCost.
        public static float Damage(float mass, float speed, float multiplier, float exponent, float minimumSpeed, float cap)
        {
            if (!TelekinesisBalance.Finite(mass) || !TelekinesisBalance.Finite(speed) || mass <= 0 || speed < minimumSpeed) return 0;
            return (float)Math.Min(cap, multiplier * Math.Pow(mass, exponent) * speed * speed);
        }

        public static int StackLoss(int count, float damage, float minimum, float maximum, float reference)
        {
            if (count <= 0 || damage <= 0 || !TelekinesisBalance.Finite(damage)) return 0;
            maximum = Math.Max(minimum, maximum);
            var fraction = Math.Min(maximum, minimum + (maximum - minimum) * damage / reference);
            return (int)Math.Min(count, Math.Max(1d, Math.Ceiling(count * fraction)));
        }

        public static float DurabilityLoss(float maximumDurability, float damage, float minimumPercent,
            float maximumPercent, float percentPerDamage, float multiplier)
        {
            if (damage <= 0 || !TelekinesisBalance.Finite(damage)) return 0;
            var percent = Math.Min(Math.Max(minimumPercent, maximumPercent), minimumPercent + damage * percentPerDamage);
            return Math.Min(maximumDurability, maximumDurability * percent / 100f * multiplier);
        }
    }
}
