"""Offline validation. No cursor activation or system settings calls."""
import ctypes as ct
from ctypes import wintypes as wt
import json
from pathlib import Path
from struct import unpack_from
import sys
import unittest
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
PACK = ROOT/"cursor-pack"
SPR = ROOT/"assets/sprites"
META = json.loads((SPR/"manifest.json").read_text(encoding="utf-8"))
ROLES = "arrow help appstarting wait crosshair ibeam nwpen no sizens sizewe sizenwse sizenesw sizeall uparrow hand pin person".split()
ANIM = ("appstarting","wait")


def file_for(role):
    return PACK/(role+(".ani" if role in ANIM else ".cur"))


class Tests(unittest.TestCase):
    def test_pack(self):
        self.assertEqual({p for p in PACK.iterdir() if p.suffix in (".cur",".ani")},
                         {file_for(r) for r in ROLES})

    def check_cur(self, data, name):
        self.assertEqual(unpack_from("<3H",data), (0,2,3))
        end = 54
        for i,n in enumerate((32,48,64)):
            w,h,c,z,x,y,size,off = unpack_from("<4B2H2I",data,6+i*16)
            self.assertEqual((w,h,c,z,off),(n,n,0,0,end))
            self.assertEqual((x,y),tuple(int(META[name][k]*n+.5) for k in ("hx","hy")))
            self.assertTrue(0<=x<n and 0<=y<n)
            self.assertEqual(unpack_from("<IiiHHII",data,off),(40,n,n*2,1,32,0,n*n*4))
            stride = ((n+31)//32)*4
            self.assertEqual(size,40+n*n*4+n*stride)
            end = off+size
            pixels = data[off+40:off+40+4*n*n]
            alpha = pixels[3::4]
            mask = data[off+40+4*n*n:end]
            self.assertEqual((min(alpha),max(alpha)),(0,255))
            self.assertGreater(alpha[(n-1-y)*n+x],60)
            for j,a in enumerate(alpha):
                row,col = divmod(j,n)
                self.assertEqual(bool(mask[row*stride+col//8] & (128>>(col%8))),a==0)
        self.assertEqual(end,len(data))

    def chunks(self, data):
        pos = 0
        while pos < len(data):
            tag,n = unpack_from("<4sI",data,pos)
            pos += 8
            self.assertLessEqual(pos+n,len(data))
            yield tag,data[pos:pos+n]
            pos += n+n%2
        self.assertEqual(pos,len(data))

    def check_ani(self, data, name):
        self.assertEqual(unpack_from("<4sI4s",data),(b"RIFF",len(data)-8,b"ACON"))
        chunks = dict(self.chunks(data[12:]))
        self.assertEqual(unpack_from("<9I",chunks[b"anih"]),(36,8,8,0,0,0,0,5,1))
        self.assertEqual(sum(unpack_from("<8I",chunks[b"rate"])),42)
        self.assertEqual(chunks[b"LIST"][:4],b"fram")
        frames = list(self.chunks(chunks[b"LIST"][4:]))
        self.assertEqual(len(frames),8)
        self.assertEqual(len(set(frames)),8)
        for i,(tag,cur) in enumerate(frames):
            self.assertEqual(tag,b"icon")
            self.check_cur(cur,f"{name}_{i}")

    def test_art(self):
        self.assertEqual(len(META),35)
        for name,m in META.items():
            with self.subTest(sprite=name), Image.open(SPR/(name+".png")) as im:
                self.assertEqual((im.mode,im.size),("RGBA",(256,256)))
                self.assertTrue(all(0<v<1 for v in m.values()))
                a = im.getchannel("A")
                x,y,w,h = a.getbbox()
                self.assertTrue(x>0 and y>0 and w<256 and h<256)
                pivot = (round(256*m["anchorX"]),round(256*m["anchorY"]))
                if name in ("dried_fish","fish_bone"):
                    self.assertEqual(a.getpixel(pivot),0)
                    for dx,dy in ((0,13),(0,-13),(13,0),(-13,0)):
                        self.assertEqual(a.getpixel((pivot[0]+dx,pivot[1]+dy)),255)
                else:
                    self.assertGreater(a.getpixel(pivot),128)
                    self.assertGreater(a.getpixel((round(256*m["hx"]),round(256*m["hy"]))),100)
        with Image.open(SPR.parent/"app_icon.ico") as icon:
            self.assertEqual(icon.ico.sizes(),{(n,n) for n in (16,32,48,64,256)})

    @unittest.skipUnless(sys.platform=="win32","Windows-only private resource loader")
    def test_windows_load(self):
        # LR_LOADFROMFILE, IMAGE_CURSOR. Private handles are destroyed immediately.
        class IconInfo(ct.Structure):
            _fields_ = [("icon",wt.BOOL),("hx",wt.DWORD),("hy",wt.DWORD),
                        ("mask",wt.HBITMAP),("color",wt.HBITMAP)]

        info = ct.windll.user32.GetIconInfo
        info.argtypes = [wt.HANDLE,ct.POINTER(IconInfo)]
        delete = ct.windll.gdi32.DeleteObject
        delete.argtypes = [wt.HANDLE]
        load = ct.windll.user32.LoadImageW
        load.argtypes = [wt.HINSTANCE,wt.LPCWSTR,wt.UINT,ct.c_int,ct.c_int,wt.UINT]
        load.restype = wt.HANDLE
        destroy = ct.windll.user32.DestroyCursor
        destroy.argtypes = [wt.HANDLE]
        for role in ROLES:
            for n in (32,48,64):
                with self.subTest(role=role,size=n):
                    handle = load(None,str(file_for(role)),2,n,n,16)
                    self.assertTrue(handle)
                    actual = IconInfo()
                    try:
                        self.assertTrue(info(handle,ct.byref(actual)))
                        self.assertFalse(actual.icon)
                        m = META[role+"_0" if role in ANIM else role]
                        self.assertEqual((actual.hx,actual.hy),tuple(int(m[k]*n+.5) for k in ("hx","hy")))
                    finally:
                        for bmp in (actual.mask,actual.color):
                            if bmp:
                                delete(bmp)
                        self.assertTrue(destroy(handle))


def role_test(role):
    def check(self):
        data = file_for(role).read_bytes()
        (self.check_ani if role in ANIM else self.check_cur)(data,role)
    return check


for role in ROLES:
    setattr(Tests,"test_role_"+role,role_test(role))
if __name__=="__main__":
    unittest.main(verbosity=2)
