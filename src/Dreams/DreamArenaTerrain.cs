using System;
using System.IO;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Engine-independent height field and the exact triangle interpolation used by MeshCollider.
    internal sealed class DreamArenaTerrain
    {
        internal readonly DreamPoint[] vertices;
        internal readonly int[] triangles;
        internal readonly int columns, rows;
        private readonly float cell, halfWidth, halfLength;
        private DreamArenaTerrain(DreamArenaLayout arena)
        {
            cell = arena.cell; halfWidth = arena.width / 2; halfLength = arena.length / 2;
            columns = (int)(arena.width / cell) + 1; rows = (int)(arena.length / cell) + 1;
            vertices = new DreamPoint[columns * rows]; triangles = new int[(columns - 1) * (rows - 1) * 6];
        }
        internal static DreamArenaTerrain Build(DreamFloorLayout layout)
        {
            var a = layout.arena;
            if (a == null || a.width != 120 || a.length != 120 || a.cell != 2 || a.markers == null || a.markers.Count > 8)
                throw new InvalidDataException("Unsupported arena terrain size.");
            var result = new DreamArenaTerrain(a);
            for (int z = 0; z < result.rows; z++) for (int x = 0; x < result.columns; x++)
            {
                float px = x * a.cell - a.width / 2, pz = z * a.cell - a.length / 2, height = 0, amplitude = a.amplitude, wavelength = a.wavelength;
                for (int octave = 0; octave < a.octaves; octave++)
                { height += Noise(layout.seed ^ unchecked(layout.floor * 7919 + octave * 104729), px / wavelength, pz / wavelength) * amplitude; amplitude *= .4f; wavelength *= .5f; }
                // Pads overlap at the same elevation; multiplying weights is order independent.
                float weight = 1;
                foreach (var marker in a.markers)
                {
                    if (marker == null) throw new InvalidDataException("Missing terrain platform.");
                    float t = Clamp((DreamArenaPlanner.Distance(marker.position, DreamFloorPlanner.P(px, 0, pz)) - marker.radius) / marker.blend);
                    weight *= t * t * (3 - 2 * t);
                }
                // The full north/south approach remains gentle and clear.
                float route = Clamp((Math.Abs(px) - 4) / 7); route = route * route * (3 - 2 * route);
                height *= weight * route;
                result.vertices[z * result.columns + x] = DreamFloorPlanner.P(px, height, pz);
                if (x == result.columns - 1 || z == result.rows - 1) continue;
                int tIndex = (z * (result.columns - 1) + x) * 6, v = z * result.columns + x;
                result.triangles[tIndex] = v; result.triangles[tIndex + 1] = v + result.columns; result.triangles[tIndex + 2] = v + 1;
                result.triangles[tIndex + 3] = v + 1; result.triangles[tIndex + 4] = v + result.columns; result.triangles[tIndex + 5] = v + result.columns + 1;
            }
            return result;
        }
        private static float Clamp(float value) => Math.Max(0, Math.Min(1, value));
        private static float Hash(int seed, int x, int z)
        {
            unchecked { uint n = (uint)seed ^ (uint)x * 0x9E3779B9u ^ (uint)z * 0x85EBCA6Bu;
                n = (n ^ (n >> 16)) * 0x7FEB352Du; n = (n ^ (n >> 15)) * 0x846CA68Bu; n ^= n >> 16; return (n & 0xFFFFFF) / 8388607.5f - 1; }
        }
        internal static float Noise(int seed, float x, float z)
        {
            int ix = (int)Math.Floor(x), iz = (int)Math.Floor(z);
            float tx = x - ix, tz = z - iz; tx = tx * tx * (3 - 2 * tx); tz = tz * tz * (3 - 2 * tz);
            float a = Hash(seed, ix, iz), b = Hash(seed, ix + 1, iz), c = Hash(seed, ix, iz + 1), d = Hash(seed, ix + 1, iz + 1);
            return (a + (b - a) * tx) * (1 - tz) + (c + (d - c) * tx) * tz;
        }
        internal float Height(float x, float z)
        {
            float gx = Math.Max(0, Math.Min(columns - 1.00001f, (x + halfWidth) / cell));
            float gz = Math.Max(0, Math.Min(rows - 1.00001f, (z + halfLength) / cell));
            int ix = (int)gx, iz = (int)gz; float tx = gx - ix, tz = gz - iz;
            float a = vertices[iz * columns + ix].y, b = vertices[iz * columns + ix + 1].y;
            float c = vertices[(iz + 1) * columns + ix].y, d = vertices[(iz + 1) * columns + ix + 1].y;
            return tx + tz <= 1 ? a + (b - a) * tx + (c - a) * tz : d + (c - d) * (1 - tx) + (b - d) * (1 - tz);
        }
        internal float Gradient(float x, float z)
        {
            float dx = (Height(x + .5f, z) - Height(x - .5f, z));
            float dz = (Height(x, z + .5f) - Height(x, z - .5f));
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }
        internal void Validate(float maxGradient)
        {
            for (int i = 0; i < vertices.Length; i++)
                if (!vertices[i].Finite || Math.Abs(vertices[i].y) > 4) throw new InvalidDataException("Invalid arena terrain vertex.");
            for (int i = 0; i < triangles.Length; i += 3)
            {
                var a = vertices[triangles[i]]; var b = vertices[triangles[i + 1]]; var c = vertices[triangles[i + 2]];
                float ux = b.x - a.x, uy = b.y - a.y, uz = b.z - a.z, vx = c.x - a.x, vy = c.y - a.y, vz = c.z - a.z;
                float nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                if (ny <= 0 || Math.Sqrt(nx * nx + nz * nz) / ny > maxGradient) throw new InvalidDataException("Steep or reversed arena triangle.");
            }
        }
    }
}
