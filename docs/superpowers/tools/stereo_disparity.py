#!/usr/bin/env python3
"""Measure left/right separation in a side-by-side frame (left half = left eye).

Usage: stereo_disparity.py FRAME.png [SEPARATION [CONVERGENCE]]

Prints one line per band: screen row, expected separation for flat ground, the
median measured value, and each block. '.' means no reliable match. Positive is
behind the screen. Needs numpy and Pillow.
"""
import sys

import numpy as np
from PIL import Image

BLOCK_W, BLOCK_H, SEARCH = 96, 20, range(-8, 49)


def bands(frame):
    half = frame.shape[1] // 2
    left, right = frame[:, :half], frame[:, half:]
    margin = max(-SEARCH[0], SEARCH[-1])
    for y in range(0, frame.shape[0] - BLOCK_H + 1, BLOCK_H):
        row = []
        for x in range(margin, half - BLOCK_W - margin, BLOCK_W):
            patch = left[y:y + BLOCK_H, x:x + BLOCK_W]
            if patch.std() < 4:
                row.append(None)
                continue
            errors = [np.abs(patch - right[y:y + BLOCK_H, x + d:x + d + BLOCK_W]).mean() for d in SEARCH]
            best = int(np.argmin(errors))
            row.append(SEARCH[best] if errors[best] < 6 else None)
        yield y, row


def main():
    frame = np.asarray(Image.open(sys.argv[1]).convert("L"), dtype=np.float32)
    separation = float(sys.argv[2]) if len(sys.argv) > 2 else 0.01
    convergence = float(sys.argv[3]) if len(sys.argv) > 3 else 1.0
    height = frame.shape[0]
    for y, row in bands(frame):
        found = [v for v in row if v is not None]
        median = f"{np.median(found):5.1f}" if found else "    -"
        expected = separation * (convergence * height - y - BLOCK_H / 2)
        print(f"y={y:4d} expect={expected:5.1f} median={median}  " + " ".join("  ." if v is None else f"{v:3d}" for v in row))


if __name__ == "__main__":
    main()
