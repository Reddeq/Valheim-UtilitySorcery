using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Creatures
{
    internal static class StoneRingRules
    {
        internal const float StoneRadius = 0.18f;
        internal const double MaxPresentationAge = 40;
        internal static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
        internal static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
        internal static Vector3 Position(Vector3 start, Vector3 center, double elapsed, float speed) =>
            Vector3.MoveTowards(start, center, Mathf.Max(0, (float)elapsed) * speed);
        internal static Vector3 Candidate(Vector3 center, int index, int count, float radius, float rotation)
        {
            var angle = (rotation + index * 360d / count) * Math.PI / 180;
            return center + new Vector3((float)Math.Sin(angle) * radius, 0.7f, (float)Math.Cos(angle) * radius);
        }
    }

    // One bounded state per bear, not six networked physics objects. No damage ledger is
    // replayed from storage: a new owner always cancels, so an interrupted volley cannot hit twice.
    internal sealed class StoneRingState
    {
        internal long Id, Owner;
        internal int Phase, Stopped, Revision;
        internal ZDOID Target;
        internal Vector3 Center;
        internal Vector3[] Starts = Array.Empty<Vector3>();
        internal Vector3[] Ends = Array.Empty<Vector3>();
        internal float Speed, Damage, CastTime, Lifetime;
        internal float SlowPercent;
        internal bool SlowVfx;
        internal double Began, Launch;
        internal readonly HashSet<ZDOID> HitPlayers = new HashSet<ZDOID>();
        internal readonly Dictionary<ZDOID, double> ReadyPlayers = new Dictionary<ZDOID, double>();
        internal bool Acknowledge(ZDOID player, double now)
        {
            if (Phase == 0 || ReadyPlayers.ContainsKey(player)) return false;
            ReadyPlayers.Add(player, now + CastTime); return true;
        }
        internal bool TryDamagePlayer(ZDOID player, double now) => Phase == 2 && now >= Launch && now <= Launch + Lifetime
            && ReadyPlayers.TryGetValue(player, out var safeAfter) && now >= safeAfter && HitPlayers.Add(player);
        internal bool LaunchAfterImpact(double impactTime, double earliestLaunch)
        {
            if (Phase != 1) return false;
            Launch = Math.Max(impactTime, earliestLaunch); Phase = 2; return true;
        }
        internal ZPackage Encode()
        {
            var p = new ZPackage(); p.Write(Id); p.Write(Owner); p.Write(Revision); p.Write(Phase); p.Write(Stopped); p.Write(Target); p.Write(Center);
            p.Write(Speed); p.Write(Damage); p.Write(CastTime); p.Write(Lifetime); p.Write(Began); p.Write(Launch); p.Write(Starts.Length);
            foreach (var v in Starts) p.Write(v);
            foreach (var v in Ends) p.Write(v);
            p.Write(SlowPercent); p.Write(SlowVfx);
            return p;
        }
        internal static StoneRingState Decode(ZPackage p)
        {
            if (p.Size() > 512) throw new InvalidDataException("Oversized ring state.");
            var s = new StoneRingState { Id = p.ReadLong(), Owner = p.ReadLong(), Revision = p.ReadInt(), Phase = p.ReadInt(), Stopped = p.ReadInt(), Target = p.ReadZDOID(),
                Center = p.ReadVector3(), Speed = p.ReadSingle(), Damage = p.ReadSingle(), CastTime = p.ReadSingle(), Lifetime = p.ReadSingle(), Began = p.ReadDouble(), Launch = p.ReadDouble() };
            var count = p.ReadInt();
            if (s.Id <= 0 || s.Revision < 0 || s.Phase < 0 || s.Phase > 2 || count < 1 || count > 12 || !StoneRingRules.Finite(s.Center)
                || s.Stopped < 0 || s.Stopped >= 1 << count
                || !Range(s.Speed, 1, 50) || !Range(s.Damage, 0, 200) || !Range(s.CastTime, 0.5f, 10) || !Range(s.Lifetime, 0.1f, 10)
                || double.IsNaN(s.Began) || double.IsInfinity(s.Began) || double.IsNaN(s.Launch) || double.IsInfinity(s.Launch))
                throw new InvalidDataException("Invalid ring state.");
            s.Starts = new Vector3[count];
            for (var i = 0; i < count; i++)
            {
                var v = p.ReadVector3();
                if (!StoneRingRules.Finite(v) || Vector3.Distance(v, s.Center) > 12) throw new InvalidDataException("Invalid stone position.");
                s.Starts[i] = v;
            }
            s.Ends = new Vector3[count];
            for (var i = 0; i < count; i++)
            {
                var v = p.ReadVector3();
                if (!StoneRingRules.Finite(v) || (s.Stopped & (1 << i)) != 0 && Vector3.Distance(v, s.Center) > 12)
                    throw new InvalidDataException("Invalid stone impact.");
                s.Ends[i] = v;
            }
            // Optional tail keeps previously saved v1 ring data readable. Old attacks
            // have no bindings; newly loaded authorities already cancel unfinished casts.
            if (p.GetPos() < p.Size())
            {
                s.SlowPercent = p.ReadSingle(); s.SlowVfx = p.ReadBool();
                if (!Range(s.SlowPercent, 0, 99)) throw new InvalidDataException("Invalid ring slow percentage.");
            }
            return s;
        }
        private static bool Range(float n, float a, float b) => StoneRingRules.Finite(n) && n >= a && n <= b;
    }
}
