"""Generates the record ledger of the metafile conversion: one row for every record type of [MS-EMF], [MS-EMFPLUS] and [MS-WMF] that the reader of DRIT.Drawing
knows by name, with what the code does with it today and how often the corpus contains it.

    python ledger.py --repo "<folder that holds DRIT.Drawing, DRIT.Presentation, DRIT.Xps>" --ledger tools/metafile/metafile-record-ledger.tsv [--check]

Columns that are computed on every run: kind, code, name, reader (a record class exists), drawing_player (the player of DRIT.Drawing mentions the record),
corpus_files (distinct corpus files that contain it), corpus_group.
Columns that people fill and the generator keeps: status (`exact`, `approximated`, `ignored`, `unsupported`), xps_mapping (what the record becomes in XPS; section 5 of the plan),
diagnostic (the code reported when approximated or ignored), note. With --check the run fails when a record of the corpus has no status: that is the gate that
stops a record from being forgotten. A row for a record that is not in the specification enumerations is never deleted by the generator."""
import argparse, csv, os, re, sys, collections

def enum_entries(path):
    out = []
    for line in open(path, encoding='utf-8-sig'):
        m = re.match(r'\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(0x[0-9A-Fa-f]+|\d+)\s*,?', line)
        if m: out.append((m.group(1), int(m.group(2), 0)))
    return out

def text_of(paths):
    return '\n'.join(open(p, encoding='utf-8-sig', errors='replace').read() for p in paths if os.path.exists(p))

def case_codes(path):
    codes = set()
    for m in re.finditer(r'case\s+(0x[0-9A-Fa-f]+|\d+)\s*:', open(path, encoding='utf-8-sig', errors='replace').read()):
        codes.add(int(m.group(1), 0))
    return codes

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--repo', required=True)
    ap.add_argument('--ledger', required=True)
    ap.add_argument('--corpus', default=None)
    ap.add_argument('--check', action='store_true')
    a = ap.parse_args()
    d = os.path.join(a.repo, 'DRIT.Drawing', 'DRIT.Drawing')
    meta = os.path.join(d, 'Metafile')
    sets = {
        'emf': enum_entries(os.path.join(meta, 'Emf', 'Enumerations', 'RecordType.cs')),
        'emf+': enum_entries(os.path.join(meta, 'EmfPlus', 'Enumerations', 'RecordType.cs')),
        'wmf': enum_entries(os.path.join(meta, 'Wmf', 'Enumerations', 'RecordType.cs')),
    }
    player_text = {'emf': text_of([os.path.join(d, 'Rendering', 'EmfPlayer.cs')]), 'wmf': text_of([os.path.join(d, 'Rendering', 'WmfPlayer.cs')]), 'emf+': text_of([os.path.join(d, 'Rendering', 'EmfPlus', 'EmfPlusPlayer.cs')])}
    reader_files = {k: [os.path.join(dp, f) for dp, _, fs in os.walk(os.path.join(meta, sub)) for f in fs] for k, sub in (('emf', 'Emf'), ('emf+', 'EmfPlus'), ('wmf', 'Wmf'))}
    class_names = {k: {os.path.splitext(os.path.basename(p))[0] for p in v} for k, v in reader_files.items()}

    # the corpus: which files contain which record
    corpus = collections.defaultdict(set)
    if a.corpus and os.path.exists(os.path.join(a.corpus, 'manifest.tsv')):
        for r in csv.DictReader(open(os.path.join(a.corpus, 'manifest.tsv'), encoding='utf-8'), delimiter='\t'):
            kinds = [('wmf' if r['kind'] == 'wmf' else 'emf', r['record_types']), ('emf+', r['plus_types'])]
            for k, types in kinds:
                for t in types.split():
                    corpus[(k, int(t))].add(r['file'])

    old = {}
    if os.path.exists(a.ledger):
        for r in csv.DictReader(open(a.ledger, encoding='utf-8'), delimiter='\t'):
            old[(r['kind'], int(r['code']))] = r

    cols = ['kind', 'code', 'name', 'reader', 'drawing_player', 'corpus_files', 'status', 'xps_mapping', 'diagnostic', 'note']
    rows = []
    known = set()
    for kind, entries in sets.items():
        for name, code in sorted(entries, key=lambda e: e[1]):
            known.add((kind, code))
            if kind == 'emf+':
                short = name[len('EmfPlus'):] if name.startswith('EmfPlus') else name
                cls = {c for c in class_names['emf+'] if c.lower().startswith('emfplus' + short.lower()) and c.lower().endswith('record')}
                reader = 'yes' if cls else 'no'
                # played: the EMF+ player has a case for the record
                played = 'yes' if re.search(r'EmfPlusScript\.' + re.escape(short) + r'\b', player_text['emf+'], re.IGNORECASE) else 'no'
            else:
                reader = 'yes' if any(re.fullmatch(re.escape(name) + r'(_.*)?', c) or c == name for c in class_names[kind]) or re.search(r'\b' + re.escape(name) + r'\b', text_of(reader_files[kind])) else 'no'
                alias = {'META_CREATEBRUSHINDIRECT': 'MetaCreatebrushindirect', 'META_ESCAPE': 'MetaEscape'}.get(name, name)
                played = 'yes' if re.search(r'\b' + re.escape(alias) + r'\b', player_text[kind]) else 'no'
            o = old.get((kind, code), {})
            rows.append({'kind': kind, 'code': code, 'name': name, 'reader': reader, 'drawing_player': played,
                         'corpus_files': len(corpus.get((kind, code), ())),
                         'status': o.get('status', ''), 'xps_mapping': o.get('xps_mapping', ''), 'diagnostic': o.get('diagnostic', ''), 'note': o.get('note', '')})
    for (kind, code), o in old.items():
        if (kind, code) not in known:
            rows.append({c: o.get(c, '') for c in cols})
    rows.sort(key=lambda r: (r['kind'], int(r['code'])))
    os.makedirs(os.path.dirname(os.path.abspath(a.ledger)), exist_ok=True)
    with open(a.ledger, 'w', encoding='utf-8', newline='') as fh:
        w = csv.DictWriter(fh, fieldnames=cols, delimiter='\t', lineterminator='\n')
        w.writeheader(); w.writerows(rows)

    for kind in sets:
        rs = [r for r in rows if r['kind'] == kind]
        inc = [r for r in rs if int(r['corpus_files']) > 0]
        print('%-4s records %3d  reader %3d  drawing player %3d  in corpus %3d  with status %3d' % (kind, len(rs), sum(r['reader'] == 'yes' for r in rs),
              sum(r['drawing_player'] == 'yes' for r in rs), len(inc), sum(bool(r['status']) for r in rs)))
    missing = [r for r in rows if int(r['corpus_files']) > 0 and not r['status']]
    if a.check and missing:
        print('records of the corpus without a status:', ', '.join('%s:%s' % (r['kind'], r['name']) for r in missing)); return 1
    return 0

sys.exit(main())
