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

final class Controller: NSObject, NSApplicationDelegate, NSMenuDelegate {
    let prefs=UserDefaults.standard
    var status:NSStatusItem!
    var panel:Overlay!
    var canvas:Canvas!
    var timer:Timer?
    var last=0.0, nextProbe=0.0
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
    private func remember(_ cursor:NSCursor,_ kind:Kind) {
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
                DispatchQueue.main.asyncAfter(deadline:.now()+0.8) {
                    precondition(self.frames>0 && self.panel.isVisible)
                    self.options.mode=2;self.refreshTimer()
                    precondition(!self.panel.isVisible && self.timer==nil)
                    print("Menu, live overlay, idle and pause OK")
                    NSApp.terminate(nil)
                }
            }
        } catch { fputs("Cannot load Black Cat artwork\n",stderr); NSApp.terminate(nil) }
    }
    func applicationWillTerminate(_ notification:Notification) {
        timer?.invalidate();panel?.orderOut(nil)
        NSWorkspace.shared.notificationCenter.removeObserver(self)
    }
    @objc func sleepNow(){ dormant=true;refreshTimer() }
    @objc func wake(){ dormant=false;refreshTimer() }
    func refreshTimer(){
        timer?.invalidate();timer=nil;last=0
        canvas.options=options;canvas.motion.reset()
        if dormant || options.mode==2 {panel.orderOut(nil);return}
        let t=Timer(timeInterval:1.0/60,target:self,selector:#selector(tick),userInfo:nil,repeats:true)
        t.tolerance=0.002
        RunLoop.main.add(t,forMode:.common);timer=t
        tick()
    }
    @objc func tick(){
        let pos=NSEvent.mouseLocation
        guard let screen=NSScreen.screens.first(where:{$0.frame.contains(pos)}) ?? NSScreen.main else {
            panel.orderOut(nil);return
        }
        let now=ProcessInfo.processInfo.systemUptime
        if now>=nextProbe && options.mode==0 {
            nextProbe=now+0.09
            if let data=NSCursor.currentSystem?.image.tiffRepresentation { type=systemShapes[data] ?? .cat }
            else { type = .cat }
        }
        let p=V(pos.x,-pos.y)
        let room=V(screen.frame.maxX-pos.x,pos.y-screen.frame.minY)
        canvas.motion.step(options,at:p,cursor:type,down:NSEvent.pressedMouseButtons & 1 != 0,
            dt: last==0 ? 1.0/60 : now-last,room:room)
        last=now
        let origin=NSPoint(x:floor(pos.x-240),y:floor(pos.y-240))
        canvas.origin=V(origin.x,-origin.y-480)
        if panel.frame.origin != origin {panel.setFrameOrigin(origin)}
        if !panel.isVisible {panel.orderFrontRegardless()}
        canvas.needsDisplay=true;frames+=1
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
    func item(_ menu:NSMenu,_ title:String,_ tag:Int,_ selected:Bool=false) {
        let i=menu.addItem(withTitle:title,action:#selector(choose(_:)),keyEquivalent:tag==98 ? "q" : "")
        i.tag=tag;i.target=self;i.state=selected ? .on : .off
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
        item(menu,local("登录时启动","Launch at login"),90,SMAppService.mainApp.status == .enabled)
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
                if service.status == .enabled {try service.unregister()} else {try service.register()}
                if service.status == .requiresApproval {SMAppService.openSystemSettingsLoginItems()}
                return
            case 91: options=Options()
            case 98: NSApp.terminate(nil);return
            default:return
            }
            save();refreshTimer()
        } catch {NSAlert(error:error).runModal()}
    }
}
