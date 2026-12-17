"""Tile preview sheets into one contact image: python3 make_contact.py out.png Name1 Name2 ..."""
import os, sys
from PIL import Image
D = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'previews', 'sheets')
out, names = sys.argv[1], sys.argv[2:]
ims = [Image.open(os.path.join(D, n + '_sheet.png')) for n in names]
w = max(i.width for i in ims)
sheet = Image.new('RGB', (w, sum(i.height for i in ims)))
y = 0
for i in ims:
    sheet.paste(i, (0, y))
    y += i.height
sheet.save(out)
