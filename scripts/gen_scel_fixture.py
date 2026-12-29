"""生成一个最小的搜狗 .scel 细胞词库（仅供 CI 回归：helper --celldict-count 应解析出 3 条）。
用法：python scripts/gen_scel_fixture.py 输出文件
格式与 helper/Features/CellDict.cs 一致：0x1540 起拼音表，0x2628 起词条。"""
import struct, sys

PY = ["ni", "hao", "shi", "jie", "yi", "wei"]
WORDS = [("你好", ["ni", "hao"]), ("世界", ["shi", "jie"]), ("一维", ["yi", "wei"])]

d = bytearray(0x2628)
d[0] = 0x40; d[1] = 0x15
p = 0x1540
struct.pack_into("<I", d, p, len(PY)); p += 4
for i, s in enumerate(PY):
    b = s.encode("utf-16-le")
    struct.pack_into("<HH", d, p, i, len(b)); p += 4
    d[p:p + len(b)] = b; p += len(b)
assert p < 0x2628
for w, parts in WORDS:
    idxs = b"".join(struct.pack("<H", PY.index(x)) for x in parts)
    wb = w.encode("utf-16-le")
    d += struct.pack("<HH", 1, len(idxs)) + idxs + struct.pack("<H", len(wb)) + wb + struct.pack("<H", 0)
d += b"\0" * max(0, 0x2700 - len(d))  # 解析器要求至少 0x2700 字节；零填充遇 pyLen=0 即停
open(sys.argv[1], "wb").write(d)
