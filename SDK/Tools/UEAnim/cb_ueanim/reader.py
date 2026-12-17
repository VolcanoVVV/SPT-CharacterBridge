"""Bounded UEFormat v10 reader. No import server or Fortnite Porting modules needed."""
import gzip
import io
import math
import struct
from pathlib import Path

MAX_SIZE = 128 * 1024 * 1024


class Reader:
    def __init__(self, data):
        self.data = memoryview(data)
        self.pos = 0

    def take(self, n):
        if n < 0 or self.pos + n > len(self.data):
            raise ValueError(f"UEAnim 数据截断，偏移 {self.pos}")
        self.pos += n
        return self.data[self.pos-n:self.pos]

    def number(self, fmt="<i"):
        return struct.unpack(fmt, self.take(struct.calcsize(fmt)))[0]

    def count(self, limit):
        n = self.number()
        if not 0 <= n <= limit:
            raise ValueError(f"UEAnim 长度超限 {n}")
        return n

    def text(self):
        return bytes(self.take(self.count(65536))).rstrip(b"\0").decode("utf8")

    def keys(self, width, frames):
        n = self.count(7202)
        fmt = "<i" + "f"*width
        values = list(struct.iter_unpack(fmt, self.take(n*struct.calcsize(fmt))))
        if any(row[0] < 0 or row[0] > frames or not all(map(math.isfinite,row)) for row in values):
            raise ValueError("UEAnim 包含无效关键帧")
        if any(a[0] > b[0] for a,b in zip(values,values[1:])):
            raise ValueError("UEAnim 关键帧未按时间排序")
        return values


def read(path):
    path = Path(path)
    if path.stat().st_size > MAX_SIZE:
        raise ValueError("UEAnim 超过 128 MiB")
    r = Reader(path.read_bytes())
    if r.take(8) != b'UEFORMAT' or r.text() != 'UEANIM':
        raise ValueError(f"{path.name} 不是 UEANIM 文件")
    version = r.number("B")
    if version != 10:
        raise ValueError(f"当前支持 UEFormat v10，所选文件为 v{version}")
    name, source = r.text(), r.text()
    if r.number("B"):
        kind, size, packed = r.text(), r.count(MAX_SIZE), r.count(MAX_SIZE)
        buf = bytes(r.take(packed))
        if kind == 'GZIP':
            with gzip.GzipFile(fileobj=io.BytesIO(buf)) as gz:
                raw = gz.read(size+1)
        elif kind == 'ZSTD':
            import zstandard
            with zstandard.ZstdDecompressor().stream_reader(io.BytesIO(buf)) as z:
                raw = z.read(size+1)
        else:
            raise ValueError("不支持的压缩格式 "+kind)
        if len(raw) != size:
            raise ValueError("解压长度不匹配")
        r = Reader(raw)
    parts = {}
    for _ in range(r.count(256)):
        key = r.text()
        parts[key] = Reader(r.take(r.count(MAX_SIZE)))
    if not {'METADATA','TRACKS'} <= parts.keys():
        raise ValueError("缺少 METADATA 或 TRACKS")
    m = parts['METADATA']
    n, fps = m.count(7201), m.number('<f')
    m.text()
    if m.number('B'):
        raise ValueError("叠加动画需要先与基础姿势烘焙")
    if n < 2 or not 0 < fps < 1000:
        raise ValueError("帧数或帧率无效")
    tracks, curves = {}, {}
    for tag, values, widths in [('TRACKS',tracks,(3,4,3)), ('CURVES',curves,(1,))]:
        if tag not in parts:
            continue
        part = parts[tag]
        for _ in range(part.count(4096)):
            key = part.text().casefold()
            if key in values:
                raise ValueError("同名轨道 "+key)
            arrays = [part.keys(w,n) for w in widths]
            values[key] = arrays if tag == 'TRACKS' else arrays[0]
        if part.pos != len(part.data):
            raise ValueError(tag+" 结构与 v10 不匹配")
    return name, n, fps, tracks, curves

