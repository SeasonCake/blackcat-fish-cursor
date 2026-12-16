import AppKit

func exercise(_ root:URL) throws {
    let art=try Artwork(root)
    let m=Motion()
    var s=Options()
    for trial in 0..<12 {
        m.reset()
        s.mode=trial%2;s.charm=(trial/2)%2;s.style=trial%3
        s.strength=1.5;s.size=72;s.fish=60;s.length=76
        for i in 0..<480 {
            let t=Double(i)/60
            let pos=V(-1_200+176*sin(5*t),320+240*cos(4*t))
            let room=V(i%280<40 ? 12 : 750,i%160<30 ? 15 : 550)
            m.step(s,at:pos,cursor:Kind(rawValue:(i/30)%3)!,down:i%25<10,dt:1.0/60,room:room)
            for pt in m.rope {
                precondition(pt.x.isFinite && pt.y.isFinite)
                precondition(abs(pt.x-pos.x)<221 && abs(pt.y-pos.y)<221)
            }
            precondition(m.head.h.isFinite && m.angle.isFinite)
        }
    }
    try art.setPNG(Data(contentsOf:root.appendingPathComponent("app.png")))
    precondition(art.custom != nil && art.customAnchor.y < 0.3)
    // Verify 4096x4096 custom PNGs downscale cleanly without stalling the main thread.
    let bigRep=NSBitmapImageRep(bitmapDataPlanes:nil,pixelsWide:4096,pixelsHigh:4096,bitsPerSample:8,samplesPerPixel:4,hasAlpha:true,isPlanar:false,colorSpaceName:.deviceRGB,bytesPerRow:4096*4,bitsPerPixel:32)!
    if let ptr=bigRep.bitmapData {
        let stride=bigRep.bytesPerRow
        ptr.assign(repeating:0,count:stride*4096)
        for y in 3920..<4020 {
            for x in 1800..<2300 {
                let off=y*stride+x*4
                ptr[off]=255;ptr[off+1]=180;ptr[off+2]=40;ptr[off+3]=255
            }
        }
    }
    let bigPng=bigRep.representation(using:.png,properties:[:])!
    let t0=ProcessInfo.processInfo.systemUptime
    try art.setPNG(bigPng)
    let elapsed=ProcessInfo.processInfo.systemUptime-t0
    precondition(elapsed<2.0 && art.custom != nil)
    precondition(art.custom!.size.width<=256 && art.custom!.size.height<=256)
    precondition(art.customAnchor.y>0.9 && abs(art.customAnchor.x-0.5)<0.05)
    // Verify multi-monitor top-edge (y == maxY), shared borders, stacked screens, and nearest fallback.
    let sideBySide=[NSRect(x:0,y:0,width:1440,height:900),NSRect(x:1440,y:0,width:1920,height:1080)]
    precondition(screenIndex(for:NSPoint(x:2000,y:1080),in:sideBySide)==1)
    precondition(screenIndex(for:NSPoint(x:1440,y:500),in:sideBySide)==1)
    precondition(screenIndex(for:NSPoint(x:1439,y:900),in:sideBySide)==0)
    precondition(screenIndex(for:NSPoint(x:3400,y:1100),in:sideBySide)==1)
    let stacked=[NSRect(x:0,y:0,width:1440,height:900),NSRect(x:0,y:900,width:1440,height:900)]
    precondition(screenIndex(for:NSPoint(x:500,y:1800),in:stacked)==1)
    precondition(screenIndex(for:NSPoint(x:500,y:900),in:stacked)==1)
    // Verify settled state after resting at a stationary pointer.
    m.reset();s=Options()
    for _ in 0..<120 { m.step(s,at:V(100,100),cursor:.cat,down:false,dt:1.0/60) }
    precondition(m.settled)
    print("5760 physics steps, 3 styles, 2 modes, screen edges, 4096 PNG, multi-monitor, idle settle and assets OK")
    guard let path=ProcessInfo.processInfo.environment["CAT_PROOF"] else {return}
    let rep=NSBitmapImageRep(bitmapDataPlanes:nil,pixelsWide:1200,pixelsHigh:448,bitsPerSample:8,samplesPerPixel:4,hasAlpha:true,isPlanar:false,colorSpaceName:.deviceRGB,bytesPerRow:0,bitsPerPixel:0)!
    let context=NSGraphicsContext(bitmapImageRep:rep)!
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current=NSGraphicsContext(cgContext:context.cgContext,flipped:true)
    let ctx=context.cgContext
    ctx.translateBy(x:0,y:448);ctx.scaleBy(x:2,y:-2)
    NSColor(srgbRed:0.18,green:0.17,blue:0.24,alpha:1).setFill()
    NSBezierPath(rect:NSRect(x:0,y:0,width:600,height:224)).fill()
    for i in 0..<5 {
        s=Options();s.mode=i==4 ? 1 : 0;s.charm=i==3 ? 1 : 0
        let p=V(Double(i*120)+(i==4 ? 48 : 33),45)
        m.reset()
        for j in 0..<120 {
            let kind:Kind=i==2 ? .paw : (i==3 ? .text : .cat)
            m.step(s,at:p,cursor:kind,down:i==1 && j>112,dt:1.0/60)
        }
        art.draw(m,s,origin:V())
    }
    NSGraphicsContext.restoreGraphicsState()
    try rep.representation(using:.png,properties:[:])!.write(to:URL(fileURLWithPath:path))
}

let app=NSApplication.shared
let controller=Controller()
if CommandLine.arguments.contains("--test") {
    try exercise(Bundle.main.resourceURL!)
    exit(0)
}
controller.testing=CommandLine.arguments.contains("--smoke")
if !controller.testing, let id=Bundle.main.bundleIdentifier,
    NSRunningApplication.runningApplications(withBundleIdentifier:id).contains(where:{$0.processIdentifier != ProcessInfo.processInfo.processIdentifier}) {exit(0)}
app.setActivationPolicy(.accessory)
app.delegate=controller
app.run()
