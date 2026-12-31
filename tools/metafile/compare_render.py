"""Metrics of the GDI+ (oracle) and DRIT.Drawing renderings written by MetafileProbe, and the ratchet against the committed baseline.

    python compare_render.py run --corpus test/corpus-metafile --render OUT --baseline baseline/render-baseline.tsv [--update | --check]

Per file: diff_pct (share of pixels that still differ by more than 48 levels after a 1-pixel tolerance, both directions, the larger kept; as in tools/rendering),
mae, the ink of both images, and the size each player reports (a different size means a different reading of the header). A file where our player threw, timed out
or drew nothing while GDI+ drew something is a failure of its own kind. The ratchet fails when a file gets worse by more than 0.5 points or a new failure appears;
--update rewrites the baseline. Python 3 with numpy and pillow."""
import argparse, csv, os, sys
import numpy as np
from PIL import Image

LEVEL = 48

def load(path):
    if not os.path.exists(path): return None
    im = Image.open(path).convert('RGBA')
    bg = Image.new('RGBA', im.size, (255, 255, 255, 255))
    bg.alpha_composite(im)
    return np.asarray(bg.convert('RGB'), dtype=np.int16)

def shifted_equal(a, b):
    """Per pixel of a: true when some pixel of the 3x3 neighbourhood in b is equal within LEVEL in every channel."""
    h, w, _ = a.shape
    pad = np.pad(b, ((1, 1), (1, 1), (0, 0)), mode='edge')
    ok = np.zeros((h, w), dtype=bool)
    for dy in range(3):
        for dx in range(3):
            n = pad[dy:dy + h, dx:dx + w]
            ok |= (np.abs(a - n).max(axis=2) <= LEVEL)
    return ok

def metrics(g, o):
    if g.shape != o.shape:
        o = np.asarray(Image.fromarray(o.astype(np.uint8)).resize((g.shape[1], g.shape[0])), dtype=np.int16)
    d1 = 1.0 - shifted_equal(g, o).mean()
    d2 = 1.0 - shifted_equal(o, g).mean()
    mae = float(np.abs(g - o).mean())
    ink_g = float((g.min(axis=2) < 250).mean())
    ink_o = float((o.min(axis=2) < 250).mean())
    return 100 * max(d1, d2), mae, 100 * ink_g, 100 * ink_o

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('cmd', choices=['run'])
    ap.add_argument('--corpus', required=True)
    ap.add_argument('--render', required=True)
    ap.add_argument('--baseline', required=True)
    ap.add_argument('--report')
    g = ap.add_mutually_exclusive_group()
    g.add_argument('--update', action='store_true')
    g.add_argument('--check', action='store_true')
    a = ap.parse_args()

    manifest = {r['file']: r for r in csv.DictReader(open(os.path.join(a.corpus, 'manifest.tsv'), encoding='utf-8'), delimiter='\t')}
    rend = {r['file']: r for r in csv.DictReader(open(os.path.join(a.render, 'render.tsv'), encoding='utf-8'), delimiter='\t')}
    rows = []
    for f, r in sorted(rend.items()):
        m = manifest[f]
        status = 'ok'
        d = mae = ig = io = float('nan')
        if r['gdi_error']: status = 'gdi-error'
        elif r['ours_error']: status = 'ours-error'
        else:
            gi = load(os.path.join(a.render, 'gdi', f + '.png'))
            oi = load(os.path.join(a.render, 'ours', f + '.png'))
            if gi is None: status = 'gdi-error'
            elif oi is None: status = 'ours-error'
            else:
                d, mae, ig, io = metrics(gi, oi)
                if ig > 0.05 and io == 0: status = 'ours-blank'
        same = (r['gdi_w'], r['gdi_h']) == (r['ours_w'], r['ours_h'])
        rows.append(dict(file=f, group=m['group'], kind=m['kind'], status=status, diff_pct=d, mae=mae, ink_gdi=ig, ink_ours=io,
                         size_gdi=r['gdi_w'] + 'x' + r['gdi_h'], size_ours=r['ours_w'] + 'x' + r['ours_h'], same_size=same, ours_ms=r['ours_ms'],
                         ours_error=r['ours_error']))

    report = a.report or os.path.join(a.render, 'report.tsv')
    cols = ['file', 'group', 'kind', 'status', 'diff_pct', 'mae', 'ink_gdi', 'ink_ours', 'size_gdi', 'size_ours', 'same_size', 'ours_ms', 'ours_error']
    with open(report, 'w', encoding='utf-8', newline='') as fh:
        w = csv.writer(fh, delimiter='\t'); w.writerow(cols)
        for r in rows: w.writerow([('%.3f' % r[c]) if isinstance(r[c], float) else r[c] for c in cols])

    # summary by group and kind
    print('files', len(rows))
    by = {}
    for r in rows: by.setdefault((r['group'], r['kind']), []).append(r)
    print('%-18s %-5s %5s %6s %6s %6s %6s %s' % ('group', 'kind', 'n', 'ok', 'blank', 'error', 'size=', 'median diff%'))
    for (gname, k), rs in sorted(by.items()):
        ok = [r for r in rs if r['status'] == 'ok']
        med = float(np.median([r['diff_pct'] for r in ok])) if ok else float('nan')
        print('%-18s %-5s %5d %6d %6d %6d %6d %.2f' % (gname, k, len(rs), len(ok), sum(r['status'] == 'ours-blank' for r in rs),
              sum(r['status'].endswith('error') for r in rs), sum(r['same_size'] for r in rs), med))

    if a.update:
        with open(a.baseline, 'w', encoding='utf-8', newline='') as fh:
            w = csv.writer(fh, delimiter='\t'); w.writerow(['file', 'group', 'kind', 'status', 'diff_pct', 'same_size'])
            for r in rows: w.writerow([r['file'], r['group'], r['kind'], r['status'], '%.2f' % r['diff_pct'] if r['diff_pct'] == r['diff_pct'] else '', r['same_size']])
        print('baseline written:', a.baseline)
        return 0
    if a.check:
        base = {r['file']: r for r in csv.DictReader(open(a.baseline, encoding='utf-8'), delimiter='\t')}
        bad = 0
        for r in rows:
            b = base.get(r['file'])
            if b is None: continue
            if b['status'] == 'ok' and r['status'] != 'ok':
                print('NEW FAILURE', r['file'], r['status'], r['ours_error']); bad += 1
            elif b['status'] == 'ok' and r['status'] == 'ok' and b['diff_pct'] and r['diff_pct'] > float(b['diff_pct']) + 0.5:
                print('WORSE', r['file'], b['diff_pct'], '->', '%.2f' % r['diff_pct']); bad += 1
        print('ratchet:', 'FAILED (%d)' % bad if bad else 'ok')
        return 1 if bad else 0
    return 0

if __name__ == '__main__':
    sys.exit(main())
