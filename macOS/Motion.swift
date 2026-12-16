import Foundation

// Coordinates are in points. The origin of the panel is its top left.
struct V {
    var x: Double
    var y: Double
    init(_ x: Double = 0, _ y: Double = 0) { self.x = x; self.y = y }
    static func + (a: V, b: V) -> V { V(a.x+b.x, a.y+b.y) }
    static func - (a: V, b: V) -> V { V(a.x-b.x, a.y-b.y) }
    static func * (a: V, s: Double) -> V { V(a.x*s, a.y*s) }
    var length: Double { hypot(x,y) }
    var point: CGPoint { CGPoint(x:x,y:y) }
    func rotated(_ a: Double) -> V { V(cos(a)*x-sin(a)*y,sin(a)*x+cos(a)*y) }
}

struct Options {
    var mode = 0, style = 0, charm = 0
    var size = 39.0, fish = 34.0, length = 38.0, strength = 1.0
    var stars = true
    var edgeAvoidance = true
}

struct Pose {
    var centre: V
    var angle: Double
    var w: Double
    var h: Double
    func map(_ x: Double, _ y: Double) -> V {
        centre + V((x-0.5)*w,(y-0.5)*h).rotated(angle)
    }
}

enum Kind: Int { case cat, paw, text }

final class Motion {
    var rope = [V](repeating:V(),count:6)
    private var previous = [V](repeating:V(),count:6)
    private var tip = V(), lastRoot = V(), velocity = V(), follow = V()
    private var tilt = 0.0, tiltSpeed = 0.0, spin = 0.0, squash = 0.0, speed = 0.0
    private var clock = 0.0, ready = false, held = false, lastStep = 0.008
    private var sx = 1.0, sy = 1.0
    private(set) var head = Pose(centre:V(), angle:0, w:0, h:0)
    private(set) var angle = 0.0, life = 0.0
    private(set) var sparks = V()
    private(set) var kind = Kind.cat
    private(set) var pressed = false
    var settled: Bool {
        ready && life <= 0 && velocity.length < 1 && (rope[5] - previous[5]).length < 0.16
    }
    func reset() {
        ready=false; held=false; velocity=V(); tilt=0; tiltSpeed=0; spin=0
        angle=0; squash=0; speed=0; life=0; sx=1; sy=1
    }

    private func swing(_ root: V, segment: Double, dt: Double) {
        let gravity=V(sin(clock*2.55)*95+sin(clock*1.37)*27,1550*sy)
        rope[0]=root
        let drag=exp(-3.75*dt)*dt/lastStep
        for i in 1...5 {
            let p=rope[i]
            var v=(p-previous[i])*drag
            if v.length>segment*1.8 { v=v*(segment*1.8/v.length) }
            previous[i]=p
            rope[i]=p+v+gravity*(dt*dt)
        }
        lastStep=dt
        for _ in 0..<7 {
            for i in 1...5 {
                let d=rope[i]-rope[i-1]
                var delta=d.length<0.0001 ? V(0,-segment*sy) : d*(1-segment/d.length)
                if i>1 { delta=delta*0.5; rope[i-1]=rope[i-1]+delta }
                rope[i]=rope[i]-delta
                var arm=rope[i]-root
                let reach=Double(i)*segment
                if arm.y*sy < -0.18*reach {
                    arm.y = -0.18*reach*sy
                    previous[i].y=root.y+arm.y
                }
                if arm.length < 0.64*reach {
                    arm.x=(arm.x < 0 ? -1 : 1)*sqrt(max(0,0.4096*reach*reach-arm.y*arm.y))
                }
                rope[i]=root+arm
            }
        }
    }

    // Keep the system hotspot unobstructed. Flip the attachment at screen edges.
    func step(_ s: Options, at p: V, cursor: Kind, down: Bool, dt rawDt: Double, room: V=V(999,999)) {
        let dt=min(0.04,max(0.001,rawDt))
        if (p-tip).length>180 || rawDt>0.2 { reset() }
        let side = s.size + s.fish*0.6+10
        let drop = (s.mode==0 ? s.size : 0)+s.length+s.fish+18
        let nx = s.edgeAvoidance && room.x < side+(sx<0 ? 16 : 0) ? -1.0 : 1.0
        let ny = s.edgeAvoidance && room.y < drop+(sy<0 ? 20 : 0) ? -1.0 : 1.0
        if nx != sx || ny != sy { reset() }
        sx=nx; sy=ny
        if !ready { tip=p; follow=p; held=down }
        kind=cursor; pressed=down
        let click=down && !held
        held=down; clock+=dt
        velocity=velocity+((p-tip)*(1/dt)-velocity)*(1-exp(-21*dt))
        tip=p
        let distance=p-follow
        let stiffness=distance.length<10 ? 90.0 : (distance.length<60 ? 29.0 : 21.0)
        follow=follow+distance*(1-exp(-stiffness*dt))
        if distance.length<0.5 || click { follow=p }
        let tiltGoal=min(0.49,max(-0.49,velocity.x*0.00053*s.strength))
        let turn=velocity.length>58 ? atan2(velocity.y,velocity.x)+2.35619449 : 0
        spin+=atan2(sin(turn-spin),cos(turn-spin))*(1-exp(-dt*13))
        if click { speed=13*s.strength }
        let steps=max(1,Int(ceil(dt*120-0.000001)))
        let h=dt/Double(steps)
        for _ in 0..<steps {
            tiltSpeed+=((tiltGoal-tilt)*324-26.64*tiltSpeed)*h
            tilt+=tiltSpeed*h
            speed+=(-squash*900-25.8*speed)*h
            squash+=speed*h
        }
        let size=s.size*(cursor == .text ? 0.60 : 1)
        let stretch = s.style==0 && cursor != .text ? min(1.55,1+(p-follow).length*0.019*s.strength) : 1
        let bounce=min(0.28,max(-0.28,squash))
        let rot = cursor == .text ? 0 : (s.style==1 ? tilt : (s.style==2 ? spin*min(1,s.strength) : 0))
        let offset=V(sx*(size*0.46+9),sy*(size*0.48+10))
        head=Pose(centre:p+offset,angle:rot,w:size*stretch*(1+bounce*0.7),h:size*(1-bounce)/pow(stretch,0.38))
        let root=s.mode==0 ? head.map(0.51,sy>0 ? 0.88 : 0.13) : p+V(6*sx,13*sy)
        if !ready || (root-lastRoot).length>165 {
            for i in 0...5 {
                rope[i]=root+V(0,sy*s.length*Double(i)/5)
                previous[i]=rope[i]
            }
            ready=true; lastRoot=root; lastStep=h; angle=0
        }
        if click {
            sparks=s.mode==0 ? head.centre : root
            life=0.43
            for i in 1...5 { previous[i]=previous[i]-V(244,-185*sy)*(lastStep*Double(i)/5) }
        }
        life=s.stars ? max(0,life-dt) : 0
        for j in 1...steps {
            swing(lastRoot+(root-lastRoot)*(Double(j)/Double(steps)),segment:s.length/5,dt:h)
        }
        lastRoot=root
        let tail=rope[5]-rope[3]
        let target=max(-1.76,min(1.76,atan2(-tail.x,abs(tail.y)*0.92)))*sy
        angle+=(target-angle)*(1-exp(-19*dt))
    }
}
