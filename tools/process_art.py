"""Rebuild all cursor artwork from the two original transparent sheets."""
from pathlib import Path
import json
import math
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "assets/sprites"
RAW = ROOT / "art/raw"
S = 16  # coordinates in 32-pixel design space
INK, WHITE, GOLD = "#1c181c", "#ffffff", "#ffbd38"
manifest = {}
L = Image.Resampling.LANCZOS


def canvas():
    return Image.new("RGBA", (32*S, 32*S))


def clean(tile, ring=None):
    """Keep the continuous ink silhouette, enclosing highlights, eyes and paws.
    Rebuild the outer white edge from signed distance, preserving eyelet holes.
    """
    px = np.asarray(tile)
    a = px[:, :, 3]
    ink = (px[:, :, :3].min(axis=2) < 180) & (a > 128)
    labels, _ = ndi.label(ink)
    main = labels == (1 + np.bincount(labels.ravel())[1:].argmax())
    solid = ndi.binary_fill_holes(main)
    rim = 25 if ring else 16
    d = ndi.distance_transform_edt(~solid)
    alpha = np.clip(rim + .5 - d, 0, 1)
    rgb = px[:, :, :3].copy()
    rgb[(d > 1.5) | (a < 128)] = 255
    if ring:
        yy, xx = np.indices(a.shape)
        radius = np.hypot(xx-ring[0], yy-ring[1])
        alpha *= np.clip(radius - 29, 0, 1)
        rgb[radius < 32] = (53, 26, 10)
    rgb[alpha == 0] = 0
    art = Image.fromarray(np.dstack([rgb, np.uint8(alpha*255)]))
    box = art.getbbox()
    pivot = None if not ring else (ring[0]+.5-box[0], ring[1]+.5-box[1])
    return art.crop(box), pivot


def place(im, item, cx, cy, h, angle=0):
    size = (round(item.width * h * S / item.height), round(h*S))
    tmp = item.resize(size, L)
    if angle:
        tmp = tmp.rotate(-angle, Image.Resampling.BICUBIC, expand=True)
    pos = (round(cx*S-tmp.width/2), round(cy*S-tmp.height/2))
    im.alpha_composite(tmp, pos)
    return pos, size


def dots(points):
    return [(round(x*S), round(y*S)) for x, y in points]


def line(im, pts, width, col):
    draw = ImageDraw.Draw(im)
    draw.line(dots(pts), fill=col, width=round(width*S), joint="curve")
    r = round(width*S/2)-1
    for x,y in dots(pts):
        draw.ellipse((x-r,y-r,x+r,y+r), fill=col)


def circle(im, x, y, r, fill, width=0):
    draw = ImageDraw.Draw(im)
    box = tuple(round(t*S) for t in (x-r,y-r,x+r,y+r))
    if width:
        draw.ellipse(box, outline=fill, width=round(width*S))
    else:
        draw.ellipse(box, fill=fill)


def poly(im, pts, col=INK, border=1.12):
    if border:
        line(im, pts+[pts[0]], 2*border, WHITE)
    ImageDraw.Draw(im).polygon(dots(pts), fill=col)


def pointer(im, pressed=False, small=False):
    b, c = (11.6,6.2) if small else (13,6.65)
    tri = [(3,3), (b,c), (c,b), (3,3)]
    poly(im,tri,WHITE,2.12)
    if not small:
        poly(im,[(5.55,5.55),(10,7.17),(7.17,10)],GOLD if pressed else (0,0,0,0),0)
    line(im, tri, 2.05, INK)


def emit(name, im, hot, anchor):
    out = im.resize((256,256), L)
    # Remove sub-visible ringing beyond the antialiased edge.
    out.paste((0,0,0,0), mask=out.getchannel("A").point(lambda a: 255 if a < 6 else 0))
    out.save(OUT / (name+".png"))
    manifest[name] = dict(zip(("hx","hy","anchorX","anchorY"),
                              [round(k/32, 8) for k in (*hot,*anchor)]))


