#!/usr/bin/env python3
"""Compares our XPS renderings with MuPDF's and keeps a ratchet baseline.

Usage
-----
    python compare.py run --manifest <dir>/manifest.tsv --width 800 [--baseline FILE] [--report FILE] [--check | --update]
    python compare.py selftest

`run` reads the manifest that `Probe scn render <dir> <width> <corpus>...` wrote (one PNG per page, made by our renderer), renders the same pages with MuPDF
(PyMuPDF opens XPS and OpenXPS) at the same pixel size, and writes one row of metrics per page.

Metrics (plan section 7, level B)
---------------------------------
    mae        mean absolute difference over the RGB channels, 0..255 (white page = 0 only against a white page)
    diff_pct   share of pixels (percent) that still differ by more than THRESHOLD in some channel after a 1-pixel tolerance: a pixel counts as equal when
               one of the pixels in its 3 x 3 neighbourhood in the other image is equal within THRESHOLD. It is measured in both directions and the
               larger share is kept, so a missing glyph and an extra glyph both count.
    ink_ref    share of non-white pixels in MuPDF's image (a blank page is "close" to anything sparse: read diff_pct together with it)
    ink_ours   the same for our image

Ratchet
-------
`--check` compares with the baseline file (tab separated, key = id and page): a page whose diff_pct is worse than its baseline by more than
RATCHET_POINTS percentage points fails, and so does a page that has a baseline and now has an error (no image, wrong size). `--update` writes the numbers
of this run into the baseline (rows of pages that were not part of this run are kept). The default baseline is baseline/rendering-baseline.tsv.
"""

import argparse
import csv
import io
import os
import sys
import zipfile

THRESHOLD = 48          # a channel difference above this counts as different
RATCHET_POINTS = 0.5    # a page may get this much worse (percentage points) before the check fails
OPENXPS = "http://schemas.openxps.org/oxps/v1.0"
XPS2005 = "http://schemas.microsoft.com/xps/2005/06"
FIELDS = ["id", "page", "width", "height", "mae", "diff_pct", "ink_ref", "ink_ours", "error", "notes"]


def load_modules():
    import numpy as np
    from PIL import Image
    import fitz
    return np, Image, fitz


def tolerant_diff_share(np, a, b, threshold=THRESHOLD, radius=1):
    """Percent of pixels of `a` that have no pixel within `radius` in `b` that is equal within `threshold` (max over channels)."""
    h, w, _ = a.shape
    padded = np.pad(b, ((radius, radius), (radius, radius), (0, 0)), mode="edge")
    best = np.full((h, w), 255, dtype=np.int16)
    for dy in range(-radius, radius + 1):
        for dx in range(-radius, radius + 1):
            shifted = padded[radius + dy:radius + dy + h, radius + dx:radius + dx + w]
            best = np.minimum(best, np.abs(a - shifted).max(axis=2))
    return float((best > threshold).mean() * 100.0)


def metrics(np, ours, ref):
    """ours, ref: int16 arrays of the same shape (H, W, 3)."""
    mae = float(np.abs(ours - ref).mean())
    diff = max(tolerant_diff_share(np, ours, ref), tolerant_diff_share(np, ref, ours))
    ink_ref = float((ref.min(axis=2) < 255 - THRESHOLD).mean() * 100.0)
    ink_ours = float((ours.min(axis=2) < 255 - THRESHOLD).mean() * 100.0)
    return mae, diff, ink_ref, ink_ours


def decode_part(data):
    """(text, encoding) of an XML part: UTF-16 with a byte order mark, UTF-8 otherwise."""
    if data[:2] == b"\xff\xfe":
        return data[2:].decode("utf-16-le"), "utf-16-le"
    if data[:2] == b"\xfe\xff":
        return data[2:].decode("utf-16-be"), "utf-16-be"
    return data.decode("utf-8-sig"), "utf-8"


def encode_part(text, encoding):
    if encoding == "utf-16-le":
        return b"\xff\xfe" + text.encode("utf-16-le")
    if encoding == "utf-16-be":
        return b"\xfe\xff" + text.encode("utf-16-be")
    return text.encode("utf-8")


