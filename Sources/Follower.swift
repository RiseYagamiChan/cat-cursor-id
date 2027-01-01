import AppKit

/// One frame of mouse state. The live app reads it from the system; the self-test feeds a script.
struct MouseSample {
    var p = CGPoint.zero
    var left = false, right = false, other = false        // currently held
    var leftClicks = 0, rightClicks = 0, otherClicks = 0  // new presses since last frame
    var scroll: CGFloat = 0
    var volume: Float? = nil                              // set when the volume just changed
    var busy = false, small = false, typed = false, ready = false, pull = false   // ready: hovering clickable/text; pull: resize edge
    var pullAngle = 0.0   // outward from the edge, ground angle y up
}

/// How each animal moves: its own pace, turning, gait and patience. Written for this app; the
/// numbers only scale the cat's behaviour, they never move the goal, so full sensitivity still
/// lands exactly on the pointer. Cat, bunny and picture keep the original defaults.
struct Personality {
    var rate = 1.0, turn = 1.0, gait = 1.0, runAt = 260.0, runKeep = 190.0, sitAfter = 6.0
    var sleepAfter = 40.0, sleepToy = 80.0, stretch = 1.0, playFrom = 1.0, playFor = 1.0, react = 18.0, zigzag = 0.0
    static func `for`(_ a: Animal) -> Personality {
        var p = Personality()
        switch a {
        case .dog: p.rate = 1.45; p.turn = 1.35; p.gait = 1.3; p.runAt = 170; p.runKeep = 120; p.sitAfter = 3.5; p.sleepAfter = 55; p.sleepToy = 95; p.stretch = 0.6; p.playFrom = 0.6; p.playFor = 1.25; p.react = 24   // lincah
        case .bear: p.rate = 0.55; p.turn = 0.55; p.gait = 0.7; p.runAt = 380; p.runKeep = 300; p.sitAfter = 10; p.sleepAfter = 22; p.sleepToy = 45; p.stretch = 1.6; p.playFrom = 1.8; p.playFor = 0.7; p.react = 10      // lambat berat
        case .fox: p.rate = 1.25; p.turn = 1.6; p.gait = 1.15; p.runAt = 220; p.runKeep = 160; p.sitAfter = 4.5; p.sleepAfter = 35; p.sleepToy = 70; p.stretch = 0.8; p.playFrom = 0.85; p.react = 26; p.zigzag = 1      // gesit, weaves at speed
        default: break
        }
        return p
    }
}

/// Decides what the cat does and where it stands. Position is the cat's feet, in screen points.
final class Follower {
    let anim = Animator()
    var pos = CGPoint(x: 400, y: 400)
    var size: CGFloat = 1                 // points per rig unit
    var sensitivity: Double = 1           // mouse response: 0.25 slow .. 3 instant
    var dotMode = false                   // arrow is a small dot the animal chases (full-cat mode: false, exact mouse)
    var dotDistance: Double = 72          // soft leash behind the dot, 0 = old glued-on behaviour .. 140 far
    var allowSleep = true
    var animal = Animal.cat   // whose personality moves it; set from the current style
    var toy = Plaything.none              // what it plays with when nothing happens
    private(set) var shrink: CGFloat = 1
    private(set) var idle: Double = 0
    private(set) var gap: CGFloat = 0
    private(set) var cue: Act?            // set for the one frame where a move with a sound begins
    private var last: CGPoint?
    private var trail: CGPoint?           // dragged behind the pointer like a leash, so the cat faces where it is going
    private var velocity = 0.0
    private var wanted: Float = -2.3
    private var downAt: CGPoint?, rightDownAt: CGPoint?, dragging = false, wasDragging = false, recovering = false, catchUp = false, catchUpT = 0.0, petting = false, petUntil = 0.0, scrollIdle: Double = 9   // catchUp: running back after a dizzy spell or a purr, at normal run speed   // petting: enjoying being stroked, stays put until petUntil
    private var reversals: [(at: Double, speed: Double, amp: Double)] = [], dirX: CGFloat = 0, runX: CGFloat = 0, runStart: Double = 0
    private var clock: Double = 0, cooldown: Double = 0, nextStretch = 14.0
    private(set) var calm: Double = 0
    private var playFrom = 12.0, playFor = 15.0     // calm: no mouse and no keyboard
    private var mouseSpeed = 0.0, leashLen = 0.0, velX = 0.0, velY = 0.0, turnVel: Float = 0   // softGoal: trail point dragged behind the dot (original trail, stretched)
    private var softGoal: CGPoint?

