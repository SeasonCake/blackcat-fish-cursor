"""Write native cursor files and preview pixels read back from their DIBs."""
import json
from pathlib import Path
from struct import pack, unpack_from
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[1]
PACK = ROOT / "cursor-pack"
SPR = ROOT / "assets/sprites"
META = json.loads((SPR/"manifest.json").read_text(encoding="utf-8"))
SIZES = (32,48,64)
ANIM = ("appstarting","wait")
ROLES = ("arrow help appstarting wait crosshair ibeam nwpen no sizens sizewe "
         "sizenwse sizenesw sizeall uparrow hand pin person").split()


def dib32(image):
    w,h = image.size
    xor = image.tobytes("raw", "BGRA", 0, -1)
    stride = ((w+31)//32)*4
    mask = bytearray(stride*h)
    for i,a in enumerate(xor[3::4]):
        if a == 0:
            y,x = divmod(i,w)
            mask[y*stride+x//8] |= 128 >> (x%8)
    return pack("<IiiHHIIiiII",40,w,2*h,1,32,0,len(xor),0,0,0,0)+xor+mask


def resize(im, n):
    im = im.resize((n,n), Image.Resampling.LANCZOS)
    im.paste((0,0,0,0),mask=im.getchannel("A").point(lambda a: 255 if a<7 else 0))
    return im


def cursor(name):
    base = Image.open(SPR/(name+".png")).convert("RGBA")
    header = pack("<HHH",0,2,len(SIZES))
    data = b""
    for n in SIZES:
        dib = dib32(resize(base,n))
        hx,hy = (int(META[name][k]*n+.5) for k in ("hx","hy"))
        header += pack("<BBBBHHII",n,n,0,0,hx,hy,len(dib),6+16*len(SIZES)+len(data))
        data += dib
    return header+data


def chunk(tag, body):
    return tag + pack("<I",len(body)) + body + bytes(len(body)%2)


def animated(role):
    frames = b"".join(chunk(b"icon",cursor(f"{role}_{i}")) for i in range(8))
    # Eight frames / 42 jiffies = 700 ms. Natural order requires no seq chunk.
    header = pack("<9I",36,8,8,0,0,0,0,5,1)
    return chunk(b"RIFF", b"ACON"+chunk(b"anih",header)+
                 chunk(b"rate",pack("<8I",*([5,5,5,6]*2)))+chunk(b"LIST",b"fram"+frames))


def read_tile(role,n):
    if role not in ROLES:
        return resize(Image.open(SPR/(role+".png")),n)
    if role in ANIM:
        raw = (PACK/(role+".ani")).read_bytes()
        raw = raw[raw.index(b"framicon")+12:]
    else:
        raw = (PACK/(role+".cur")).read_bytes()
    off = unpack_from("<I", raw, 6+16*SIZES.index(n)+12)[0]+40
    return Image.frombytes("RGBA",(n,n),raw[off:off+4*n*n],"raw","BGRA",0,-1)


def preview():
    names = ROLES + ["arrow_click","hand_click","dried_fish","fish_bone"]
    labels = ("正常选择 帮助选择 后台运行 忙 精确选择 文本选择 手写 不可用 垂直调整 水平调整 "
              "对角调整一 对角调整二 移动 候选选择 链接选择 位置选择 人员选择 点击 抓握 小鱼干 鱼骨头").split()
    page = Image.new("RGB",(1464,786),"#25232b")
    draw = ImageDraw.Draw(page)
    def label(x,y,s,sz,color="#faf7f1",bold=False,anchor="lm"):
        font = ImageFont.truetype("msyhbd.ttc" if bold else "msyh.ttc",sz)
        draw.text((x,y),s,font=font,anchor=anchor,fill=color)
    page.paste(read_tile("person",64),(28,17),read_tile("person",64))
    label(108,47,"黑猫 × 小鱼干",29,bold=True)
    label(354,49,"WINDOWS    /    CURSOR SET",16,"#ffcc72",True)
    label(1432,48,"17 种系统光标    ·    2 种按下状态    ·    2 款挂件       /       64 px  +  32 px",16,"#dad6de",anchor="rm")
    for i,(name,desc) in enumerate(zip(names,labels)):
        x,y = 32+i%7*202, 99+i//7*225
        for j,bg in enumerate(("#F5F5F7","#181A20")):
            left = x+j*96
            draw.rounded_rectangle((left,y,left+93,y+149),radius=9,fill=bg)
            for n,dy in [(64,13),(32,100)]:
                im = read_tile(name,n)
                page.paste(im,(left+47-n//2,y+dy),im)
        label(x+95,y+173,desc,17,"#ffc865" if i>=17 else "#fcfaf8",True,"mm")
        label(x+95,y+196,name,14,"#c5c0cd",anchor="mm")
    (ROOT/"preview").mkdir(exist_ok=True)
    page.save(ROOT/"preview/cursor-sheet.png")


def art_check():
    sheet = Image.new("RGB",(1500,1140),"#4d4955")
    draw = ImageDraw.Draw(sheet)
    for i,name in enumerate(META):
        x,y=(i%5)*300,(i//5)*162
        item=Image.open(SPR/(name+".png")).resize((138,138),Image.Resampling.LANCZOS)
        for j,bg in enumerate(("#FFFFFF","#111111")):
            tile=Image.new("RGBA",item.size,bg)
            sheet.paste(Image.alpha_composite(tile,item),(x+10+j*142,y+2))
        draw.text((x+12,y+142),name,fill="white")
    sheet.save(ROOT/"preview/art-check.png")


if __name__ == "__main__":
    PACK.mkdir(exist_ok=True)
    for role in ROLES:
        if role in ANIM:
            (PACK/(role+".ani")).write_bytes(animated(role))
        else:
            (PACK/(role+".cur")).write_bytes(cursor(role))
    preview()
    art_check()
    print("Wrote 15 DIB cursors, 2 animated cursors and cursor-sheet.png.")
