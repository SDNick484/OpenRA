#!/usr/bin/env python3
"""Check that health bars sit at the depth of their units in a side-by-side frame (left half = left eye).

Usage: bar_disparity.py FRAME.png

Take the frame with Game.StatusBars=AlwaysShow. Finds each bar at full health in the left eye (by its exact colours)
and the same bar in the right eye, and prints its row, its left edge, the separation of the bar, and the separation of
the picture just under the bar, where the unit is. Separations are right minus left; positive is behind the screen.
A bar is OK when the two differ by at most 1 px: a bar moves a whole pixel per eye, the world half of one.
Damaged bars are not found. Exits with status 1 when a bar is not OK or no bar is found. Needs Pillow.
"""
import sys

from PIL import Image

MIN_RUN, SEARCH = 10, range(-12, 49)
FILL, EDGE = (50, 205, 50), (25, 102, 25)

# The patch under a bar that is matched between the eyes: rows below the bar, and its height
UNDER, PATCH_H = 25, 40


def bars(frame, eye, width, height):
    """Bars at full health, as (row, left, length): a row of FILL with a row of EDGE above and below it."""
    found = []
    for y in range(1, height - 1):
        x = 0
        while x < width:
            if frame.getpixel((x + eye * width, y)) != FILL:
                x += 1
                continue
            start = x
            while x < width and frame.getpixel((x + eye * width, y)) == FILL:
                x += 1
            edges = [frame.getpixel((start + eye * width, y + dy)) for dy in (-1, 1)]
            if x - start >= MIN_RUN and edges == [EDGE, EDGE]:
                found.append((y, start, x - start))
    return found


def under(grey, width, height, y, x, length):
    """The separation of the patch under a bar: the offset at which the left eye's patch best matches the right eye."""
    top, bottom = min(y + UNDER, height), min(y + UNDER + PATCH_H, height)
    if bottom - top < 8:
        return None
    left = [grey.getpixel((px, py)) for py in range(top, bottom) for px in range(x, x + length)]
    best = None
    for d in SEARCH:
        if x + d < 0 or x + d + length > width:
            continue
        right = [grey.getpixel((width + px + d, py)) for py in range(top, bottom) for px in range(x, x + length)]
        error = sum(abs(a - b) for a, b in zip(left, right))
        if best is None or error < best[0]:
            best = (error, d)
    return best[1]


def main():
    frame = Image.open(sys.argv[1]).convert("RGB")
    grey = frame.convert("L")
    width, height = frame.width // 2, frame.height
    left, right = bars(frame, 0, width, height), bars(frame, 1, width, height)
    bad = 0
    for y, x, length in left:
        match = [r for r in right if r[0] == y and r[2] == length and abs(r[1] - x) <= SEARCH[-1]]
        world = under(grey, width, height, y, x, length)
        if len(match) != 1 or world is None:
            print(f"row {y:4d}  x {x:4d}  no single match in the right eye, or no room under the bar")
            bad += 1
            continue
        bar = match[0][1] - x
        ok = abs(bar - world) <= 1
        bad += not ok
        print(f"row {y:4d}  x {x:4d}  bar {bar:3d}  under it {world:3d}  {'OK' if ok else 'MISMATCH'}")
    if not left:
        print("no health bars found")
    sys.exit(1 if bad or not left else 0)


if __name__ == "__main__":
    main()
