from pathlib import Path
import zipfile
root=next(p for p in Path(__file__).resolve().parents if (p/'Tools/New-ActionPack.ps1').exists())
dest=Path(__file__).resolve().parent / 'Builder.zip'
unity=root/'Unity'
def read(p):
 return p.read_text(encoding="utf-8-sig")
with zipfile.ZipFile(dest,'w',zipfile.ZIP_DEFLATED) as z:
 for path in ('Packages/manifest.json','Packages/packages-lock.json','ProjectSettings/ProjectVersion.txt'):
  z.write(unity/path,'Unity/'+path)
 for p in (unity/'Assets').rglob('*'):
  if not p.is_file() or p.suffix!='.cs' and not p.name.endswith('LICENSE.txt'): continue
  if not set(p.relative_to(unity).parts).isdisjoint({'Output','Recipes','Sources'}): continue
  z.write(p,p.relative_to(root).as_posix())
 ps=read(root/'Tools/New-ActionPack.ps1').replace("[guid]::NewGuid().ToString('N')","[guid]::NewGuid().ToString('N').Substring(0,10)")
 z.writestr('Tools/New-ActionPack.ps1',ps.encode('utf-8-sig'))
print(dest,dest.stat().st_size)