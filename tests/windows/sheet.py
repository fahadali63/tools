"""Prints small copies of the screenshots into the build log, so they can be looked at without downloading anything."""
import base64, io, pathlib, sys
from PIL import Image

for file in sorted(pathlib.Path(sys.argv[1]).glob("*.png")):
    picture = Image.open(file).convert("RGB")
    picture.thumbnail((1100, 1100))
    out = io.BytesIO()
    picture.save(out, "WEBP", quality=70)
    text = base64.b64encode(out.getvalue()).decode()
    print(f"PICTURE {file.stem}")
    for i in range(0, len(text), 4000):
        print(f"DATA {text[i:i + 4000]}")
