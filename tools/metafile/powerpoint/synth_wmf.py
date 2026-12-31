import struct,os,sys
def rec(fn,params=b''):
    size=(6+len(params))//2
    return struct.pack('<IH',size,fn)+params
def wmf(win=1000,bbox=None,inch=1440,mapmode=8,widths=(0,1,2,5,10,20,50),winy=None,org=(0,0),vpext=None):
    winx=win; winy=winy or win
    bbox=bbox or (winx,winy)
    recs=[]
    if mapmode is not None: recs.append(rec(0x0103,struct.pack('<h',mapmode)))
    recs.append(rec(0x020B,struct.pack('<hh',org[1],org[0])))
    recs.append(rec(0x020C,struct.pack('<hh',winy,winx)))
    n=len(widths)
    for i,w in enumerate(widths):
        recs.append(rec(0x02FA,struct.pack('<HhhI',0,w,0,0)))   # CreatePenIndirect solid black
        recs.append(rec(0x012D,struct.pack('<H',i)))
        y=int(winy*(i+1)/(n+1))
        recs.append(rec(0x0214,struct.pack('<hh',y,int(winx*0.1))))
        recs.append(rec(0x0213,struct.pack('<hh',y,int(winx*0.9))))
    recs.append(rec(0,b''))
    body=b''.join(recs)
    maxrec=max(len(r)//2 for r in recs)
    hdr=struct.pack('<HHHIHIH',1,9,0x300,(18+len(body))//2,n,maxrec,0)
    data=hdr+body
    key=0x9AC6CDD7
    ph=struct.pack('<IHhhhhHI',key,0,0,0,bbox[0],bbox[1],inch,0)
    chk=0
    for i in range(0,20,2): chk^=struct.unpack_from('<H',ph,i)[0]
    return ph+struct.pack('<H',chk)+data
cases={
 'a_win1000_box400':dict(win=1000,box=(400,400)),
 'b_win1000_box200':dict(win=1000,box=(200,200)),
 'c_win1000_nomm_box400':dict(win=1000,mapmode=None,box=(400,400)),
 'd_win10000_box400':dict(win=10000,box=(400,400)),
 'e_win1000_inch96_box400':dict(win=1000,inch=96,box=(400,400)),
 'f_win1000_bbox2000_box400':dict(win=1000,bbox=(2000,2000),box=(400,400)),
 'g_win1000_box400x200':dict(win=1000,box=(400,200)),
 'h_win1000_inch576_box400':dict(win=1000,inch=576,box=(400,400)),
}
os.makedirs('files',exist_ok=True)
import json
meta={}
for k,v in cases.items():
    box=v.pop('box'); open('files/%s.wmf'%k,'wb').write(wmf(**v)); meta[k]=dict(box=box,**v)
json.dump(meta,open('meta.json','w'))
print(len(cases),'files')
