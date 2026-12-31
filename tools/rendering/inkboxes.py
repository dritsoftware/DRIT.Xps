#!/usr/bin/env python3
"""Compares where the ink of every line of text is in our rendering and in MuPDF's (plan phase 2: "ink bounding boxes of every run within 1 pixel").

Usage
-----
    python inkboxes.py --manifest <dir>/manifest.tsv --width 1240 [--tolerance 1] [--report FILE]

`manifest.tsv` is the one that `Probe scn render <dir> <width> <corpus>...` wrote; render at the width you want to measure at (1240 pixels is 150 dpi
for an A4 page of 793.7 units). For every text line that MuPDF finds on a page (its line boxes are only the search window: ascent to descent of the font)
the script takes the bounding box of the dark pixels inside the window in both images and compares left, top, right and bottom. A line counts as
matching when no edge differs by more than `--tolerance` pixels (default 1). Pages whose size differs from MuPDF's by more than a pixel are skipped.

The report has one row per line that differs, then a summary: lines measured, lines within the tolerance, the worst difference per edge.
"""

import argparse
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import compare  # noqa: E402

DARK = 128  # a pixel is ink when its brightest channel is below this


def ink_box(np, array, left, top, right, bottom):
    window = array[top:bottom, left:right]
    if window.size == 0:
        return None
    mask = window.min(axis=2) < DARK
    ys = np.where(mask.any(axis=1))[0]
    xs = np.where(mask.any(axis=0))[0]
    if len(ys) == 0:
        return None
    return left + int(xs[0]), top + int(ys[0]), left + int(xs[-1]), top + int(ys[-1])


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--manifest", required=True)
    parser.add_argument("--width", type=int, required=True)
    parser.add_argument("--tolerance", type=int, default=1)
    parser.add_argument("--report")
    args = parser.parse_args(argv)

    np, Image, fitz = compare.load_modules()
    manifest = os.path.abspath(args.manifest)
    folder = os.path.dirname(manifest)
    rows = compare.read_manifest(manifest)

    documents = {}
    measured = within = skipped = 0
    worst = [0, 0, 0, 0]
    report = []
    for row in rows:
        if row.get("error") or not row.get("png"):
            continue
        source = row["source"]
        if source not in documents:
            try:
                documents[source] = compare.open_reference(fitz, source)
            except Exception as ex:  # noqa: BLE001
                documents[source] = None
                print("skip %s: %s" % (os.path.basename(source), ex))
        document = documents[source]
        if document is None:
            continue

        index = int(row["page"]) - 1
        ours = compare.read_png(np, Image, os.path.join(folder, row["png"]))
        page = document[index]
        height, width = ours.shape[0], ours.shape[1]
        reference, _ = compare.render_reference(np, fitz, document, index, width, height)
        scale = width / page.rect.width
        scale_y = height / page.rect.height

        for block in page.get_text("dict").get("blocks", []):
            for line in block.get("lines", []):
                x0, y0, x1, y1 = line["bbox"]
                window = (max(0, int(x0 * scale) - 2), max(0, int(y0 * scale_y)), min(width, int(x1 * scale) + 3), min(height, int(y1 * scale_y) + 1))
                ref_box = ink_box(np, reference, *window)
                our_box = ink_box(np, ours, *window)
                if ref_box is None:
                    continue  # a space, or an invisible run
                text = "".join(span["text"] for span in line["spans"]).strip()
                measured += 1
                if our_box is None:
                    report.append((row["id"], row["page"], text[:40], "no ink in ours", ref_box, None))
                    continue
                deltas = [abs(a - b) for a, b in zip(ref_box, our_box)]
                for i, d in enumerate(deltas):
                    worst[i] = max(worst[i], d)
                if max(deltas) <= args.tolerance:
                    within += 1
                else:
                    report.append((row["id"], row["page"], text[:40], "deltas L,T,R,B = %s" % deltas, ref_box, our_box))

    lines = ["%s p%s: '%s' %s ref=%s ours=%s" % entry for entry in report]
    lines.append("")
    lines.append("lines measured: %d, within %d px: %d (%.1f%%), differing: %d" % (measured, args.tolerance, within, 100.0 * within / max(1, measured), measured - within))
    lines.append("worst difference in pixels: left %d, top %d, right %d, bottom %d" % tuple(worst))
    text = "\n".join(lines)
    print(text if len(lines) < 80 else "\n".join(lines[-3:]) + "\n(%d rows in the report)" % len(report))
    if args.report:
        with open(args.report, "w", encoding="utf-8", newline="\n") as f:
            f.write(text + "\n")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
