"""Run directly with Python; checks the actual embedded source recording."""
import math
import hashlib
from pathlib import Path
import struct
import unittest
import wave
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
ASSET = 'assets/audio/shift_rustle.wav'


class ShiftRustle(unittest.TestCase):
    def test_short_mono_rustle_with_headroom_and_quiet_edges(self):
        self.assertTrue((ROOT / ASSET).is_file(), 'Missing Shift rustle')
        self.assertEqual(hashlib.sha256((ROOT / ASSET).read_bytes()).hexdigest(),
                         'd59a3ba2d847a933146a9f49f2d58b4015d517019a8d4711985d4c1e485a855d', 'Use the approved departure cut')
        with wave.open(str(ROOT / ASSET), 'rb') as wav:
            self.assertEqual((wav.getnchannels(), wav.getsampwidth()), (1, 2))
            n, rate = wav.getnframes(), wav.getframerate()
            self.assertTrue(0.2 <= n / rate <= 0.6)
            samples = struct.unpack(f'<{n}h', wav.readframes(n))
        self.assertTrue(5000 < max(map(abs, samples)) < 30000)
        rms = lambda xs: math.sqrt(sum(x*x for x in xs) / len(xs))
        self.assertGreater(rms(samples), 800)
        for edge in (samples[:rate//200], samples[-rate//200:]):
            self.assertLess(rms(edge), rms(samples)*0.12)

    def test_embedded_name_matches_loader(self):
        project = ET.parse(ROOT / 'ReddeqsUtilitySorcery.csproj')
        resources = [e for e in project.iter() if e.get('Include') == ASSET]
        self.assertEqual(len(resources), 1)
        loader = (ROOT / 'src/Audio/ShiftAudioSystem.cs').read_text()
        self.assertIn('"' + resources[0].attrib['LogicalName'] + '"', loader)


if __name__ == '__main__':
    unittest.main()