def openxps_to_xps2005(path):
    """The bytes of the package at `path` with the OpenXPS namespaces and relationship types renamed to XPS 1.0, or None when it is not OpenXPS.

    MuPDF reads XPS 1.0 only: given an OpenXPS package it opens the zip as a comic-book archive of its images. OpenXPS is the same markup in
    other namespaces (the x:Key namespace is the OpenXPS namespace plus '/resourcedictionary-key', so one prefix rename covers it), so the
    reference renders the same content after a rename. Nothing else is changed, and no DRIT code is involved.
    """
    with zipfile.ZipFile(path) as source:
        try:
            rels = source.read("_rels/.rels")
        except KeyError:
            return None
        if OPENXPS.encode("ascii") not in rels and OPENXPS.encode("utf-16-le") not in rels:
            return None
        out = io.BytesIO()
        with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as target:
            for info in source.infolist():
                data = source.read(info.filename)
                name = info.filename.lower()
                if name.endswith((".fpage", ".fdoc", ".fdseq", ".rels", ".dict", ".xml")) or name == "[content_types].xml":
                    try:
                        text, encoding = decode_part(data)
                        data = encode_part(text.replace(OPENXPS, XPS2005), encoding)
                    except UnicodeError:
                        pass  # not text: carry it over
                target.writestr(info.filename, data)
        return out.getvalue()


def open_reference(fitz, path):
    """Opens `path` with MuPDF as XPS (an OpenXPS package is renamed to XPS 1.0 first); refuses a file that MuPDF took for something else."""
    converted = openxps_to_xps2005(path)
    document = fitz.open(stream=converted, filetype="xps") if converted is not None else fitz.open(path)
    kind = (document.metadata or {}).get("format", "")
    if "XPS" not in kind.upper():
        raise RuntimeError("MuPDF did not open the file as XPS (it says: %s)" % (kind or "unknown"))
    return document


def read_manifest(path):
    with io.open(path, encoding="utf-8", newline="") as f:
        rows = list(csv.DictReader(f, delimiter="\t"))
    return rows


def read_png(np, Image, path):
    image = Image.open(path)
    if image.mode in ("RGBA", "LA", "P"):
        image = image.convert("RGBA")
        background = Image.new("RGBA", image.size, (255, 255, 255, 255))
        background.alpha_composite(image)
        image = background
    return np.asarray(image.convert("RGB"), dtype=np.int16)


def render_reference(np, fitz, document, page_index, width, height):
    """MuPDF's rendering of one page at width x height pixels (cropped or padded with white if MuPDF's rounding differs by a pixel)."""
    page = document[page_index]
    rect = page.rect
    matrix = fitz.Matrix(width / rect.width, height / rect.height)
    pix = page.get_pixmap(matrix=matrix, alpha=False, colorspace=fitz.csRGB)
    array = np.frombuffer(pix.samples, dtype=np.uint8).reshape(pix.height, pix.width, pix.n)[:, :, :3].astype(np.int16)
    out = np.full((height, width, 3), 255, dtype=np.int16)
    h = min(height, array.shape[0])
    w = min(width, array.shape[1])
    out[:h, :w] = array[:h, :w]
    return out, (rect.width, rect.height)


