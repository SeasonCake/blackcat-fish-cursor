import AppKit
import ServiceManagement
import UniformTypeIdentifiers

final class Overlay: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
    init(_ view:Canvas) {
        super.init(contentRect:view.bounds,styleMask:[.nonactivatingPanel,.borderless],backing:.buffered,defer:false)
        contentView=view
        backgroundColor = .clear
        hasShadow=false
        isOpaque=false
        hidesOnDeactivate=false
        ignoresMouseEvents=true
        isReleasedWhenClosed=false
        level = .floating
        collectionBehavior=[.canJoinAllSpaces,.fullScreenAuxiliary,.ignoresCycle,.stationary]
    }
}

private func local(_ zh:String,_ en:String) -> String {
    Locale.preferredLanguages.first?.hasPrefix("zh")==true ? zh : en
}

// Strict match resolves shared borders; inclusive match catches top/right pixel edges (y == maxY).
func screenIndex(for pos:NSPoint,in frames:[NSRect]) -> Int? {
    if let i=frames.firstIndex(where:{$0.contains(pos)}) { return i }
    if let i=frames.firstIndex(where:{pos.x >= $0.minX && pos.x <= $0.maxX && pos.y >= $0.minY && pos.y <= $0.maxY}) { return i }
    var best:Int?, bestDist:CGFloat = .infinity
    for (i,f) in frames.enumerated() {
        let dx=pos.x - min(max(pos.x,f.minX),f.maxX)
        let dy=pos.y - min(max(pos.y,f.minY),f.maxY)
        let d=dx*dx+dy*dy
        if d<bestDist { bestDist=d; best=i }
    }
    return best
}

