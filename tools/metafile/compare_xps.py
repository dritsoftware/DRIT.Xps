"""Metrics of the XPS conversion of the metafile corpus (MetafileProbe xps) against what DRIT.Drawing draws of the same metafile, and the ratchet against the committed baseline.

    python compare_xps.py run --corpus test/corpus-metafile --render OUT --baseline baseline/xps-baseline.tsv [--update | --check]

Per file: the converted package is rendered by XpsRenderer (OUT/xps/<file>.png) and compared with the picture that the metafile player draws (OUT/ours/<file>.png) with the
metric of compare_render.py. A file that is converted completely (the diagnostics do not name text, images or brushes that were left out or approximated) is
`complete`: its difference is what the XPS writer and the XPS renderer add by themselves, and it is the number to keep small. The others are `partial` until the phases for
images, text and gradients are done. The ratchet fails when a file gets worse by more than 0.5 points, when a conversion that worked fails, or when a complete file turns partial."""
import argparse, csv, importlib.util, os, sys
import numpy as np

spec = importlib.util.spec_from_file_location('compare_render', os.path.join(os.path.dirname(os.path.abspath(__file__)), 'compare_render.py'))
CR = importlib.util.module_from_spec(spec)
spec.loader.exec_module(CR)

PARTIAL = ('TextNotWritten', 'ImageNotWritten', 'BrushApproximated', 'ClipApproximated', 'LineCapApproximated', 'PenAlignmentIgnored', 'PenTransformIgnored', 'LayerMaskNotWritten', 'InvalidGeometrySkipped')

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
    rend = {r['file']: r for r in csv.DictReader(open(os.path.join(a.render, 'xps.tsv'), encoding='utf-8'), delimiter='\t')}
    rows = []
    for f, r in sorted(rend.items()):
        m = manifest[f]
        d = mae = ink_ours = ink_xps = float('nan')
        status = 'ok'
        codes = [c.split(':')[0] for c in r['diagnostics'].split(',') if c]
        coverage = 'partial' if any(c in PARTIAL for c in codes) else 'complete'
        if r['error']:
            status = 'xps-error'
        else:
            oi = CR.load(os.path.join(a.render, 'ours', f + '.png'))
            xi = CR.load(os.path.join(a.render, 'xps', f + '.png'))
            if oi is None or xi is None:
                status = 'xps-error'
            else:
                d, mae, ink_ours, ink_xps = CR.metrics(oi, xi)
                if ink_ours > 0.05 and ink_xps == 0:
                    status = 'xps-blank'
        rows.append(dict(file=f, group=m['group'], kind=m['kind'], status=status, coverage=coverage, diff_pct=d, mae=mae, ink_ours=ink_ours, ink_xps=ink_xps,
                         xps_bytes=r['xps_bytes'], import_ms=r['import_ms'], render_ms=r['render_ms'], diagnostics=r['diagnostics'], error=r['error']))

    report = a.report or os.path.join(a.render, 'xps-report.tsv')
    cols = ['file', 'group', 'kind', 'status', 'coverage', 'diff_pct', 'mae', 'ink_ours', 'ink_xps', 'xps_bytes', 'import_ms', 'render_ms', 'diagnostics', 'error']
    with open(report, 'w', encoding='utf-8', newline='') as fh:
        w = csv.writer(fh, delimiter='\t'); w.writerow(cols)
        for r in rows: w.writerow([('%.3f' % r[c]) if isinstance(r[c], float) else r[c] for c in cols])

    print('files', len(rows), ' errors', sum(r['status'] == 'xps-error' for r in rows), ' blank', sum(r['status'] == 'xps-blank' for r in rows))
    print('%-18s %-5s %5s %9s %9s %12s %12s' % ('group', 'kind', 'n', 'complete', 'partial', 'median(compl)', 'median(part)'))
    by = {}
    for r in rows: by.setdefault((r['group'], r['kind']), []).append(r)
    def med(rs):
        v = [r['diff_pct'] for r in rs if r['status'] == 'ok']
        return float(np.median(v)) if v else float('nan')
    for (gname, k), rs in sorted(by.items()):
        c = [r for r in rs if r['coverage'] == 'complete']; p = [r for r in rs if r['coverage'] == 'partial']
        print('%-18s %-5s %5d %9d %9d %12.2f %12.2f' % (gname, k, len(rs), len(c), len(p), med(c), med(p)))
    complete = [r for r in rows if r['coverage'] == 'complete' and r['status'] == 'ok']
    print('complete files: %d, median %.2f, 90th percentile %.2f' % (len(complete), med(complete), float(np.percentile([r['diff_pct'] for r in complete], 90)) if complete else float('nan')))
    for r in sorted(complete, key=lambda r: -r['diff_pct'])[:8]:
        print('  worst complete: %s %s %.2f' % (r['file'], r['kind'], r['diff_pct']))

    if a.update:
        with open(a.baseline, 'w', encoding='utf-8', newline='') as fh:
            w = csv.writer(fh, delimiter='\t'); w.writerow(['file', 'group', 'kind', 'status', 'coverage', 'diff_pct'])
            for r in rows: w.writerow([r['file'], r['group'], r['kind'], r['status'], r['coverage'], '%.2f' % r['diff_pct'] if r['diff_pct'] == r['diff_pct'] else ''])
        print('baseline written:', a.baseline)
        return 0
    if a.check:
        base = {r['file']: r for r in csv.DictReader(open(a.baseline, encoding='utf-8'), delimiter='\t')}
        bad = 0
        for r in rows:
            b = base.get(r['file'])
            if b is None: continue
            if b['status'] == 'ok' and r['status'] != 'ok':
                print('NEW FAILURE', r['file'], r['status'], r['error']); bad += 1
            elif b['coverage'] == 'complete' and r['coverage'] == 'partial':
                print('NO LONGER COMPLETE', r['file'], r['diagnostics']); bad += 1
            elif b['status'] == 'ok' and r['status'] == 'ok' and b['diff_pct'] and r['diff_pct'] > float(b['diff_pct']) + 0.5:
                print('WORSE', r['file'], b['diff_pct'], '->', '%.2f' % r['diff_pct']); bad += 1
        print('ratchet:', 'FAILED (%d)' % bad if bad else 'ok')
        return 1 if bad else 0
    return 0

sys.exit(main())
