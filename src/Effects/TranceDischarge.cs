using UnityEngine;
using Random = System.Random;

namespace ReddeqsUtilitySorcery.Effects
{
    // One reusable set of channels per overlay. Coordinates are fractions of the short screen side.
    internal sealed class TranceDischarge
    {
        internal enum Shape { Single, Tree, Split, Web, Buried }

        internal sealed class Path
        {
            internal readonly Vector2[] Points = new Vector2[65];
            internal int Segments;
            internal float Power;
        }

        internal readonly Path[] Paths = new Path[24];
        internal readonly Vector4[] LightSpans = new Vector4[6];
        internal Shape Kind { get; private set; }
        internal int Count { get; private set; }
        internal float Duration, Depth, Width, Intensity;
        private float roughness;
        private Random random;

        internal TranceDischarge()
        {
            for (int i = 0; i < Paths.Length; i++) Paths[i] = new Path();
        }

        private float Range(float min, float max) => min + (max - min) * (float)random.NextDouble();
        private float Turn(float min, float max) => (random.Next(2) == 0 ? -1f : 1f) * Range(min, max);
        private static Vector2 Direction(float angle) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

        internal void Generate(Random rng)
        {
            random = rng;
            // Skip the previous family without rerolling or changing the ability palette.
            const int shapeCount = (int)Shape.Buried + 1;
            int draw = random.Next(Count == 0 ? shapeCount : shapeCount - 1);
            if (Count != 0 && draw >= (int)Kind) draw++;
            Kind = (Shape)draw;
            Count = 0;
            float angle = Range(0f, 2f * Mathf.PI);
            Depth = Kind == Shape.Buried ? Range(.9f, 1f) : Range(.02f, .52f);
            Duration = Kind == Shape.Buried ? Range(.77f, .96f) : Range(.44f, .76f);
            Width = Range(.86f, 1.38f);
            Intensity = Range(.78f, 1f);
            roughness = Range(.10f, .24f);
            int leaders = 1;

            if (Kind == Shape.Web)
            {
                // Several independent leaders growing from a common pocket of charge.
                int arms = random.Next(5, LightSpans.Length + 1);
                leaders = arms;
                float step = 2f * Mathf.PI / arms;
                for (int i = 0; i < arms; i++)
                    Channel(Vector2.zero, angle + (i + Range(-.3f, .3f)) * step,
                        Range(.11f, .27f), Range(.60f, .91f));
                for (int i = 0; i < arms; i++) Branch(Paths[i], random.Next(1, 3));
            }
            else
            {
                float length = Kind == Shape.Single ? Range(.4f, .58f) :
                    Kind == Shape.Buried ? Range(.13f, .33f) : Range(.28f, .45f);
                var trunk = Channel(Direction(angle) * (-length * .5f), angle, length, 1f);
                switch (Kind)
                {
                    case Shape.Tree:
                        int limbs = random.Next(5, 9);
                        for (int i = 0; i < limbs; i++) Branch(trunk, random.Next(2, 4));
                        break;
                    case Shape.Split:
                        leaders = 2;
                        var joint = trunk.Points[random.Next(trunk.Segments / 4, trunk.Segments / 2)];
                        var twin = Channel(joint, angle + Turn(.66f, 1.48f), length * Range(.47f, .72f), Range(.82f, 1f));
                        int twigs = random.Next(1, 5);
                        for (int i = 0; i < twigs; i++) Branch(random.Next(2) == 0 ? trunk : twin, 1);
                        break;
                    case Shape.Buried:
                        Branch(trunk, random.Next(1, 4));
                        break;
                }
            }
            SampleLight(leaders);
        }

        private void Branch(Path parent, int generations)
        {
            if (Count == Paths.Length) return;
            var delta = parent.Points[parent.Segments] - parent.Points[0];
            var start = parent.Points[random.Next(parent.Segments / 5, parent.Segments * 4 / 5)];
            float angle = Mathf.Atan2(delta.y, delta.x) + Turn(.38f, 1.38f);
            var child = Channel(start, angle, delta.magnitude * Range(.27f, .54f), parent.Power * Range(.54f, .82f));
            if (generations > 1) Branch(child, generations - 1);
        }

        private Path Channel(Vector2 start, float angle, float length, float power)
        {
            var path = Paths[Count++];
            path.Power = power;
            int last = path.Segments = length >= .28f ? 64 : length >= .12f ? 32 : length >= .06f ? 16 : 8;
            var points = path.Points;
            var axis = Direction(angle);
            var side = new Vector2(-axis.y, axis.x);
            points[0] = start;
            points[last] = Vector2.ClampMagnitude(start + axis * length, .34f);
            float scatter = length * roughness;
            float decay = Range(.51f, .68f);
            for (int step = last; step > 1; step /= 2)
            {
                for (int i = 0; i < last; i += step)
                {
                    var mid = (points[i] + points[i + step]) * .5f + side * Range(-scatter, scatter);
                    points[i + step / 2] = Vector2.ClampMagnitude(mid, .35f);
                }
                scatter *= decay;
            }
            return path;
        }

        // Independent spans avoid lighting a phantom line between the tips of two forks.
        private void SampleLight(int leaders)
        {
            int slot = 0;
            for (int i = 0; i < leaders; i++)
            {
                var path = Paths[i];
                int spans = (LightSpans.Length - slot) / (leaders - i);
                for (int j = 0; j < spans; j++)
                {
                    var a = path.Points[j * path.Segments / spans];
                    var b = path.Points[(j + 1) * path.Segments / spans];
                    LightSpans[slot++] = new Vector4(a.x, a.y, b.x, b.y);
                }
            }
        }
    }
}
