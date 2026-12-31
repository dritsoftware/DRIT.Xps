import zipfile,re,sys,json
import xml.etree.ElementTree as ET
ns='{http://schemas.microsoft.com/xps/2005/06}'
z=zipfile.ZipFile(sys.argv[1]); meta=json.load(open('meta.json')); keys=list(meta)
def walk(el,scale,out):
    t=el.find(ns+el.tag.split('}')[1]+'.RenderTransform')
    sc=scale
    if t is not None:
        m=t[0].get('Matrix').split(',') ; a,b,c,d=[float(x) for x in m[:4]]
        sc=scale*((a*d-b*c)**0.5)
    if el.tag==ns+'Path' and el.get('StrokeThickness') and el.get('Data') and el.get('Stroke'):
        pts=re.findall(r'(-?[\d.]+(?:E-?\d+)?),(-?[\d.]+(?:E-?\d+)?)',el.get('Data'))
        if len(pts)>=2: out.append((float(pts[0][1])*sc if False else float(pts[0][1]),float(el.get('StrokeThickness')),sc,float(pts[-1][0])-float(pts[0][0])))
    for ch in el: walk(ch,sc,out)
for i,k in enumerate(keys,1):
    b=z.read('Documents/1/Pages/%d.fpage'%i); s=b.decode('utf-16' if b[:2]==b'\xff\xfe' else 'utf-8-sig')
    root=ET.fromstring(s); out=[]; walk(root,1.0,out)
    out=[o for o in out if o[3]>1]; out.sort()
    print(k,meta[k]['box'],'canvas scale',[round(o[2],4) for o in out][:1])
    print('   raw',[round(o[1],4) for o in out]); print('   eff',[round(o[1]*o[2],3) for o in out])
