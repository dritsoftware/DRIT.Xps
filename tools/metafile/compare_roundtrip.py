"""Metrics of the reverse direction (XPS back to EMF and WMF) over the metafile corpus (MetafileProbe roundtrip), and the ratchet against the committed baseline.

    python compare_roundtrip.py run --corpus test/corpus-metafile --render OUT --baseline baseline/roundtrip-baseline.tsv [--update | --check]

Per file: the metafile is converted to XPS and written back as an EMF and as a WMF; each is drawn by DRIT.Drawing (OUT/emf, OUT/wmf) and compared with the original drawn by the same
player (OUT/ours) with the metric of compare_render.py. The difference is what the two conversions add together. The ratchet fails when a file gets worse by more than 0.5 points,
when a round trip that worked fails, or when a picture that had ink turns blank."""
import argparse, csv, importlib.util, os, sys
import numpy as np

spec = importlib.util.spec_from_file_location('compare_render', os.path.join(os.path.dirname(os.path.abspath(__file__)), 'compare_render.py'))
CR = importlib.util.module_from_spec(spec)
spec.loader.exec_module(CR)

def judge(render, folder, f, ours):
    img = CR.load(os.path.join(render, folder, f + '.png'))
    if img is None or ours is None:
        return 'error', float('nan'), float('nan')
    d, mae, ink_ours, ink_x = CR.metrics(ours, img)
    return ('blank' if ink_ours > 0.05 and ink_x == 0 else 'ok'), d, ink_x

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
    rend = {r['file']: r for r in csv.DictReader(open(os.path.join(a.render, 'roundtrip.tsv'), encoding='utf-8'), delimiter='\t')}
    rows = []
    for f, r in sorted(rend.items()):
        m = manifest[f]
        row = dict(file=f, group=m['group'], kind=m['kind'], diagnostics=r['diagnostics'], error=r['error'], emf_bytes=r['emf_bytes'], wmf_bytes=r['wmf_bytes'])
        if r['error']:
            row.update(emf_status='error', emf_diff=float('nan'), wmf_status='error', wmf_diff=float('nan'))
        else:
            ours = CR.load(os.path.join(a.render, 'ours', f + '.png'))
            row['emf_status'], row['emf_diff'], _ = judge(a.render, 'emf', f, ours)
            row['wmf_status'], row['wmf_diff'], _ = judge(a.render, 'wmf', f, ours)
        rows.append(row)

    report = a.report or os.path.join(a.render, 'roundtrip-report.tsv')
    cols = ['file', 'group', 'kind', 'emf_status', 'emf_diff', 'wmf_status', 'wmf_diff', 'emf_bytes', 'wmf_bytes', 'diagnostics', 'error']
    with open(report, 'w', encoding='utf-8', newline='') as fh:
        w = csv.writer(fh, delimiter='\t'); w.writerow(cols)
        for r in rows: w.writerow([('%.3f' % r[c]) if isinstance(r[c], float) else r[c] for c in cols])

    print('files', len(rows), ' errors', sum(r['emf_status'] == 'error' for r in rows), ' emf blank', sum(r['emf_status'] == 'blank' for r in rows), ' wmf blank', sum(r['wmf_status'] == 'blank' for r in rows))
    for fmt in ('emf', 'wmf'):
        v = [r[fmt + '_diff'] for r in rows if r[fmt + '_status'] == 'ok']
        if v:
            print('%s: %d ok, median %.2f, 90th percentile %.2f' % (fmt, len(v), float(np.median(v)), float(np.percentile(v, 90))))
        for r in sorted([r for r in rows if r[fmt + '_status'] == 'ok'], key=lambda r: -r[fmt + '_diff'])[:6]:
            print('  worst %s: %s %s %.2f' % (fmt, r['file'], r['kind'], r[fmt + '_diff']))

    keys = ['file', 'group', 'kind', 'emf_status', 'emf_diff', 'wmf_status', 'wmf_diff']
    if a.update:
        with open(a.baseline, 'w', encoding='utf-8', newline='') as fh:
            w = csv.writer(fh, delimiter='\t'); w.writerow(keys)
            for r in rows: w.writerow([('%.2f' % r[c]) if isinstance(r[c], float) and r[c] == r[c] else ('' if isinstance(r[c], float) else r[c]) for c in keys])
        print('baseline written:', a.baseline)
        return 0
    if a.check:
        base = {r['file']: r for r in csv.DictReader(open(a.baseline, encoding='utf-8'), delimiter='\t')}
        bad = 0
        for r in rows:
            b = base.get(r['file'])
            if b is None: continue
            for fmt in ('emf', 'wmf'):
                if b[fmt + '_status'] == 'ok' and r[fmt + '_status'] != 'ok':
                    print('NEW FAILURE', fmt, r['file'], r[fmt + '_status'], r['error']); bad += 1
                elif b[fmt + '_status'] == 'ok' and b[fmt + '_diff'] and r[fmt + '_diff'] > float(b[fmt + '_diff']) + 0.5:
                    print('WORSE', fmt, r['file'], b[fmt + '_diff'], '->', '%.2f' % r[fmt + '_diff']); bad += 1
        print('ratchet:', 'FAILED (%d)' % bad if bad else 'ok')
        return 1 if bad else 0
    return 0

sys.exit(main())
