"""Focused source contract: style is local; old deer and modified creatures use their own presentation."""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[1]
CONFIG = (ROOT / 'src/Core/ModConfig.cs').read_text(encoding='utf-8-sig')
SYSTEM = (ROOT / 'src/Effects/ShiftEffectsSystem.cs').read_text(encoding='utf-8-sig')
AUDIO = (ROOT / 'src/Audio/ShiftAudioSystem.cs').read_text(encoding='utf-8-sig')


class ShiftPresentation(unittest.TestCase):
    def test_new_style_is_local_and_default(self):
        self.assertIn('config.Bind(SorceryConfigSections.Vfx, "UseLegacyShiftEffects", false', CONFIG)

    def test_player_and_vertical_arrival_use_selected_sound(self):
        player = SYSTEM.split('internal void Play(Player')[1].split('public void Dispose')[0]
        self.assertIn('PlaySound(origin)', player)
        sound = SYSTEM.split('internal void PlaySound')[1].split('internal void EmitDefensive')[0]
        for token in ('UseLegacyShiftEffects.Value', 'audio.PlayShift(origin)', 'audio.PlayRustle(origin)'):
            self.assertIn(token, sound)

    def test_defensive_receiver_uses_player_presentation(self):
        emitter = (ROOT / 'src/Effects/ShiftEffectsEmitter.cs').read_text()
        receiver = emitter.split('private void ReceiveDefensive')[1].split('private void ReceiveSound')[0]
        self.assertIn('System.Play(player, origin, destination, passive)', receiver)
        self.assertIn('FlashPassiveShift()', SYSTEM.split('internal void Play(Player')[1])

    def test_deer_keeps_original_sound(self):
        body = SYSTEM.split('internal void PlayCreatureShift')[1].split('internal void')[0]
        self.assertIn('audio.PlayCreatureShift(origin)', body)
        self.assertNotIn('PlaySound(origin)', body)

    def test_shifted_uses_current_spectral_effects(self):
        shifted = (ROOT / 'src/CreatureModifiers/ShiftedCreature.cs').read_text()
        self.assertIn('effects.PlayModifiedCreatureShift(creature, origin, destination)', shifted)
        self.assertNotIn('effects.PlayCreatureShift(', shifted)
        body = SYSTEM.split('internal void PlayModifiedCreatureShift')[1].split('internal void')[0]
        for token in ('audio.PlayCreatureRustle(origin)', 'config.ShiftVfxEnabled.Value', 'SpectralShiftVfx.PlayCreature(creature, origin, destination)', 'ShiftVfxSystem.Headless'):
            self.assertIn(token, body)
        self.assertNotIn('PlayShiftDepartureVfx', body)
        self.assertIn('creatureRustle = LoadClip("ReddeqsUtilitySorcery.Assets.shift_rustle.wav"', AUDIO)
        spectral = (ROOT / 'src/Effects/SpectralShiftVfx.cs').read_text()
        creature = spectral.split('internal static SpectralShiftVfx PlayCreature')[1].split('private static void PlayCore')[0]
        self.assertIn('CollectCreature(creature, collider.bounds, sources)', creature)
        self.assertIn('PlayCore(creature', creature)
        self.assertIn('ShiftPoseBaker.BakeCreature', spectral)
        self.assertLess(shifted.index('effects.PrepareModifiedCreatureShift('), shifted.index('system.TryMove('))
        self.assertIn('if (!committed && prepared) prepared.Cancel()', shifted)
        self.assertIn('observed = now', shifted)
        self.assertIn('if (prepared || !config.ShiftVfxEnabled.Value) return', body)
        self.assertIn('fx.departureParts++', spectral)
        bake = (ROOT / 'src/Effects/ShiftPoseBaker.cs').read_text().split('internal static bool BakeCreature')[1]
        self.assertIn('skin.BakeMesh(mesh, bestScale)', bake)
        self.assertIn('creature departure pose captured', bake)

    def test_shifted_follows_native_path(self):
        hooks = (ROOT / 'src/CreatureModifiers/CreaturePathHooks.cs').read_text()
        for token in ('"MoveTo"', '"m_path"', '"m_lastFindPathTarget"', 'if (__result', 'MatchesPathGoal(cachedGoal, __1)', 'TryShiftAlongPath(corners[0]'):
            self.assertIn(token, hooks)
        shifted = (ROOT / 'src/CreatureModifiers/ShiftedCreature.cs').read_text()
        self.assertIn('CreatureModifierRules.RouteStep(origin, corner, goal', shifted)
        self.assertIn('clearPath: true, exactDirection: true', shifted)
        self.assertNotIn('CreatureModifierRules.Choose(', shifted)
        self.assertNotIn('TryMove(', shifted.split('public void Tick')[1].split('internal bool CanShiftOnRoute')[0])
        destination = (ROOT / 'src/CreatureModifiers/CreatureShiftDestination.cs').read_text()
        self.assertIn('(exactDirection ? 1 : 12)', destination)

    def test_only_player_teleport_clips_are_boosted(self):
        boosted = [line.strip().split(' = ')[0] for line in AUDIO.splitlines()
                   if 'boostPlayerShift: true' in line]
        self.assertCountEqual(boosted, ['legacy', 'rustle'])


if __name__ == '__main__':
    unittest.main()
