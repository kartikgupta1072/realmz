#!/usr/bin/env python3
"""Unit tests for remaster/audio-pipeline/audio_tools.py."""

from __future__ import annotations

import json
import struct
import sys
import tempfile
import unittest
import wave
from pathlib import Path

AUDIO_PIPELINE_DIR = Path(__file__).resolve().parent
if str(AUDIO_PIPELINE_DIR) not in sys.path:
    sys.path.insert(0, str(AUDIO_PIPELINE_DIR))

import audio_tools  # noqa: E402


def _write_test_wav(path: Path, samples: list[int], sample_rate: int = 44100) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    raw = struct.pack(f"<{len(samples)}h", *samples)
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(sample_rate)
        wf.writeframes(raw)


def _write_test_wav_8bit(path: Path, samples: list[int], sample_rate: int = 22050, channels: int = 1) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    raw = bytes(samples)
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(channels)
        wf.setsampwidth(1)
        wf.setframerate(sample_rate)
        wf.writeframes(raw)


class AudioToolsTests(unittest.TestCase):
    def test_synth_ui_determinism_and_format(self) -> None:
        expected_names = {
            "ui_hover_tick.wav",
            "ui_slate_click.wav",
            "ui_gold_chime.wav",
            "ui_error_thud.wav",
            "ui_equip_clink.wav",
            "sfx_shield_break.wav",
            "sfx_weakness_hit.wav",
        }
        with tempfile.TemporaryDirectory() as tmp:
            dir_a = Path(tmp) / "run_a"
            dir_b = Path(tmp) / "run_b"

            res_a = audio_tools.run_synth_ui(dir_a, seed=20261128)
            res_b = audio_tools.run_synth_ui(dir_b, seed=20261128)

            self.assertEqual(len(res_a), 7)
            self.assertEqual(len(res_b), 7)

            map_a = {Path(item["file"]).name: item["sha256"] for item in res_a}
            map_b = {Path(item["file"]).name: item["sha256"] for item in res_b}
            self.assertEqual(set(map_a.keys()), expected_names)
            self.assertEqual(map_a, map_b)

            for name in expected_names:
                wav_a = dir_a / name
                wav_b = dir_b / name
                self.assertEqual(wav_a.read_bytes(), wav_b.read_bytes())

                metrics = audio_tools.analyze_wav(wav_a)
                self.assertEqual(metrics["sample_rate"], 44100)
                self.assertEqual(metrics["channels"], 1)
                self.assertEqual(metrics["sample_width"], 2)
                self.assertGreater(metrics["num_frames"], 0)
                self.assertGreater(metrics["rms_dbfs"], -50.0)
                self.assertLess(metrics["peak_dbfs"], -1.0)

            shield_metrics = audio_tools.analyze_wav(dir_a / "sfx_shield_break.wav")
            self.assertAlmostEqual(shield_metrics["duration_sec"], 0.32, delta=0.02)
            self.assertAlmostEqual(shield_metrics["peak_dbfs"], -3.0, delta=0.05)

            weakness_metrics = audio_tools.analyze_wav(dir_a / "sfx_weakness_hit.wav")
            self.assertAlmostEqual(weakness_metrics["duration_sec"], 0.18, delta=0.02)
            self.assertAlmostEqual(weakness_metrics["peak_dbfs"], -3.0, delta=0.05)

    def test_declip_sfx_attenuates_clipped_and_preserves_clean(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            sfx_dir = Path(tmp) / "sfx"
            sub_dir = sfx_dir / "nested"

            clean_path = sfx_dir / "clean_16.wav"
            clipped16_path = sfx_dir / "clipped_16.wav"
            clipped8_path = sub_dir / "clipped_8.wav"

            clean_samples = [16000 if (i % 40) < 20 else -16000 for i in range(4410)]
            _write_test_wav(clean_path, clean_samples)
            clean_bytes_before = clean_path.read_bytes()

            clipped_samples = [32767 if (i % 20) < 10 else -32767 for i in range(4410)]
            _write_test_wav(clipped16_path, clipped_samples)

            clipped8_samples = [255 if (i % 16) < 8 else 0 for i in range(2205)]
            _write_test_wav_8bit(clipped8_path, clipped8_samples, sample_rate=22050, channels=1)

            summary = audio_tools.run_declip_sfx(sfx_dir, target_peak_db=-1.5, threshold_db=-0.1)
            self.assertEqual(summary["scanned_count"], 3)
            self.assertEqual(summary["declipped_count"], 2)
            self.assertEqual(summary["skipped_count"], 1)

            # Non-clipped file must remain byte-for-byte untouched
            self.assertEqual(clean_path.read_bytes(), clean_bytes_before)

            m16 = audio_tools.analyze_wav(clipped16_path)
            self.assertEqual(m16["sample_rate"], 44100)
            self.assertEqual(m16["channels"], 1)
            self.assertEqual(m16["sample_width"], 2)
            self.assertEqual(m16["num_frames"], 4410)
            self.assertLess(m16["peak_dbfs"], -0.1)
            self.assertAlmostEqual(m16["peak_dbfs"], -1.5, delta=0.05)

            m8 = audio_tools.analyze_wav(clipped8_path)
            self.assertEqual(m8["sample_rate"], 22050)
            self.assertEqual(m8["channels"], 1)
            self.assertEqual(m8["sample_width"], 1)
            self.assertEqual(m8["num_frames"], 2205)
            self.assertLess(m8["peak_dbfs"], -0.1)
            self.assertAlmostEqual(m8["peak_dbfs"], -1.5, delta=0.15)

    def test_audit_detects_clean_clipped_and_silent_wavs(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp) / "RealmzAudio"
            sfx_dir = root / "sfx"
            out_json = Path(tmp) / "reports" / "audio_audit.json"

            # Clean WAV at roughly -6 dBFS
            clean_samples = [16000 if (i % 40) < 20 else -16000 for i in range(4410)]
            _write_test_wav(sfx_dir / "clean.wav", clean_samples)

            # Clipped WAV with full-scale +/-32767 samples
            clipped_samples = [32767 if (i % 20) < 10 else -32767 for i in range(4410)]
            _write_test_wav(sfx_dir / "clipped.wav", clipped_samples)

            # Silent WAV (all zeros)
            silent_samples = [0] * 4410
            _write_test_wav(sfx_dir / "silent.wav", silent_samples)

            report = audio_tools.run_audit(root, out_json, measure_lufs=False)
            self.assertTrue(out_json.is_file())
            parsed = json.loads(out_json.read_text(encoding="utf-8"))
            self.assertEqual(parsed, report)

            summary = parsed["summary"]
            self.assertEqual(summary["total_files"], 3)
            self.assertEqual(summary["wav_count"], 3)
            self.assertEqual(summary["clean_count"], 1)
            self.assertEqual(summary["issue_count"], 2)
            self.assertEqual(summary["clipping_count"], 1)
            self.assertEqual(summary["silent_count"], 1)

            by_path = {entry["path"]: entry for entry in parsed["files"]}
            self.assertEqual(by_path["sfx/clean.wav"]["flags"], [])
            self.assertEqual(by_path["sfx/clipped.wav"]["flags"], ["clipping"])
            self.assertEqual(by_path["sfx/silent.wav"]["flags"], ["silent"])


if __name__ == "__main__":
    unittest.main()