def run(args):
    np, Image, fitz = load_modules()
    manifest_path = os.path.abspath(args.manifest)
    folder = os.path.dirname(manifest_path)
    rows = read_manifest(manifest_path)

    results = []
    documents = {}
    for row in rows:
        key = (row["id"], row["page"])
        record = {"id": row["id"], "page": row["page"], "width": "", "height": "", "mae": "", "diff_pct": "", "ink_ref": "", "ink_ours": "", "error": "", "notes": row.get("notes", "")}
        results.append(record)
        if row.get("error"):
            record["error"] = "ours: " + row["error"]
            continue

        source = row["source"]
        try:
            if source not in documents:
                documents[source] = open_reference(fitz, source)
            document = documents[source]
            page_index = int(row["page"]) - 1
            if page_index >= document.page_count:
                record["error"] = "mupdf: has only %d pages" % document.page_count
                continue

            ours = read_png(np, Image, os.path.join(folder, row["png"]))
            height, width = ours.shape[0], ours.shape[1]
            record["width"], record["height"] = str(width), str(height)

            reference, (rw, rh) = render_reference(np, fitz, document, page_index, width, height)
            expected_height = max(1, int(round(width * rh / rw)))
            if abs(expected_height - height) > 1:
                record["error"] = "size: ours is %dx%d, the page aspect gives %dx%d" % (width, height, width, expected_height)
                continue

            mae, diff, ink_ref, ink_ours = metrics(np, ours, reference)
            record["mae"] = "%.3f" % mae
            record["diff_pct"] = "%.3f" % diff
            record["ink_ref"] = "%.3f" % ink_ref
            record["ink_ours"] = "%.3f" % ink_ours
        except Exception as ex:  # one broken file must not stop the run
            record["error"] = "mupdf: %s: %s" % (type(ex).__name__, str(ex).replace("\t", " ").replace("\n", " ")[:160])

    write_table(args.report, results)
    summarize(results)

    status = 0
    if args.baseline:
        baseline = read_table(args.baseline) if os.path.exists(args.baseline) else {}
        if args.update:
            merged = dict(baseline)
            for record in results:
                if not record["error"]:
                    merged[(record["id"], record["page"])] = record
            write_table(args.baseline, [merged[k] for k in sorted(merged, key=lambda k: (k[0], int(k[1])))])
            print("baseline updated: %s (%d pages)" % (args.baseline, len(merged)))
        elif args.check:
            status = check(results, baseline)
    return status


def check(results, baseline):
    failures = []
    new = 0
    for record in results:
        key = (record["id"], record["page"])
        old = baseline.get(key)
        if old is None:
            new += 1
            continue
        if record["error"]:
            failures.append("%s p%s: was measurable, now: %s" % (key[0], key[1], record["error"]))
            continue
        now = float(record["diff_pct"])
        before = float(old["diff_pct"])
        if now > before + RATCHET_POINTS:
            failures.append("%s p%s: diff_pct %.3f is worse than the baseline %.3f by more than %.1f points" % (key[0], key[1], now, before, RATCHET_POINTS))
    seen = {(r["id"], r["page"]) for r in results}
    missing = [k for k in baseline if k not in seen]
    print("check: %d pages, %d new (not in the baseline), %d baseline pages not in this run, %d failures" % (len(results), new, len(missing), len(failures)))
    for failure in failures:
        print("  FAIL " + failure)
    return 1 if failures else 0


