"""Opens every converted file in a folder with a second program: python tests/verify.py <folder>"""
import os,sys,subprocess,json,zipfile
from PIL import Image
import pillow_heif,openpyxl
pillow_heif.register_heif_opener()
try: import pypdf
except: pypdf=None
bad=0;n=0
for f in sorted(os.listdir(sys.argv[1])):
    p=os.path.join(sys.argv[1],f); e=f.rsplit('.',1)[-1].lower(); n+=1
    try:
        if e in('png','jpg','webp','avif','bmp','ico','gif','heic'): Image.open(p).load()
        elif e=='pdf': r=pypdf.PdfReader(p); assert len(r.pages)
        elif e in('mp4','mov','avi','mkv','webm','mp3','wav','m4a','ogg','flac'):
            r=subprocess.run(['ffmpeg','-v','error','-i',p,'-f','null','-'],capture_output=True,text=True); assert r.returncode==0 and not r.stderr.strip(), r.stderr[:200]
        elif e=='docx': assert zipfile.ZipFile(p).testzip() is None
        elif e=='json': json.load(open(p))
        elif e=='xlsx': assert openpyxl.load_workbook(p).active.max_row>=1
        elif e=='zip': assert zipfile.ZipFile(p).testzip() is None
        else: assert open(p,encoding='utf8').read().strip()
    except Exception as x: bad+=1; print('BAD',f,repr(x)[:200])
print(n,'files',bad,'bad')
sys.exit(bad > 0)
