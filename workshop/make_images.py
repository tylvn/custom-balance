#!/usr/bin/env python3
"""Generate the Steam Workshop cover and preview images for CustomBalance."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent
FONT_ZH = r"C:/Windows/Fonts/msyhbd.ttc"
FONT_ZH_REG = r"C:/Windows/Fonts/msyh.ttc"
FONT_EN = r"C:/Windows/Fonts/arialbd.ttf"

GOLD = (239, 200, 81)
CREAM = (245, 240, 228)
MUTED = (178, 174, 190)
TEAL = (72, 214, 224)
PURPLE = (138, 96, 230)


def font(path: str, size: int):
    return ImageFont.truetype(path, size)


def gradient(size, top=(16, 14, 34), bottom=(38, 22, 62)):
    w, h = size
    img = Image.new("RGB", size)
    px = img.load()
    for y in range(h):
        t = y / max(1, h - 1)
        px_y = tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3))
        for x in range(w):
            px[x, y] = px_y
    return img


def rounded(draw, box, fill, outline=None, radius=16, width=2):
    draw.rounded_rectangle(box, radius=radius, fill=fill, outline=outline, width=width)


def make_cover():
    w, h = 800, 800
    img = gradient((w, h), (18, 14, 40), (40, 24, 70))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle((16, 16, w - 16, h - 16), radius=24, outline=GOLD, width=3)
    d.rounded_rectangle((30, 30, w - 30, h - 30), radius=18, outline=(72, 214, 224), width=1)

    d.text((w // 2, 74), "CUSTOM BALANCE", font=font(FONT_EN, 48), fill=GOLD, anchor="mm")
    d.text((w // 2, 132), "自定义平衡回调合集", font=font(FONT_ZH, 38), fill=CREAM, anchor="mm")
    d.line((110, 172, w - 110, 172), fill=GOLD, width=2)

    items = [
        ("华美手镯", "自选 4 张附魔迅捷 2"),
        ("图章戒指", "拾起获得 999 金币"),
        ("君王矿石", "生成卡牌获得 2 格挡"),
        ("艳丽围巾", "第 5 张手牌免费"),
        ("切肉刀 · 烹饪", "移除 2 张牌，+9 最大生命"),
        ("空值 / Null", "2 层虚弱（升级 3 层）"),
        ("同步 / Synchronize", "3 个历史版本自由切换"),
        ("愚者稀有攻击 ×3", "哇交响乐 / 重复射击 / 旋律射击"),
    ]
    y = 206
    for idx, (name, desc) in enumerate(items):
        col = TEAL if idx % 2 == 0 else PURPLE
        rounded(d, (64, y, w - 64, y + 54), (26, 26, 48), (60, 58, 86), radius=10, width=1)
        d.rectangle((64, y + 8, 70, y + 46), fill=col)
        d.text((88, y + 27), name, font=font(FONT_ZH, 21), fill=GOLD, anchor="lm")
        d.text((318, y + 27), desc, font=font(FONT_ZH_REG, 17), fill=CREAM, anchor="lm")
        y += 62

    rounded(d, (64, 716, w - 64, 764), (24, 58, 66), GOLD, radius=12, width=2)
    d.text((w // 2, 740), "独立运行 · 无缝嵌入 Custom Card Balance 设置面板",
           font=font(FONT_ZH, 19), fill=CREAM, anchor="mm")
    out = ROOT / "image.png"
    img.save(out, optimize=True)
    print(f"Wrote {out} ({out.stat().st_size} bytes)")


def make_preview():
    w, h = 1280, 720
    img = gradient((w, h), (16, 14, 34), (44, 24, 76))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle((20, 20, w - 20, h - 20), radius=22, outline=GOLD, width=3)
    d.text((60, 66), "一处设置，自由调整全部回调", font=font(FONT_ZH, 36), fill=GOLD, anchor="lm")
    d.text((60, 112), "Standalone  |  Custom Card Balance Companion  |  F1 / F2 / F3",
           font=font(FONT_EN, 18), fill=MUTED, anchor="lm")

    rounded(d, (60, 156, w - 60, h - 70), (24, 24, 38), (165, 139, 80), radius=20, width=2)
    d.text((100, 196), "平衡调整 · 回调选项", font=font(FONT_ZH, 32), fill=CREAM, anchor="lm")
    d.text((w - 100, 196), "F2 回调 / F1 卡牌 / F3 进阶", font=font(FONT_ZH_REG, 19), fill=GOLD, anchor="rm")

    tabs = [("Custom Card Balance", 100), ("Custom Ascension Balance", 350), ("回调选项", 640)]
    for label, x in tabs:
        active = label == "回调选项"
        rounded(d, (x, 236, x + 230, 286), (71, 90, 84) if active else (74, 72, 75),
                GOLD if active else (133, 133, 133), radius=12, width=2 if active else 1)
        d.text((x + 115, 261), label, font=font(FONT_ZH_REG if active else FONT_EN, 17),
               fill=CREAM if active else MUTED, anchor="mm")

    rounded(d, (100, 306, w - 100, 590), (17, 19, 27), (107, 90, 56), radius=16, width=1)
    rows = [
        ("华美手镯 / Beautiful Bracelet", "自选 4 张牌附魔迅捷 2", "启用"),
        ("图章戒指 / Signet Ring", "拾起时获得 999 金币", "启用"),
        ("同步 / Synchronize", "V0_110 · V0_104 · Vanilla", "V0_110"),
        ("哇 交响乐 / Wah Symphony", "重新计入「哇」「啾」「叽」", "启用"),
    ]
    y = 328
    for name, effect, state in rows:
        d.rectangle((114, y + 6, 119, y + 50), fill=TEAL)
        d.text((136, y + 28), name, font=font(FONT_ZH, 20), fill=GOLD, anchor="lm")
        d.text((530, y + 28), effect, font=font(FONT_ZH_REG, 18), fill=CREAM, anchor="lm")
        rounded(d, (w - 250, y + 6, w - 130, y + 50), (36, 81, 92), GOLD, radius=10, width=2)
        d.text((w - 190, y + 28), state, font=font(FONT_ZH_REG, 18), fill=CREAM, anchor="mm")
        y += 64

    rounded(d, (860, 616, 1060, 668), (36, 81, 92), GOLD, radius=12, width=2)
    d.text((960, 642), "保存并退出", font=font(FONT_ZH, 22), fill=CREAM, anchor="mm")
    rounded(d, (640, 616, 830, 668), (36, 68, 76), (74, 135, 148), radius=12, width=2)
    d.text((735, 642), "取消", font=font(FONT_ZH, 22), fill=CREAM, anchor="mm")

    out = ROOT / "previews" / "01-settings-panel.png"
    img.save(out, optimize=True)
    print(f"Wrote {out} ({out.stat().st_size} bytes)")


if __name__ == "__main__":
    make_cover()
    make_preview()