def make_horizontal_fish(tile, ring_center):
    """Separate the dried fish body from its top nose ring, rotate it horizontal
    (head left, toasted back up, belly/fin down, tail right), and reattach the
    golden eyelet ring cleanly behind the top center of its dorsal back.
    """
    px = np.asarray(tile).copy()
    a = px[:, :, 3]
    rgb = px[:, :, :3]
    yy, xx = np.indices(a.shape)
    rx, ry = ring_center
    r_ring = np.hypot(xx - rx, yy - ry)

    is_dark = (rgb[:, :, 0] < 95) & (rgb[:, :, 1] < 60) & (rgb[:, :, 2] < 45) & (a > 128)
    is_white = (rgb.min(axis=2) > 200) | (a <= 128)
    is_color = (~is_dark) & (~is_white) & (r_ring > 88)
    clab, _ = ndi.label(is_color)
    counts = np.bincount(clab.ravel())
    fish_color = (clab > 0) & (counts[clab] > 300)
    dist_fish = ndi.distance_transform_edt(~fish_color)

    ink = (rgb.min(axis=2) < 180) & (a > 128)
    fish_ink = np.where(r_ring > 122, ink, dist_fish <= 15.5)
    flab, _ = ndi.label(fish_ink)
    fish_main = flab == (1 + np.bincount(flab.ravel())[1:].argmax())
    fish_solid = ndi.binary_fill_holes(fish_main)

    fish_rgba = px.copy()
    fish_rgba[(r_ring <= 122) & (~fish_color) & fish_solid] = (46, 20, 10, 255)
    fish_rgba[~fish_solid] = 0
    fish_v = Image.fromarray(fish_rgba)
    fish_v = fish_v.crop(fish_v.getbbox())
    snack, _ = clean(fish_v)

    fish_h = fish_v.rotate(90, expand=True)
    ring_crop = tile.crop((rx - 98, ry - 98, rx + 98, ry + 98))
    rpx = np.asarray(ring_crop).copy()
    ryy, rxx = np.indices((196, 196))
    rr = np.hypot(rxx - 98, ryy - 98)
    ring_mask = (rr <= 93.5) & (rr >= 30.5) & (rpx[:, :, 3] > 128) & (rpx[:, :, :3].min(axis=2) < 195)
    rpx[~ring_mask] = 0
    rdim = round(196 * 0.86)
    ring_im = Image.fromarray(rpx).resize((rdim, rdim), L)
    rc_local = rdim // 2

    fa = np.asarray(fish_h)[:, :, 3] > 128
    pad_top, pad_side = 160, 50
    comp = Image.new("RGBA", (fish_h.width + pad_side * 2, fish_h.height + pad_top + pad_side), (0, 0, 0, 0))
    attach_x = int(round(fish_h.width * 0.44))
    dorsal_y = int(np.where(fa[:, attach_x])[0].min())
    ring_cx = pad_side + attach_x
    ring_cy = pad_top + dorsal_y - 50
    comp.alpha_composite(ring_im, (ring_cx - rc_local, ring_cy - rc_local))
    comp.alpha_composite(fish_h, (pad_side, pad_top))

    cpx = np.asarray(comp)
    ca = cpx[:, :, 3]
    csolid = ndi.binary_fill_holes(ca > 128)
    d = ndi.distance_transform_edt(~csolid)
    alpha = np.clip(22.5 - d, 0, 1)
    crgb = cpx[:, :, :3].copy()
    crgb[(d > 1.5) | (ca < 128)] = 255
    cyy, cxx = np.indices(ca.shape)
    crad = np.hypot(cxx - ring_cx, cyy - ring_cy)
    hole_r = 25.0
    alpha *= np.clip(crad - hole_r, 0, 1)
    crgb[crad < hole_r + 3] = (53, 26, 10)
    crgb[alpha == 0] = 0
    art = Image.fromarray(np.dstack([crgb, np.uint8(alpha * 255)]))
    box = art.getbbox()
    pivot = (ring_cx + 0.5 - box[0], ring_cy + 0.5 - box[1])
    return art.crop(box), pivot, snack


