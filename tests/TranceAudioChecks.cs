using System;
using System.IO;
using System.Text;
using ReddeqsUtilitySorcery.Audio;
using ReddeqsUtilitySorcery.Core;

internal static class TranceAudioChecks
{
    internal static void Run(Action<bool, string> check)
    {
        check(AnomalyAudioMix.Proximity(18f,18f)==0f
            && AnomalyAudioMix.Proximity(30f,18f)==0f
            && AnomalyAudioMix.Proximity(2f,18f)==1f
            && AnomalyAudioMix.Proximity(8f,18f)>AnomalyAudioMix.Proximity(12f,18f),
            "anomaly resonance strengthens smoothly to full gain within two metres");
        check(Math.Abs(AnomalyAudioMix.Combined(1f,.025f,1f)-.025f)<.00001f
            && Math.Abs(AnomalyAudioMix.Combined(.2f,.01f,0f)-.2f)<.00001f
            && AnomalyAudioMix.Combined(0f,.01f,1f)==0f,
            "shared mixer chooses the stronger attenuation and preserves other active modes");
        check(AnomalyAudioMix.Follow(0f,1f,.55f,2.5f,.55f)==1f
            && AnomalyAudioMix.Follow(1f,0f,.55f,2.5f,2.5f)==0f
            && Math.Abs(AnomalyAudioMix.Follow(1f,0f,.55f,2.5f,1.25f)-.5f)<.00001f,
            "ordinary distance changes use bounded continuous gains");
        check(AnomalyDryAudio.DbGain(0f)==1f && AnomalyDryAudio.DbGain(-80f)==0f
            && Math.Abs(AnomalyDryAudio.DbGain(-20f)-.1f)<.00001f
            && Math.Abs(AnomalyDryAudio.CueVolume(.6f,1.5f,.5f)-.45f)<.00001f
            && AnomalyDryAudio.CueVolume(.6f,1.5f,0f)==0f,
            "independent anomaly cues respect the user's GUI gain and mute without applying world/music ducking");
        var sequence=new AnomalyAudioMix.Sequence();
        sequence.Tick(.7f,AnomalyAudioPhase.Approach,0f,true,.55f);
        float heldDuck=sequence.Duck,heldHum=sequence.Hum;
        sequence.Tick(0f,AnomalyAudioPhase.Pending,0f,true,2f);
        check(sequence.Duck==heldDuck && sequence.Hum==heldHum,
            "pending claim holds the actual pre-interaction levels rather than forcing maximum attenuation");
        sequence.Tick(0f,AnomalyAudioPhase.Absorbing,.5f,true,.5f);
        check(sequence.Duck==heldDuck && sequence.Hum>0f && sequence.Hum<heldHum
            && AnomalyAudioMix.RiserGain(.5f)>AnomalyAudioMix.RiserGain(0f),
            "riser grows while hum fades and both world/music gains stay fixed");
        sequence.Tick(0f,AnomalyAudioPhase.Absorbing,1f,true,1f);
        check(sequence.Duck==heldDuck && sequence.Hum==0f && Math.Abs(AnomalyAudioMix.RiserGain(1f)-1f)<.00001f,
            "hum is silent by the end of the riser but ducking persists through first impact and departure windup");
        sequence.Tick(0f,AnomalyAudioPhase.Departed,1f,true,1.25f);
        check(sequence.Duck==heldDuck && sequence.Hum==0f,"second impact starts recovery without a gain jump");
        sequence.Tick(0f,AnomalyAudioPhase.Departed,1f,true,1.25f);
        check(Math.Abs(sequence.Duck-heldDuck*.5f)<.00001f,"world and music recover smoothly together");
        sequence.Tick(0f,AnomalyAudioPhase.Approach,0f,true,0f);
        check(sequence.Duck==0f && sequence.Hum==0f,"recovery completes even after the ceremony tail ends");
        sequence.Tick(1f,AnomalyAudioPhase.Approach,0f,true,.55f);
        sequence.Tick(0f,AnomalyAudioPhase.Pending,0f,true,0f);
        sequence.Tick(0f,AnomalyAudioPhase.Approach,0f,true,2.5f);
        check(sequence.Duck==0f && sequence.Hum==0f,"cancelled claim cannot leave attenuation stuck");
        sequence.Tick(1f,AnomalyAudioPhase.Approach,0f,true,.55f);
        sequence.Tick(0f,AnomalyAudioPhase.Absorbing,.5f,false,0f);
        check(sequence.Duck==0f && sequence.Hum==0f,"disabled or muted hum never leaves world attenuated");
        RuneClickChecks(check);
        check(TranceAudioController.MusicTarget(false, true, 0.2f) == 0f
            && TranceAudioController.MusicTarget(true, true, 0.2f) == 0f
            && TranceAudioController.MusicTarget(true, false, 0.2f) == 0.2f
            && TranceAudioController.MusicTarget(false, false, 0.2f) == 1f,
            "awakening mutes music, trance retains configured gain, inactive restores native gain");
        check(TranceAudioController.MusicTarget(false, false, .2f, true, .5f) == .5f
            && TranceAudioController.MusicTarget(true, false, .2f, true, .5f) == .2f
            && TranceAudioController.MusicTarget(false, true, .2f, true, .5f) == 0f,
            "Clairvoyance quiet audio has lower priority than trance and awakening");
        check(TranceAudioController.WhisperTarget(false, false, true, .25f) == .25f
            && TranceAudioController.WhisperTarget(true, false, true, .25f) == 1f
            && TranceAudioController.WhisperTarget(false, false, false, .25f) == 0f,
            "shared whisper loop targets quiet Clairvoyance, full trance or silence");
        check(Math.Abs(ReddeqsUtilitySorcery.Effects.ClairvoyanceScreenEffects.Saturation(1f, .65f, 1f) - .65f) < .0001f
            && ReddeqsUtilitySorcery.Effects.ClairvoyanceScreenEffects.Saturation(.8f, .65f, 0f) == .8f
            && ReddeqsUtilitySorcery.Effects.ClairvoyanceScreenEffects.Vignette(0f, .25f, 1f) == .25f
            && ReddeqsUtilitySorcery.Effects.ClairvoyanceScreenEffects.Vignette(.4f, .25f, 1f) == .4f,
            "Clairvoyance respects native saturation and stronger existing vignette");
        var musicFade = new TranceAudioController.GainFade(1f);
        check(Math.Abs(musicFade.Tick(.5f, 1.5f, .75f) - .75f) < .0001f
            && musicFade.Tick(.5f, 1.5f, .75f) == .5f,
            "quiet music reaches half-volume over the full configured fade duration");
        var whisperFade = new TranceAudioController.GainFade(0f);
        var midway = whisperFade.Tick(.25f, 1.5f, .75f);
        check(Math.Abs(midway - .125f) < .0001f && whisperFade.Tick(0f, 1.5f, 0f) == midway
            && whisperFade.Tick(0f, 1.5f, 1.5f) == 0f,
            "rapid toggle reverses quiet whisper fade without a discontinuity");
        using (var stream = typeof(ModConstants).Assembly.GetManifestResourceStream(SorceryAssets.Audio.TranceAmbient))
        using (var memory = new MemoryStream())
        {
            check(stream != null, "trance ambient WAV exists in the production assembly");
            stream.CopyTo(memory);
            var pcm = WavPcm16.Decode(memory.ToArray());
            check(pcm.Channels == 2 && pcm.SampleRate == 48000 && pcm.Samples.Length == 6002018,
                "original PCM24 stereo trance recording decodes without re-encoding");
            check(Array.TrueForAll(pcm.Samples, sample => !float.IsNaN(sample) && Math.Abs(sample) <= 1),
                "PCM24 trance recording produces finite normalized samples");
            var loop = TranceAudioLoop.Prepare(pcm.Samples, pcm.Channels, pcm.SampleRate, TranceAudioLoop.CrossfadeSeconds);
            check(loop.Length == pcm.Samples.Length - 28800 * 2, "trance loop overlaps exactly 0.6 seconds of stereo audio");
            check(Array.TrueForAll(loop, sample => !float.IsNaN(sample) && Math.Abs(sample) <= 1),
                "linear crossfade never adds clipping or invalid samples");
            var before = 0f;
            foreach (var sample in loop) before = Math.Max(before, Math.Abs(sample));
            TranceAudioLoop.Normalize(loop);
            var after = 0f;
            foreach (var sample in loop) after = Math.Max(after, Math.Abs(sample));
            check(before < 0.3f && Math.Abs(after - 0.8f) < 0.00001f,
                "quiet production trance recording gains audible headroom before menu-volume attenuation");
            check(Array.TrueForAll(loop, sample => !float.IsNaN(sample) && Math.Abs(sample) <= 0.80001f),
                "normalized trance loop retains safe peak headroom without clipping");
            System.Console.WriteLine("INFO: trance recording length=" + pcm.Samples.Length / 2.0 / 48000 + "s; prepared loop=" + loop.Length / 2.0 / 48000 + "s");
        }
        check(TranceAudioLoop.Normalize(new float[4])[0] == 0, "normalizing digital silence never divides by zero");
        var tiny = TranceAudioLoop.Normalize(new[] { 0.00001f, -0.00001f });
        check(Math.Abs(tiny[0] - 0.00008f) < 0.0000001f, "normalization caps amplification of nearly silent noise");
        var extremes = WavPcm16.Decode(Extremes24());
        check(extremes.Samples.Length == 3 && extremes.Samples[0] == -1 && extremes.Samples[1] == 0
            && extremes.Samples[2] == 8388607f / 8388608f, "PCM24 sign extension, zero and positive extreme decode correctly");
        var input = new float[24];
        for (var i = 0; i < 12; i++) { input[i*2] = (i - 6) / 12f; input[i*2+1] = -input[i*2]; }
        var original = (float[])input.Clone();
        var prepared = TranceAudioLoop.Prepare(input, 2, 10, 0.3f);
        check(prepared.Length == 18 && prepared[0] == input[6] && prepared[12] == input[18]
            && prepared[16] == input[4], "loop rotates the head and joins both crossfade boundaries to adjacent source frames");
        check(Math.Abs(prepared[16] - prepared[0]) < Math.Abs(input[22] - input[0]),
            "prepared loop removes the large artificial tail-to-head jump");
        var stereo = true; var unchanged = true;
        for (var i = 0; i < prepared.Length; i += 2) stereo &= Math.Abs(prepared[i] + prepared[i+1]) < 0.00001;
        for (var i = 0; i < input.Length; i++) unchanged &= input[i] == original[i];
        check(stereo && unchanged, "crossfade preserves stereo separation and does not mutate source samples");
        check(TranceAudioLoop.Prepare(new float[2], 2, 48000, 0.6f).Length == 2,
            "very short audio safely bypasses overlap");
        var bounded = TranceAudioLoop.Prepare(input, 2, 48000, 100);
        check(bounded.Length > 0 && bounded.Length % 2 == 0, "excessive overlap is bounded to complete stereo frames");
    }
    private static void RuneClickChecks(Action<bool, string> check)
    {
        using var stream = typeof(ModConstants).Assembly.GetManifestResourceStream(SorceryAssets.Audio.TranceRuneClick);
        check(stream != null && SorceryAssets.Audio.TranceRuneClick != SorceryAssets.Audio.AbilitySwitch,
            "rune click uses its own embedded cue, distinct from hotbar switching");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var pcm = WavPcm16.Decode(bytes.ToArray());
        var peak = 0f;
        foreach (var sample in pcm.Samples) peak = Math.Max(peak, Math.Abs(sample));
        check(pcm.Channels == 1 && pcm.SampleRate == 44100 && pcm.Samples.Length == 13451 &&
            peak > .6f && peak < .7f && pcm.Samples[0] == 0f && pcm.Samples[pcm.Samples.Length - 1] == 0f,
            "short 305 ms rune click has bounded peak and smooth silent boundaries");
        using var module = Mono.Cecil.ModuleDefinition.ReadModule(typeof(ModConstants).Assembly.Location);
        Mono.Cecil.MethodDefinition Method(string type, string name) =>
            System.Linq.Enumerable.Single(
                System.Linq.Enumerable.Single(module.Types, t => t.Name == type).Methods,
                m => m.Name == name);
        bool Calls(Mono.Cecil.MethodDefinition method, string type, string name) =>
            System.Linq.Enumerable.Any(method.Body.Instructions, i => i.Operand is Mono.Cecil.MethodReference r &&
                r.DeclaringType.Name == type && r.Name == name);
        check(Calls(Method("TranceAudioController", "Initialize"), "SorceryUI", "add_RuneClicked") &&
            Calls(Method("TranceAudioController", "OnDestroy"), "SorceryUI", "remove_RuneClicked") &&
            Calls(Method("TranceAudioController", "PlayRuneClick"), "TranceAudioController", "RouteMenuAudio") &&
            Calls(Method("TranceAudioController", "PlayRuneClick"), "AudioSource", "Stop") &&
            Calls(Method("TranceAudioController", "PlayRuneClick"), "AudioSource", "Play"),
            "rune feedback is bound for the menu lifecycle, uses GUI gain and replaces its own tail");
        check(Calls(Method("AbilitySFXController", "OnEvent"), "SorceryUI", "get_GameplayBlocked"),
            "slot changes in trance avoid simultaneous gameplay switch feedback");
    }

    private static byte[] Extremes24()
    {
        using (var memory = new MemoryStream())
        using (var writer = new BinaryWriter(memory, Encoding.ASCII, true))
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write(46u); writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16u); writer.Write((ushort)1); writer.Write((ushort)1); writer.Write(48000u); writer.Write(144000u);
            writer.Write((ushort)3); writer.Write((ushort)24); writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write(9u);
            writer.Write(new byte[] { 0,0,128, 0,0,0, 255,255,127, 0 });
            return memory.ToArray();
        }
    }
}
