using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace ReddeqsUtilitySorcery.Dreams
{
    [DataContract]
    internal sealed class DreamExitProp
    {
        [DataMember(IsRequired = true)] public string id, prefab;
        [DataMember(IsRequired = true)] public int weight;
        [DataMember(IsRequired = true)] public float scale;
        [DataMember(IsRequired = true)] public DreamPoint offset, rotation;
        internal void Validate()
        {
            if (!DreamSpawnPointCatalog.Identifier(id) || !DreamSpawnPointCatalog.Identifier(prefab) || weight < 1 || weight > 10000
                || !DreamPoint.FiniteValue(scale) || scale <= 0 || scale > 5 || !offset.Finite || !rotation.Finite
                || Math.Abs(offset.x) > 2 || Math.Abs(offset.y) > 2 || Math.Abs(offset.z) > 2
                || Math.Abs(rotation.x) > 360 || Math.Abs(rotation.y) > 360 || Math.Abs(rotation.z) > 360)
                throw new InvalidDataException("Invalid dream exit prop.");
        }
    }
    [DataContract]
    internal sealed class DreamExitPropCatalog
    {
        private const ulong PropStream = 0xC6BC279692B5CC83UL;
        [DataMember(IsRequired = true)] public int version;
        [DataMember(IsRequired = true)] public List<DreamExitProp> entries;
        private static readonly Lazy<DreamExitPropCatalog> current = new Lazy<DreamExitPropCatalog>(() =>
        {
            using var stream = typeof(DreamExitPropCatalog).Assembly.GetManifestResourceStream("UtilitySorcery.Dreams.ExitProps");
            using var reader = new StreamReader(stream ?? throw new InvalidDataException("Dream exit prop catalog missing."));
            return Load(reader.ReadToEnd());
        });
        internal static DreamExitPropCatalog Current => current.Value;
        internal static DreamExitPropCatalog Load(string json)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
            var result = (DreamExitPropCatalog)new DataContractJsonSerializer(typeof(DreamExitPropCatalog)).ReadObject(stream);
            if (result.version < 1 || result.version > 1000000 || result.entries == null || result.entries.Count < 1 || result.entries.Count > 128
                || result.entries.Any(e => e == null) || result.entries.Select(e => e.id).Distinct().Count() != result.entries.Count)
                throw new InvalidDataException("Invalid dream exit prop catalog.");
            foreach (var entry in result.entries) entry.Validate();
            result.entries = result.entries.OrderBy(e => e.id, StringComparer.Ordinal).ToList();
            return result;
        }
        internal void Plan(DreamFloorLayout layout, DreamSpawnPointCatalog markers)
        {
            var rng = markers.Random(layout, PropStream, version);
            DreamExitProp Pick()
            {
                int ticket = rng.Next(entries.Sum(e => e.weight));
                foreach (var entry in entries.OrderBy(e => e.id, StringComparer.Ordinal))
                { ticket -= entry.weight; if (ticket < 0) return DreamCodec.Copy(entry); }
                throw new InvalidOperationException("Dream exit prop weights exhausted.");
            }
            // Keep the existing stream/version for next-floor props. Wake selection
            // has its own saved presentation revision and consumes no gameplay RNG.
            layout.exitPropVersion = TotemPresentationVersion; layout.nextProp = Pick(); layout.wakeProp = Totem();
        }
        internal const int TotemPresentationVersion = 2;
        internal const string TotemId = "inception_totem";
        internal static DreamExitProp Totem() => new DreamExitProp {
            id = TotemId, prefab = "DreamWakeTotem", weight = 1, scale = 1,
            offset = default, rotation = default
        };
        internal static bool IsTotem(DreamExitProp prop) => prop?.id == TotemId && prop.prefab == "DreamWakeTotem";
        internal static void ValidateSaved(DreamFloorLayout layout)
        {
            if (layout.generator < 10)
            {
                if (layout.exitPropVersion != 0 || layout.nextProp != null || layout.wakeProp != null)
                    throw new InvalidDataException("Exit props in a historical dream layout.");
                return;
            }
            if (layout.exitPropVersion < 1 || layout.exitPropVersion > 1000000 || layout.nextProp == null || layout.wakeProp == null)
                throw new InvalidDataException("Dream exit props missing.");
            layout.nextProp.Validate(); layout.wakeProp.Validate();
            if (layout.exitPropVersion == TotemPresentationVersion && !IsTotem(layout.wakeProp))
                throw new InvalidDataException("Dream wake totem missing.");
        }
    }
}
