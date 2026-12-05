#!/usr/bin/env python3
"""The game's icon: a close-up of our own Queen model in a gold frame. Run from the project: python3 Tools/icon.py OUT.png"""
import sys
from PIL import Image, ImageDraw, ImageEnhance
N = 512
p = Image.open("docs/art-refs/blender/pieces/QueenBlack_front.png").convert("RGB")
box = (150, 0, 430, 280)                       # the crown, the face, the shoulders
im = ImageEnhance.Contrast(p.crop(box).resize((N, N), Image.LANCZOS)).enhance(1.15)
im = ImageEnhance.Brightness(im).enhance(1.12).convert("RGBA")
d = ImageDraw.Draw(im)
d.rounded_rectangle([7, 7, N - 8, N - 8], 72, outline=(60, 32, 20, 255), width=22)
d.rounded_rectangle([9, 9, N - 10, N - 10], 70, outline=(242, 180, 90, 255), width=13)
mask = Image.new("L", im.size, 0)
ImageDraw.Draw(mask).rounded_rectangle([0, 0, N - 1, N - 1], 78, fill=255)
im.putalpha(mask)
im.save(sys.argv[1])