final class Controller: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private struct CursorMetric: Hashable { let w,h,hx,hy:Int }
    let prefs=UserDefaults.standard
    var status:NSStatusItem!
    var panel:Overlay!
    var canvas:Canvas!
    var timer:Timer?
    var last=0.0, nextProbe=0.0, lastActive=0.0, timerInterval=0.0
    var lastMouse:NSPoint?
    var lastDown=false
    var type=Kind.cat
    var dormant=false
    var testing=false
    var frames=0
    var options=Options()
    var customURL:URL {
        FileManager.default.urls(for:.applicationSupportDirectory,in:.userDomainMask)[0]
            .appendingPathComponent("BlackCatFishCursor/Charm.png")
    }
    // Compare against the standard macOS artwork very sparingly. Unknown shapes
    // keep the cat. None of the system cursor images are ever written or hidden.
    private var systemShapes=[Data:Kind]()
    private var knownMetrics=Set<CursorMetric>()
    private func metric(_ cursor:NSCursor) -> CursorMetric {
        CursorMetric(w:Int((cursor.image.size.width*10).rounded()),
                     h:Int((cursor.image.size.height*10).rounded()),
                     hx:Int((cursor.hotSpot.x*10).rounded()),
                     hy:Int((cursor.hotSpot.y*10).rounded()))
    }
    private func remember(_ cursor:NSCursor,_ kind:Kind) {
        knownMetrics.insert(metric(cursor))
        if let data=cursor.image.tiffRepresentation {systemShapes[data]=kind}
    }
    func applicationDidFinishLaunching(_ n:Notification) {
        do {
            let art=try Artwork(Bundle.main.resourceURL!)
            if !testing {
                load()
                if let data=try? Data(contentsOf:customURL) { try? art.setPNG(data) }
                if options.charm==2 && art.custom==nil { options.charm=0 }
            }
            canvas=Canvas(art)
            panel=Overlay(canvas)
            remember(.pointingHand,.paw);remember(.openHand,.paw);remember(.closedHand,.paw)
            remember(.iBeam,.text);remember(.iBeamCursorForVerticalLayout,.text)
            status=NSStatusBar.system.statusItem(withLength:NSStatusItem.squareLength)
            let image=art.images["app"]!
            image.size=NSSize(width:20,height:20)
            status.button?.image=image
            status.button?.toolTip=local("黑猫 × 小鱼干","Black Cat Fish Cursor")
            let menu=NSMenu();menu.delegate=self;status.menu=menu
            rebuild(menu)
            let ws=NSWorkspace.shared.notificationCenter
            for name in [NSWorkspace.sessionDidResignActiveNotification,NSWorkspace.screensDidSleepNotification] {
                ws.addObserver(self,selector:#selector(sleepNow),name:name,object:nil)
            }
            for name in [NSWorkspace.sessionDidBecomeActiveNotification,NSWorkspace.screensDidWakeNotification] {
                ws.addObserver(self,selector:#selector(wake),name:name,object:nil)
            }
            refreshTimer()
            if testing {
                precondition(panel.ignoresMouseEvents && !panel.canBecomeKey && menu.items.count>6)
                DispatchQueue.main.asyncAfter(deadline:.now()+2.4) {
                    precondition(self.frames>0 && self.panel.isVisible)
                    precondition((self.timer?.timeInterval ?? 0) > 1.0/30.0)
                    self.options.mode=2;self.refreshTimer()
                    precondition(!self.panel.isVisible && self.timer==nil)
                    print("Menu, live overlay, idle and pause OK")
                    NSApp.terminate(nil)
                }
            }
        } catch { fputs("Cannot load Black Cat artwork\n",stderr); exit(1) }
    }
    func applicationWillTerminate(_ notification:Notification) {
        timer?.invalidate();panel?.orderOut(nil)
        NSWorkspace.shared.notificationCenter.removeObserver(self)
    }
    @objc func sleepNow(){ dormant=true;refreshTimer() }
    @objc func wake(){ dormant=false;refreshTimer() }
    private func scheduleTimer(_ interval:Double) {
        if timer != nil && abs(timerInterval-interval)<0.0001 { return }
        timer?.invalidate();timer=nil;timerInterval=interval
        let t=Timer(timeInterval:interval,target:self,selector:#selector(tick),userInfo:nil,repeats:true)
        t.tolerance=min(0.01,interval*0.2)
        RunLoop.main.add(t,forMode:.common);timer=t
    }
    func refreshTimer(){
        timer?.invalidate();timer=nil;timerInterval=0;last=0;nextProbe=0
        lastActive=ProcessInfo.processInfo.systemUptime
        lastMouse=nil
        canvas.options=options;canvas.motion.reset()
        if dormant || options.mode==2 {panel.orderOut(nil);return}
        scheduleTimer(1.0/60)
        tick()
    }
    @objc func tick(){
        let pos=NSEvent.mouseLocation
        let screens=NSScreen.screens
        guard let idx=screenIndex(for:pos,in:screens.map(\.frame)) else {
            panel.orderOut(nil);return
        }
        let screen=screens[idx]
        let now=ProcessInfo.processInfo.systemUptime
        let down=NSEvent.pressedMouseButtons & 1 != 0
        if lastMouse != pos || down != lastDown {
            lastMouse=pos;lastDown=down;lastActive=now
        }
        let idleNow=now-lastActive>1.5 && canvas.motion.settled
        if now>=nextProbe && options.mode==0 {
            nextProbe=now+(idleNow ? 0.5 : 0.09)
            let prev=type
            if let cur=NSCursor.currentSystem, knownMetrics.contains(metric(cur)),
               let data=cur.image.tiffRepresentation { type=systemShapes[data] ?? .cat }
            else { type = .cat }
            if type != prev { lastActive=now }
        }
        let p=V(pos.x,-pos.y)
        let room=V(screen.frame.maxX-pos.x,pos.y-screen.frame.minY)
        canvas.motion.step(options,at:p,cursor:type,down:down,
            dt: last==0 ? 1.0/60 : now-last,room:room)
        last=now
        let origin=NSPoint(x:floor(pos.x-240),y:floor(pos.y-240))
        canvas.origin=V(origin.x,-origin.y-480)
        if panel.frame.origin != origin {panel.setFrameOrigin(origin)}
        if !panel.isVisible {panel.orderFrontRegardless()}
        canvas.needsDisplay=true;frames+=1
        let wantIdle=now-lastActive>1.5 && canvas.motion.settled
        scheduleTimer(wantIdle ? 1.0/24 : 1.0/60)
    }
    func load(){
        let d=prefs
        d.register(defaults:["size":39.0,"fish":34.0,"length":38.0,"strength":1.0,"stars":true,"edge":true])
        options.mode=min(2,max(0,d.integer(forKey:"mode")))
        options.style=min(2,max(0,d.integer(forKey:"style")))
        options.charm=min(2,max(0,d.integer(forKey:"charm")))
        options.size=min(72,max(22,d.double(forKey:"size")))
        options.fish=min(60,max(20,d.double(forKey:"fish")))
        options.length=min(76,max(20,d.double(forKey:"length")))
        options.strength=min(1.5,max(0,d.double(forKey:"strength")))
        options.stars=d.bool(forKey:"stars");options.edgeAvoidance=d.bool(forKey:"edge")
    }
    func save(){
        let d=prefs
        d.set(options.mode,forKey:"mode");d.set(options.style,forKey:"style");d.set(options.charm,forKey:"charm")
        d.set(options.size,forKey:"size");d.set(options.fish,forKey:"fish")
        d.set(options.length,forKey:"length");d.set(options.strength,forKey:"strength")
        d.set(options.stars,forKey:"stars");d.set(options.edgeAvoidance,forKey:"edge")
    }
    func addItem(_ menu:NSMenu,_ title:String,_ tag:Int,_ state:NSControl.StateValue) {
        let i=menu.addItem(withTitle:title,action:#selector(choose(_:)),keyEquivalent:tag==98 ? "q" : "")
        i.tag=tag;i.target=self;i.state=state
    }
    func item(_ menu:NSMenu,_ title:String,_ tag:Int,_ selected:Bool=false) {
        addItem(menu,title,tag,selected ? .on : .off)
    }
    func group(_ menu:NSMenu,_ title:String,_ tags:Int,_ labels:[String],_ current:Int) {
        let child=NSMenu(title:title)
        menu.addItem(withTitle:title,action:nil,keyEquivalent:"").submenu=child
        for (idx,label) in labels.enumerated(){item(child,label,tags+idx,current==idx)}
    }
    let sizes=[[26.0,32,39,48,58,72],[20.0,27,34,42,50,60],[20.0,30,38,48,60,76],[0.0,0.5,0.75,1,1.25,1.5]]
    func menuNeedsUpdate(_ menu:NSMenu) {rebuild(menu)}
    func rebuild(_ menu:NSMenu){
        menu.removeAllItems()
        item(menu,local("黑猫和小鱼干","Cat and charm"),0,options.mode==0)
        item(menu,local("只挂小鱼干","Charm only"),1,options.mode==1)
        item(menu,local("暂停","Pause"),2,options.mode==2)
        menu.addItem(.separator())
        group(menu,local("弹性风格","Motion"),10,[local("果冻拉伸","Stretch"),local("轻轻倾斜","Tilt"),local("随向旋转","Rotate")],options.style)
        var charms=[local("小鱼干","Dried fish"),local("鱼骨","Fish bone")]
        if canvas.art.custom != nil {charms.append(local("我的挂件","My charm"))}
        group(menu,local("挂件","Charm"),20,charms,options.charm)
        item(menu,local("选一张 PNG…","Choose a PNG…"),25)
        item(menu,local("点击星光","Click sparkles"),26,options.stars)
        item(menu,local("避开屏幕边缘","Avoid screen edges"),27,options.edgeAvoidance)
        let names=[local("猫咪大小","Cat size"),local("挂件大小","Charm size"),local("绳长","Cord length"),local("弹性","Elasticity")]
        let values=[options.size,options.fish,options.length,options.strength]
        for j in sizes.indices {
            let labels=sizes[j].map { j==3 ? String(format:"%.3g×",$0) : String(Int($0))+" pt" }
            group(menu,names[j],30+10*j,labels,sizes[j].firstIndex(of:values[j]) ?? -1)
        }
        menu.addItem(.separator())
        let loginStatus=SMAppService.mainApp.status
        let loginState:NSControl.StateValue=loginStatus == .enabled ? .on : (loginStatus == .requiresApproval ? .mixed : .off)
        addItem(menu,local("登录时启动","Launch at login"),90,loginState)
        item(menu,local("恢复动效默认值","Reset effects"),91)
        item(menu,local("退出","Quit"),98)
    }
    @objc func choose(_ i:NSMenuItem){
        let tag=i.tag
        do {
            switch tag {
            case 0...2: options.mode=tag
            case 10...12: options.style=tag-10
            case 20...22: options.charm=tag-20
            case 25:
                let open=NSOpenPanel()
                open.allowedContentTypes=[.png];open.allowsMultipleSelection=false
                NSApp.activate(ignoringOtherApps:true)
                guard open.runModal() == .OK,let url=open.url else {return}
                let data=try Data(contentsOf:url)
                try canvas.art.setPNG(data)
                try FileManager.default.createDirectory(at:customURL.deletingLastPathComponent(),withIntermediateDirectories:true)
                try data.write(to:customURL,options:.atomic)
                options.charm=2
            case 26: options.stars.toggle()
            case 27: options.edgeAvoidance.toggle()
            case 30...35: options.size=sizes[0][tag-30]
            case 40...45: options.fish=sizes[1][tag-40]
            case 50...55: options.length=sizes[2][tag-50]
            case 60...65: options.strength=sizes[3][tag-60]
            case 90:
                let service=SMAppService.mainApp
                if service.status == .requiresApproval {SMAppService.openSystemSettingsLoginItems();return}
                if service.status == .enabled {try service.unregister()} else {try service.register()}
                if service.status == .requiresApproval {SMAppService.openSystemSettingsLoginItems()}
                return
            case 91:
                let keepMode=options.mode, keepCharm=options.charm
                options=Options()
                options.mode=keepMode;options.charm=keepCharm
            case 98: NSApp.terminate(nil);return
            default:return
            }
            save();refreshTimer()
        } catch {
            NSApp.activate(ignoringOtherApps:true)
            NSAlert(error:error).runModal()
        }
    }
}
