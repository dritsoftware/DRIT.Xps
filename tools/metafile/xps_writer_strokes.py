# Effective pen widths (XPS units, 1/96 inch) in the pages that xps-writer-synthetic.ps1 wrote to out/*.xps: one line per horizontal stroke, top to bottom.
import zipfile,re,sys,glob,json
for p in sorted(glob.glob('out/*.xps')):
    z=zipfile.ZipFile(p); b=z.read('Documents/1/Pages/1.fpage'); s=b.decode('utf-16' if b[:2]==b'\xff\xfe' else 'utf-8-sig')
    out=[]
    for m in re.finditer(r'<Path [^>]*?Data="([^"]*)"[^>]*?StrokeThickness="([^"]*)"',s):
        pts=re.findall(r'(-?[\d.]+),(-?[\d.]+)',m.group(1))
        if len(pts)>=2 and abs(float(pts[-1][0])-float(pts[0][0]))>1: out.append((round(float(pts[0][1]),1),float(m.group(2))))
    print(p[4:], 'widths', [t for y,t in sorted(out)])
