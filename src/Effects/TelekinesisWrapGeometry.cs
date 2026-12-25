using UnityEngine;

namespace ReddeqsUtilitySorcery.Effects
{
    // Pure shape math. Normalized directions are mapped onto a rounded box,
    // preserving the target's three independent dimensions rather than a sphere.
    internal static class TelekinesisWrapGeometry
    {
        internal const int StrandCount = 3;
        internal const int PointCount = 56;
        internal static Vector3 Radii(Vector3 extents) => new Vector3(
            Mathf.Clamp(extents.x + 0.035f, 0.065f, 40f),
            Mathf.Clamp(extents.y + 0.035f, 0.065f, 40f),
            Mathf.Clamp(extents.z + 0.035f, 0.065f, 40f));

        internal static Vector3 Surface(Vector3 direction, Vector3 radii)
        {
            if (direction.sqrMagnitude < 0.000001f) direction = Vector3.forward;
            direction = direction.normalized;
            // Fourth-power superellipsoid: rounded edges but less detached from
            // long, flat or box-shaped objects than a circumscribed sphere.
            var x = direction.x * direction.x;
            var y = direction.y * direction.y;
            var z = direction.z * direction.z;
            var scale = 1f / Mathf.Sqrt(Mathf.Sqrt(x * x + y * y + z * z));
            return Vector3.Scale(direction * scale, radii);
        }

        internal static Vector3 ContactDirection(Vector3 offset, Vector3 radii)
        {
            var direction = new Vector3(offset.x / radii.x, offset.y / radii.y, offset.z / radii.z);
            return direction.sqrMagnitude < 0.000001f ? Vector3.forward : direction.normalized;
        }

        internal static Vector3 LongAxis(Vector3 radii) =>
            radii.x >= radii.y && radii.x >= radii.z ? Vector3.right
            : radii.y >= radii.z ? Vector3.up : Vector3.forward;

        internal static Vector3 StrandDirection(Vector3 contact, Vector3 axis, int strand, float t, float time)
        {
            t = Mathf.Clamp01(t);
            if (t <= 0f) return contact;
            var latitude = Mathf.Asin(Mathf.Clamp(Vector3.Dot(contact, axis), -1f, 1f));
            var radial = contact - axis * Vector3.Dot(contact, axis);
            if (radial.sqrMagnitude < 0.000001f)
                radial = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.forward : Vector3.up);
            radial = radial.normalized;
            var tangent = Vector3.Cross(axis, radial);
            // Two counter-wound helices travel toward opposite ends. A third
            // diagonal belt crosses them near the middle. They share one root.
            float endLatitude, turns;
            if (strand == 0) { endLatitude = 1.18f; turns = 1.48f; }
            else if (strand == 1) { endLatitude = -1.18f; turns = -1.58f; }
            else { endLatitude = -latitude * 0.65f; turns = 1.1f; }
            var envelope = Mathf.Sin(Mathf.PI * t);
            var lat = Mathf.Lerp(latitude, endLatitude, t);
            if (strand == 2) lat += 0.48f * Mathf.Sin(t * Mathf.PI * 2f);
            lat = Mathf.Clamp(lat + 0.065f * envelope * Mathf.Sin(t * 19f - time * 3f + strand),
                -Mathf.PI * 0.5f, Mathf.PI * 0.5f);
            var angle = turns * Mathf.PI * 2f * t + 0.12f * envelope * Mathf.Sin(time * 4f - t * 12f + strand);
            return axis * Mathf.Sin(lat)
                + (radial * Mathf.Cos(angle) + tangent * Mathf.Sin(angle)) * Mathf.Cos(lat);
        }
    }
}
