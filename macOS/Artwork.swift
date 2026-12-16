import AppKit
import ImageIO

final class Artwork {
    var images: [String:NSImage] = [:]
    var custom: NSImage?
    var customAnchor=V(0.5,0.075)
    let anchors: [String: [String: Double]]
    init(_ root: URL) throws {
        let manifest=try Data(contentsOf:root.appendingPathComponent("manifest.json"))
        anchors=try JSONDecoder().decode([String:[String:Double]].self,from:manifest)
        for key in ["cat","smile","peek","hand","hand_click","dried_fish","fish_bone","app"] {
            guard let im=NSImage(contentsOf:root.appendingPathComponent(key+".png")), im.isValid else {
                throw CocoaError(.fileReadCorruptFile)
            }
            images[key]=im
        }
    }
    func setPNG(_ data: Data) throws {
        guard let src=CGImageSourceCreateWithData(data as CFData,nil),
              (CGImageSourceGetType(src) as String?) == "public.png",
              let props=CGImageSourceCopyPropertiesAtIndex(src,0,nil) as? [CFString:Any],
              let w=props[kCGImagePropertyPixelWidth] as? Int,let h=props[kCGImagePropertyPixelHeight] as? Int,
              w>0,h>0,w<=4096,h<=4096
        else { throw CocoaError(.fileReadCorruptFile) }
        let cg:CGImage?
        if max(w,h)>256 {
            let opts:[CFString:Any]=[
                kCGImageSourceCreateThumbnailFromImageAlways:true,
                kCGImageSourceCreateThumbnailWithTransform:true,
                kCGImageSourceThumbnailMaxPixelSize:256,
                kCGImageSourceShouldCacheImmediately:true
            ]
            cg=CGImageSourceCreateThumbnailAtIndex(src,0,opts as CFDictionary)
        } else {
            cg=CGImageSourceCreateImageAtIndex(src,0,nil)
        }
        guard let image=cg else { throw CocoaError(.fileReadCorruptFile) }
        let tw=image.width, th=image.height
        guard tw>0,th>0 else { throw CocoaError(.fileReadCorruptFile) }
        var pixels=[UInt8](repeating:0,count:tw*th*4)
        let drawn:Bool=pixels.withUnsafeMutableBytes { buf in
            guard let base=buf.baseAddress,
                  let ctx=CGContext(data:base,width:tw,height:th,bitsPerComponent:8,bytesPerRow:tw*4,
                                    space:CGColorSpaceCreateDeviceRGB(),
                                    bitmapInfo:CGImageAlphaInfo.premultipliedLast.rawValue)
            else { return false }
            ctx.interpolationQuality = .high
            ctx.draw(image,in:CGRect(x:0,y:0,width:tw,height:th))
            return true
        }
        guard drawn else { throw CocoaError(.fileReadCorruptFile) }
        for y in 0..<th {
            var left = -1, right = -1
            let row=y*tw*4
            for x in 0..<tw {
                if pixels[row+x*4+3]>102 {
                    if left<0 { left=x }
                    right=x
                }
            }
            if left>=0 {
                customAnchor=V(Double(left+right+1)/Double(2*tw),Double(y)/Double(th))
                custom=NSImage(cgImage:image,size:NSSize(width:tw,height:th))
                return
            }
        }
        throw CocoaError(.fileReadCorruptFile)
    }
    private func paint(_ im:NSImage, _ pose:Pose) {
        NSGraphicsContext.saveGraphicsState()
        let t=NSAffineTransform()
        t.translateX(by:pose.centre.x,yBy:pose.centre.y)
        t.rotate(byRadians:pose.angle)
        t.concat()
        im.draw(in:NSRect(x:-pose.w*0.5,y:-pose.h*0.5,width:pose.w,height:pose.h),
                from:.zero,operation:.sourceOver,fraction:1,respectFlipped:true,hints:nil)
        NSGraphicsContext.restoreGraphicsState()
    }
    func draw(_ m:Motion, _ s:Options, origin:V) {
        guard s.mode != 2,let ctx=NSGraphicsContext.current else {return}
        NSGraphicsContext.saveGraphicsState()
        defer {NSGraphicsContext.restoreGraphicsState()}
        let t=NSAffineTransform()
        t.translateX(by:-origin.x,yBy:-origin.y)
        t.concat()
        ctx.imageInterpolation = .high
        let cord=NSBezierPath()
        cord.move(to:m.rope[0].point)
        for i in 0..<5 {
            let p=m.rope[i], q=m.rope[i+1]
            let a=p+(q-m.rope[max(0,i-1)])*(1.0/6)
            let b=q-(m.rope[min(5,i+2)]-p)*(1.0/6)
            cord.curve(to:q.point,controlPoint1:a.point,controlPoint2:b.point)
        }
        cord.lineCapStyle = .round
        let ink=NSColor(srgbRed:0.26,green:0.12,blue:0.05,alpha:1)
        let gold=NSColor(srgbRed:1,green:0.69,blue:0.13,alpha:1)
        ink.setStroke();cord.lineWidth=3.1;cord.stroke()
        gold.setStroke();cord.lineWidth=1.8;cord.stroke()
        NSColor(srgbRed:1,green:0.94,blue:0.62,alpha:1).setStroke()
        cord.setLineDash([1.4,1.8],count:2,phase:0);cord.lineWidth=1;cord.stroke()
        let key=s.charm==1 ? "fish_bone" : "dried_fish"
        let anchor=V(anchors[key]?["anchorX"] ?? 0.5,anchors[key]?["anchorY"] ?? 0.15)
        let custom = s.charm==2 && self.custom != nil
        let pivot=custom ? customAnchor : anchor
        let im=custom ? self.custom! : images[key]!
        let ratio=s.fish/max(im.size.width,im.size.height)
        var pendant=Pose(centre:m.rope[5],angle:m.angle,w:im.size.width*ratio,h:im.size.height*ratio)
        pendant.centre=pendant.centre+(m.rope[5]-pendant.map(pivot.x,pivot.y))
        paint(im,pendant)
        if s.mode==0 {
            let name:String
            switch m.kind {
            case .cat: name=m.pressed ? "smile" : "cat"
            case .paw: name=m.pressed ? "hand_click" : "hand"
            case .text: name="peek"
            }
            paint(images[name]!,m.head)
        }
        if m.life>0 {
            let age=0.43-m.life
            for i in 0..<6 {
                let a=Double(i)*Double.pi/3-0.35
                let radius=(i%2==0 ? 4.6 : 3.3)*(0.55+m.life)
                let p=m.sparks+V(cos(a),sin(a))*((s.mode==0 ? s.size*0.43 : 9)+age*95)+V(0,age*(age*130-45))
                let star=NSBezierPath()
                for j in 0..<8 {
                    let b=Double(j)*Double.pi/4
                    let v=p+V(cos(b),sin(b)*1.18)*(radius*(j%2==0 ? 1 : 0.38))
                    if j==0 {star.move(to:v.point)} else {star.line(to:v.point)}
                }
                star.close()
                let fraction=min(1,m.life*4)
                gold.withAlphaComponent(fraction).setFill()
                ink.withAlphaComponent(fraction).setStroke()
                star.lineWidth=0.8;star.fill();star.stroke()
            }
        }
    }
}

final class Canvas: NSView {
    let motion=Motion()
    var origin=V()
    var options=Options()
    let art:Artwork
    init(_ art: Artwork) {
        self.art=art
        super.init(frame:NSRect(x:0,y:0,width:480,height:480))
    }
    required init?(coder:NSCoder) { fatalError() }
    override var isFlipped:Bool { true }
    override var isOpaque:Bool { false }
    override func draw(_ dirtyRect:NSRect) {
        NSGraphicsContext.current?.cgContext.clear(bounds)
        art.draw(motion,options,origin:origin)
    }
}
