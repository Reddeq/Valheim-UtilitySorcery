using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using BepInEx;
using BepInEx.Logging;

namespace ReddeqsUtilitySorcery.Dreams
{
    // Local presentation only. Kept out of run saves and server configuration sync.
    [DataContract]
    internal sealed class DreamVeilSettings
    {
        [DataMember(IsRequired=true)] public int version=1, layers=3;
        [DataMember(IsRequired=true)] public float depth=.5f, density=.32f, noiseSpeed=1;
        [DataMember(IsRequired=true)] public float red=.55f, green=.65f, blue=.73f;
        [DataMember(IsRequired=true)] public float overlap=.08f, dissolve=.8f, drawDistance=36;
        [DataMember(EmitDefaultValue=false)] public int? clouds;
        internal int CloudCount=>clouds??12;
        internal static DreamVeilSettings Current { get; private set; } = new DreamVeilSettings();
        internal static string FilePath => Path.Combine(Paths.ConfigPath,"UtilitySorcery","Dreams","veil-vfx.json");
        internal void Validate()
        {
            bool Range(float value,float min,float max)=>DreamPoint.FiniteValue(value) && value>=min && value<=max;
            if(version!=1 || layers<1 || layers>5 || CloudCount<8 || CloudCount>16 || !Range(depth,layers==1?0:.1f,1)
                || !Range(density,.02f,.65f) || !Range(noiseSpeed,0,3) || !Range(red,0,1) || !Range(green,0,1) || !Range(blue,0,1)
                || !Range(overlap,0,.15f) || !Range(dissolve,.1f,3) || !Range(drawDistance,8,96))
                throw new InvalidDataException("Invalid dream veil VFX settings.");
        }
        internal static DreamVeilSettings Read(Stream stream)
        {
            var value=(DreamVeilSettings)new DataContractJsonSerializer(typeof(DreamVeilSettings)).ReadObject(stream);
            if(value==null)throw new InvalidDataException("Missing dream veil VFX settings.");
            value.Validate();return value;
        }
        internal static void Reload(ManualLogSource log)
        {
            try
            {
                if(!File.Exists(FilePath))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    using(var output=File.Create(FilePath))new DataContractJsonSerializer(typeof(DreamVeilSettings)).WriteObject(output,new DreamVeilSettings());
                }
                using(var input=File.OpenRead(FilePath))Current=Read(input);
                log.LogInfo("[DreamVeil] Local VFX settings loaded: "+FilePath);
            }
            catch(Exception error) when(error is IOException || error is UnauthorizedAccessException || error is SerializationException || error is ArgumentException)
            {log.LogError("[DreamVeil] Retained previous VFX settings: "+error);}
        }
    }
}
