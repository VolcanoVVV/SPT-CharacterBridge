from pathlib import Path
import zipfile
import sys
root=next(p for p in Path(__file__).resolve().parents if (p/'Tools/New-ActionPack.ps1').exists())
dest=Path(__file__).resolve().parent / 'Builder.zip'
unity=root/'Unity'
sdk=root/'AuthorKit/Source' if (root/'AuthorKit/Source').is_dir() else root
sys.path.insert(0,str(sdk/'Tools'))
import cb_licenses
notices=cb_licenses.entries()
def read(p):
 return p.read_text(encoding="utf-8-sig")
temp=dest.with_suffix('.zip.partial')
with zipfile.ZipFile(temp,'w',zipfile.ZIP_DEFLATED) as z:
 for name,data in notices.items(): z.writestr(name,data)
 z.write(sdk/'Tools/CBLicenses.ps1','Tools/CBLicenses.ps1')
 for path in ('Packages/manifest.json','Packages/packages-lock.json','ProjectSettings/ProjectVersion.txt'):
  z.write(unity/path,'Unity/'+path)
 for p in (unity/'Assets').rglob('*'):
  if not p.is_file() or p.suffix!='.cs' and not p.name.endswith('LICENSE.txt'): continue
  if not set(p.relative_to(unity).parts).isdisjoint({'Output','Recipes','Sources'}): continue
  z.write(p,p.relative_to(root).as_posix())
 ps=read(root/'Tools/New-ActionPack.ps1').replace("[guid]::NewGuid().ToString('N')","[guid]::NewGuid().ToString('N').Substring(0,10)")
 z.writestr('Tools/New-ActionPack.ps1',ps.encode('utf-8-sig'))
cb_licenses.verify(temp)
temp.replace(dest)
print(dest,dest.stat().st_size)
