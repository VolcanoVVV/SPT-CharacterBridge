import math,struct,io,json
from pathlib import Path

def decode(path):
    f=io.BytesIO(Path(path).read_bytes())
    def read(fmt):
        return struct.unpack('<'+fmt,f.read(struct.calcsize('<'+fmt)))
    def string():return f.read(read('B')[0]).decode()
    assert f.read(5)==b'TCB1\1'
    name=string()
    sec,n,nb,nf=read('fiBB')
    body={}
    for i in range(nb):
        key=string()
        body[key]=[read('4f') for _ in range(n)]
    face={}
    for i in range(nf):
        key=string()
        face[key]=read(str(n)+'f')
    travel=list(struct.iter_unpack('<fff',f.read()))
    assert len(travel) in (0,n)
    return name,sec,n,body,face,travel

def angle(a,b):
    z=sum(x*y for x,y in zip(a,b))/math.sqrt(sum(x*x for x in a)*sum(x*x for x in b))
    return 2*math.degrees(math.acos(min(1,abs(z))))


