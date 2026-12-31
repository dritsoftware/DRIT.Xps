"""Builds the metafile corpus: every distinct EMF, EMF+ and WMF found in the given folders (standalone files, media of OOXML/ODF packages, blips of the
PowerPoint 97-2003 'Pictures' stream, nested zip archives), de-duplicated by SHA-256, written to <out>/files/<sha8>.<ext> with a manifest.tsv.

The corpus is generated, never committed (no images in Git): test/corpus-metafile/ is ignored. Usage:
    python collect.py --out test/corpus-metafile --max-per-signature 3 SOURCE [SOURCE ...]
Sources are folders or archives. A file's *signature* is its kind and the set of record types it contains; at most --max-per-signature files per signature
and per source group are kept, so that thousands of near-identical Excel charts do not drown the rare records."""
import argparse, hashlib, io, os, struct, sys, zipfile, zlib, collections
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import metafile_records as m

EXT = {'wmf': 'wmf', 'emf': 'emf', 'emf+': 'emf'}

def placeable(raw, bounds, ptsize):
    """A WMF blip has no placeable header; PowerPoint takes the size from the blip header: units per inch = bounds width / (size in EMU / 914400)."""
    if raw[:4] == b'\xd7\xcd\xc6\x9a' or ptsize[0] <= 0: return raw
    width = abs(bounds[2] - bounds[0])
    inch = round(width * 914400 / ptsize[0]) if width > 0 else 0
    if not 1 <= inch <= 65535: inch = 1440
    box = [max(-32768, min(32767, v)) for v in bounds]
    words = [0xCDD7, 0x9AC6, 0] + [v & 0xFFFF for v in box] + [inch, 0, 0]
    checksum = 0
    for w in words: checksum ^= w
    return struct.pack('<IHhhhhHIH', 0x9AC6CDD7, 0, *box, inch, 0, checksum) + raw

def ppt_blips(data):
    """Metafile blips (EMF 0xF01A, WMF 0xF01B) of the Pictures stream of a .ppt, or of any OfficeArt blob store."""
    pos = 0
    while pos + 8 <= len(data):
        ver_inst, rtype, length = struct.unpack_from('<HHI', data, pos)
        if rtype in (0xF01A, 0xF01B) and pos + 8 + length <= len(data):
            inst = ver_inst >> 4
            body = data[pos + 8:pos + 8 + length]
            off = 16 + (16 if inst in (0x3D5, 0x217, 0x543) else 0)
            if len(body) > off + 34:
                size, = struct.unpack_from('<I', body, off)
                compression = body[off + 32]
                payload = body[off + 34:]
                try:
                    raw = zlib.decompress(payload) if compression == 0 else payload
                except Exception:
                    raw = None
                if raw:
                    if rtype == 0xF01B:
                        bounds = struct.unpack_from('<4i', body, off + 4)
                        ptsize = struct.unpack_from('<2i', body, off + 20)
                        yield placeable(raw, bounds, ptsize), {}
                    else:
                        yield raw, {}
            pos += 8 + length
        elif ver_inst & 0xF == 0xF:  # container: descend
            pos += 8
        else:
            pos += 8 + length

def from_ole(path):
    try:
        import olefile
        if not olefile.isOleFile(path): return
        ole = olefile.OleFileIO(path)
    except Exception:
        return
    for name in ole.listdir():
        if name[-1] in ('Pictures', 'Data', 'WordDocument', 'PowerPoint Document') or 'Pict' in name[-1]:
            try:
                for raw, info in ppt_blips(ole.openstream(name).read()):
                    yield raw, info
            except Exception:
                pass
    ole.close()

def walk(src, depth=0):
    """Yields (origin, bytes, info) for every metafile under src."""
    if os.path.isdir(src):
        for d, _, fs in os.walk(src):
            for f in sorted(fs):
                yield from walk_file(os.path.join(d, f), depth)
    else:
        yield from walk_file(src, depth)

def walk_file(path, depth):
    low = path.lower()
    try:
        if low.endswith(('.emf', '.wmf')):
            yield path, open(path, 'rb').read(), {}
        elif low.endswith(('.zip', '.docx', '.xlsx', '.pptx', '.vsdx', '.odt', '.ods', '.odp', '.odg', '.xlsm', '.docm', '.pptm', '.potx', '.dotx', '.xltx')) and depth < 3:
            with zipfile.ZipFile(path) as z:
                yield from zip_members(z, path, depth)
        elif low.endswith(('.ppt', '.doc', '.xls', '.pot', '.vsd', '.pub', '.ppt.bak')):
            for raw, info in from_ole(path):
                yield path + '#blip', raw, info
    except Exception as e:
        print('skip', path, e, file=sys.stderr)

def zip_members(z, origin, depth):
    for n in z.namelist():
        ln = n.lower()
        if ln.endswith(('.emf', '.wmf')):
            yield origin + '!' + n, z.read(n), {}
        elif ln.endswith(('.zip', '.docx', '.xlsx', '.pptx', '.odt', '.ods', '.odp')) and depth < 2:
            try:
                with zipfile.ZipFile(io.BytesIO(z.read(n))) as inner:
                    yield from zip_members(inner, origin + '!' + n, depth + 1)
            except Exception:
                pass
        elif ln.endswith(('.ppt', '.doc', '.xls')) and depth < 2:
            tmp = io.BytesIO(z.read(n))
            try:
                import olefile
                if olefile.isOleFile(tmp):
                    ole = olefile.OleFileIO(tmp)
                    for name in ole.listdir():
                        if name[-1] in ('Pictures', 'Data', 'WordDocument', 'PowerPoint Document'):
                            for raw, info in ppt_blips(ole.openstream(name).read()):
                                yield origin + '!' + n + '#blip', raw, info
            except Exception:
                pass

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--out', required=True)
    ap.add_argument('--max-per-signature', type=int, default=3)
    ap.add_argument('--group', action='append', default=[], help='NAME=SOURCE: sources of one group, the cap applies per group and signature')
    ap.add_argument('--max-bytes', type=int, default=8 * 1024 * 1024)
    a = ap.parse_args()
    os.makedirs(os.path.join(a.out, 'files'), exist_ok=True)
    rows = []
    seen = set()
    kept = collections.Counter()
    for g in a.group:
        name, src = g.split('=', 1)
        total = 0
        for origin, data, info in walk(src):
            if len(data) > a.max_bytes: continue
            h = hashlib.sha256(data).hexdigest()
            if h in seen: continue
            s = m.summary(data)
            if s is None: continue
            seen.add(h)
            total += 1
            sig = (name, s['kind'], tuple(sorted(set(s['records']))), tuple(sorted(set(s['plus']))))
            if kept[sig] >= a.max_per_signature: continue
            kept[sig] += 1
            fn = h[:12] + '.' + EXT[s['kind']]
            open(os.path.join(a.out, 'files', fn), 'wb').write(data)
            rows.append((fn, h, s['kind'], name, len(data), len(s['records']), ' '.join(map(str, sorted(set(s['records'])))), ' '.join(map(str, sorted(set(s['plus'])))), os.path.relpath(origin, src) if origin.startswith(src) else origin))
        print(name, 'distinct', total, file=sys.stderr)
    with open(os.path.join(a.out, 'manifest.tsv'), 'w', encoding='utf-8') as f:
        f.write('file\tsha256\tkind\tgroup\tbytes\trecords\trecord_types\tplus_types\torigin\n')
        for r in sorted(rows): f.write('\t'.join(map(str, r)) + '\n')
    print(len(rows), 'files kept', collections.Counter((r[3], r[2]) for r in rows))

main()
