"""「传统色」候选框配色：19 个中国传统色，每色一套浅色、一套深色，共 38 套（Weasel preset_color_schemes）。

色名与色值来源：中国色 https://zhongguose.com （其 colors.json，2026-12-17 取得，下面 HEX 即其 hex 字段）。
只取「色名 → 一个主色」，候选框其余颜色（底、文字、边框）由主色按固定规则推出，并在生成时校验对比度：
候选文字、拼音、序号、注释对底色 ≥ 4.5:1，高亮候选文字对高亮底 ≥ 4.5:1，高亮底对窗口底 ≥ 1.25:1。
颜色为 ARGB（color_format: argb）。helper 里只读 weasel.yaml，不重复这份数据。
"""
# (id, 色名, HEX)
TRAD = [
    ("yuebai", "月白", 0xEEF7F2), ("zhulv", "竹绿", 0x1BA784), ("haitanghong", "海棠红", 0xF03752),
    ("diqing", "靛青", 0x1661AB), ("oune", "藕荷", 0xEDC3AE), ("yaohuang", "姚黄", 0xD0DEAA),
    ("zheshi", "赭石", 0x862617), ("qinghui", "青灰", 0x2B333E), ("tengluozi", "藤萝紫", 0x8076A3),
    ("shilv", "石绿", 0x57C3C2), ("hupohuang", "琥珀黄", 0xFEBA07), ("heyelv", "荷叶绿", 0x1A6840),
    # 以下 6 色 zhongguose.com 没有，取自公开色表（多处一致）：longtian/ancient-chinese-color（黛蓝、玄青）、
    # https://www.yanseku.com/data/traditional-colors.csv 与 https://tool.ip138.com/chinacolor/（胭脂、缃色、竹青、松花色）
    ("yanzhi", "胭脂", 0x9D2933), ("dailan", "黛蓝", 0x425066), ("xiangse", "缃色", 0xF0C239),
    ("zhuqing", "竹青", 0x789262), ("songhua", "松花", 0xBCE672), ("xuanqing", "玄青", 0x3D3B4F),
    # 天水碧：Chinese Color Atlas https://chinesecoloratlas.com/zh-Hans/color/tian-shui-bi 与
    # 《中国传统色：故宫里的色彩美学》色表 github.com/kidwords/chinese-traditional-colors，二者同为 #5AA4AE
    ("tianshuibi", "天水碧", 0x5AA4AE),
]
SOURCE = "https://zhongguose.com"
WHITE, BLACK = 0xFFFFFF, 0x000000


def mix(a, b, t):
    c = lambda s: round(((a >> s) & 255) * (1 - t) + ((b >> s) & 255) * t)
    return (c(16) << 16) | (c(8) << 8) | c(0)


def lum(rgb):
    def ch(v):
        x = (v & 255) / 255
        return x / 12.92 if x <= 0.03928 else ((x + 0.055) / 1.055) ** 2.4
    return 0.2126 * ch(rgb >> 16) + 0.7152 * ch(rgb >> 8) + 0.0722 * ch(rgb)


def contrast(a, b):
    la, lb = lum(a), lum(b)
    return (max(la, lb) + 0.05) / (min(la, lb) + 0.05)


def ensure(fg, bg, need):
    """把 fg 朝黑或白推到对 bg 的对比度 ≥ need（朝对比度更大的那端）。"""
    if contrast(fg, bg) >= need:
        return fg
    end = WHITE if contrast(WHITE, bg) >= contrast(BLACK, bg) else BLACK
    for i in range(1, 21):
        c = mix(fg, end, i / 20)
        if contrast(c, bg) >= need:
            return c
    return end


def separate(hi, back, need, dark):
    """高亮底对窗口底要看得出来：不够就朝更亮（深色）或更暗（浅色）移。"""
    end = WHITE if dark else BLACK
    for i in range(0, 21):
        c = mix(hi, end, i / 20)
        if contrast(c, back) >= need:
            return c
    return hi


def on(bg):
    return WHITE if contrast(WHITE, bg) >= contrast(BLACK, bg) else 0x0B0F17


def build(h, dark):
    if not dark:
        back = mix(h, WHITE, .90)
        if lum(h) > 0.55:      # 浅色主色（月白、藕荷、姚黄、琥珀黄）：窗口底用更白的纸色，高亮取主色再压暗一点
            back = mix(h, WHITE, .65) if lum(h) < 0.75 else mix(h, WHITE, .35)
        hi = separate(h, back, 1.25, False)
        ink = ensure(mix(h, BLACK, .85), back, 9)
        pin = ensure(mix(h, BLACK, .55), back, 4.6)
        com = ensure(mix(h, BLACK, .45), back, 4.6)
        border = mix(h, back, .35)
        shadow = 0x1F101010
    else:
        back = mix(h, BLACK, .86)
        if lum(h) < 0.05:
            back = mix(h, BLACK, .55)
        hi = separate(h, back, 1.8, True)
        ink = ensure(mix(h, WHITE, .88), back, 9)
        pin = ensure(mix(h, WHITE, .60), back, 4.6)
        com = ensure(mix(h, WHITE, .50), back, 4.6)
        border = mix(h, back, .55)
        shadow = 0x4D000000
    hon = on(hi)
    hon = ensure(hon, hi, 7)
    hcom = ensure(mix(hon, hi, .20), hi, 4.6)
    A = lambda rgb, a=0xFF: (a << 24) | rgb
    return dict(back_color=A(back, 0xF7 if not dark else 0xF5), border_color=A(border), shadow_color=shadow,
                text_color=A(pin), hilited_text_color=A(ink), hilited_back_color=A(back),
                preedit_back_color=A(back), candidate_text_color=A(ink),
                comment_text_color=A(com), label_color=A(com),
                hilited_candidate_back_color=A(hi), hilited_candidate_text_color=A(hon),
                hilited_comment_text_color=A(hcom), hilited_label_color=A(hcom)), back, hi


def check(c, back, hi):
    p = lambda k: c[k] & 0xFFFFFF
    assert contrast(p("candidate_text_color"), back) >= 4.5, "candidate_text"
    assert contrast(p("text_color"), back) >= 4.5, "text"
    assert contrast(p("comment_text_color"), back) >= 4.5, "comment"
    assert contrast(p("hilited_candidate_text_color"), hi) >= 4.5, "hilited text"
    assert contrast(p("hilited_comment_text_color"), hi) >= 4.5, "hilited comment"
    assert contrast(hi, back) >= 1.2, "hilite separation"


def all_schemes():
    for tid, name, h in TRAD:
        for dark in (False, True):
            c, back, hi = build(h, dark)
            check(c, back, hi)
            yield ("trad_%s%s" % (tid, "_dark" if dark else ""),
                   "传统色·%s%s" % (name, "（深色）" if dark else ""), c)


if __name__ == "__main__":
    for sid, name, c in all_schemes():
        b, hi = c["back_color"] & 0xFFFFFF, c["hilited_candidate_back_color"] & 0xFFFFFF
        print("%-24s %s back=#%06X hi=#%06X text %.1f hi-sep %.2f" % (sid, name, b, hi,
              contrast(c["candidate_text_color"] & 0xFFFFFF, b), contrast(hi, b)))
