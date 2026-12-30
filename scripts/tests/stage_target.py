"""Check the single-dancer native fixture using ImageMagick RGB output."""
import subprocess
import sys
from pathlib import Path


def verify(name, width, height, rgb, editing):
    # Exclude the navigation rail and the Studio command column. Find the
    # solid mint dancer, independent of its position or the stage scale.
    if len(rgb) != width * height * 3:
        raise ValueError(f"{name}: unexpected capture format")
    mint = bytes.fromhex("67edc2")
    points = []
    for y in range(270, height):
        for x in range(260, width - 315):
            start = (width * y + x) * 3
            if rgb[start:start + 3] == mint:
                points.append((x + .5, y + .5))
    if not 65 <= len(points) <= 120:
        raise AssertionError(f"{name}: expected one mint dancer, found {len(points)} pixels")
    cx, cy = [sum(axis) / len(axis) for axis in zip(*points)]
    # The edit target is a white ring of radius nine around the selected
    # millimetre coordinates. Require coverage in every quadrant after resize.
    hits = [0] * 4
    for y in range(int(cy) - 11, int(cy) + 12):
        for x in range(int(cx) - 11, int(cx) + 12):
            dx, dy = x + .5 - cx, y + .5 - cy
            if 7.5 ** 2 <= dx * dx + dy * dy <= 10.5 ** 2:
                start = (width * y + x) * 3
                if min(rgb[start:start + 3]) >= 175:
                    hits[2 * (dy > 0) + (dx > 0)] += 1
    if (editing and min(hits) < 5) or (not editing and any(hits)):
        raise AssertionError(f"{name}: unexpected target coverage {hits} near {cx}, {cy}")
    print(f"PASS {name}: dancer centre {cx:.1f}, {cy:.1f}, ring pixels {hits}")


if __name__ == "__main__":
    for filename in ("stage.png", "compact.png", "view-1.png"):
        path = Path(sys.argv[1]) / filename
        size = subprocess.check_output(["identify", "-format", "%w %h", path])
        pixels = subprocess.check_output(["convert", path, "-depth", "8", "rgb:-"])
        verify(filename, *map(int, size.split()), pixels, filename != "view-1.png")
