using UnityEngine;

namespace ReddeqsUtilitySorcery.Abilities.Telekinesis
{
    // One world root plus bounded world-space offsets and rotations in native
    // prefab traversal order. No network object is spawned for individual bones.
    internal sealed class LivingRagdollFrame
    {
        internal readonly int Sequence;
        internal readonly Vector3 Root;
        internal readonly Vector3[] Positions;
        internal readonly Quaternion[] Rotations;
        internal readonly float Squash;
        internal LivingRagdollFrame(int sequence, Vector3 root, Vector3[] positions, Quaternion[] rotations, float squash = 0f)
        { Sequence = sequence; Root = root; Positions = positions; Rotations = rotations; Squash = squash; }
        internal bool Valid(float maxOffset = 6f, bool allowSingle = false)
        {
            if (!TelekinesisBalance.Finite(maxOffset) || maxOffset <= 0 || maxOffset > LivingRagdollRules.MaxProfileOffset
                || Sequence < 1 || Sequence > LivingRagdollRules.MaxFrames || !TelekinesisThrowMath.Finite(Root)
                || Positions == null || Rotations == null || Positions.Length != Rotations.Length
                || Positions.Length > LivingRagdollRules.MaxLimbs
                || (Positions.Length < 3 && !(allowSingle && Positions.Length == 1))
                || !TelekinesisBalance.Finite(Squash)
                || (Positions.Length == 1 ? Squash < 0f || Squash > SoftBodyRagdollPlanner.MaxSquash : Squash != 0f)) return false;
            for (var n = 0; n < Positions.Length; n++)
            {
                var q = Rotations[n];
                var norm = q.x*q.x + q.y*q.y + q.z*q.z + q.w*q.w;
                if (!TelekinesisThrowMath.Finite(Positions[n]) || Positions[n].sqrMagnitude > maxOffset * maxOffset
                    || !TelekinesisBalance.Finite(norm) || norm < .8f || norm > 1.2f) return false;
            }
            return true;
        }
        internal void Write(ZPackage p)
        {
            p.Write(Sequence); p.Write(Root); p.Write(Positions.Length);
            for (var n = 0; n < Positions.Length; n++)
            {
                var q = Rotations[n]; p.Write(Positions[n]);
                p.Write(q.x); p.Write(q.y); p.Write(q.z); p.Write(q.w);
            }
            if (Positions.Length == 1) p.Write(Squash);
        }
        internal static LivingRagdollFrame Read(ZPackage p, float maxOffset = 6f, bool allowSingle = false)
        {
            // Fixed header: sequence (4), root (12), limb count (4).
            if (p == null || p.Size() - p.GetPos() < 20) return null;
            var sequence = p.ReadInt(); var root = p.ReadVector3(); var count = p.ReadInt();
            if (count > LivingRagdollRules.MaxLimbs || (count < 3 && !(allowSingle && count == 1))
                || p.Size() - p.GetPos() != count * 28 + (count == 1 ? 4 : 0)) return null;
            var positions = new Vector3[count]; var rotations = new Quaternion[count];
            for (var n = 0; n < count; n++)
            {
                positions[n] = p.ReadVector3();
                rotations[n] = new Quaternion(p.ReadSingle(),p.ReadSingle(),p.ReadSingle(),p.ReadSingle());
            }
            var frame = new LivingRagdollFrame(sequence, root, positions, rotations, count == 1 ? p.ReadSingle() : 0f);
            return frame.Valid(maxOffset, allowSingle) ? frame : null;
        }
    }
}
