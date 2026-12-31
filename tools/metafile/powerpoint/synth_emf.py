import struct,os,json
def erec(t,payload=b''):
    size=8+len(payload)
    pad=(-size)%4
    payload+=b'\0'*pad; size+=pad
    return struct.pack('<II',t,size)+payload
def emf(bounds=(0,0,999,999),frame=(0,0,2646,2646),dev=(1920,1080),mm=(508,286),widths=(0,1,2,5,10,20),mapmode=None,win=None,vp=None,world=None,span=1000):
    recs=[]
    if mapmode is not None: recs.append(erec(17,struct.pack('<I',mapmode)))   # SETMAPMODE
    if win: recs.append(erec(9,struct.pack('<ii',*win)))   # SETWINDOWEXTEX
    if vp: recs.append(erec(11,struct.pack('<ii',*vp)))    # SETVIEWPORTEXTEX
    n=len(widths)
    for i,w in enumerate(widths):
        ih=i+1
        recs.append(erec(38,struct.pack('<IIiiI',ih,0,w,0,0)))  # CREATEPEN: ihPen, lopn(style, width.x, width.y, color)
        recs.append(erec(37,struct.pack('<I',ih)))             # SELECTOBJECT
        y=int(span*(i+1)/(n+1))
        recs.append(erec(27,struct.pack('<ii',int(span*0.1),y)))
        recs.append(erec(54,struct.pack('<ii',int(span*0.9),y)))
    recs.append(erec(14,struct.pack('<III',0,16,20)))
    body=b''.join(recs)
    hdr=struct.pack('<II',1,88)+struct.pack('<4i',*bounds)+struct.pack('<4i',*frame)+struct.pack('<IIIIHHIII',0x464D4520,0x10000,88+len(body),len(recs)+1,n+1,0,0,0,0)
    hdr+=struct.pack('<ii',*dev)+struct.pack('<ii',*mm)
    # pad to 88 bytes
    hdr=hdr.ljust(88,b'\0')
    return hdr+body
cases={
 'ea_basic_box400':dict(box=(400,400)),
 'eb_basic_box200':dict(box=(200,200)),
 'ec_frame5000_box400':dict(frame=(0,0,5000,5000),box=(400,400)),
 'ed_dev_mm_other':dict(dev=(1024,768),mm=(270,203),box=(400,400)),
 'ef_72dpi':dict(dev=(1680,1050),mm=(593,370),box=(400,400)),
 'eg_real':dict(bounds=(0,0,383,424),frame=(0,0,13590,15011),dev=(1680,1050),mm=(593,370),span=380,box=(287,321)),
 'eh_real_96':dict(bounds=(0,0,383,424),frame=(0,0,13590,15011),box=(287,321),span=380),
 'ee_anisotropic':dict(mapmode=8,win=(1000,1000),vp=(2000,2000),box=(400,400)),
}
meta={}
for k,v in cases.items():
    box=v.pop('box'); open('files/%s.emf'%k,'wb').write(emf(**v)); meta[k]=dict(box=box,**{a:b for a,b in v.items()})
json.dump(meta,open('meta.json','w'))
print(len(cases))
