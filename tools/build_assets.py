#!/usr/bin/env python3
"""Builds all Fang & Forge Phase 1 textures, icons, modicon.png, item/block JSONs, recipes & lang."""
from __future__ import annotations

import json
import math
import random
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "assets" / "fangforge"


def _noise_px(rng: random.Random, base: tuple[int, int, int], dark: tuple[int, int, int], t: float) -> tuple[int, int, int]:
    j = rng.randint(-12, 12)
    r = max(0, min(255, int(base[0] * (1 - t) + dark[0] * t + j)))
    g = max(0, min(255, int(base[1] * (1 - t) + dark[1] * t + j)))
    b = max(0, min(255, int(base[2] * (1 - t) + dark[2] * t + j)))
    return (r, g, b)


def draw_icon(path: Path, seed: str, shape: str, c_main: tuple[int, int, int], c_dark: tuple[int, int, int], c_hi: tuple[int, int, int]):
    rng = random.Random(seed)
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    px = img.load()
    draw = ImageDraw.Draw(img)

    if shape == "hide":
        pts = [(7, 5), (12, 7), (20, 7), (25, 5), (27, 11), (24, 16), (27, 25), (21, 27), (16, 24), (11, 27), (5, 25), (8, 16), (5, 11)]
        draw.polygon(pts, fill=c_main + (255,), outline=c_dark + (255,))
        draw.polygon([(10, 10), (22, 10), (21, 22), (11, 22)], fill=c_hi + (180,))
    elif shape == "claw":
        pts = [(6, 25), (9, 15), (15, 8), (24, 5), (25, 8), (19, 14), (16, 21), (12, 27)]
        draw.polygon(pts, fill=c_main + (255,), outline=c_dark + (255,))
        draw.line([(10, 22), (16, 12), (23, 7)], fill=c_hi + (255,), width=2)
    elif shape == "fang":
        pts = [(9, 5), (19, 5), (22, 12), (19, 20), (14, 28), (11, 19), (8, 12)]
        draw.polygon(pts, fill=c_main + (255,), outline=c_dark + (255,))
        draw.line([(12, 7), (14, 24)], fill=c_hi + (255,), width=2)
    elif shape == "organ":
        draw.ellipse((6, 7, 26, 26), fill=c_main + (255,), outline=c_dark + (255,))
        draw.ellipse((10, 10, 18, 17), fill=c_hi + (235,))
        draw.line([(16, 4), (16, 8)], fill=c_dark + (255,), width=3)
    elif shape == "plate":
        pts = [(6, 8), (16, 4), (26, 8), (25, 21), (16, 28), (7, 21)]
        draw.polygon(pts, fill=c_main + (255,), outline=c_dark + (255,))
        draw.polygon([(10, 10), (16, 7), (22, 10), (21, 19), (16, 24), (11, 19)], fill=c_hi + (165,))
    elif shape == "gem":
        pts = [(16, 3), (26, 12), (22, 26), (16, 29), (10, 26), (6, 12)]
        draw.polygon(pts, fill=c_main + (255,), outline=c_dark + (255,))
        draw.polygon([(16, 6), (22, 13), (16, 23), (10, 13)], fill=c_hi + (230,))
        draw.ellipse((13, 10, 17, 14), fill=(255, 255, 255, 220))
    elif shape == "horn":
        pts = [(6, 25), (8, 16), (13, 10), (20, 6), (26, 7), (23, 12), (17, 15), (14, 22), (11, 27)]
        draw.polygon(pts, fill=c_main + (255,), outline=c_dark + (255,))
        draw.line([(15, 11), (19, 3)], fill=c_hi + (255,), width=2)
        draw.line([(11, 17), (18, 13)], fill=c_hi + (255,), width=2)
    elif shape == "sphere":
        draw.ellipse((5, 5, 27, 27), fill=c_main + (255,), outline=c_dark + (255,))
        draw.ellipse((9, 8, 18, 16), fill=c_hi + (225,))
        draw.arc((7, 7, 25, 25), 20, 160, fill=c_dark + (255,), width=2)
    elif shape == "sinew":
        draw.line([(5, 24), (12, 17), (20, 14), (27, 7)], fill=c_dark + (255,), width=6)
        draw.line([(5, 24), (12, 17), (20, 14), (27, 7)], fill=c_main + (255,), width=4)
        draw.line([(7, 22), (13, 16), (21, 13), (26, 8)], fill=c_hi + (230,), width=1)
    else:  # skull / crown
        draw.ellipse((7, 7, 25, 22), fill=c_main + (255,), outline=c_dark + (255,))
        draw.rectangle((11, 19, 21, 27), fill=c_main + (255,), outline=c_dark + (255,))
        draw.ellipse((10, 12, 14, 16), fill=c_dark + (255,))
        draw.ellipse((18, 12, 22, 16), fill=c_dark + (255,))
        draw.polygon([(8, 7), (12, 3), (16, 7), (20, 3), (24, 7)], fill=c_hi + (255,))

    # Subtle painterly grain on opaque pixels
    for y in range(32):
        for x in range(32):
            r, g, b, a = px[x, y]
            if a > 200:
                j = rng.randint(-9, 9)
                px[x, y] = (max(0, min(255, r + j)), max(0, min(255, g + j)), max(0, min(255, b + j)), a)

    path.parent.mkdir(parents=True, exist_ok=True)
    img.save(path)