def build():
    OUT.mkdir(exist_ok=True, parents=True)
    cats = Image.open(RAW / "cat_sheet.png").convert("RGBA")
    poses = [clean(cats.crop((x,y,x+512,y+512)))[0]
             for y in (0,512) for x in (0,512,1024)]
    idle, happy, paw, grab, surprised, mascot = poses
    fish = Image.open(RAW / "fish_sheet.png").convert("RGBA")

    # Horizontal dried fish charm (head left, toasted back up, eyelet ring on top dorsal center)
    horiz_fish, (ax, ay), snack = make_horizontal_fish(fish.crop((0, 0, 627, 1254)), (295, 175))
    im = canvas()
    (left, top), (w, h) = place(im, horiz_fish, 16, 16, 31 * horiz_fish.height / horiz_fish.width)
    pivot = ((left + ax * w / horiz_fish.width) / S, (top + ay * h / horiz_fish.height) / S)
    emit("dried_fish", im, pivot, pivot)

    # Vertical fishbone bonus charm
    bone, (bx, by) = clean(fish.crop((627, 0, 1254, 1254)), (957 - 627, 175))
    im = canvas()
    (left, top), (w, h) = place(im, bone, 16, 16, 31)
    pivot = ((left + bx * w / bone.width) / S, (top + by * h / bone.height) / S)
    emit("fish_bone", im, pivot, pivot)

    for name, cat in (("arrow",idle), ("arrow_click",happy)):
        im = canvas()
        place(im,cat,19.8,18.75,25.3)
        pointer(im,cat is happy)
        emit(name,im,(3,3),(18.6,29.7))
    for name, p in (("hand",paw), ("hand_click",grab)):
        im = canvas()
        place(im,p,16,16 if p is paw else 15,29 if p is paw else 27,0 if p is paw else -18)
        emit(name,im,(12,3.2),(19.1,28 if p is paw else 26))
    im = canvas()
    place(im, mascot,16,16,31)
    emit("person",im,(14.7,15),(14.7,29.6))
    Image.open(OUT/"person.png").save(OUT.parent/"app_icon.ico",
                                        sizes=[(n,n) for n in (16,32,48,64,256)])

    im = canvas()
    place(im,idle,19.6,19.2,24.6)
    # Hook of a hand-drawn question mark.
    pts = [(7.8+4.3*math.cos(t/20), 7.3+4.1*math.sin(t/20))
           for t in range(-61,19)] + [(8.1,12.6),(8.1,13.5)]
    for c,w in [(WHITE,5.1),(INK,2.9)]:
        line(im,pts,w,c)
        circle(im,8.1,17.8,w*.5+.3,c)
    circle(im,8.1,17.8,1.15,GOLD)
    emit("help",im,(4,7),(18.6,29.9))

    im = canvas()
    place(im,surprised,12.2,18.9,24.8)
    circle(im,23.4,8.5,8.15,WHITE)
    circle(im,23.4,8.5,7.05,"#de343f",2.45)
    line(im,[(19.4,12.5),(27.4,4.5)],2.55,"#de343f")
    emit("no",im,(16,16),(11,29.4))

    im = canvas()
    # Trace the chin so no cropped neck or tail is left below the peeking head.
    peek = idle.copy()
    y,x = np.indices((peek.height, peek.width))
    q = np.hypot((x-176)/160,(y-201)/130)
    p = np.array(peek)
    p[(y>206)&(q>1.0)] = (255,255,255,255)
    p[(y>206)&(q>1.1)] = (0,0,0,0)
    peek = Image.fromarray(p)
    peek = peek.crop(peek.getbbox())
    place(im,peek,23,24,13.4)
    for width,col in [(4.5,WHITE),(2.2,INK)]:
        line(im,[(10,4),(10,28)],width,col)
        for y in (3.6,28.4):
            m = 1 if y<16 else -1
            line(im,[(5,y),(8,y),(10,y+1*m),(12,y),(15,y)],width,col)
    emit("ibeam",im,(10,16),(21.7,29.8))

    for start in (False,True):
        for i in range(8):
            im = canvas()
            if start:
                cx, cy, r = 24,24,5.2
                place(im,idle,17.7,15.3,21.6)
                pointer(im,small=True)
            else:
                cx, cy, r = 16,16,12.4
                place(im,idle,16,16,20)
            a = i*45-60
            pts = [(cx+r*math.cos(math.radians(t)),cy+r*math.sin(math.radians(t)))
                   for t in range(a-292,a-16,3)]
            for w,c in [(4.45,WHITE),(2.8,INK),(1.55,GOLD)]:
                line(im,pts,w,c)
            place(im,snack,cx+r*math.cos(math.radians(a)),
                  cy+r*math.sin(math.radians(a)),8.8 if start else 10.6,a+180)
            emit(("appstarting_" if start else "wait_")+str(i), im,
                 (3,3) if start else (16,16), (15.5,25.6) if start else (15,24.5))

    im = canvas()
    for width,col in [(4.25,WHITE),(2.15,INK)]:
        for s in [-1,1]:
            line(im,[(16,16+s*4.2),(16,16+s*13.45)],width,col)
            line(im,[(16+s*4.2,16),(16+s*13.45,16)],width,col)
        circle(im,16,16,width*.5+.9,col)
    emit("crosshair",im,(16,16),(16,29))

    # Orthogonal and diagonal double arrows share the exact same geometry.
    head = [(0,-14),(5.7,-7.5),(1.75,-7.5)]
    single = head+[(1.75,12),(-1.75,12),(-1.75,-7.5),(-5.7,-7.5)]
    pair = head + [(1.75,7.5),(5.7,7.5),(0,14),(-5.7,7.5),(-1.75,7.5),
                   (-1.75,-7.5),(-5.7,-7.5)]
    for name,deg in [("sizens",0),("sizewe",90),("sizenwse",-45),
                     ("sizenesw",45),("uparrow",0),("sizeall",0)]:
        im = canvas()
        a = math.radians(deg)
        verts = single if name=="uparrow" else pair
        if name=="sizeall":
            verts = []
            for j in range(4):
                for x,y in [(0,-14),(4.6,-8.7),(1.6,-8.7),(1.6,-1.6),(8.7,-1.6),(8.7,-4.6)]:
                    verts.append((x,y))
                # Rebuild rotated quadrant from the six vertices above.
                for k in range(len(verts)-6,len(verts)):
                    for _ in range(j):
                        x,y = verts[k]
                        verts[k] = (-y,x)
        scale = 1.32 if deg in (-45,45) else 1
        pts = [(16+scale*(x*math.cos(a)-y*math.sin(a)),
                16+scale*(x*math.sin(a)+y*math.cos(a))) for x,y in verts]
        poly(im,pts)
        emit(name,im,(16,2 if name=="uparrow" else 16),
             {"sizewe":(16,17),"sizenwse":(28,28),"sizenesw":(4,28),
              "uparrow":(16,27.6)}.get(name,(16,29)))

    im = canvas()
    poly(im,[(2.5,2.5),(11,5.6),(28.9,23.5),(28.9,27.2),(27.2,28.9),
             (23.5,28.9),(5.6,11)])
    poly(im,[(5,5),(9.8,6.7),(6.7,9.8)],GOLD,0)
    line(im,[(20.7,20.7),(25.6,25.6)],4.3,GOLD)
    line(im,[(18.2,21.6),(21.6,18.2)],.95,WHITE)
    emit("nwpen",im,(2.5,2.5),(26,28))
    im = canvas()
    poly(im,[(10,13),(22,13),(16,30)])
    circle(im,16,11,10,WHITE)
    poly(im,[(10,13),(22,13),(16,30)],INK,0)
    circle(im,16,11,9,INK)
    # Golden fish silhouette in the pin.
    ImageDraw.Draw(im).ellipse((10*S,8*S,18.8*S,14*S),fill=GOLD)
    poly(im,[(17,11),(21.5,8.3),(21.5,13.7)],GOLD,0)
    circle(im,12.6,10.6,.8,INK)
    emit("pin",im,(16,29.8),(16,28.9))
    (OUT/"manifest.json").write_text(json.dumps(manifest,indent=2)+"\n",encoding="utf-8")
    print(f"Exported {len(manifest)} sprites and multi-resolution icon.")


if __name__ == "__main__":
    build()
