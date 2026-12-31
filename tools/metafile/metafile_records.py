"""Independent reader of the record structure of EMF, EMF+ and WMF files (no DRIT code): the type of every record, so that the corpus and the coverage ledger
are built from what the files contain and not from what our own reader decodes. Python 3, standard library only."""
import struct

def kind(data):
    if data[:4] == b'\xd7\xcd\xc6\x9a': return 'wmf'
    if len(data) >= 44 and struct.unpack_from('<I', data, 0)[0] == 1 and data[40:44] == b' EMF': return 'emf'
    if len(data) >= 18 and struct.unpack_from('<HH', data, 0)[0] in (1, 2) and struct.unpack_from('<H', data, 4)[0] == 0x0300 | 0 or (len(data) >= 6 and struct.unpack_from('<H', data, 4)[0] in (0x0100, 0x0300)):
        return 'wmf'
    return None

def wmf_records(data):
    """Function codes of a WMF (placeable or plain)."""
    pos = 22 if data[:4] == b'\xd7\xcd\xc6\x9a' else 0
    pos += 18  # METAHEADER
    out = []
    while pos + 6 <= len(data):
        size, func = struct.unpack_from('<IH', data, pos)
        if size < 3: break
        out.append(func)
        if func == 0: break
        pos += size * 2
    return out

def emf_records(data):
    """(type, plus_types) per EMF record; EMF+ record types are listed for every EMR_COMMENT that carries the 'EMF+' identifier."""
    pos = 0
    out = []
    plus = []
    while pos + 8 <= len(data):
        t, s = struct.unpack_from('<II', data, pos)
        if s < 8 or pos + s > len(data): break
        out.append(t)
        if t == 70 and s >= 16 and struct.unpack_from('<I', data, pos + 12)[0] == 0x2B464D45:
            p = pos + 16
            end = pos + 8 + struct.unpack_from('<I', data, pos + 8)[0]
            while p + 12 <= end:
                rt, flags, size, dsize = struct.unpack_from('<HHII', data, p)
                plus.append(rt)
                if size < 12: break
                p += size
        pos += s
        if t == 14: break
    return out, plus

def summary(data):
    k = kind(data)
    if k == 'wmf': return {'kind': 'wmf', 'records': wmf_records(data), 'plus': []}
    if k == 'emf':
        r, p = emf_records(data)
        return {'kind': 'emf+' if p else 'emf', 'records': r, 'plus': p}
    return None
