import json,os,sys,subprocess,time
import win32com.client
def pids():
    out=subprocess.run(['tasklist','/FI','IMAGENAME eq POWERPNT.EXE','/FO','CSV','/NH'],capture_output=True,text=True).stdout
    return {int(l.split('","')[1]) for l in out.splitlines() if 'POWERPNT' in l}
before=pids()
if before: print('PowerPoint already running',before); sys.exit(1)
EXT=sys.argv[2] if len(sys.argv)>2 else 'wmf'
meta=json.load(open('meta.json'))
here=os.getcwd()
app=win32com.client.Dispatch('PowerPoint.Application')
mine=pids()
try:
    pres=app.Presentations.Add(WithWindow=0)
    pres.PageSetup.SlideWidth=720; pres.PageSetup.SlideHeight=540
    for k,v in meta.items():
        s=pres.Slides.Add(pres.Slides.Count+1,12)
        bw,bh=v['box']
        s.Shapes.AddPicture(os.path.join(here,'files',k+'.'+EXT),False,True,50,50,bw,bh)
    out=os.path.join(here,sys.argv[1] if len(sys.argv)>1 else 'out.xps')
    pres.SaveAs(out,33)
    pres.Close()
finally:
    try: app.Quit()
    except Exception as e: print('quit',e)
    time.sleep(2)
    for p in pids()-before:
        subprocess.run(['taskkill','/PID',str(p),'/F'],capture_output=True)
print('done')
