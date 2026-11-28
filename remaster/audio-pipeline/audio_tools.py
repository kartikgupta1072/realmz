#!/usr/bin/env python3
"""Audio pipeline utilities for Realmz HD-2D Remaster.

Provides deterministic UI foley synthesis, non-destructive WAV/OGG auditing
(sample metrics plus optional ffmpeg EBU R128 LUFS), and ffmpeg loudnorm
normalization.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import math
import random
import re
import shutil
import struct
import subprocess
import sys
import wave
from pathlib import Path
from typing import Any, Dict, List, Optional, Sequence, Tuple

try:
    import numpy as np  # type: ignore
except ImportError:
    np = None  # type: ignore

CREATE_NO_WINDOW = 0x08000000 if sys.platform == "win32" else 0
SAMPLE_RATE = 44100
CHANNELS = 1
SAMPLE_WIDTH = 2
TARGET_UI_PEAK_DBFS = -3.0
CLIPPING_THRESHOLD_DBFS = -0.1
SILENT_THRESHOLD_DBFS = -70.0
DEFAULT_TARGET_LUFS = -16.0
LUFS_OUTLIER_TOLERANCE = 4.0

LUFS_REGEX = re.compile(r"\bI:\s*(-?\d+(?:\.\d+)?)\s*LUFS")


def _default_repo_root() -> Path:
    return Path(__file__).resolve().parents[2]


def _default_audio_root() -> Path:
    return _default_repo_root() / "remaster" / "RealmzUnity" / "Assets" / "Resources" / "RealmzAudio"


def _default_audit_out() -> Path:
    return _default_repo_root() / ".scratch" / "runs" / "audio_audit.json"


def _default_preview_dir() -> Path:
    return _default_repo_root() / ".scratch" / "audio_preview"


def _sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as fh:
        while True:
            chunk = fh.read(65536)
            if not chunk:
                break
            digest.update(chunk)
    return digest.hexdigest()


def _linear_to_dbfs(value: float, floor_db: float = -120.0) -> float:
    if value <= 0.0:
        return floor_db
    return max(floor_db, 20.0 * math.log10(value))


def _decode_pcm_to_float(raw_frames: bytes, sample_width: int) -> List[float]:
    if not raw_frames:
        return []

    if np is not None:
        if sample_width == 1:
            arr = np.frombuffer(raw_frames, dtype=np.uint8).astype(np.float64)
            arr = (arr - 128.0) / 128.0
            return arr.tolist()
        if sample_width == 2:
            arr = np.frombuffer(raw_frames, dtype="<i2").astype(np.float64) / 32768.0
            return arr.tolist()
        if sample_width == 4:
            arr = np.frombuffer(raw_frames, dtype="<i4").astype(np.float64) / 2147483648.0
            return arr.tolist()

    if sample_width == 1:
        return [((b - 128) / 128.0) for b in raw_frames]
    if sample_width == 2:
        count = len(raw_frames) // 2
        return [s / 32768.0 for s in struct.unpack(f"<{count}h", raw_frames[: count * 2])]
    if sample_width == 3:
        samples: List[float] = []
        limit = len(raw_frames) - (len(raw_frames) % 3)
        for idx in range(0, limit, 3):
            b0, b1, b2 = raw_frames[idx], raw_frames[idx + 1], raw_frames[idx + 2]
            val = b0 | (b1 << 8) | (b2 << 16)
            if val & 0x800000:
                val -= 0x1000000
            samples.append(val / 8388608.0)
        return samples
    if sample_width == 4:
        count = len(raw_frames) // 4
        return [s / 2147483648.0 for s in struct.unpack(f"<{count}i", raw_frames[: count * 4])]

    raise ValueError(f"Unsupported WAV sample width: {sample_width} bytes")


def analyze_wav(wav_path: Path) -> Dict[str, Any]:
    """Read WAV header and PCM amplitude metrics without modifying the file."""
    with wave.open(str(wav_path), "rb") as wf:
        channels = wf.getnchannels()
        sample_width = wf.getsampwidth()
        sample_rate = wf.getframerate()
        num_frames = wf.getnframes()
        raw_frames = wf.readframes(num_frames)

    duration_sec = (num_frames / float(sample_rate)) if sample_rate > 0 else 0.0

    if num_frames == 0 or not raw_frames:
        return {
            "sample_rate": sample_rate,
            "channels": channels,
            "sample_width": sample_width,
            "num_frames": num_frames,
            "duration_sec": round(duration_sec, 6),
            "rms_dbfs": -120.0,
            "peak_dbfs": -120.0,
        }

    if np is not None and sample_width in (1, 2, 4):
        if sample_width == 1:
            arr = (np.frombuffer(raw_frames, dtype=np.uint8).astype(np.float64) - 128.0) / 128.0
        elif sample_width == 2:
            arr = np.frombuffer(raw_frames, dtype="<i2").astype(np.float64) / 32768.0
        else:
            arr = np.frombuffer(raw_frames, dtype="<i4").astype(np.float64) / 2147483648.0

        if arr.size == 0:
            peak_lin = 0.0
            rms_lin = 0.0
        else:
            peak_lin = float(np.max(np.abs(arr)))
            rms_lin = float(np.sqrt(np.mean(np.square(arr))))
    else:
        samples = _decode_pcm_to_float(raw_frames, sample_width)
        if not samples:
            peak_lin = 0.0
            rms_lin = 0.0
        else:
            peak_lin = max(abs(s) for s in samples)
            rms_lin = math.sqrt(sum(s * s for s in samples) / len(samples))

    return {
        "sample_rate": sample_rate,
        "channels": channels,
        "sample_width": sample_width,
        "num_frames": num_frames,
        "duration_sec": round(duration_sec, 6),
        "rms_dbfs": round(_linear_to_dbfs(rms_lin), 4),
        "peak_dbfs": round(_linear_to_dbfs(peak_lin), 4),
    }


def measure_lufs_ffmpeg(file_path: Path, ffmpeg_exe: str) -> Optional[float]:
    """Run ffmpeg ebur128 filter to extract integrated LUFS."""
    cmd = [
        ffmpeg_exe,
        "-nostats",
        "-i",
        str(file_path),
        "-filter_complex",
        "ebur128",
        "-f",
        "null",
        "-",
    ]
    proc = subprocess.run(
        cmd,
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        creationflags=CREATE_NO_WINDOW,
        check=False,
    )
    matches = LUFS_REGEX.findall(proc.stderr or "")
    if not matches:
        return None
    return float(matches[-1])


def _collect_audio_files(audio_root: Path) -> List[Path]:
    seen = set()
    collected: List[Path] = []

    def add_path(p: Path) -> None:
        resolved = p.resolve()
        if resolved not in seen and p.is_file():
            seen.add(resolved)
            collected.append(p)

    sfx_dir = audio_root / "sfx"
    if sfx_dir.is_dir():
        for p in sorted(sfx_dir.rglob("*.wav")):
            add_path(p)

    for p in sorted(audio_root.rglob("*.wav")):
        add_path(p)

    music_dir = audio_root / "music"
    if music_dir.is_dir():
        for p in sorted(music_dir.glob("*.ogg")):
            add_path(p)

    collected.sort(key=lambda p: p.relative_to(audio_root).as_posix().lower())
    return collected


def run_audit(audio_root: Path, out_path: Path, measure_lufs: bool = False) -> Dict[str, Any]:
    """Audit WAV and OGG assets under audio_root and write structured JSON report."""
    if not audio_root.exists():
        raise FileNotFoundError(f"Audio root does not exist: {audio_root}")

    ffmpeg_exe = shutil.which("ffmpeg") if measure_lufs else None
    audio_files = _collect_audio_files(audio_root)

    file_records: List[Dict[str, Any]] = []
    issues: List[Dict[str, Any]] = []
    wav_count = 0
    ogg_count = 0
    clipping_count = 0
    silent_count = 0
    loudness_outlier_count = 0
    error_count = 0

    for path in audio_files:
        rel_path = path.relative_to(audio_root).as_posix()
        ext = path.suffix.lower()
        flags: List[str] = []
        record: Dict[str, Any] = {
            "path": rel_path,
            "format": ext.lstrip("."),
            "size_bytes": path.stat().st_size,
        }

        if ext == ".wav":
            wav_count += 1
            try:
                metrics = analyze_wav(path)
                record.update(metrics)
                if metrics["peak_dbfs"] >= CLIPPING_THRESHOLD_DBFS:
                    flags.append("clipping")
                    clipping_count += 1
                if metrics["rms_dbfs"] <= SILENT_THRESHOLD_DBFS:
                    flags.append("silent")
                    silent_count += 1
            except (wave.Error, ValueError, EOFError) as exc:
                flags.append("decode_error")
                record["error"] = str(exc)
                error_count += 1
        elif ext == ".ogg":
            ogg_count += 1

        if measure_lufs and ffmpeg_exe is not None:
            lufs = measure_lufs_ffmpeg(path, ffmpeg_exe)
            if lufs is not None:
                record["lufs"] = round(lufs, 3)
                if abs(lufs - DEFAULT_TARGET_LUFS) > LUFS_OUTLIER_TOLERANCE:
                    flags.append("loudness_outlier")
                    loudness_outlier_count += 1

        record["flags"] = flags
        file_records.append(record)

        if flags:
            issue_entry: Dict[str, Any] = {
                "path": rel_path,
                "flags": flags,
            }
            for key in ("peak_dbfs", "rms_dbfs", "lufs", "error"):
                if key in record:
                    issue_entry[key] = record[key]
            issues.append(issue_entry)

    report = {
        "audio_root": str(audio_root),
        "summary": {
            "total_files": len(file_records),
            "wav_count": wav_count,
            "ogg_count": ogg_count,
            "clean_count": len(file_records) - len(issues),
            "issue_count": len(issues),
            "clipping_count": clipping_count,
            "silent_count": silent_count,
            "loudness_outlier_count": loudness_outlier_count,
            "error_count": error_count,
            "lufs_checked": bool(measure_lufs and ffmpeg_exe is not None),
        },
        "files": file_records,
        "issues": issues,
    }

    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    return report


def _apply_fade_envelope(
    samples: List[float],
    sample_rate: int,
    fade_in_ms: float,
    fade_out_ms: float,
) -> List[float]:
    n = len(samples)
    if n == 0:
        return samples
    fade_in_samples = min(n, max(1, int(sample_rate * (fade_in_ms / 1000.0))))
    fade_out_samples = min(n, max(1, int(sample_rate * (fade_out_ms / 1000.0))))

    out = list(samples)
    for i in range(fade_in_samples):
        gain = 0.5 * (1.0 - math.cos(math.pi * (i / float(fade_in_samples))))
        out[i] *= gain
    for i in range(fade_out_samples):
        idx = n - 1 - i
        gain = 0.5 * (1.0 - math.cos(math.pi * (i / float(fade_out_samples))))
        out[idx] *= gain
    return out


def _peak_normalize(samples: List[float], target_dbfs: float) -> List[float]:
    if not samples:
        return samples
    peak = max(abs(s) for s in samples)
    if peak <= 1e-12:
        return samples
    target_linear = 10.0 ** (target_dbfs / 20.0)
    scale = target_linear / peak
    return [max(-1.0, min(1.0, s * scale)) for s in samples]


def _write_mono_wav_16(path: Path, samples: Sequence[float], sample_rate: int = SAMPLE_RATE) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    pcm_values = [int(round(max(-1.0, min(1.0, s)) * 32767.0)) for s in samples]
    raw = struct.pack(f"<{len(pcm_values)}h", *pcm_values)
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(CHANNELS)
        wf.setsampwidth(SAMPLE_WIDTH)
        wf.setframerate(sample_rate)
        wf.writeframes(raw)


def _encode_float_to_pcm(samples: Sequence[float], sample_width: int) -> bytes:
    if sample_width == 1:
        vals = [max(0, min(255, int(round(s * 128.0 + 128.0)))) for s in samples]
        return bytes(vals)
    if sample_width == 2:
        vals = [max(-32768, min(32767, int(round(s * 32768.0)))) for s in samples]
        return struct.pack(f"<{len(vals)}h", *vals)
    if sample_width == 3:
        out = bytearray(len(samples) * 3)
        for idx, s in enumerate(samples):
            val = max(-8388608, min(8388607, int(round(s * 8388608.0))))
            if val < 0:
                val += 0x1000000
            base = idx * 3
            out[base] = val & 0xFF
            out[base + 1] = (val >> 8) & 0xFF
            out[base + 2] = (val >> 16) & 0xFF
        return bytes(out)
    if sample_width == 4:
        vals = [max(-2147483648, min(2147483647, int(round(s * 2147483648.0)))) for s in samples]
        return struct.pack(f"<{len(vals)}i", *vals)
    raise ValueError(f"Unsupported WAV sample width: {sample_width} bytes")


def _apply_linear_edge_fade(
    samples: List[float],
    channels: int,
    sample_rate: int,
    fade_ms: float = 2.0,
) -> List[float]:
    if not samples or channels <= 0 or sample_rate <= 0:
        return samples
    num_frames = len(samples) // channels
    if num_frames < 2:
        return samples
    fade_frames = min(num_frames // 2, int(sample_rate * (fade_ms / 1000.0)))
    if fade_frames <= 0:
        return samples

    out = list(samples)
    for frame_idx in range(fade_frames):
        gain = frame_idx / float(fade_frames)
        start_base = frame_idx * channels
        end_base = (num_frames - 1 - frame_idx) * channels
        for ch in range(channels):
            out[start_base + ch] *= gain
            out[end_base + ch] *= gain
    return out


def run_declip_sfx(
    sfx_dir: Path,
    target_peak_db: float = -1.5,
    threshold_db: float = CLIPPING_THRESHOLD_DBFS,
) -> Dict[str, Any]:
    """Attenuate clipped SFX WAV files cleanly to target_peak_db with 2 ms edge fades."""
    if not sfx_dir.is_dir():
        raise FileNotFoundError(f"SFX directory does not exist: {sfx_dir}")

    wav_files = sorted(sfx_dir.rglob("*.wav"))
    declipped_files: List[Dict[str, Any]] = []
    skipped_count = 0

    for wav_path in wav_files:
        metrics = analyze_wav(wav_path)
        if metrics["num_frames"] == 0 or metrics["peak_dbfs"] < threshold_db:
            skipped_count += 1
            continue

        with wave.open(str(wav_path), "rb") as wf:
            channels = wf.getnchannels()
            sample_width = wf.getsampwidth()
            sample_rate = wf.getframerate()
            num_frames = wf.getnframes()
            raw_frames = wf.readframes(num_frames)

        samples = _decode_pcm_to_float(raw_frames, sample_width)
        samples = _apply_linear_edge_fade(samples, channels, sample_rate, fade_ms=2.0)
        scaled = _peak_normalize(samples, target_peak_db)
        encoded = _encode_float_to_pcm(scaled, sample_width)

        with wave.open(str(wav_path), "wb") as wf:
            wf.setnchannels(channels)
            wf.setsampwidth(sample_width)
            wf.setframerate(sample_rate)
            wf.writeframes(encoded)

        after_metrics = analyze_wav(wav_path)
        declipped_files.append(
            {
                "file": str(wav_path),
                "before_peak_dbfs": metrics["peak_dbfs"],
                "after_peak_dbfs": after_metrics["peak_dbfs"],
            }
        )

    return {
        "sfx_dir": str(sfx_dir),
        "scanned_count": len(wav_files),
        "declipped_count": len(declipped_files),
        "skipped_count": skipped_count,
        "files": declipped_files,
    }


def _synth_hover_tick(rng: random.Random) -> List[float]:
    duration_sec = 0.045
    n = int(SAMPLE_RATE * duration_sec)
    samples: List[float] = []
    lp_noise = 0.0
    for i in range(n):
        t = i / float(SAMPLE_RATE)
        noise = rng.uniform(-1.0, 1.0)
        lp_noise = 0.65 * lp_noise + 0.35 * noise
        env = math.exp(-t * 115.0)
        transient = lp_noise * math.exp(-t * 260.0) * 0.35
        body = (
            0.70 * math.sin(2.0 * math.pi * 1180.0 * t)
            + 0.30 * math.sin(2.0 * math.pi * 2340.0 * t)
        ) * env
        samples.append(body + transient)
    samples = _apply_fade_envelope(samples, SAMPLE_RATE, fade_in_ms=2.0, fade_out_ms=10.0)
    return _peak_normalize(samples, TARGET_UI_PEAK_DBFS)


def _synth_slate_click(rng: random.Random) -> List[float]:
    duration_sec = 0.085
    n = int(SAMPLE_RATE * duration_sec)
    samples: List[float] = []
    phase = 0.0
    prev_noise = 0.0
    for i in range(n):
        t = i / float(SAMPLE_RATE)
        freq = 540.0 + 1150.0 * math.exp(-t * 95.0)
        phase += 2.0 * math.pi * freq / float(SAMPLE_RATE)
        raw_noise = rng.uniform(-1.0, 1.0)
        hp_noise = raw_noise - 0.55 * prev_noise
        prev_noise = raw_noise

        click_transient = hp_noise * math.exp(-t * 190.0) * 0.55
        stone_body = math.sin(phase) * math.exp(-t * 58.0) * 0.75
        stone_ring = math.sin(2.0 * math.pi * 2890.0 * t) * math.exp(-t * 95.0) * 0.25
        samples.append(click_transient + stone_body + stone_ring)
    samples = _apply_fade_envelope(samples, SAMPLE_RATE, fade_in_ms=1.5, fade_out_ms=16.0)
    return _peak_normalize(samples, TARGET_UI_PEAK_DBFS)


def _synth_gold_chime(rng: random.Random) -> List[float]:
    duration_sec = 0.260
    n = int(SAMPLE_RATE * duration_sec)
    samples: List[float] = []
    partials = [
        (659.25, 1.00, 13.5),
        (987.77, 0.52, 16.0),
        (1318.51, 0.38, 19.0),
        (1975.53, 0.22, 24.0),
        (2710.00, 0.10, 32.0),
    ]
    detune = rng.uniform(-1.5, 1.5)
    for i in range(n):
        t = i / float(SAMPLE_RATE)
        val = 0.0
        for freq, amp, decay in partials:
            val += amp * math.sin(2.0 * math.pi * (freq + detune) * t) * math.exp(-t * decay)
        strike = rng.uniform(-1.0, 1.0) * math.exp(-t * 320.0) * 0.08
        samples.append(val + strike)
    samples = _apply_fade_envelope(samples, SAMPLE_RATE, fade_in_ms=4.0, fade_out_ms=45.0)
    return _peak_normalize(samples, TARGET_UI_PEAK_DBFS)


def _synth_error_thud(rng: random.Random) -> List[float]:
    duration_sec = 0.140
    n = int(SAMPLE_RATE * duration_sec)
    samples: List[float] = []
    phase = 0.0
    lp_noise = 0.0
    for i in range(n):
        t = i / float(SAMPLE_RATE)
        freq = 56.0 + 105.0 * math.exp(-t * 38.0)
        phase += 2.0 * math.pi * freq / float(SAMPLE_RATE)
        lp_noise = 0.85 * lp_noise + 0.15 * rng.uniform(-1.0, 1.0)
        thud = math.sin(phase) * math.exp(-t * 24.0) * 0.85
        sub = math.sin(2.0 * math.pi * 88.0 * t) * math.exp(-t * 30.0) * 0.35
        grit = lp_noise * math.exp(-t * 65.0) * 0.35
        samples.append(thud + sub + grit)
    samples = _apply_fade_envelope(samples, SAMPLE_RATE, fade_in_ms=3.0, fade_out_ms=24.0)
    return _peak_normalize(samples, TARGET_UI_PEAK_DBFS)


def _synth_equip_clink(rng: random.Random) -> List[float]:
    duration_sec = 0.160
    n = int(SAMPLE_RATE * duration_sec)
    samples = [0.0] * n
    strikes = [(0.0, 1.0), (0.024, 0.72)]
    partials = [
        (1480.0, 0.55, 28.0),
        (2365.0, 0.70, 32.0),
        (3710.0, 0.45, 38.0),
        (5180.0, 0.25, 48.0),
    ]
    jitter = rng.uniform(-8.0, 8.0)
    for onset_sec, strike_gain in strikes:
        onset_idx = int(onset_sec * SAMPLE_RATE)
        for i in range(onset_idx, n):
            dt = (i - onset_idx) / float(SAMPLE_RATE)
            val = 0.0
            for freq, amp, decay in partials:
                val += amp * math.sin(2.0 * math.pi * (freq + jitter) * dt) * math.exp(-dt * decay)
            spark = rng.uniform(-1.0, 1.0) * math.exp(-dt * 220.0) * 0.22
            samples[i] += strike_gain * (val + spark)
    samples = _apply_fade_envelope(samples, SAMPLE_RATE, fade_in_ms=1.5, fade_out_ms=26.0)
    return _peak_normalize(samples, TARGET_UI_PEAK_DBFS)


def _synth_shield_break(rng: random.Random) -> List[float]:
    duration_sec = 0.320
    n = int(SAMPLE_RATE * duration_sec)
    samples: List[float] = []
    phase = 0.0
    prev_noise = 0.0
    shards = [
        (0.000, 1.00, 2450.0, 22.0),
        (0.018, 0.85, 3680.0, 26.0),
        (0.042, 0.72, 5120.0, 30.0),
        (0.078, 0.55, 6840.0, 34.0),
        (0.125, 0.38, 4290.0, 28.0),
    ]
    jitters = [rng.uniform(-45.0, 45.0) for _ in shards]
    for i in range(n):
        t = i / float(SAMPLE_RATE)
        punch_freq = 42.0 + 118.0 * math.exp(-t * 28.0)
        phase += 2.0 * math.pi * punch_freq / float(SAMPLE_RATE)
        punch = math.sin(phase) * math.exp(-t * 16.0) * 0.78
        sub_punch = math.sin(2.0 * math.pi * 62.0 * t) * math.exp(-t * 22.0) * 0.32

        raw_noise = rng.uniform(-1.0, 1.0)
        hp_noise = raw_noise - 0.72 * prev_noise
        prev_noise = raw_noise
        crackle = hp_noise * math.exp(-t * 15.0) * 0.42

        crystal = 0.0
        for (onset, gain, freq, decay), jitter in zip(shards, jitters):
            if t >= onset:
                dt = t - onset
                f = freq + jitter
                tone = (
                    0.65 * math.sin(2.0 * math.pi * f * dt)
                    + 0.35 * math.sin(2.0 * math.pi * (f * 1.49) * dt)
                )
                crystal += gain * tone * math.exp(-dt * decay)
        samples.append(punch + sub_punch + crackle + crystal * 0.55)
    samples = _apply_fade_envelope(samples, SAMPLE_RATE, fade_in_ms=1.5, fade_out_ms=35.0)
    return _peak_normalize(samples, TARGET_UI_PEAK_DBFS)


def _synth_weakness_hit(rng: random.Random) -> List[float]:
    duration_sec = 0.180
    n = int(SAMPLE_RATE * duration_sec)
    samples: List[float] = []
    phase = 0.0
    prev_noise = 0.0
    detune = rng.uniform(-3.0, 3.0)
    partials = [
        (1046.50, 0.85, 19.0),
        (1567.98, 0.65, 22.0),
        (2093.00, 0.55, 25.0),
        (3135.96, 0.35, 31.0),
        (4186.01, 0.20, 38.0),
    ]
    for i in range(n):
        t = i / float(SAMPLE_RATE)
        impact_freq = 95.0 + 225.0 * math.exp(-t * 75.0)
        phase += 2.0 * math.pi * impact_freq / float(SAMPLE_RATE)
        impact = math.sin(phase) * math.exp(-t * 48.0) * 0.65

        raw_noise = rng.uniform(-1.0, 1.0)
        hp_noise = raw_noise - 0.65 * prev_noise
        prev_noise = raw_noise
        snap = hp_noise * math.exp(-t * 150.0) * 0.45

        chime = 0.0
        for freq, amp, decay in partials:
            chime += amp * math.sin(2.0 * math.pi * (freq + detune) * t) * math.exp(-t * decay)
        samples.append(impact + snap + chime * 0.60)
    samples = _apply_fade_envelope(samples, SAMPLE_RATE, fade_in_ms=1.5, fade_out_ms=28.0)
    return _peak_normalize(samples, TARGET_UI_PEAK_DBFS)


UI_PRESETS = (
    ("ui_hover_tick.wav", _synth_hover_tick),
    ("ui_slate_click.wav", _synth_slate_click),
    ("ui_gold_chime.wav", _synth_gold_chime),
    ("ui_error_thud.wav", _synth_error_thud),
    ("ui_equip_clink.wav", _synth_equip_clink),
    ("sfx_shield_break.wav", _synth_shield_break),
    ("sfx_weakness_hit.wav", _synth_weakness_hit),
)


def run_synth_ui(out_dir: Path, seed: int = 20261128) -> List[Dict[str, str]]:
    """Deterministically generate 7 UI and combat foley WAV presets."""
    out_dir.mkdir(parents=True, exist_ok=True)
    results: List[Dict[str, str]] = []
    for index, (filename, synth_fn) in enumerate(UI_PRESETS):
        preset_rng = random.Random(seed + index * 1009)
        samples = synth_fn(preset_rng)
        out_path = out_dir / filename
        _write_mono_wav_16(out_path, samples, SAMPLE_RATE)
        results.append(
            {
                "file": str(out_path),
                "sha256": _sha256_file(out_path),
            }
        )
    return results


def run_normalize(src_path: Path, dst_path: Path, target_lufs: float = DEFAULT_TARGET_LUFS) -> None:
    """Normalize an audio file to target LUFS using ffmpeg loudnorm."""
    if not src_path.is_file():
        raise FileNotFoundError(f"Input audio file not found: {src_path}")
    ffmpeg_exe = shutil.which("ffmpeg")
    if not ffmpeg_exe:
        raise RuntimeError("ffmpeg executable was not found on PATH")

    dst_path.parent.mkdir(parents=True, exist_ok=True)
    filter_arg = f"loudnorm=I={target_lufs}:TP=-1.5:LRA=11"
    cmd = [
        ffmpeg_exe,
        "-y",
        "-nostats",
        "-i",
        str(src_path),
        "-af",
        filter_arg,
        str(dst_path),
    ]
    proc = subprocess.run(
        cmd,
        capture_output=True,
        text=True,
        encoding="utf-8",
        errors="replace",
        creationflags=CREATE_NO_WINDOW,
        check=False,
    )
    if proc.returncode != 0:
        raise RuntimeError(f"ffmpeg loudnorm failed (exit={proc.returncode}): {proc.stderr.strip()}")


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(description="Realmz Audio Pipeline CLI")
    subparsers = parser.add_subparsers(dest="command", required=True)

    audit_parser = subparsers.add_parser("audit", help="Audit WAV and OGG assets")
    audit_parser.add_argument(
        "--audio-root",
        type=Path,
        default=_default_audio_root(),
        help="Root directory of RealmzAudio assets",
    )
    audit_parser.add_argument(
        "--out",
        type=Path,
        default=_default_audit_out(),
        help="Output JSON report path",
    )
    audit_parser.add_argument(
        "--lufs",
        action="store_true",
        help="Measure integrated LUFS using ffmpeg ebur128 if available",
    )

    synth_parser = subparsers.add_parser("synth-ui", help="Synthesize deterministic UI foley WAV presets")
    synth_parser.add_argument(
        "--out-dir",
        type=Path,
        default=_default_preview_dir(),
        help="Output directory for generated UI WAVs",
    )
    synth_parser.add_argument(
        "--seed",
        type=int,
        default=20261128,
        help="Deterministic RNG seed",
    )

    norm_parser = subparsers.add_parser("normalize", help="Normalize audio file loudness via ffmpeg")
    norm_parser.add_argument("--input", required=True, type=Path, help="Source audio file")
    norm_parser.add_argument("--output", required=True, type=Path, help="Destination audio file")
    norm_parser.add_argument(
        "--target-lufs",
        type=float,
        default=DEFAULT_TARGET_LUFS,
        help="Target integrated LUFS (default: -16.0)",
    )

    declip_parser = subparsers.add_parser("declip-sfx", help="Attenuate clipped SFX WAV files cleanly")
    declip_parser.add_argument(
        "--sfx-dir",
        type=Path,
        default=_default_audio_root() / "sfx",
        help="Root SFX directory to scan recursively for WAV files",
    )
    declip_parser.add_argument(
        "--target-peak-db",
        type=float,
        default=-1.5,
        help="Target peak dBFS for attenuated files (default: -1.5)",
    )
    declip_parser.add_argument(
        "--threshold-db",
        type=float,
        default=CLIPPING_THRESHOLD_DBFS,
        help="Peak dBFS threshold at or above which files are declipped (default: -0.1)",
    )

    return parser


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = build_parser()
    args = parser.parse_args(argv)

    if args.command == "audit":
        report = run_audit(args.audio_root, args.out, measure_lufs=args.lufs)
        summary = report["summary"]
        print(
            f"Audio audit complete: total={summary['total_files']} "
            f"wav={summary['wav_count']} ogg={summary['ogg_count']} "
            f"issues={summary['issue_count']} (clipping={summary['clipping_count']}, "
            f"silent={summary['silent_count']}, loudness_outlier={summary['loudness_outlier_count']}, "
            f"error={summary['error_count']}) -> {args.out}"
        )
        return 0

    if args.command == "synth-ui":
        results = run_synth_ui(args.out_dir, seed=args.seed)
        for item in results:
            print(f"{item['file']}  sha256={item['sha256']}")
        return 0

    if args.command == "normalize":
        run_normalize(args.input, args.output, target_lufs=args.target_lufs)
        print(f"Normalized {args.input} -> {args.output} (target={args.target_lufs} LUFS)")
        return 0

    if args.command == "declip-sfx":
        summary = run_declip_sfx(
            args.sfx_dir,
            target_peak_db=args.target_peak_db,
            threshold_db=args.threshold_db,
        )
        print(
            f"Declip SFX complete: scanned={summary['scanned_count']} "
            f"declipped={summary['declipped_count']} skipped={summary['skipped_count']} "
            f"dir={summary['sfx_dir']}"
        )
        return 0

    parser.print_help()
    return 1


if __name__ == "__main__":
    raise SystemExit(main())