    func step(_ dt: Double, _ m: MouseSample) {
        clock += dt; cooldown -= dt; cue = nil
        let pers = Personality.for(animal)
        let from = last ?? m.p; last = m.p
        let dx = m.p.x - from.x, moved = hypot(dx, m.p.y - from.y)
        let wasIdle = idle
        if moved > 0.5 || m.leftClicks + m.rightClicks + m.otherClicks > 0 || m.scroll != 0 { idle = 0 } else { idle += dt }
        if idle < wasIdle { nextStretch = .random(in: 12...17) * pers.stretch }
        if idle == 0 || m.typed { if calm > 0 { playFrom = .random(in: 11...14) * pers.playFrom; playFor = .random(in: 14...20) * pers.playFor }; calm = 0 } else { calm += dt }
        shrink += ((m.small ? 0.62 : 1) - shrink) * CGFloat(1 - exp(-12 * dt))
        let k = size * shrink, act = anim.act
        if recovering, act != .fall, act != .wake { recovering = false }   // interrupted some other way: no longer getting up from a fall
        if petting, act != .purr { petting = false }   // interrupted some other way: no longer being stroked

        // Shake: several quick left-right reversals. Speed tells petting from shaking.
        if dx != 0 {
            if dx * dirX < 0 {
                if abs(runX) > 14, clock - runStart < 0.6 { reversals.append((clock, Double(abs(runX)) / max(0.01, clock - runStart), Double(abs(runX)))) }
                runX = 0; runStart = clock
            }
            if runX == 0 { runStart = clock - dt }
            runX += dx; dirX = dx
        }
        reversals.removeAll { clock - $0.at > 1.3 }
        var shake: Act?
        let stroking = petting && act == .purr && hypot(m.p.x - pos.x, m.p.y - pos.y) < 180 * k   // still being stroked nearby: may extend the purr
        if reversals.count >= 5, cooldown <= 0 || stroking, !m.left, reversals.map(\.amp).reduce(0, +) / Double(reversals.count) <= 420 {
            let v = reversals.map(\.speed).reduce(0, +) / Double(reversals.count)
            shake = v > 1100 ? .fall : .purr
            reversals.removeAll(); cooldown = shake == .purr ? 0 : 3
        }

        // Where to look and stand: paws just behind the pointer.
        let reach: Float = 33
        func paw(_ h: Float) -> CGPoint { let g = projectGround(cos(h) * reach, sin(h) * reach); return CGPoint(x: CGFloat(g.x) * k, y: CGFloat(g.y) * k - 1) }
        let to = CGPoint(x: m.p.x - pos.x, y: m.p.y - pos.y), dist = hypot(to.x, to.y)
        let tail = trail ?? m.p, pull = CGPoint(x: m.p.x - tail.x, y: m.p.y - tail.y), leash = hypot(pull.x, pull.y), reachLeash = 12 * k
        trail = tail
        if leash > reachLeash {
            trail = CGPoint(x: m.p.x - pull.x / leash * reachLeash, y: m.p.y - pull.y / leash * reachLeash)
            wanted = atan2(Float(pull.y) / 0.62, Float(pull.x))
        }
        // Heading decided below once the goal is known: face where the body is
        // actually going. Facing the pointer while the goal lay the other way
        // made it walk backwards on a reversal.
        // Dragging something (left or right hold + move, e.g. a file): come
        // straight to the pointer and push/pull attached, like the web
        // Playground file drag -- the dot leash must not hold it behind.
        if m.leftClicks > 0 { downAt = m.p }
        if m.rightClicks > 0 { rightDownAt = m.p }
        if !m.left { downAt = nil }
        if !m.right { rightDownAt = nil }
        dragging = (downAt.map { hypot(m.p.x - $0.x, m.p.y - $0.y) > 6 } ?? false)
                || (rightDownAt.map { hypot(m.p.x - $0.x, m.p.y - $0.y) > 6 } ?? false)
        if !dragging, wasDragging, dotMode, dotDistance > 0 {
            softGoal = pos; leashLen = max(leashLen, Double(hypot(m.p.x - pos.x, m.p.y - pos.y)))
        }
        wasDragging = dragging
        let sens = min(3, max(0.25, sensitivity))
        mouseSpeed += (Double(moved) / max(dt, 0.001) - mouseSpeed) * (1 - exp(-11 * dt))
        // Dot distance, the original repo's way: a trail point dragged behind
        // the pointer; on a reversal it stays, the pointer passes the cat,
        // then drags it the other way -- no goal swinging round the pointer.
        if dotMode, dotDistance > 0, !dragging {
            let breathe = idle > 0.35 ? 1 + 0.045 * sin(clock * 1.7 + pers.rate * 2) : 1
            let closeness = animal == .dog ? 0.92 : animal == .bear ? 1.08 : 1
            let distFrac = min(140, max(0, dotDistance)) / 140
            let effDist = min(140, max(0, dotDistance)) * (1 + 0.9 * distFrac * distFrac)
            let wantLeash = effDist * Double(k) * (0.86 + 0.34 * tanh(mouseSpeed / 450)) * breathe * closeness + 32 * Double(k)   // + paw reach: feet on trail point
            leashLen += (wantLeash - leashLen) * (1 - exp(-5 * dt))
            var sg = softGoal ?? pos
            let tx = m.p.x - sg.x, ty = m.p.y - sg.y, td = hypot(tx, ty)
            if td > CGFloat(leashLen), td > 0.001 { sg = CGPoint(x: m.p.x - tx / td * CGFloat(leashLen), y: m.p.y - ty / td * CGFloat(leashLen)) }
            softGoal = sg
        } else if !dragging { softGoal = nil; leashLen = 0; if mouseSpeed <= 420 { velX = 0; velY = 0 } } else { softGoal = nil }
        func goalPoint() -> CGPoint { let q = paw(anim.heading); var g = softGoal ?? CGPoint(x: m.p.x - q.x, y: m.p.y - q.y)
            if m.pull { g.x += CGFloat(cos(m.pullAngle) * 26 * Double(k)); g.y += CGFloat(sin(m.pullAngle) * 0.62 * 26 * Double(k)) }; return g }
        var goal = goalPoint()
        var ex = goal.x - pos.x, ey = goal.y - pos.y, err = hypot(ex, ey)
        let carve = dotMode && dotDistance > 0 || dragging || mouseSpeed > 420 || Double(err) > 110 * Double(k)
        if act != .fall, act != .purr {
            if m.pull, err < 60 * k { wanted = Float(m.pullAngle + .pi) }
            else if err > 9 * k { wanted = atan2(Float(ey) / 0.62, Float(ex)) }
            else if m.ready || dragging || dotMode && dotDistance > 0 { wanted = atan2(Float(to.y) / 0.62, Float(to.x)) }
            else if idle > 0.35, !m.left { wanted = cos(wanted) <= 0 ? -2.35 : -0.8 }
        }
        if carve && hypot(velX, velY) > 200 * Double(k) && Double(err) > 180 * Double(k) && act != .fall && act != .purr {
            let gd = atan2(velY, velX)
            let velHeading = Float(atan2(sin(gd) / 0.62, cos(gd)))
            let ahead = wrapAngle(wanted - velHeading)
            if abs(ahead) > 1.25 { wanted = wrapAngle(velHeading + (ahead > 0 ? 1.25 : -1.25)) }
        }
        let locked = (act == .fall || act == .purr) && (!anim.finished || petting)
        var turnLeft: Float = 0
        if !locked {
            var turn = wrapAngle(wanted - anim.heading)
            // Turn around through the front, so the face stays in view.
            if !(carve && err > 9 * k), abs(turn) > 2.2, sin(wanted) < 0.4, sin(anim.heading + turn / 2) > 0.1 { turn -= turn > 0 ? 2 * .pi : -2 * .pi }
            // Reversing is a walking turn through the side (~4.4 rad/s, about
            // a second while stepping the arc below), not a flip on the spot.
            // Idle settling to face the viewer turns the same walking way.
            let fastTurn = max(0, min(1, (Double(err) / Double(k) - 190) / 220 + max(0, mouseSpeed - 500) / 1600))
            let turnCap = Float((4.4 + 0.9 * pers.turn) * (1 + 1.25 * fastTurn))
            let wantVel = max(-turnCap, min(turnCap, turn * Float(5.2 + 4 * fastTurn)))
            turnVel += (wantVel - turnVel) * Float(1 - exp(-(7 + 11 * fastTurn) * dt))
            var now = turnVel * Float(dt)
            if abs(now) > abs(turn) { now = turn; turnVel = turn / Float(dt) }
            anim.heading = wrapAngle(anim.heading + now)
            anim.turnRate += (turnVel - anim.turnRate) * Float(1 - exp(-(9 + 7 * fastTurn) * dt))
            turnLeft = turn - now
        } else { anim.turnRate = 0; turnVel = 0 }
        let turningWalk = !locked && abs(turnLeft) > 0.35 && act != .sleep && !m.ready && !m.pull && !dragging
        goal = goalPoint(); ex = goal.x - pos.x; ey = goal.y - pos.y; err = hypot(ex, ey)
        let fade = min(1, max(0, (3 - sens) / 2.25))   // personality fades out as sensitivity rises, so at full the animal is glued to the pointer exactly as before
        if pers.zigzag > 0, err > 0, !dragging {
            // A fox weaves: the goal sways sideways while it runs, settling back onto the pointer as it arrives.
            let sway = sin(clock * 8.5) * 9 * Double(k) * pers.zigzag * fade * min(1, max(0, velocity / 260)) * min(1, max(0, Double(err) / (50 * Double(k))))
            ex += CGFloat(-sin(anim.heading)) * CGFloat(sway); ey += CGFloat(cos(anim.heading) * 0.62) * CGFloat(sway); err = hypot(ex, ey)
        }
        gap = dist
        var speed: CGFloat = 0
        // Dizzy (and getting up after it) and purring under a stroke: stay exactly
        // where it is, however far the pointer goes, until it is done.
        if (recovering && (act == .fall || act == .wake)) || (petting && act == .purr) { velX = 0; velY = 0 }
        let pullIn: CGFloat = (recovering && (act == .fall || act == .wake)) || (petting && act == .purr) ? 0 : locked && act == .fall ? max(0, 1 - 90 / max(err, 1)) : 1
        if pullIn > 0 {
            var f = CGFloat(1 - exp(-(m.left ? 46.0 : 30.0) * sens * max(1, sens) * (1 + (pers.rate - 1) * fade) * dt)) * pullIn   // quadratic above 1: full sensitivity, no visible lag
            // Back on its feet after a dizzy spell: run to the pointer at a normal
            // run speed instead of closing a far gap in one exponential leap.
            if catchUp {
                if err <= 24 * k { catchUp = false }
                else {
                    catchUpT += dt
                    let ramp = min(1, catchUpT / 0.6), ease = ramp * ramp * (3 - 2 * ramp)
                    let boost = min(2, 1 + max(0, catchUpT - 1.5) * 0.5)   // pointer keeps fleeing: cap rises slowly, still no leap
                    let maxStep = 500 * (0.7 + 0.3 * pers.rate) * Double(k) * (0.6 + 0.4 * sens) * ease * boost * dt
                    f = min(f, CGFloat(maxStep) / max(err, 1))
                }
            }
            if carve {
                var dvx = Double(ex * f) / dt, dvy = Double(ey * f) / dt
                // Goal behind it: creep, do not slide backwards.
                let ha = atan2(Double(sin(anim.heading)) * 0.62, Double(cos(anim.heading)))
                let da = Double(wrapAngle(Float(atan2(dvy, dvx) - ha))), dv0 = hypot(dvx, dvy)
                if dv0 > 0.001 { let al = max(0, cos(da)), fastGoal = max(0, min(1, (Double(err) / Double(k) - 90) / 260)), sc = min(1, (120 + 1100 * fastGoal + 1500 * al * al) * Double(k) / dv0); dvx *= sc; dvy *= sc }
                let dv = hypot(dvx, dvy), cap = (840 + 460 * sens) * Double(k) * (0.7 + 0.3 * pers.rate)
                if dv > cap, dv > 0.001 { dvx *= cap / dv; dvy *= cap / dv }
                let vs0 = hypot(velX, velY), dvMag = hypot(dvx, dvy)
                if vs0 > 200 * Double(k), dvMag > 0.001 {
                    let limA = (4.5 + abs(Double(turnVel))) * dt
                    let dda = Double(wrapAngle(Float(atan2(dvy, dvx) - atan2(velY, velX))))
                    if abs(dda) > limA { let na2 = atan2(velY, velX) + max(-limA, min(limA, dda)); dvx = cos(na2) * dvMag; dvy = sin(na2) * dvMag }
                }
                let vb = 1 - exp(-28 * dt); velX += (dvx - velX) * vb; velY += (dvy - velY) * vb
                let vs = hypot(velX, velY)
                if vs > 60 * Double(k) {
                    let va = atan2(velY, velX), ha2 = atan2(Double(sin(anim.heading)) * 0.62, Double(cos(anim.heading)))
                    let da2 = Double(wrapAngle(Float(ha2 - va)))
                    if abs(da2) > 0.15 { let vrot = abs(Double(turnVel)) * 1.6 + 6 + 0.8 * pers.turn, lim = vrot * dt, na = va + max(-lim, min(lim, da2)), vsc = 0.88 + 0.12 * max(0, cos(da2)); velX = cos(na) * vs * vsc; velY = sin(na) * vs * vsc }
                }
                pos.x += CGFloat(velX * dt); pos.y += CGFloat(velY * dt); speed = CGFloat(hypot(velX, velY))
            } else { pos.x += ex * f; pos.y += ey * f; speed = err * f / CGFloat(dt) }
            if turningWalk, err < 70 * k {
                // Step forward along the heading while turning: walking arc.
                let arc = min(56, 20 + 6 * abs(Double(turnVel))) * Double(k) * sin(min(Double(abs(turnLeft)), .pi / 2)) * pers.gait
                let ax = Double(cos(anim.heading)) * arc * dt, ay = Double(sin(anim.heading)) * 0.62 * arc * dt
                pos.x += CGFloat(ax); pos.y += CGFloat(ay)
                if var sg2 = softGoal { sg2.x += CGFloat(ax); sg2.y += CGFloat(ay); softGoal = sg2 }
                speed = max(speed, CGFloat(arc))
            }
        }
        let unit = speed / k   // rig units per second
        let push = (Double(unit) - velocity) * (1 - exp(-pers.react * dt)); velocity += push
        anim.push = max(-1, min(1, Float(push / dt) / 2200))

        // Pick the move, most urgent first.
        anim.held = m.left || m.right || m.other

        scrollIdle = m.scroll != 0 ? 0 : scrollIdle + dt
        let moving = unit > 26 || err > 9 * k || turningWalk
        if recovering, act == .wake, anim.finished { recovering = false; catchUp = true; catchUpT = 0 }   // back on its feet: run back to the pointer below
        if petting, act == .purr, clock >= petUntil, shake != .purr { petting = false; if err > 24 * k { catchUp = true; catchUpT = 0 } }   // stroke over: run back at normal speed, no leap
        if let s = shake {
            if s == .fall { anim.heading = cos(anim.heading) <= 0 ? -2.75 : -0.4; wanted = anim.heading; recovering = true; petting = false; catchUp = false; anim.play(s, restart: true); cue = s }
            else if petting, act == .purr { petUntil = clock + 2 }   // still being stroked: enjoy it longer, no restart, no repeated sound
            else { petting = true; petUntil = clock + 2; catchUp = false; anim.play(s, restart: true); cue = s }
        }
        else if recovering, act == .fall, anim.finished { anim.dizzyWake = true; anim.play(.wake, restart: true) }   // sit swaying, straighten, stand, then walk
        else if recovering, act == .fall || act == .wake { }   // still dizzy / getting up: clicks and scroll wait
        else if petting, act == .purr, m.leftClicks + m.rightClicks + m.otherClicks == 0 { }   // still being stroked: stay enjoying it
        else if m.leftClicks > 0 { anim.play(.leftPaw, restart: true); cue = .leftPaw }
        else if m.rightClicks > 0 { anim.play(.rightPaw, restart: true); cue = .rightPaw }
        else if m.otherClicks > 0 { anim.play(.bothPaws, restart: true); cue = .bothPaws }
        else if dragging { anim.play(err > 30 * k ? (unit > (act == .run ? CGFloat(pers.runKeep) : CGFloat(pers.runAt)) ? .run : .walk) : .drag) }   // far: run to the pointer; attached: push/pull pose
        else if m.pull, !moving { anim.play(.drag) }   // menarik pinggir: held pull pose, oriented to the edge
        else if m.ready, !moving { anim.play(.drag) }   // siap mendorong: held push pose while hovering clickable/text
        else if let v = m.volume {
            anim.loudness = v
            let again = act == .meow
            anim.play(.meow, restart: true); cue = .meow
            if again { anim.step(0.13) }          // already talking: skip the pop-in
        }
        else if act.duration != nil, !anim.finished, !(moving && (act == .stretch || act == .wake) && dist > 70 * k) { }
        else if scrollIdle < 0.32, abs(m.scroll) > 0 || act == .roll { if act != .roll { cue = .roll }; anim.play(.roll) }
        else if moving {
            if act == .sleep, anim.t > 3, dist < 90 * k { anim.play(.wake) }
            else { anim.play(unit > (act == .run ? CGFloat(pers.runKeep) : CGFloat(pers.runAt)) ? .run : .walk) }
        }
        else if m.busy { anim.play(.loading) }
        else if act == .sleep, idle < 0.1 { anim.play(.wake) }
        else if idle > (toy == .none ? pers.sleepAfter : pers.sleepToy), allowSleep { anim.play(.sleep) }
        else if toy != .none, calm > playFrom {
            anim.toys = toy
            if calm < playFrom + playFor { anim.play(.play) } else { playFrom = calm + .random(in: 8...14) * pers.playFrom; playFor = .random(in: 14...20) * pers.playFor; anim.play(.sit) }
        }
        else if idle > pers.sitAfter { if idle > nextStretch { nextStretch = idle + .random(in: 14...24) * pers.stretch; anim.play(.stretch, restart: true) } else { anim.play(.sit) } }
        else { anim.play(.idle) }

        anim.gait = turningWalk && anim.act == .walk ? max(1.5 * Float(pers.gait), Float(pers.gait) * Float(min(2.6, max(1.1, unit / 55)))) : (m.ready || m.pull) && anim.act == .drag && !dragging ? 0.12 : Float(pers.gait) * (anim.act == .run ? Float(min(4.2, max(2, unit / 100))) : Float(min(2.6, max(1.1, unit / 55))))
        if m.scroll != 0 { anim.rollSpeed = max(4, min(16, Float(abs(m.scroll)) * 1.1 + 4)) * (m.scroll > 0 ? -1 : 1) }
        anim.step(Float(dt))
    }
    func jump(to p: CGPoint) { pos = p; last = p; trail = nil; recovering = false; catchUp = false; petting = false; softGoal = nil; leashLen = 0; mouseSpeed = 0; velX = 0; velY = 0; dragging = false; wasDragging = false; downAt = nil; rightDownAt = nil }
}
