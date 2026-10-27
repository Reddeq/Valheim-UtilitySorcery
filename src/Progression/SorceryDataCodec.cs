using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace ReddeqsUtilitySorcery.Progression
{
    // Unity's native serializer omitted nested mod-defined types in actual character
    // saves. Use the framework serializer; explicit contracts preserve our existing IDs.
    public static class SorceryDataCodec
    {
        public static string Serialize(PlayerSorceryData data)
        {
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(PlayerSorceryData)).WriteObject(stream, data);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }
        public static PlayerSorceryData Deserialize(string json, out bool repaired)
        {
            PlayerSorceryData data;
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                data = (PlayerSorceryData)new DataContractJsonSerializer(typeof(PlayerSorceryData)).ReadObject(stream);
            repaired = false;
            // Recognize only the exact scalar-only v2 initiation payload produced by
            // 0.2.0. Never reset claimed rewards or reinterpret other corrupted saves.
            if (data != null && data.version == 2 && data.initiated && data.activeSlot == 1
                && data.highestUnlockedMarkTier == 1 && data.slots == null
                && data.learnedAbilities == null && data.abilities == null)
            {
                data.slots = new List<AbilitySlotState> { new AbilitySlotState { id = 1 } };
                data.learnedAbilities = new List<LearnedAbilityState>();
                data.abilities = new AbilityModifiers();
                repaired = true;
            }
            if (data != null && (data.version == 2 || data.version == 3)) SorceryMarkClaims.Migrate(data);
            return data;
        }
        public static PlayerSorceryData Copy(PlayerSorceryData data) => Deserialize(Serialize(data), out _);
    }
}