def draw_tile(path: Path, seed: str, base: tuple[int, int, int], dark: tuple[int, int, int], accent: tuple[int, int, int], pattern: str):
    rng = random.Random(seed)
    img = Image.new("RGBA", (64, 64), base + (255,))
    px = img.load()
    for y in range(64):
        for x in range(64):
            t = 0.25 + 0.35 * math.sin(x * 0.25) * math.cos(y * 0.25)
            col = _noise_px(rng, base, dark, max(0.0, min(1.0, t)))
            if pattern == "fur" and (x + y * 3) % 7 == 0:
                col = _noise_px(rng, accent, dark, 0.3)
            elif pattern == "plate" and (x % 16 == 0 or y % 16 == 0):
                col = dark
            elif pattern == "glow" and 18 <= x <= 46 and 18 <= y <= 46:
                d = math.hypot(x - 32, y - 32) / 22.0
                if d < 1.0:
                    col = _noise_px(rng, accent, base, d)
            elif pattern == "wood" and (y % 8 == 0 or (x % 32 == 0 and (y // 8) % 2 == 0)):
                col = dark
            px[x, y] = col + (255,)
    path.parent.mkdir(parents=True, exist_ok=True)
    img.save(path)


def draw_modicon(path: Path):
    """Crisp 480x480 painterly emblem matching Vintage Story sister mods (crossed fang & anvil crest)."""
    img = Image.new("RGBA", (480, 480), (24, 21, 19, 255))
    draw = ImageDraw.Draw(img)
    # Warm stone & brass shield frame
    draw.rounded_rectangle((22, 22, 458, 458), radius=42, fill=(38, 30, 26, 255), outline=(196, 152, 74, 255), width=12)
    draw.rounded_rectangle((42, 42, 438, 438), radius=30, fill=(30, 24, 22, 255), outline=(112, 82, 44, 255), width=5)
    # Glowing forge hearth radial halo
    for r in range(155, 10, -5):
        t = r / 155.0
        col = (int(232 * (1 - t) + 34 * t), int(126 * (1 - t) + 26 * t), int(48 * (1 - t) + 22 * t), 255)
        draw.ellipse((240 - r, 230 - r, 240 + r, 230 + r), fill=col)
    # Crossed ivory beast fangs
    draw.polygon([(115, 118), (154, 104), (242, 226), (344, 344), (308, 356), (206, 252)], fill=(238, 226, 198, 255), outline=(92, 68, 42, 255))
    draw.polygon([(365, 118), (326, 104), (238, 226), (136, 344), (172, 356), (274, 252)], fill=(238, 226, 198, 255), outline=(92, 68, 42, 255))
    # Forged iron anvil silhouette at center-bottom
    draw.polygon([(140, 265), (340, 265), (376, 290), (310, 312), (288, 354), (326, 384), (154, 384), (192, 354), (170, 312), (112, 290)], fill=(78, 84, 92, 255), outline=(228, 196, 128, 255))
    # Glowing resonance crown diamond above anvil
    draw.polygon([(240, 88), (288, 152), (240, 216), (192, 152)], fill=(86, 236, 226, 255), outline=(244, 212, 124, 255))
    draw.polygon([(240, 112), (266, 152), (240, 192), (214, 152)], fill=(198, 255, 250, 255))
    img.convert("RGB").save(path)


MATERIALS = {
    "bear": [
        ("thickhide", "Ursine Thick Hide", "hide", (112, 74, 48), (54, 34, 20), (156, 112, 78), False),
        ("sinew", "Ursine Heavy Sinew", "sinew", (196, 154, 124), (108, 66, 52), (234, 204, 178), False),
        ("ridgeclaw", "Ursine Ridge-Claw", "claw", (166, 152, 132), (62, 54, 46), (226, 216, 196), False),
        ("fang", "Ursine Great Fang", "fang", (232, 220, 194), (118, 98, 72), (252, 248, 234), False),
        ("tallowgland", "Ursine Winter Tallow-Gland", "organ", (222, 176, 86), (124, 82, 28), (252, 224, 146), False),
        ("marrow", "Ursine Hearth Marrow", "organ", (198, 84, 62), (96, 32, 24), (244, 148, 118), False),
        ("skullplate", "Ursine Apex Skull-Plate", "skull", (218, 204, 178), (94, 82, 66), (248, 238, 212), True),
        ("crownpelt", "Ursine Gold-Crown Pelt", "hide", (184, 136, 66), (82, 52, 22), (248, 214, 122), True),
    ],
    "canid": [
        ("pelt", "Packhunter Pelt", "hide", (132, 128, 124), (58, 56, 54), (186, 182, 176), False),
        ("packsinew", "Packhunter Sinew", "sinew", (202, 168, 142), (112, 78, 62), (238, 216, 196), False),
        ("dewclaw", "Canid Dewclaw", "claw", (142, 134, 126), (52, 48, 44), (206, 198, 188), False),
        ("alphafang", "Alpha Wolf Fang", "fang", (236, 228, 208), (112, 102, 86), (255, 252, 242), False),
        ("howlsac", "Howling Throat-Sac", "organ", (176, 88, 96), (86, 32, 42), (232, 148, 156), False),
        ("ribplate", "Alpha Rib-Plate", "plate", (198, 186, 166), (88, 78, 64), (236, 228, 212), False),
        ("alphamantle", "Alpha Silver-Crown Mantle", "hide", (166, 182, 196), (68, 78, 92), (228, 238, 248), True),
    ],
    "ungulate": [
        ("primehide", "Monarch Prime Hide", "hide", (148, 104, 68), (72, 48, 28), (196, 152, 108), False),
        ("ironhoof", "Ironclad Hoof", "plate", (96, 88, 82), (42, 38, 36), (146, 138, 132), False),
        ("marrow", "Great Ungulate Marrow", "organ", (212, 132, 92), (112, 58, 36), (248, 186, 144), False),
        ("boartusk", "Boar War-Tusk", "fang", (226, 214, 184), (114, 96, 68), (250, 244, 224), False),
        ("bristleplate", "Boar Bristle-Plate", "plate", (118, 94, 74), (52, 38, 28), (168, 138, 112), False),
        ("ramhorn", "Bighorn Spiral Horn", "horn", (164, 136, 98), (76, 58, 36), (218, 192, 148), True),
        ("crownantler", "Monarch Crown Antler", "horn", (206, 184, 136), (98, 82, 52), (246, 230, 184), True),
        ("monarchheart", "Monarch Heartstone", "gem", (212, 72, 68), (104, 24, 26), (254, 158, 132), False),
    ],
    "horror": [
        ("carapace", "Rust-Forged Carapace", "plate", (118, 82, 62), (48, 32, 24), (174, 126, 94), False),
        ("sinew", "Twisted Horror Sinew", "sinew", (102, 86, 98), (44, 34, 46), (156, 136, 152), False),
        ("bonebolt", "Bowtorn Bone-Bolt", "claw", (188, 178, 158), (82, 74, 62), (232, 224, 206), False),
        ("resonator", "Bell Resonator Shard", "gem", (92, 184, 178), (34, 86, 88), (166, 246, 238), False),
        ("ichor", "Nightmare Ichor Gland", "organ", (96, 62, 124), (42, 22, 62), (168, 122, 214), False),
        ("sawblade", "Locust Bronze Sawblade", "plate", (176, 126, 66), (78, 52, 24), (232, 184, 108), False),
        ("gearheart", "Temporal Gear-Heart", "skull", (112, 196, 184), (42, 92, 86), (192, 252, 242), True),
        ("coregem", "Abyssal Temporal Core-Gem", "gem", (76, 228, 214), (24, 104, 108), (186, 255, 250), False),
    ],
}

UPGRADES = [
    ("armorsphere", "bone", "Bone Armor Sphere", "sphere", (212, 198, 168), (96, 84, 64), (248, 240, 216)),
    ("armorsphere", "marrow", "Marrow Armor Sphere", "sphere", (218, 114, 72), (108, 42, 24), (254, 182, 132)),
    ("armorsphere", "crown", "Gold-Crown Armor Sphere", "sphere", (236, 192, 76), (124, 84, 22), (255, 242, 168)),
    ("jewel", "beastslayer", "Beast-Slayer Trophy Jewel", "gem", (222, 92, 66), (108, 34, 24), (254, 168, 136)),
    ("jewel", "horrorsbane", "Horror's Bane Resonance Jewel", "gem", (72, 218, 208), (24, 98, 96), (178, 254, 248)),
    ("jewel", "frostguard", "Frostguard Winter Jewel", "gem", (128, 196, 242), (48, 92, 138), (212, 242, 255)),
    ("snare", "rope", "Hunter's Capture Snare", "sinew", (184, 146, 94), (86, 62, 34), (236, 206, 152)),
    ("bait", "sedative", "Sedative Hunt Bait", "organ", (134, 186, 128), (52, 88, 54), (208, 248, 196)),
    ("bomb", "barrel", "Hunter's Blast Barrel", "sphere", (196, 86, 44), (78, 32, 22), (255, 196, 86)),
    ("bomb", "concussive", "Concussive Flash-Charge", "gem", (218, 228, 204), (92, 102, 84), (255, 255, 236)),
]


def write_json(path: Path, obj):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(obj, indent=2) + "\n", encoding="utf-8", newline="\n")


def main():
    lang: dict[str, str] = {
        "tabname-fangforge": "Fang & Forge",
        "item-falx-ursine": "Ursine Fang-Falx",
        "item-falx-rustbane": "Rust-Bane Horror Falx",
        "item-spear-canid": "Packhunter Fang-Spear",
        "item-armor-head-ursine": "Ursine Warplate Helm",
        "item-armor-body-ursine": "Ursine Warplate Cuirass",
        "item-armor-legs-ursine": "Ursine Warplate Greaves",
        "block-trophyblock-ursine": "Ursine Hearth Trophy",
        "block-trophyblock-antler": "Monarch Antler Pedestal",
        "block-trophyblock-horrorward": "Horror-Brass Ward Lantern",
    }

    # 1. Material icons & itemtypes
    for group, rows in MATERIALS.items():
        states = []
        trophy_states = []
        for code, title, shape, cm, cd, ch, is_trophy in rows:
            states.append(code)
            if is_trophy:
                trophy_states.append(f"{group}-{code}")
            lang[f"item-{group}-{code}"] = title
            draw_icon(ASSETS / "textures" / "item" / "materials" / f"{group}-{code}.png", f"ff_{group}_{code}", shape, cm, cd, ch)

        item_doc = {
            "code": group,
            "maxstacksize": 64,
            "variantgroups": [{"code": "part", "states": states}],
            "textures": {"all": {"base": f"fangforge:item/materials/{group}-{{part}}"}},
            "creativeinventory": {"general": ["*"], "items": ["*"], "fangforge": ["*"]},
        }
        if trophy_states:
            item_doc["behaviorsByType"] = {
                "@.*(" + "|".join(s.split("-", 1)[1] for s in trophy_states) + ")$": [{"name": "fangforgetrophy"}]
            }
        write_json(ASSETS / "itemtypes" / "materials" / f"{group}.json", item_doc)

    # 2. Armor Spheres & Trophy Jewels
    sphere_states = [r[1] for r in UPGRADES if r[0] == "armorsphere"]
    jewel_states = [r[1] for r in UPGRADES if r[0] == "jewel"]
    for prefix, code, title, shape, cm, cd, ch in UPGRADES:
        lang[f"item-{prefix}-{code}"] = title
        draw_icon(ASSETS / "textures" / "item" / "upgrades" / f"{prefix}-{code}.png", f"ff_{prefix}_{code}", shape, cm, cd, ch)

    write_json(ASSETS / "itemtypes" / "materials" / "armorsphere.json", {
        "code": "armorsphere",
        "maxstacksize": 32,
        "variantgroups": [{"code": "tier", "states": sphere_states}],
        "textures": {"all": {"base": "fangforge:item/upgrades/armorsphere-{tier}"}},
        "creativeinventory": {"general": ["*"], "items": ["*"], "fangforge": ["*"]},
    })
    write_json(ASSETS / "itemtypes" / "materials" / "jewel.json", {
        "code": "jewel",
        "maxstacksize": 16,
        "variantgroups": [{"code": "trait", "states": jewel_states}],
        "textures": {"all": {"base": "fangforge:item/upgrades/jewel-{trait}"}},
        "creativeinventory": {"general": ["*"], "items": ["*"], "fangforge": ["*"]},
    })
    write_json(ASSETS / "itemtypes" / "materials" / "capturegear.json", {
        "code": "snare",
        "maxstacksize": 16,
        "variantgroups": [{"code": "kind", "states": ["rope"]}],
        "textures": {"all": {"base": "fangforge:item/upgrades/snare-{kind}"}},
        "creativeinventory": {"general": ["*"], "items": ["*"], "tools": ["*"], "fangforge": ["*"]},
    })
    write_json(ASSETS / "itemtypes" / "materials" / "capturebait.json", {
        "code": "bait",
        "maxstacksize": 16,
        "variantgroups": [{"code": "kind", "states": ["sedative"]}],
        "textures": {"all": {"base": "fangforge:item/upgrades/bait-{kind}"}},
        "creativeinventory": {"general": ["*"], "items": ["*"], "tools": ["*"], "fangforge": ["*"]},
    })
    write_json(ASSETS / "itemtypes" / "weapons" / "ordnance.json", {
        "code": "bomb",
        "class": "ItemHunterBomb",
        "maxstacksize": 16,
        "variantgroups": [{"code": "kind", "states": ["barrel", "concussive"]}],
        "textures": {"all": {"base": "fangforge:item/upgrades/bomb-{kind}"}},
        "creativeinventory": {"general": ["*"], "items": ["*"], "tools": ["*"], "fangforge": ["*"]},
    })

    # 3. Custom textures for weapons, armor, trophy blocks + modicon.png
    draw_tile(ASSETS / "textures" / "item" / "weapons" / "ursine-blade.png", "w_ursine", (196, 184, 158), (82, 70, 54), (236, 224, 194), "plate")
    draw_tile(ASSETS / "textures" / "item" / "weapons" / "rustbane-blade.png", "w_rustbane", (84, 178, 172), (34, 72, 76), (176, 250, 242), "glow")
    draw_tile(ASSETS / "textures" / "item" / "weapons" / "canid-spear.png", "w_canid", (214, 206, 192), (76, 72, 68), (248, 244, 232), "plate")
    draw_tile(ASSETS / "textures" / "entity" / "armor" / "ursine.png", "a_ursine", (118, 78, 48), (52, 34, 22), (218, 188, 134), "fur")
    draw_tile(ASSETS / "textures" / "block" / "trophy-ursine.png", "b_ursine", (112, 72, 46), (52, 34, 22), (224, 186, 118), "fur")
    draw_tile(ASSETS / "textures" / "block" / "trophy-antler.png", "b_antler", (138, 106, 68), (64, 46, 28), (236, 218, 172), "wood")
    draw_tile(ASSETS / "textures" / "block" / "trophy-horrorward.png", "b_ward", (68, 62, 58), (32, 28, 26), (92, 242, 232), "glow")
    if not (ROOT / "docs" / "media" / "fangforge-emblem.png").is_file():
        draw_modicon(ROOT / "modicon.png")

    # 4. Weapons (Falx + Spear)
    write_json(ASSETS / "itemtypes" / "weapons" / "hunterblade.json", {
        "code": "falx",
        "tags": ["weapon", "weapon-melee", "weapon-sword", "tool-sword"],
        "damagedby": ["blockbreaking", "attacking"],
        "tool": "sword",
        "variantgroups": [{"code": "branch", "states": ["ursine", "rustbane"]}],
        "behaviors": [{"name": "fangforgeweapon"}],
        "shape": {"base": "game:item/tool/blade/falx"},
        "texturesByType": {
            "falx-ursine": {
                "falxstring": {"base": "game:block/cloth/burlap/string"},
                "thongs": {"base": "game:block/cloth/leather/longstiches"},
                "woodguard": {"base": "game:block/wood/debarked/aged"},
                "handle": {"base": "game:block/wood/debarked/aged"},
                "falxblade": {"base": "fangforge:item/weapons/ursine-blade"},
                "cloth": {"base": "game:block/transparent"},
                "handguard": {"base": "game:block/metal/sheet/iron1"},
                "spinerivet": {"base": "game:block/metal/sheet/iron1"},
                "pips": {"base": "game:block/transparent"},
            },
            "falx-rustbane": {
                "falxstring": {"base": "game:block/transparent"},
                "thongs": {"base": "game:block/transparent"},
                "woodguard": {"base": "game:block/transparent"},
                "handle": {"base": "game:block/wood/debarked/veryaged"},
                "falxblade": {"base": "fangforge:item/weapons/rustbane-blade"},
                "cloth": {"base": "game:block/transparent"},
                "handguard": {"base": "game:block/metal/sheet/brass1"},
                "spinerivet": {"base": "game:block/metal/sheet/brass1"},
                "pips": {"base": "game:block/transparent"},
            },
        },
        "heldTpHitAnimation": "falxhit",
        "attackRange": 2.75,
        "attackpowerbytype": {"falx-ursine": 4.6, "falx-rustbane": 4.8},
        "durabilitybytype": {"falx-ursine": 460, "falx-rustbane": 480},
        "tooltierbytype": {"falx-ursine": 3, "falx-rustbane": 3},
        "creativeinventory": {"general": ["*"], "items": ["*"], "tools": ["*"], "fangforge": ["*"]},
        "attributes": {"heldItemPitchFollow": 0.9},
        "guiTransform": {"translation": {"x": 0, "y": 0, "z": 0}, "rotation": {"x": -89, "y": 47, "z": 33}, "origin": {"x": 0.37, "y": 0, "z": 0.48}, "scale": 1.48},
        "fpHandTransform": {"translation": {"x": -0.2, "y": -0.2, "z": 0.3}, "rotation": {"x": -18, "y": 15, "z": 90}, "scale": 2.45},
        "tpHandTransform": {"translation": {"x": -0.77, "y": 0.02, "z": -0.57}, "rotation": {"x": -90, "y": 0, "z": -10}, "origin": {"x": 0.5, "y": 0, "z": 0.5}, "scale": 0.9},
    })

    write_json(ASSETS / "itemtypes" / "weapons" / "hunterspear.json", {
        "code": "spear",
        "class": "ItemSpear",
        "tags": ["weapon", "weapon-melee", "weapon-spear"],
        "damagedby": ["attacking"],
        "tool": "spear",
        "variantgroups": [{"code": "branch", "states": ["canid"]}],
        "behaviors": [{"name": "AnimationAuthoritative"}, {"name": "fangforgeweapon"}],
        "shape": {"base": "game:item/tool/spear/metal-iron"},
        "textures": {"ingot": {"base": "fangforge:item/weapons/canid-spear"}},
        "heldTpIdleAnimation": "spearidle",
        "heldRightReadyAnimation": "spearidle",
        "heldTpHitAnimation": "spearhit",
        "attackRange": 3.6,
        "attackpower": 4.4,
        "durability": 420,
        "tooltier": 3,
        "creativeinventory": {"general": ["*"], "items": ["*"], "tools": ["*"], "fangforge": ["*"]},
        "attributes": {"heldItemPitchFollow": 1, "damage": 6.5, "spearEntityCode": "game:spear-generic-iron"},
        "guiTransform": {"translation": {"x": 0, "y": 0, "z": 0}, "rotation": {"x": -48, "y": 40, "z": -38}, "origin": {"x": 0.5, "y": 0.5, "z": 0.5}, "scale": 1.15},
    })

    # 5. Ursine Warplate 3-Piece Armor Set
    write_json(ASSETS / "itemtypes" / "armor" / "ursine.json", {
        "code": "armor",
        "heldTpIdleAnimation": "holdunderarm",
        "variantgroups": [
            {"code": "bodypart", "states": ["head", "body", "legs"]},
            {"code": "set", "states": ["ursine"]},
        ],
        "shapeByType": {"armor-*": {"base": "game:entity/humanoid/seraph/armor/hide/bear/{bodypart}"}},
        "texturesByType": {
            "*": {
                "seraph": {"base": "game:block/transparent"},
                "material": {"base": "fangforge:entity/armor/ursine"},
            }
        },
        "behaviors": [{"name": "Wearable"}, {"name": "fangforgearmor"}],
        "attributes": {
            "visibleDamageEffect": True,
            "footStepSound": "game:wearable/leather*",
            "clothesCategoryByType": {
                "armor-head-*": "armorhead",
                "armor-body-*": "armorbody",
                "armor-legs-*": "armorlegs",
            },
            "warmth": 2.5,
            "attachableToEntity": {
                "texturePrefixCode": "fangforge-armor-{bodypart}-{set}",
                "categoryCodeByType": {
                    "armor-head-*": "armorhead",
                    "armor-body-*": "armorbody",
                    "armor-legs-*": "armorlegs",
                },
            },
            "protectionModifiers": {
                "protectionTier": 3,
                "relativeProtection": 0.82,
                "flatDamageReduction": 1.1,
                "perTierRelativeProtectionLoss": [0.02, 0.08],
                "perTierFlatDamageReductionLoss": [0.02, 0.08],
            },
            "statModifiers": {
                "rangedWeaponsAcc": -0.02,
                "healingeffectivness": -0.05,
                "hungerrate": 0.04,
                "walkSpeed": -0.02,
            },
        },
        "storageFlags": 128,
        "creativeinventory": {"general": ["*"], "items": ["*"], "clothing": ["*"], "fangforge": ["*"]},
        "renderAlphaTest": 0.25,
        "durability": 750,
        "tpHandTransformByType": {
            "armor-head-*": {"translation": {"x": -0.82, "y": -2.2, "z": -0.5}, "rotation": {"x": 18, "y": 169, "z": 30}, "origin": {"x": 0.5, "y": 1.7, "z": 0.5}, "scale": 0.64},
            "armor-body-*": {"translation": {"x": -1, "y": -1.9, "z": -0.5}, "rotation": {"x": 97, "y": -168, "z": 94}, "origin": {"x": 0.5, "y": 1.5, "z": 0.5}, "scale": 0.67},
            "armor-legs-*": {"translation": {"x": -0.7, "y": -0.6, "z": -0.4}, "rotation": {"x": 95, "y": -20, "z": -91}, "origin": {"x": 0.5, "y": 0.7, "z": 0.5}, "scale": 0.74},
        },
        "guiTransformByType": {
            "armor-head-*": {"translation": {"x": 0, "y": 0, "z": 0}, "rotation": {"x": -26, "y": -46, "z": -180}, "origin": {"x": 0.6, "y": 1.72, "z": 0.5}, "scale": 2},
            "armor-body-*": {"translation": {"x": 3, "y": 0, "z": 0}, "rotation": {"x": -26, "y": -46, "z": -180}, "origin": {"x": 0.5, "y": 1.11, "z": 0.5}, "scale": 1.37},
            "armor-legs-*": {"translation": {"x": 1, "y": 0, "z": 0}, "rotation": {"x": -26, "y": -46, "z": -180}, "origin": {"x": 0.5, "y": 0.37, "z": 0.53}, "scale": 2.14},
        },
    })

    # 6. Placeable Trophy & Resonant Building Blocks
    write_json(ASSETS / "blocktypes" / "trophyblock.json", {
        "code": "trophyblock",
        "variantgroups": [{"code": "kind", "states": ["ursine", "antler", "horrorward"]}],
        "drawtype": "Cube",
        "blockmaterial": "Wood",
        "resistance": 2.5,
        "lightAbsorption": 99,
        "lightHsvByType": {
            "trophyblock-horrorward": [18, 4, 15],
            "*": [0, 0, 0],
        },
        "textures": {
            "all": {"base": "fangforge:block/trophy-{kind}"},
        },
        "creativeinventory": {"general": ["*"], "decorative": ["*"], "fangforge": ["*"]},
        "sounds": {"place": "game:block/planks", "hit": "game:block/planks", "break": "game:block/planks"},
    })

    # 7. Crafting, Upgrade & Socketing Grid Recipes
    recipes = [
        # Armor Spheres
        {
            "ingredientPattern": " B ,BMB, B ",
            "ingredients": {
                "B": {"type": "item", "code": "game:bone", "quantity": 1},
                "M": {"type": "item", "code": "fangforge:bear-marrow", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "item", "code": "fangforge:armorsphere-bone", "quantity": 2},
        },
        {
            "ingredientPattern": " Q ,QMQ, Q ",
            "ingredients": {
                "Q": {"type": "item", "code": "game:clearquartz", "quantity": 1},
                "M": {"type": "item", "code": "fangforge:ungulate-marrow", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "item", "code": "fangforge:armorsphere-marrow", "quantity": 2},
        },
        # Trophy Jewels
        {
            "ingredientPattern": " F ,FQF, F ",
            "ingredients": {
                "F": {"type": "item", "code": "fangforge:canid-alphafang", "quantity": 1},
                "Q": {"type": "item", "code": "game:clearquartz", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "item", "code": "fangforge:jewel-beastslayer", "quantity": 1},
        },
        {
            "ingredientPattern": " R ,RQR, R ",
            "ingredients": {
                "R": {"type": "item", "code": "fangforge:horror-resonator", "quantity": 1},
                "Q": {"type": "item", "code": "game:clearquartz", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "item", "code": "fangforge:jewel-horrorsbane", "quantity": 1},
        },
        {
            "ingredientPattern": " G ,GQG, G ",
            "ingredients": {
                "G": {"type": "item", "code": "fangforge:bear-tallowgland", "quantity": 1},
                "Q": {"type": "item", "code": "game:clearquartz", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "item", "code": "fangforge:jewel-frostguard", "quantity": 1},
        },
        # Ursine Warplate Armor Set (Head / Body / Legs)
        {
            "ingredientPattern": "HHH,CSC",
            "ingredients": {
                "H": {"type": "item", "code": "fangforge:bear-thickhide", "quantity": 1},
                "C": {"type": "item", "code": "fangforge:bear-ridgeclaw", "quantity": 1},
                "S": {"type": "item", "code": "fangforge:bear-sinew", "quantity": 1},
            },
            "width": 3, "height": 2,
            "output": {"type": "item", "code": "fangforge:armor-head-ursine", "quantity": 1},
        },
        {
            "ingredientPattern": "HCH,HSH,HHH",
            "ingredients": {
                "H": {"type": "item", "code": "fangforge:bear-thickhide", "quantity": 1},
                "C": {"type": "item", "code": "fangforge:bear-ridgeclaw", "quantity": 1},
                "S": {"type": "item", "code": "fangforge:bear-sinew", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "item", "code": "fangforge:armor-body-ursine", "quantity": 1},
        },
        {
            "ingredientPattern": "HSH,H H,C C",
            "ingredients": {
                "H": {"type": "item", "code": "fangforge:bear-thickhide", "quantity": 1},
                "C": {"type": "item", "code": "fangforge:bear-ridgeclaw", "quantity": 1},
                "S": {"type": "item", "code": "fangforge:bear-sinew", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "item", "code": "fangforge:armor-legs-ursine", "quantity": 1},
        },
        # Weapons
        {
            "ingredientPattern": " FC,FSC, S ",
            "ingredients": {
                "F": {"type": "item", "code": "fangforge:bear-fang", "quantity": 1},
                "C": {"type": "item", "code": "fangforge:bear-ridgeclaw", "quantity": 1},
                "S": {"type": "item", "code": "fangforge:bear-sinew", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "item", "code": "fangforge:falx-ursine", "quantity": 1},
        },
        {
            "ingredientPattern": " CR,CSR, S ",
            "ingredients": {
                "C": {"type": "item", "code": "fangforge:horror-carapace", "quantity": 1},
                "R": {"type": "item", "code": "fangforge:horror-resonator", "quantity": 1},
                "S": {"type": "item", "code": "fangforge:horror-sinew", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "item", "code": "fangforge:falx-rustbane", "quantity": 1},
        },
        {
            "ingredientPattern": "  F, S ,W  ",
            "ingredients": {
                "F": {"type": "item", "code": "fangforge:canid-alphafang", "quantity": 1},
                "S": {"type": "item", "code": "fangforge:canid-packsinew", "quantity": 1},
                "W": {"type": "item", "code": "game:stick", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "item", "code": "fangforge:spear-canid", "quantity": 1},
        },
        # Live Shapeless Upgrade & Jewel Socket Recipes (processed by CollectibleBehaviorFangWeapon / FangArmor!)
        {
            "ingredientPattern": "AS",
            "shapeless": True,
            "ingredients": {
                "A": {"type": "item", "code": "fangforge:armor-*-ursine", "name": "part"},
                "S": {"type": "item", "code": "fangforge:armorsphere-*"},
            },
            "width": 2, "height": 1,
            "output": {"type": "item", "code": "fangforge:armor-{part}-ursine", "quantity": 1},
        },
        {
            "ingredientPattern": "WS",
            "shapeless": True,
            "ingredients": {
                "W": {"type": "item", "code": "fangforge:falx-*", "name": "branch"},
                "S": {"type": "item", "code": "fangforge:armorsphere-*"},
            },
            "width": 2, "height": 1,
            "output": {"type": "item", "code": "fangforge:falx-{branch}", "quantity": 1},
        },
        {
            "ingredientPattern": "WJ",
            "shapeless": True,
            "ingredients": {
                "W": {"type": "item", "code": "fangforge:falx-*", "name": "branch"},
                "J": {"type": "item", "code": "fangforge:jewel-*"},
            },
            "width": 2, "height": 1,
            "output": {"type": "item", "code": "fangforge:falx-{branch}", "quantity": 1},
        },
        {
            "ingredientPattern": "WS",
            "shapeless": True,
            "ingredients": {
                "W": {"type": "item", "code": "fangforge:spear-*", "name": "branch"},
                "S": {"type": "item", "code": "fangforge:armorsphere-*"},
            },
            "width": 2, "height": 1,
            "output": {"type": "item", "code": "fangforge:spear-{branch}", "quantity": 1},
        },
        {
            "ingredientPattern": "WJ",
            "shapeless": True,
            "ingredients": {
                "W": {"type": "item", "code": "fangforge:spear-*", "name": "branch"},
                "J": {"type": "item", "code": "fangforge:jewel-*"},
            },
            "width": 2, "height": 1,
            "output": {"type": "item", "code": "fangforge:spear-{branch}", "quantity": 1},
        },
        # Monster Hunter Explosive & Mechanical Ordnance (Zero Player Magic!)
        {
            "ingredientPattern": " P ,BTB, P ",
            "ingredients": {
                "P": {"type": "item", "code": "game:plank-*", "quantity": 1},
                "B": {"type": "item", "code": "game:blastingpowder", "quantity": 1},
                "T": {"type": "item", "code": "fangforge:bear-tallowgland", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "item", "code": "fangforge:bomb-barrel", "quantity": 2},
        },
        {
            "ingredientPattern": " R ,BHB, R ",
            "ingredients": {
                "R": {"type": "item", "code": "fangforge:horror-resonator", "quantity": 1},
                "B": {"type": "item", "code": "game:blastingpowder", "quantity": 1},
                "H": {"type": "item", "code": "fangforge:canid-howlsac", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "item", "code": "fangforge:bomb-concussive", "quantity": 2},
        },
        # Capture Gear (use on Limping <= 28% HP wild creatures!)
        {
            "ingredientPattern": " S ,RCR, S ",
            "ingredients": {
                "S": {"type": "item", "code": "fangforge:canid-packsinew", "quantity": 1},
                "R": {"type": "item", "code": "game:rope", "quantity": 1},
                "C": {"type": "item", "code": "fangforge:bear-ridgeclaw", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "item", "code": "fangforge:snare-rope", "quantity": 2},
        },
        {
            "ingredientPattern": " F ,HGH, F ",
            "ingredients": {
                "F": {"type": "block", "code": "game:flower-*-free", "quantity": 1},
                "H": {"type": "item", "code": "game:honeycomb", "quantity": 1},
                "G": {"type": "item", "code": "fangforge:bear-tallowgland", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "item", "code": "fangforge:bait-sedative", "quantity": 2},
        },
        # Trophy & Building Blocks
        {
            "ingredientPattern": "HHH,HPH,WWW",
            "ingredients": {
                "H": {"type": "item", "code": "fangforge:bear-thickhide", "quantity": 1},
                "P": {"type": "item", "code": "fangforge:bear-fang", "quantity": 1},
                "W": {"type": "item", "code": "game:plank-*", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "block", "code": "fangforge:trophyblock-ursine", "quantity": 2},
        },
        {
            "ingredientPattern": "A A,WWW,WWW",
            "ingredients": {
                "A": {"type": "item", "code": "fangforge:ungulate-ramhorn", "quantity": 1},
                "W": {"type": "item", "code": "game:plank-*", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "block", "code": "fangforge:trophyblock-antler", "quantity": 2},
        },
        {
            "ingredientPattern": "CRC,RQR,CRC",
            "ingredients": {
                "C": {"type": "item", "code": "fangforge:horror-carapace", "quantity": 1},
                "R": {"type": "item", "code": "fangforge:horror-resonator", "quantity": 1},
                "Q": {"type": "item", "code": "game:clearquartz", "quantity": 1},
            },
            "width": 3, "height": 3,
            "output": {"type": "block", "code": "fangforge:trophyblock-horrorward", "quantity": 2},
        },
    ]
    write_json(ASSETS / "recipes" / "grid" / "fangforge.json", recipes)
    write_json(ASSETS / "lang" / "en.json", lang)
    print(f"FANGFORGE_ASSETS_OK: {sum(len(v) for v in MATERIALS.values())} materials, {len(UPGRADES)} spheres/jewels, 3 weapons, 3 armor pcs, 3 trophy blocks, {len(recipes)} recipes")


if __name__ == "__main__":
    main()