def summarize(results):
    measured = [r for r in results if not r["error"]]
    errors = [r for r in results if r["error"]]
    print("pages: %d measured, %d with an error" % (len(measured), len(errors)))
    for record in errors:
        print("  ERROR %s p%s: %s" % (record["id"], record["page"], record["error"]))
    if measured:
        diffs = sorted(float(r["diff_pct"]) for r in measured)
        mean = sum(diffs) / len(diffs)
        print("diff_pct: mean %.3f, median %.3f, max %.3f" % (mean, diffs[len(diffs) // 2], diffs[-1]))
        for limit in (1, 3, 5, 10, 25):
            print("  pages within %2d%%: %d of %d" % (limit, sum(1 for d in diffs if d <= limit), len(diffs)))


def write_table(path, rows):
    if not path:
        return
    folder = os.path.dirname(os.path.abspath(path))
    os.makedirs(folder, exist_ok=True)
    with io.open(path, "w", encoding="utf-8", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=FIELDS, delimiter="\t", lineterminator="\n", extrasaction="ignore")
        writer.writeheader()
        for row in rows:
            writer.writerow({k: row.get(k, "") for k in FIELDS})


def read_table(path):
    with io.open(path, encoding="utf-8", newline="") as f:
        return {(r["id"], r["page"]): r for r in csv.DictReader(f, delimiter="\t")}


def selftest():
    np, Image, fitz = load_modules()
    rng = np.random.RandomState(1)
    base = (rng.rand(40, 60, 3) * 255).astype(np.int16)

    assert metrics(np, base, base) == (0.0, 0.0, metrics(np, base, base)[2], metrics(np, base, base)[3])
    shifted = np.roll(base, 1, axis=1)
    assert tolerant_diff_share(np, base, shifted) == 0.0 or tolerant_diff_share(np, base, shifted) < 3, "a one pixel shift is within the tolerance (edges aside)"
    assert tolerant_diff_share(np, base, np.roll(base, 5, axis=1)) > 50, "a five pixel shift of noise is a difference"
    inverted = 255 - base
    assert metrics(np, base, inverted)[0] > 50
    white = np.full((40, 60, 3), 255, dtype=np.int16)
    black = np.zeros((40, 60, 3), dtype=np.int16)
    assert metrics(np, white, white)[1] == 0.0
    assert metrics(np, white, black)[1] == 100.0
    mae, diff, ink_ref, ink_ours = metrics(np, white, black)
    assert (ink_ref, ink_ours) == (100.0, 0.0)

    # a line of ink that our image lacks is found in the reverse direction, though every pixel of `white` has a white neighbour
    line = white.copy()
    line[:, 30] = 0
    assert metrics(np, white, line)[1] > 0, "an element that is missing in ours is counted"
    assert metrics(np, line, white)[1] > 0, "an element that is extra in ours is counted"

    # ratchet
    old = {("a", "1"): {"diff_pct": "10.0"}, ("b", "1"): {"diff_pct": "5.0"}}
    good = [dict(id="a", page="1", diff_pct="10.4", error=""), dict(id="b", page="1", diff_pct="2.0", error=""), dict(id="c", page="1", diff_pct="99", error="")]
    bad = [dict(id="a", page="1", diff_pct="10.6", error=""), dict(id="b", page="1", diff_pct="5.0", error="")]
    broken = [dict(id="a", page="1", diff_pct="", error="mupdf: x"), dict(id="b", page="1", diff_pct="5", error="")]
    assert check(good, old) == 0
    assert check(bad, old) == 1
    assert check(broken, old) == 1

    # OpenXPS to XPS 1.0 renaming
    import tempfile
    folder = tempfile.mkdtemp()
    sample = os.path.join(folder, "s.oxps")
    page16 = ('<FixedPage xmlns="%s" xmlns:x="%s/resourcedictionary-key"/>' % (OPENXPS, OPENXPS)).encode("utf-16-le")
    with zipfile.ZipFile(sample, "w") as z:
        z.writestr("_rels/.rels", '<Relationships><Relationship Type="%s/fixedrepresentation" Target="/a.fdseq"/></Relationships>' % OPENXPS)
        z.writestr("Documents/1/Pages/1.fpage", b"\xff\xfe" + page16)
        z.writestr("Resources/Fonts/x.odttf", b"\x00\x01" + OPENXPS.encode())
    converted = openxps_to_xps2005(sample)
    with zipfile.ZipFile(io.BytesIO(converted)) as z:
        assert XPS2005 in z.read("_rels/.rels").decode() and OPENXPS not in z.read("_rels/.rels").decode()
        page, encoding = decode_part(z.read("Documents/1/Pages/1.fpage"))
        assert encoding == "utf-16-le" and OPENXPS not in page and (XPS2005 + "/resourcedictionary-key") in page
        assert OPENXPS.encode() in z.read("Resources/Fonts/x.odttf"), "binary parts are untouched"
    plain = os.path.join(folder, "p.xps")
    with zipfile.ZipFile(plain, "w") as z:
        z.writestr("_rels/.rels", '<Relationships><Relationship Type="%s/fixedrepresentation" Target="/a.fdseq"/></Relationships>' % XPS2005)
    assert openxps_to_xps2005(plain) is None
    print("selftest ok")
    return 0


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)
    run_parser = sub.add_parser("run")
    run_parser.add_argument("--manifest", required=True)
    run_parser.add_argument("--width", type=int, default=0, help="informational; the size is taken from our images")
    run_parser.add_argument("--baseline")
    run_parser.add_argument("--report")
    group = run_parser.add_mutually_exclusive_group()
    group.add_argument("--check", action="store_true")
    group.add_argument("--update", action="store_true")
    sub.add_parser("selftest")
    args = parser.parse_args(argv)
    return selftest() if args.command == "selftest" else run(args)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
