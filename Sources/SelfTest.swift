import AppKit
import QuartzCore
import SwiftUI
import simd

/// Tests that use a scripted mouse, so the real pointer is never moved.
enum SelfTest {
    /// Runs the follower without any window and checks each reaction.
    static func logic() -> Bool {
        var ok = true
        func check(_ n: String, _ b: Bool, _ note: String = "") { print(b ? "PASS" : "FAIL", n, note); ok = ok && b }
        func run(_ secs: Double, _ f: Follower, _ g: (Double, Int) -> MouseSample) -> Set<Act> { var s = Set<Act>(); for i in 0..<Int(secs * 60) { f.step(1 / 60, g(Double(i) / 60, i)); s.insert(f.anim.act) }; return s }
        func at(_ x: CGFloat, _ y: CGFloat) -> MouseSample { var m = MouseSample(); m.p = CGPoint(x: x, y: y); return m }
        func fresh() -> Follower { let f = Follower(); f.size = 0.72; f.jump(to: CGPoint(x: 500, y: 500)); _ = run(1.5, f) { _, _ in at(500, 500) }; return f }

        var f = fresh(); check("settles to idle", f.anim.act == .idle, f.anim.act.rawValue)
        let paw = projectGround(cos(f.anim.heading) * 33, sin(f.anim.heading) * 33)
        check("paws rest on the pointer", hypot(f.pos.x + CGFloat(paw.x) * 0.72 - 500, f.pos.y + CGFloat(paw.y) * 0.72 - 501) < 2)
        for (n, x, y) in [("right", 900.0, 500.0), ("left", 100, 500), ("up", 500, 900), ("down", 500, 100)] {
            f = fresh(); let s = run(0.6, f) { _, _ in at(x, y) }
            check("runs \(n)", s.contains(.run)); check("catches up \(n)", hypot(f.pos.x - x, f.pos.y - y) < 45, "gap \(Int(f.gap))")
        }
        for (n, a) in [("right", Float(0)), ("left", .pi), ("up", .pi / 2), ("down", -.pi / 2)] { for v in [60.0, 150, 400] {
            f = fresh(); _ = run(1, f) { t, _ in at(500 + CGFloat(cos(a)) * v * t, 500 + CGFloat(sin(a)) * v * t) }
            check("faces \(n) when going \(n) at \(Int(v))", abs(wrapAngle(f.anim.heading - a)) < 0.3, "\(f.anim.heading)")
        } }
        // Chasing a still, far pointer: face the pointer, not the idle diagonal.
        for a in [0.0, .pi / 4, .pi / 2, 3 * .pi / 4, .pi, -3 * .pi / 4, -.pi / 2, -.pi / 4] {
            f = fresh(); f.sensitivity = 0.25
            let mx = 500 + 420 * cos(a), my = 500 + 420 * sin(a); var worst: Float = 0
            for i in 0..<130 {   // walking turn first (~1s), then faces it
                f.step(1 / 60, at(CGFloat(mx), CGFloat(my)))
                if i >= 60, f.gap > 60 { worst = max(worst, abs(wrapAngle(f.anim.heading - atan2(Float(my - Double(f.pos.y)) / 0.62, Float(mx - Double(f.pos.x)))))) }
            }
            check("faces the still pointer while chasing at \(Int(a * 180 / .pi)) degrees", worst < 0.2, "\(worst)")
        }
        f = fresh(); var worst: Float = 0; _ = run(20, f) { t, i in   // frantic use: the springs must never fly apart
            var m = at(500 + 380 * CGFloat(sin(t * 3.1) * cos(t * 1.7)), 500 + 300 * CGFloat(sin(t * 2.3))); m.leftClicks = i % 47 == 0 ? 1 : 0; m.scroll = i % 200 < 30 ? 6 : 0
            let p = f.anim.pose; worst = max(worst, simd_length(p.head), simd_length(p.hip), simd_length(p.chest), simd_length(p.fl)); if worst.isNaN { worst = 999 }; return m }
        check("body holds together", worst < 95, "\(worst)")
        f = fresh(); for _ in 0..<40 { var m = at(900, 500); m.leftClicks = 1; f.step(0.5, m) }
        check("survives a slow computer", simd_length(f.anim.pose.head) < 95)
        f = fresh(); check("slow move walks", run(1, f) { t, _ in at(500 + 90 * t, 500) }.contains(.walk))
        f = fresh(); check("left click", run(0.1, f) { _, i in var m = at(500, 500); m.leftClicks = i == 2 ? 1 : 0; return m }.contains(.leftPaw))
        f = fresh(); check("right click", run(0.1, f) { _, i in var m = at(500, 500); m.rightClicks = i == 2 ? 1 : 0; return m }.contains(.rightPaw))
        f = fresh(); check("middle click", run(0.1, f) { _, i in var m = at(500, 500); m.otherClicks = i == 2 ? 1 : 0; return m }.contains(.bothPaws))
        f = fresh(); check("drag", run(0.5, f) { t, i in var m = at(500 + 100 * t, 500); m.left = true; m.leftClicks = i == 0 ? 1 : 0; return m }.contains(.drag))
        _ = run(1, f) { _, _ in at(550, 500) }; check("drag ends", f.anim.act == .idle, f.anim.act.rawValue)
        f = fresh(); check("scroll rolls", run(0.4, f) { _, _ in var m = at(500, 500); m.scroll = 4; return m }.contains(.roll))
        _ = run(1, f) { _, _ in at(500, 500) }; check("roll ends", f.anim.act == .idle, f.anim.act.rawValue)
        f = fresh(); check("volume talks", run(0.1, f) { _, i in var m = at(500, 500); m.volume = i == 1 ? 0.5 : nil; return m }.contains(.meow))
        f = fresh(); check("busy waits", run(0.2, f) { _, _ in var m = at(500, 500); m.busy = true; return m }.contains(.loading))
        f = fresh(); var s = run(1.6, f) { t, _ in at(500 + 35 * CGFloat(sin(t * 2 * .pi * 3)), 500) }; check("gentle shake purrs", s.contains(.purr) && !s.contains(.fall))
        f = fresh(); s = run(1.6, f) { t, _ in at(500 + 150 * CGFloat(sin(t * 2 * .pi * 4)), 500) }; check("hard shake falls", s.contains(.fall) && !s.contains(.purr))
        f = fresh()
        for i in 0..<200 where f.anim.act != .purr { f.step(1 / 60.0, at(500 + CGFloat(35 * sin(Double(i) / 60 * 2 * .pi * 3)), 500)) }
        do {
            let strokedAt = f.pos; var busy = 0
            for i in 0..<100 {
                let q = Double(i) / 60 * 2.2
                f.step(1 / 60.0, at(500 + CGFloat(400 * sin(q)), 900 - CGFloat(400 * cos(q))))
                if f.anim.act == .purr { busy += 1 }
            }
            check("stays put while purring, however far the pointer goes", busy == 100 && f.pos == strokedAt)
            var biggestStep: CGFloat = 0, beforeStep = f.pos
            for _ in 0..<(60 * 4) { f.step(1 / 60.0, at(900, 900)); biggestStep = max(biggestStep, hypot(f.pos.x - beforeStep.x, f.pos.y - beforeStep.y)); beforeStep = f.pos }
            check("after the stroke runs back at normal speed, no leap", biggestStep < 12 && f.gap < 45)
        }
        f = fresh()
        for i in 0..<200 where f.anim.act != .purr { f.step(1 / 60.0, at(500 + CGFloat(35 * sin(Double(i) / 60 * 2 * .pi * 3)), 500)) }
        do {
            let strokedAt = f.pos; var busy = 0
            for i in 0..<(60 * 4) { f.step(1 / 60.0, at(f.pos.x + CGFloat(35 * sin(Double(i) / 60 * 2 * .pi * 3)), f.pos.y)); if f.anim.act == .purr { busy += 1 } }
            check("continued stroking nearby extends the purr in place", busy > 60 * 3 && f.pos == strokedAt)
        }
        f = fresh()
        for i in 0..<200 where f.anim.act != .fall { f.step(1 / 60.0, at(500 + CGFloat(150 * sin(Double(i) / 60 * 2 * .pi * 4)), 500)) }
        do {
            let fell = f.pos; var busy = 0
            for i in 0..<100 {
                let q = Double(i) / 60 * 2.2
                f.step(1 / 60.0, at(500 + CGFloat(400 * sin(q)), 900 - CGFloat(400 * cos(q))))
                if f.anim.act == .fall { busy += 1 }
            }
            check("stays put while dizzy, however far the pointer goes", busy == 100 && f.pos == fell, "\(busy) dizzy frames")
            var seq: [Act] = [], worst: Float = 0, chasing = -1, wakeFrames = 0, sitFrames = 0, headSway: Float = 0
            for i in 0..<(60 * 4) {
                f.step(1 / 60.0, at(900, 900)); if seq.last != f.anim.act { seq.append(f.anim.act) }
                if f.anim.act == .wake { wakeFrames += 1; headSway = max(headSway, abs(f.anim.pose.headRoll)); if f.anim.pose.hip.z < 24, f.anim.pose.chest.z > 30 { sitFrames += 1 } }
                if f.anim.act == .walk || f.anim.act == .run {
                    if chasing < 0 { chasing = i }
                    if i - chasing > 12, f.gap > 100 { worst = max(worst, abs(wrapAngle(f.anim.heading - atan2(Float(900 - Double(f.pos.y)) / 0.62, Float(900 - Double(f.pos.x)))))) }
                }
            }
            let wakeAt = seq.firstIndex(of: .wake), chaseAt = seq.firstIndex { $0 == .walk || $0 == .run }
            check("gets up first, then chases the pointer again", wakeAt != nil && chaseAt != nil && wakeAt! < chaseAt! && f.gap < 45, "\(seq) gap \(Int(f.gap))")
            check("faces the pointer while running back after a dizzy spell", worst < 0.2, "\(worst)")
            check("dizzy wake sits swaying before standing", wakeFrames >= 72 && sitFrames >= 20 && headSway > 0.12, "\(wakeFrames) wake, \(sitFrames) sit, sway \(headSway)")
        }
        f = fresh(); s = run(60, f) { _, _ in at(500, 500) }; check("sits, then sleeps", s.contains(.sit) && f.anim.act == .sleep)
        check("wakes", run(0.3, f) { _, _ in at(530, 500) }.contains(.wake))
        f = fresh(); f.allowSleep = false; check("no nap when off", !run(60, f) { _, _ in at(500, 500) }.contains(.sleep))
        let dog = Personality.for(.dog), bear = Personality.for(.bear), fox = Personality.for(.fox), cat = Personality.for(.cat)
        check("personalities differ", dog.runAt < cat.runAt && bear.runAt > cat.runAt && fox.turn > dog.turn && bear.turn < cat.turn && bear.gait < cat.gait && dog.gait > cat.gait && fox.zigzag > 0 && cat.zigzag == 0)
        f = fresh(); f.animal = .dog; check("dog runs at a trot", run(1, f) { t, _ in at(500 + 130 * t, 500) }.contains(.run))
        f = fresh(); f.animal = .bear; s = run(1, f) { t, _ in at(500 + 130 * t, 500) }; check("bear only walks at a trot", s.contains(.walk) && !s.contains(.run))
        f = fresh(); f.animal = .bear; _ = run(25, f) { _, _ in at(500, 500) }; check("bear naps sooner", f.anim.act == .sleep, f.anim.act.rawValue)
        f = fresh(); f.animal = .bear; f.sensitivity = 3; _ = run(0.5, f) { _, _ in at(900, 500) }; check("full sensitivity still glues the bear to the pointer", f.gap < 30, "gap \(Int(f.gap))")
        func left(_ toy: Plaything) -> Follower { let f = fresh(); f.toy = toy; return f }
        f = left(.yarn); check("does not play too soon", !run(8, f) { _, _ in at(500, 500) }.contains(.play)); s = run(40, f) { _, _ in at(500, 500) }
        check("plays when left alone, with breaks", s.contains(.play) && s.contains(.sit) && !s.contains(.sleep)); _ = run(40, f) { _, _ in at(500, 500) }; check("sleeps after playing", f.anim.act == .sleep)
        f = left(.fish); check("plays nothing while you type", !run(60, f) { _, i in var m = at(500, 500); m.typed = i % 60 == 0; return m }.contains(.play))
        for toy in Plaything.real {
            f = left(toy); _ = run(18, f) { _, _ in at(500, 500) }; check("plays with \(toy.rawValue)", f.anim.act == .play && f.anim.toy == toy && f.anim.toyShow > 0.95)
            var jump: Float = 0, body: Float = 0, was = toy.spot(0).p; for i in 1..<3000 { let p = toy.spot(Float(i) / 120).p; jump = max(jump, simd_length(p - was)); was = p }
            let a = Animator(); a.toys = toy; a.play(.play); for _ in 0..<1500 { a.step(1 / 60); body = max(body, simd_length(a.pose.head), simd_length(a.pose.fl), simd_length(a.pose.hl)) }
            check("\(toy.rawValue) moves smoothly", jump < 5 && body < 95, "\(jump) \(body)")
            _ = run(0.1, f) { _, _ in at(560, 500) }; check("drops the \(toy.rawValue) when the mouse moves", f.anim.act != .play); _ = run(0.4, f) { _, _ in at(560, 500) }; check("and it is gone", f.anim.toyShow < 0.02)
        }
        f = left(.none); check("no toy, no play", !run(39, f) { _, _ in at(500, 500) }.contains(.play)); f = left(.any); _ = run(18, f) { _, _ in at(500, 500) }; check("surprise picks a real toy", Plaything.real.contains(f.anim.toy) && f.anim.act == .play)
        func cues(_ secs: Double, _ g: (Double, Int) -> MouseSample) -> [Act] { let f = fresh(); var l: [Act] = []; for i in 0..<Int(secs * 60) { f.step(1 / 60, g(Double(i) / 60, i)); if let c = f.cue { l.append(c) } }; return l }
        check("one sound per click", cues(1) { _, i in var m = at(500, 500); m.leftClicks = i == 2 ? 1 : 0; return m } == [.leftPaw])
        check("one sound per scroll", cues(1) { _, _ in var m = at(500, 500); m.scroll = 4; return m } == [.roll])
        check("one sound per volume change", cues(1) { _, i in var m = at(500, 500); m.volume = i == 1 ? 0.5 : nil; return m } == [.meow])
        check("hard shake sounds once", cues(1.6) { t, _ in at(500 + 150 * CGFloat(sin(t * 2 * .pi * 4)), 500) } == [.fall])
        check("moving and resting are silent", cues(60) { t, _ in at(500 + min(400, 300 * t), 500) }.isEmpty)
        let broken = Sounds.shared.broken(); check("every sound file plays", broken.isEmpty, broken.joined(separator: " "))
        for _ in 0..<200 { let r = Style.random(); if (try? JSONDecoder().decode(Style.self, from: JSONEncoder().encode(r))) != r { check("style round trip", false) } }
        f = fresh(); _ = run(0.6, f) { _, _ in at(900, 500) }; _ = run(1.5, f) { _, _ in at(900, 500) }
        check("turns back to face you", abs(wrapAngle(f.anim.heading + 0.8)) < 0.1, "\(f.anim.heading)")
        // Pointer modes: animal full (no dot), small dot to chase, normal arrow.
        // Dot distance: soft leash behind the travel direction, dot stays visible.
        for a in [0.0, Double.pi / 4, .pi / 2, 3 * .pi / 4, .pi, -3 * .pi / 4, -.pi / 2, -.pi / 4] {
            f = fresh(); f.dotMode = true; var mx = 500.0, my = 500.0
            for i in 0..<150 { mx = 500 + cos(a) * 3.2 * Double(i); my = 500 + sin(a) * 3.2 * Double(i); f.step(1 / 60.0, at(CGFloat(mx), CGFloat(my))) }
            _ = run(4, f) { _, _ in at(CGFloat(mx), CGFloat(my)) }
            let behind = (mx - Double(f.pos.x)) * cos(a) + (my - Double(f.pos.y)) * sin(a)
            let side = abs(-(mx - Double(f.pos.x)) * sin(a) + (my - Double(f.pos.y)) * cos(a))
            let face = abs(wrapAngle(f.anim.heading - Float(atan2((my - Double(f.pos.y)) / 0.62, mx - Double(f.pos.x)))))
            check("settles behind the dot at \(Int(a * 180 / .pi)) degrees, facing it", behind > 34 && side < 26 && face < 0.35, "behind \(Int(behind)) side \(Int(side)) gap \(Int(f.gap))")
        }
        f = fresh(); f.dotMode = true; f.dotDistance = 0; _ = run(3, f) { _, _ in at(800, 500) }
        check("dot distance 0 glues on like before", f.gap < 45, "gap \(Int(f.gap))")
        f = fresh(); f.dotMode = true; f.dotDistance = 140; var mx2 = 500.0
        for i in 0..<300 { mx2 = 500 + 3.2 * Double(i); f.step(1 / 60.0, at(CGFloat(mx2), 500)) }
        _ = run(6, f) { _, _ in at(CGFloat(mx2), 500) }
        check("dot distance full is really far", f.gap > 170, "gap \(Int(f.gap))")
        // Dragging a file in dot mode: come to the pointer and push attached (v1.6.8).
        f = fresh(); f.dotMode = true; f.dotDistance = 140
        _ = run(2, f) { t, i in var m = at(CGFloat(700 + 240 * t), 500); m.left = true; m.leftClicks = i == 0 ? 1 : 0; return m }
        check("left drag comes to the pointer and pushes attached", f.gap < 60 && f.anim.act == .drag, "gap \(Int(f.gap)) act \(f.anim.act)")
        f = fresh(); f.dotMode = true; f.dotDistance = 140
        _ = run(2, f) { t, i in var m = at(CGFloat(700 + 240 * t), 500); m.right = true; m.rightClicks = i == 0 ? 1 : 0; return m }
        check("right drag comes to the pointer and pulls attached", f.gap < 60 && f.anim.act == .drag, "gap \(Int(f.gap)) act \(f.anim.act)")
        f = fresh(); f.dotMode = true; var gaps: [Double] = []; var pts: [CGPoint] = []
        for i in 0..<110 { f.step(1 / 60.0, at(CGFloat(300 + 5 * i), 500)); pts.append(f.pos); gaps.append(Double(f.gap)) }
        for i in 0..<110 { f.step(1 / 60.0, at(850, CGFloat(500 + 5 * i))); pts.append(f.pos); gaps.append(Double(f.gap)) }
        var maxDev = 0.0; let pa = pts[100], pb = pts[pts.count - 1]
        for q in pts.dropFirst(100) { maxDev = max(maxDev, abs(Double((pb.y - pa.y) * q.x - (pb.x - pa.x) * q.y + pb.x * pa.y - pb.y * pa.x)) / hypot(Double(pb.y - pa.y), Double(pb.x - pa.x))) }
        check("dot leash curves and breathes, not on rails", maxDev > 18 && (gaps.dropFirst(60).max() ?? 0) - (gaps.dropFirst(60).min() ?? 0) > 18, "curve \(Int(maxDev))")
        f = fresh(); f.dotMode = true; f.dotDistance = 140
        var backFrames = 0, moveFrames = 0, leftFace = 0, maxStepRev = 0.0, prevRev = f.pos
        func revStep(_ mxRev: Double) { f.step(1 / 60.0, at(CGFloat(mxRev), 500))
            let vxRev = Double(f.pos.x - prevRev.x) * 60, vyRev = Double(f.pos.y - prevRev.y) * 60
            maxStepRev = max(maxStepRev, hypot(Double(f.pos.x - prevRev.x), Double(f.pos.y - prevRev.y)))
            if hypot(vxRev, vyRev) > 120 { moveFrames += 1; if abs(wrapAngle(f.anim.heading - Float(atan2(vyRev / 0.62, vxRev)))) > 1.9 { backFrames += 1 } }
            prevRev = f.pos }
        for i in 0..<180 { revStep(600 + 4 * Double(i)) }
        for _ in 0..<120 { revStep(1316) }
        for i in 0..<240 { revStep(1316 - 4 * Double(i)); if i > 90, i < 200, cos(f.anim.heading) < -0.3 { leftFace += 1 } }
        check("reversal never walks backwards or teleports", backFrames == 0 && maxStepRev < 26 && leftFace > 88, "back \(backFrames)/\(moveFrames) step \(maxStepRev) leftFace \(leftFace)")
        // Reversing / idle settling is a walking arc turn, not a flip (v1.6.9).
        f = fresh(); f.dotMode = true; var mx3 = 400.0
        for _ in 0..<180 { mx3 += 3; f.step(1 / 60.0, at(CGFloat(mx3), 500)) }
        _ = run(2, f) { _, _ in at(CGFloat(mx3), 500) }
        let tx3 = Double(f.pos.x) - 160; var maxAng = 0.0, path3 = 0.0, prevH3 = f.anim.heading, prevP3 = f.pos, walk3 = 0, turn3 = 0
        for _ in 0..<240 { f.step(1 / 60.0, at(CGFloat(tx3), 500)); let dh = Double(abs(wrapAngle(f.anim.heading - prevH3))); maxAng = max(maxAng, dh * 60)
            path3 += hypot(Double(f.pos.x - prevP3.x), Double(f.pos.y - prevP3.y))
            if dh > 0.015 { turn3 += 1; if f.anim.act == .walk || f.anim.act == .run { walk3 += 1 } }
            prevH3 = f.anim.heading; prevP3 = f.pos }
        check("reversing walks an arc, no flip", maxAng < 5.6 && turn3 > 28 && Double(walk3) > Double(turn3) * 0.7 && path3 > 18, "ang \(maxAng) turn \(turn3) walk \(walk3) path \(Int(path3))")
        f = fresh(); f.anim.heading = 0; var maxAng2 = 0.0, path4 = 0.0, prevH4: Float = 0, prevP4 = f.pos, walk4 = 0
        for _ in 0..<240 { f.step(1 / 60.0, at(533, 500)); let dh = Double(abs(wrapAngle(f.anim.heading - prevH4))); maxAng2 = max(maxAng2, dh * 60)
            path4 += hypot(Double(f.pos.x - prevP4.x), Double(f.pos.y - prevP4.y))
            if f.anim.act == .walk { walk4 += 1 }; prevH4 = f.anim.heading; prevP4 = f.pos }
        check("idle settle turns walking to face front", maxAng2 < 5.6 && walk4 > 8 && path4 > 6 && abs(wrapAngle(f.anim.heading + 0.8)) < 0.2, "ang \(maxAng2) walk \(walk4) path \(Int(path4)) heading \(f.anim.heading)")
        check("pointer mode: animal is the whole mouse", Overlay.pointerMode(hideArrow: true, showDot: false, typing: false) == "none")
        check("pointer mode: arrow becomes a small dot to chase", Overlay.pointerMode(hideArrow: false, showDot: true, typing: false) == "dot")
        check("pointer mode: dot rests while typing", Overlay.pointerMode(hideArrow: false, showDot: true, typing: true) == "none")
        f = fresh(); check("ready hover holds the push pose", run(0.5, f) { _, _ in var m = at(500, 500); m.ready = true; return m }.contains(.drag))
        f = fresh(); _ = run(0.5, f) { _, _ in var m = at(500, 500); m.ready = true; return m }
        check("ready pose holds still", f.anim.act == .drag && f.anim.gait < 0.2, "\(f.anim.act) gait \(f.anim.gait)")
        _ = run(0.6, f) { _, _ in at(500, 500) }; check("ready pose ends when hover ends", f.anim.act == .idle, "\(f.anim.act)")
        f = fresh(); _ = run(0.8, f) { _, _ in var m = at(500, 500); m.pull = true; m.pullAngle = 0; return m }
        check("resize hover pulls the edge, body outside it", f.anim.act == .drag && abs(wrapAngle(f.anim.heading - .pi)) < 0.35 && f.pos.x > 500, "\(f.anim.act) heading \(f.anim.heading) x \(f.pos.x)")
        _ = run(2, f) { _, _ in at(500, 500) }; check("pull pose ends when hover ends", f.anim.act == .idle, "\(f.anim.act)")
        check("pointer mode: normal arrow stays", Overlay.pointerMode(hideArrow: false, showDot: false, typing: false) == "own")
        if ProcessInfo.processInfo.environment["CATCURSOR_DIR"] != nil {
            let q = Model(), was = (q.sounds, q.soundVolume); q.sounds = false; q.soundVolume = 0.3
            check("sound settings are remembered", { let r = Model(); return !r.sounds && r.soundVolume == 0.3 }()); (q.sounds, q.soundVolume) = was
            let a = Model(); a.selected = "marmalade"; a.edit { $0.fur = "3366FF" }; a.edit { $0.name = "Blue" }
            check("editing a built-in makes one copy", a.custom.count == 1 && a.current.name == "Blue" && Style.builtins[1].fur == "F08C2E")
            a.save(); let b = Model(); check("custom style survives a restart", b.custom == a.custom && b.current == a.current)
            b.remove(b.current); check("delete falls back to Midnight", b.custom.isEmpty && b.current.id == "midnight")
        }
        if let en = Lang.english {     // only inside the finished app, where the language files are
            let ids = Lang.all.filter { $0.file == nil }.map(\.id); check("ships five languages", Set(ids).isSuperset(of: ["en", "zh-Hans", "fr", "ja", "es"]), "\(ids)")
            for l in Lang.all where l.file == nil && l.id != "en" { let gone = en.texts.keys.filter { Language.base($0) == $0 && l.texts[$0] == nil }; check("\(l.name) is complete", gone.isEmpty, gone.joined(separator: " ")) }
            var missing: [String] = []; func need(_ k: String) { if en.texts[k] == nil { missing.append(k) } }
            Act.allCases.forEach { need("move.\($0.rawValue)") }; Plaything.allCases.forEach { need("toy.\($0.rawValue)") }; Animal.allCases.forEach { need("animal.\($0.rawValue)") }; Pattern.allCases.forEach { need("pattern.\($0)") }; Accessory.allCases.forEach { need("wear.\($0.rawValue)") }; Power.allCases.forEach { need("power.\($0.rawValue)") }; Style.builtins.forEach { need("style.\($0.id)") }
            check("every move and style has a text", missing.isEmpty, missing.joined(separator: " "))
            Lang.use("en"); check("English stays as it was", Style.builtins.allSatisfy { $0.title == $0.name && $0.says == $0.word } && Animal.cat.label == "Cat" && L("menu.off") == "Turn Off" && L("cursor.login") == "Open when I log in")
            func finds(_ w: [String]) -> String? { Lang.match(w)?.id }
            check("follows the computer", finds(["fr-CA"]) == "fr" && finds(["zh-CN"]) == "zh-Hans" && finds(["zh-Hans-SG"]) == "zh-Hans" && finds(["es_MX"]) == "es" && finds(["ja"]) == "ja" && finds(["xx", "ja-JP"]) == "ja" && finds(["en-GB", "fr"]) == "en")
            check("Traditional Chinese readers don't get Simplified", finds(["zh-Hant-TW"]) == nil && finds(["zh-HK"]) == nil)
            Lang.use("fr"); var mine = Style.builtins[8]; let shown = mine.title; mine.id = "X"; mine.name = "Bear"; mine.word = "Hello"
            check("built-in styles are translated, own names and words are not", shown == "Ours" && mine.title == "Bear" && mine.says == "Hello" && Style.builtins[8].says == "GROAR !")
            check("a copy of a copy keeps its name", Model.copyName("Ours") == "Ours à moi" && Model.copyName("Ours à moi") == "Ours à moi")
            check("fills in words", L("delete.ask", ["name": "{name} $1"]) == "Supprimer « {name} $1 » ?")
            func read(_ s: String) -> Language? { try? Language(Data(s.utf8), id: "t", english: en.texts) }
            let bits = read(#"{"language":"Test","code":"xx","texts":{"tab.style":"Look","delete.ask":"Gone?","nonsense":"x","tab.cursor":5,"edit.nose":" ","menu.off.mac":"Uit"}}"#)
            check("keeps only the good lines of a file", bits?.texts == ["tab.style": "Look", "menu.off.mac": "Uit"], "\(bits?.texts ?? [:])")
            check("refuses broken files", read("{") == nil && read("[]") == nil && read(#"{"texts":{"tab.style":"x"}}"#) == nil && read(#"{"language":"A","texts":{}}"#) == nil)
            check("the file to translate opens again", read(Lang.template())?.texts.count == en.texts.count && Lang.template().contains("My language"))
            if ProcessInfo.processInfo.environment["CATCURSOR_DIR"] != nil {
                let u = Store.folder.appendingPathComponent("in.json"); try? #"{"language":"Nederlands","code":"nl","author":"../../An na","texts":{"tab.style":"Stijl"}}"#.write(to: u, atomically: true, encoding: .utf8)
                let l = try? Lang.add(u), m = Model(); m.language = l?.id ?? ""
                check("somebody's own language works", L("tab.style") == "Stijl" && L("tab.cursor") == "Cursor" && finds(["nl-BE"]) == l?.id, l?.id ?? "")
                check("its file stays in its folder", l?.file?.deletingLastPathComponent().resolvingSymlinksInPath().path == Lang.folder.resolvingSymlinksInPath().path)
                check("the language is remembered", { _ = Model(); return Lang.now?.id == l?.id }()); let had = Lang.all.count; _ = try? Lang.add(u); check("adding it again replaces it", Lang.all.count == had)
                try? FileManager.default.removeItem(at: Lang.folder); m.language = ""
                check("yarn is the first design", m.look == .yarn); m.look = .parts; check("the chosen design is remembered", Model().look == .parts); m.look = .yarn
                var gone = 0; let bar = NSStatusBar.system.statusItem(withLength: 24); var p: MenuPanel? = bar.button.map { MenuPanel(CatMenu(model: m, yarnOut: false, throwYarn: {}, customize: {}, quit: {}), under: $0) { gone += 1 } }
                let z = p?.frame.size ?? .zero; check("the menu has a size and can take keys", z.width == 336 && z.height > 400 && z.height < 620 && p?.canBecomeKey == true, "\(z)")
                p?.close(); p?.close(); check("the menu closes once", gone == 1, "\(gone)"); p = nil; NSStatusBar.system.removeStatusItem(bar)
            }
            Lang.use("en")
        }
        // Heroes
        check("six heroes", Style.builtins.filter { $0.power != .none }.count == 6)
        let old = #"{"pattern":1,"name":"Old","accent":"E5B437","accessory":"collar","fluff":1,"outline":"FAFAF7","ears":1,"word":"MEOW!","head":1,"emoji":"🐸","pupil":"15181C","eye":"F2D24B","accessoryColor":"D8392F","animal":"cat","eyeSize":1,"outlineWidth":1,"fur2":"59626F","pupilSize":0.8,"inner":"C8A3A6","nose":true,"chub":1,"tail":1,"id":"OLD","fur":"8E97A3"}"#
        check("styles saved before heroes still open", (try? JSONDecoder().decode(Style.self, from: Data(old.utf8)))?.power == Power.none)
        for s in Style.builtins {
            let p = Powers(), hero = s.power != .none; f = fresh(); var most = 0, slow = 0.0
            func go(_ secs: Double, _ g: (Double, Int) -> MouseSample) { for i in 0..<Int(secs * 60) { f.step(1 / 60, g(Double(i) / 60, i)); let t = CACurrentMediaTime(); p.step(1 / 60, s.power, style: s, feet: f.pos, k: 0.72, act: f.anim.act, cue: f.cue, paw: f.pos); most = max(most, p.sparks(s, k: 0.72).count); slow = max(slow, CACurrentMediaTime() - t) } }
            go(3) { t, _ in at(500 + 700 * sin(t * 4), 500 + 300 * cos(t * 5)) }; let trail = most
            most = 0; go(3) { _, _ in at(500, 500) }; most = 0; go(0.4) { _, i in var m = at(500, 500); m.leftClicks = i == 2 ? 1 : 0; return m }
            check("\(s.name): trail and tap", hero ? trail > 15 && most > 3 : trail == 0 && most == 0, "trail \(trail), tap \(most), slowest \(String(format: "%.2f", slow * 1000)) ms")
            go(45) { _, _ in at(500, 500) }; check("\(s.name): nothing left while asleep", p.empty)
            _ = trail
        }
        return ok
    }

    /// Plays every reaction on screen with a scripted pointer, saving pictures of the overlay window only.
    static func run(_ o: Overlay, _ m: Model) {
        let s = NSScreen.main!.frame, c = CGPoint(x: s.midX, y: s.midY)
        o.script = { t in
            var x = MouseSample(); x.p = c
            switch t {
            case ..<1.5: x.p = CGPoint(x: c.x + 300 * cos(t * 3), y: c.y + 160 * sin(t * 3))
            case ..<3: x.leftClicks = 0; if abs(t - 2.2) < 0.009 { x.leftClicks = 1 }
            case ..<4: x.scroll = 5
            case ..<5.5: if abs(t - 4.4) < 0.009 { x.volume = 0.8 }
            case ..<7: x.p = CGPoint(x: c.x + 160 * sin(t * 25), y: c.y)
            case ..<(CommandLine.arguments.contains("--long") ? 25 : 10): break       // "--long" also waits for the toy
            default: return nil
            }
            return x
        }
        o.start()
        guard let i = CommandLine.arguments.firstIndex(of: "--selftest"), CommandLine.arguments.count > i + 1 else { return }
        let dir = CommandLine.arguments[i + 1]; var n = 0
        Timer.scheduledTimer(withTimeInterval: 0.31, repeats: true) { _ in n += 1; snap(o.windowNumber, "\(dir)/f\(n).png"); if o.power.showing { snap(o.power.windowNumber, "\(dir)/p\(n).png") } }
    }

    /// Films the real window for the promo while styles are picked in it: 30 pictures a second, 8 seconds.
    static func film(_ a: App, _ dir: String) {
        a.model.selected = "midnight"; a.model.sounds = false
        var todo: [(Double, () -> Void)] = [(1.55, { a.model.selected = "voltpaw" }), (2.4, { Stage.shown?.play(.run) }), (4.4, { a.model.selected = "emberfox" }), (4.95, { a.model.selected = "frostbun" }), (5.5, { a.model.selected = "bouldor" }), (6.05, { a.model.selected = "duskclaw" }), (6.6, { a.model.selected = "novahound" })]
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.5) {
            typealias Fn = @convention(c) (CGRect, UInt32, UInt32, UInt32) -> Unmanaged<CGImage>?
            let f = unsafeBitCast(dlsym(dlopen(nil, RTLD_NOW), "CGWindowListCreateImage"), to: Fn.self), id = UInt32(a.window!.windowNumber), t0 = CACurrentMediaTime(); var shots: [CGImage] = []
            Timer.scheduledTimer(withTimeInterval: 1 / 120, repeats: true) { tm in
                let t = CACurrentMediaTime() - t0
                while let n = todo.first, t >= n.0 { n.1(); todo.removeFirst() }
                while Double(shots.count) / 30 <= t, shots.count < 240 { if let i = f(.null, CGWindowListOption.optionIncludingWindow.rawValue, id, CGWindowImageOption.boundsIgnoreFraming.rawValue)?.takeRetainedValue() { shots.append(i) } else { break } }
                if shots.count >= 240 { tm.invalidate(); a.window?.orderOut(nil); DispatchQueue.concurrentPerform(iterations: shots.count) { n in autoreleasepool { try? NSBitmapImageRep(cgImage: shots[n]).representation(using: .png, properties: [.compressionFactor: 0.2])?.write(to: URL(fileURLWithPath: String(format: "%@/ui%03d.png", dir, n))) } }; NSApp.terminate(nil) }
            }
        }
    }

    /// Pictures of the settings, the language picker and the menu in every language, drawn without showing a window. "--quick" does English only.
    static func langSheet(_ dir: String) {
        let m = Model(), was = (m.language, m.selected, m.look), quick = CommandLine.arguments.contains("--quick")
        func shot<V: View>(_ v: V, _ name: String, _ size: CGSize? = nil, then: () -> Void = {}) {
            let h = NSHostingView(rootView: v), z = size ?? h.fittingSize, w = NSWindow(contentRect: CGRect(origin: .zero, size: z), styleMask: size == nil ? [.borderless] : [.titled, .fullSizeContentView], backing: .buffered, defer: false)
            w.isReleasedWhenClosed = false; w.contentView = h; h.layoutSubtreeIfNeeded(); RunLoop.main.run(until: Date() + 0.12); then(); RunLoop.main.run(until: Date() + 0.3)
            if let r = h.bitmapImageRepForCachingDisplay(in: h.bounds) { h.cacheDisplay(in: h.bounds, to: r); try? r.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: "\(dir)/\(name).png")) }
            w.contentView = nil
        }
        for l in Lang.all where !quick || l.id == "en" {
            for k in Look.allCases { for tab in 0..<6 where l.id == "en" || (k == .yarn) == (tab % 2 == 0) || tab == 5 {
                m.look = k; m.selected = ["bear", "fox", "marmalade", "voltpaw", "midnight", "smoke"][tab]; m.language = l.id == "en" ? "fr" : "en"
                shot(Studio(model: m, tab: tab), "\(l.id)-\(k.rawValue)-\(tab)", CGSize(width: 940, height: 730)) { m.language = l.id }       // switched while open
            } }
            m.selected = "frog"; shot(Studio(model: m, tab: 2), "\(l.id)-emoji", CGSize(width: 940, height: 730))
            for (k, id) in [(Look.yarn, "marmalade"), (.parts, "midnight")] { m.look = k; m.selected = id; shot(LanguagePicker(model: m) {}, "\(l.id)-picker-\(k.rawValue)"); shot(CatMenu(model: m, yarnOut: false, throwYarn: {}, customize: {}, quit: {}), "\(l.id)-menu-\(k.rawValue)") }
            for s in [Style.builtins[0], Style.builtins[12], Style.builtins[17]] { if let i = Still.image(s, act: .meow, t: 0.5, scale: 2) { Still.png(i, "\(dir)/\(l.id)-says-\(s.id).png") } }
        }
        (m.language, m.selected, m.look) = was
    }

    /// Picture of one of this app's own windows (needs no Screen Recording permission).
    static func snap(_ id: Int, _ path: String) {
        typealias Fn = @convention(c) (CGRect, UInt32, UInt32, UInt32) -> Unmanaged<CGImage>?
        guard let f = dlsym(dlopen(nil, RTLD_NOW), "CGWindowListCreateImage") else { return }
        if let i = unsafeBitCast(f, to: Fn.self)(.null, CGWindowListOption.optionIncludingWindow.rawValue, UInt32(id), CGWindowImageOption.boundsIgnoreFraming.rawValue)?.takeRetainedValue() { Still.png(i, path) }
    }
}
