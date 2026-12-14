"""Sample the offline renderer at 50 fps. No live cursor, UI or settings."""
from pathlib import Path
from tempfile import TemporaryDirectory
import subprocess
from PIL import Image

root = Path(__file__).resolve().parents[1]
out = root/"preview"
out.mkdir(exist_ok=True)
with TemporaryDirectory(dir=root,prefix="frames-") as tmp:
    subprocess.run([root/"BlackCatFishCursor.exe","--render-motion",tmp],check=True)
    frames = []
    for i in range(270):
        with Image.open(Path(tmp)/f"{i:03}.png") as sprite:
            l,t,r,b=sprite.getbbox()
            if min(l,t,sprite.width-r,sprite.height-b)<1:
                raise ValueError(f"Clipped frame {i}: {l,t,r,b}")
            frame=Image.new("RGB",(768,260),"#F5F5F7")
            frame.paste("#181A20",(384,0,768,260))
            for x in (0,384):
                frame.paste(sprite,(x,0),sprite)
            frames.append(frame)
    sample=Image.new("RGB",(768,260*18))
    for j in range(18):
        sample.paste(frames[15*j],(0,260*j))
    palette=sample.quantize(256)
    frames=[im.quantize(palette=palette,dither=Image.Dither.NONE) for im in frames]
    frames[0].save(out/"motion.gif",save_all=True,append_images=frames[1:],duration=20,loop=0,optimize=False)
    print("Rendered 270 frames in 5.4 s of simulation, all inside the viewport.")
