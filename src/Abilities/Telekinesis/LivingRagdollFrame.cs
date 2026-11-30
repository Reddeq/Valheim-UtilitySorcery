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
        internal LivingRagdollFrame(int sequence, Vector3 root, Vector3[] positions, Quaternion[] rotations)
        { Sequence = sequence; Root = root; Positions = positions; Rotations = rotations; }
        internal bool Valid(float maxOffset = 6f)
        {
            if (!TelekinesisBalance.Finite(maxOffset) || maxOffset <= 0 || maxOffset > LivingRagdollRules.MaxProfileOffset
                || Sequence < 1 || Sequence > LivingRagdollRules.MaxFrames || !TelekinesisThrowMath.Finite(Root)
                || Positions == null || Rotations == null || Positions.Length != Rotations.Length
                || Positions.Length < 3 || Positions.Length > LivingRagdollRules.MaxLimbs) return false;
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
        }
        internal static LivingRagdollFrame Read(ZPackage p, float maxOffset = 6f)
        {
            var sequence = p.ReadInt(); var root = p.ReadVector3(); var count = p.ReadInt();
            if (count < 3 || count > LivingRagdollRules.MaxLimbs || p.Size() - p.GetPos() != count * 28) return null;
            var positions = new Vector3[count]; var rotations = new Quaternion[count];
            for (var n = 0; n < count; n++)
            {
                positions[n] = p.ReadVector3();
                rotations[n] = new Quaternion(p.ReadSingle(),p.ReadSingle(),p.ReadSingle(),p.ReadSingle());
            }
            var frame = new LivingRagdollFrame(sequence, root, positions, rotations);
            return frame.Valid(maxOffset) ? frame : null;
        }
    }
}
