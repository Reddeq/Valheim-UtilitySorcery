"""Focused source contract: style is local and affects player Shift only."""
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

    def test_only_player_teleport_clips_are_boosted(self):
        boosted = [line.strip().split(' = ')[0] for line in AUDIO.splitlines()
                   if 'boostPlayerShift: true' in line]
        self.assertCountEqual(boosted, ['legacy', 'rustle'])


if __name__ == '__main__':
    unittest.main()
