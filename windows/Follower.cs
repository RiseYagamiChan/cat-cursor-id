using System;
using System.Collections.Generic;
using System.Linq;
using static M;

struct P2 { public double x, y; public P2(double x, double y) { this.x = x; this.y = y; } }

/// One frame of mouse state. The live app reads it from Windows; the self-test feeds a script. y points up.
struct MouseSample
{
    public P2 p;
    public bool left, right, other;                     // currently held
    public int leftClicks, rightClicks, otherClicks;    // new presses since last frame
    public double scroll;
    public float? volume;                               // set when the volume just changed
    public bool busy, small, typed, ready, pull; public double pullAngle;   // ready: hovering clickable/text; pull: hovering a resize edge, pullAngle = outward from the edge (ground, y up)
}

/// How each animal moves: its own pace, turning, gait and patience. Written for this app; the
/// numbers only scale the cat's behaviour, they never move the goal, so full sensitivity still
/// lands exactly on the pointer. Cat, bunny and picture keep the original defaults.
struct Personality
{
    public double rate, turn, gait, runAt, runKeep, sitAfter, sleepAfter, sleepToy, stretch, playFrom, playFor, react, zigzag;
    public static Personality For(Animal a)
    {
        var p = new Personality { rate = 1, turn = 1, gait = 1, runAt = 260, runKeep = 190, sitAfter = 6, sleepAfter = 40, sleepToy = 80, stretch = 1, playFrom = 1, playFor = 1, react = 9, zigzag = 0 };
        if (a == Animal.dog) { p.rate = 1.45; p.turn = 1.35; p.gait = 1.3; p.runAt = 170; p.runKeep = 120; p.sitAfter = 3.5; p.sleepAfter = 55; p.sleepToy = 95; p.stretch = 0.6; p.playFrom = 0.6; p.playFor = 1.25; p.react = 12; }        // lincah: quick off the mark, eager to sit, stretch and play
        else if (a == Animal.bear) { p.rate = 0.55; p.turn = 0.55; p.gait = 0.7; p.runAt = 380; p.runKeep = 300; p.sitAfter = 10; p.sleepAfter = 22; p.sleepToy = 45; p.stretch = 1.6; p.playFrom = 1.8; p.playFor = 0.7; p.react = 6; }     // lambat berat: slow to start and turn, heavy steps, naps sooner
        else if (a == Animal.fox) { p.rate = 1.25; p.turn = 1.6; p.gait = 1.15; p.runAt = 220; p.runKeep = 160; p.sitAfter = 4.5; p.sleepAfter = 35; p.sleepToy = 70; p.stretch = 0.8; p.playFrom = 0.85; p.react = 13; p.zigzag = 1; } // gesit: fastest turn, weaves side to side at speed
        return p;
    }
}

/// Decides what the cat does and where it stands. Position is the cat's feet.
sealed class Follower
{
    public readonly Animator anim = new Animator();
    public P2 pos = new P2(400, 400);
    public double size = 1;             // points per rig unit
    public double sensitivity = 1;      // mouse response: 0.25 slow .. 3 instant
    public bool dotMode;                // arrow is a small dot the animal chases
    public bool fullCat;                // animal IS the mouse: glued exact, no delay, any sensitivity
    public bool Glued => fullCat && !catchUp && !recovering && !petting;   // window may be shifted with the mouse between renders
    public double dotDistance = 72;     // soft leash behind the dot, 0 = old glued-on behaviour .. 140 far
    public bool allowSleep = true;
    public Animal animal = Animal.cat;  // whose personality moves it; set from the current style
    public Plaything toy = Plaything.none;      // what it plays with when nothing happens
    public double calm; double playFrom = 12, playFor = 15;   // calm: no mouse and no keyboard
    public double shrink = 1, idle, gap;
    public Act? cue;                    // set for the one frame where a move with a sound begins
    P2? last, trail, downAt, rightDownAt; bool wasDragging;            // trail: dragged behind the pointer like a leash, so the cat faces where it is going
    double velocity, scrollIdle = 9, dirX, runX, runStart, clock, cooldown, nextStretch = 14;
    float wanted = -2.3f; bool dragging, recovering, catchUp, petting, turningWalk, turnLatch; double catchUpT, petUntil;   // turningWalk: big slow turn, feet step visibly   // catchUp: running back after a dizzy spell or a purr, at normal run speed   // recovering: dizzy from a hard shake, then getting up   // petting: enjoying being stroked, stays put until petUntil
    readonly List<(double at, double speed, double amp)> reversals = new List<(double, double, double)>();
    double mouseSpeed, leashLen, velX, velY; float turnVel;   // heading angular velocity: eases in/out like the original, never constant-rate stiff
    P2? softGoal;   // trail point dragged behind the dot (the original repo's trail, stretched to the chosen distance)

    public void step(double dt, MouseSample m)
    {
        clock += dt; cooldown -= dt; cue = null;
        var pers = Personality.For(animal);
        var from = last ?? m.p; last = m.p;
        double dx = m.p.x - from.x, moved = hypot(dx, m.p.y - from.y), wasIdle = idle;
        if (moved > 0.5 || m.leftClicks + m.rightClicks + m.otherClicks > 0 || m.scroll != 0) idle = 0; else idle += dt;
        if (idle < wasIdle) nextStretch = random(12, 17) * pers.stretch;
        if (idle == 0 || m.typed) { if (calm > 0) { playFrom = random(11, 14) * pers.playFrom; playFor = random(14, 20) * pers.playFor; } calm = 0; } else calm += dt;
        shrink += ((m.small ? 0.62 : 1) - shrink) * (1 - Math.Exp(-12 * dt));
        double k = size * shrink; var act = anim.act;
        if (recovering && act != Act.fall && act != Act.wake) recovering = false;   // interrupted some other way: no longer getting up from a fall
        if (petting && act != Act.purr) petting = false;   // interrupted some other way: no longer being stroked

        // Shake: several quick left-right reversals. Speed tells petting from shaking.
        if (dx != 0)
        {
            if (dx * dirX < 0)
            {
                if (Math.Abs(runX) > 14 && clock - runStart < 0.6) reversals.Add((clock, Math.Abs(runX) / Math.Max(0.01, clock - runStart), Math.Abs(runX)));
                runX = 0; runStart = clock;
            }
            if (runX == 0) runStart = clock - dt;
            runX += dx; dirX = dx;
        }
        reversals.RemoveAll(r => clock - r.at > 1.3);
        Act? shake = null;
        bool stroking = petting && act == Act.purr && hypot(m.p.x - pos.x, m.p.y - pos.y) < 180 * k;   // still being stroked nearby: may extend the purr
        if (reversals.Count >= 5 && (cooldown <= 0 || stroking) && !m.left && reversals.Average(r => r.amp) <= 420) { shake = reversals.Average(r => r.speed) > 1100 ? Act.fall : Act.purr; reversals.Clear(); cooldown = shake == Act.purr ? 0 : 3; }   // in-place shake only: wide fast sweeps are a chase (reference loops), never dizzy

        // Where to look and stand: paws just behind the pointer.
        P2 to = new P2(m.p.x - pos.x, m.p.y - pos.y); double dist = hypot(to.x, to.y);
        var tail = trail ?? m.p; double px = m.p.x - tail.x, py = m.p.y - tail.y, leash = hypot(px, py), reachLeash = 12 * k;
        trail = tail;
        if (leash > reachLeash)
        {
            trail = new P2(m.p.x - px / leash * reachLeash, m.p.y - py / leash * reachLeash);
            wanted = (float)Math.Atan2(py / 0.62, px);
        }
        // Heading is decided below, once the goal is known: face where the body
        // is actually going (the original trail feel). Facing the pointer while
        // the goal lay the other way made it walk backwards on a reversal.
        // Dragging something (left or right hold + move, e.g. a file): the
        // animal comes straight to the pointer and pushes/pulls attached,
        // like the web Playground file drag -- the dot-distance leash must
        // not hold it behind. Release: leash restarts from where it stands.
        if (m.leftClicks > 0) downAt = m.p;
        if (m.rightClicks > 0) rightDownAt = m.p;
        if (!m.left) downAt = null;
        if (!m.right) rightDownAt = null;
        dragging = (downAt is P2 dl && hypot(m.p.x - dl.x, m.p.y - dl.y) > 6)
                || (rightDownAt is P2 dr && hypot(m.p.x - dr.x, m.p.y - dr.y) > 6);
        if (!dragging && wasDragging && dotMode && dotDistance > 0)
        { softGoal = pos; leashLen = Math.Max(leashLen, hypot(m.p.x - pos.x, m.p.y - pos.y)); }
        wasDragging = dragging;
        double sens = Math.Max(0.25, Math.Min(3, sensitivity));
        mouseSpeed += (moved / Math.Max(dt, 0.001) - mouseSpeed) * (1 - Math.Exp(-11 * dt));
        // Dot distance, the original repo's way: a trail point dragged behind
        // the pointer. It only moves when the pointer pulls it past the chosen
        // distance, so on a reversal it stays put, the pointer passes the cat,
        // then drags it the other way -- no goal swinging round the pointer.
        if (dotMode && dotDistance > 0 && !dragging)
        {
            double breathe = idle > 0.35 ? 1 + 0.045 * Math.Sin(clock * 1.7 + pers.rate * 2) : 1;
            double closeness = animal == Animal.dog ? 0.92 : animal == Animal.bear ? 1.08 : 1;
            double distFrac = Math.Max(0, Math.Min(140, dotDistance)) / 140;
            double effDist = Math.Max(0, Math.Min(140, dotDistance)) * (1 + 0.9 * distFrac * distFrac);   // slider top end really is far: 140 -> ~266 rig units, default 72 barely changes
            double wantLeash = effDist * k * (0.86 + 0.34 * Math.Tanh(mouseSpeed / 450)) * breathe * closeness + 32 * k;   // + paw reach: feet rest on the trail point, no heading offset to orbit
            leashLen += (wantLeash - leashLen) * (1 - Math.Exp(-5 * dt));   // stretches at speed, settles back slowly
            var sg = softGoal ?? pos;
            double tx = m.p.x - sg.x, ty = m.p.y - sg.y, td = hypot(tx, ty);
            if (td > leashLen && td > 0.001) sg = new P2(m.p.x - tx / td * leashLen, m.p.y - ty / td * leashLen);
            softGoal = sg;
        }
        else if (!dragging) { softGoal = null; leashLen = 0; if (mouseSpeed <= 420) { velX = 0; velY = 0; } } else softGoal = null;   // keep velocity through a fast flick so full-cat can carve too
        // Goal: paws on the trail point (dot mode) or on the pointer (original).
        double GoalX() { var gg = Rig.ProjectGround(cos(anim.heading) * 33, sin(anim.heading) * 33); return softGoal?.x ?? m.p.x - gg.x * k + (m.pull ? Math.Cos(m.pullAngle) * 26 * k : 0); }
        double GoalY() { var gg = Rig.ProjectGround(cos(anim.heading) * 33, sin(anim.heading) * 33); return softGoal?.y ?? m.p.y - (gg.y * k - 1) + (m.pull ? Math.Sin(m.pullAngle) * 0.62 * 26 * k : 0); }
        double ex = GoalX() - pos.x, ey = GoalY() - pos.y, err = hypot(ex, ey), speed = 0;
        // Heading: the original repo's way. `wanted` already follows the
        // trail (mouse travel direction) above; settle facing the viewer.
        // Only exceptions: ready/pull/drag face their target, and a far
        // still pointer (catch-up after dizzy) is faced directly.
        if (act != Act.fall && act != Act.purr)
        {
            if (m.pull && err < 60 * k) wanted = (float)(m.pullAngle + Math.PI);
            else if (m.ready || dragging) wanted = (float)Math.Atan2(to.y / 0.62, to.x);
            else if ((catchUp || idle > 0.35) && err > 48 * k) wanted = (float)Math.Atan2(ey / 0.62, ex);
            else if (idle > 0.35 && !m.left && act != Act.fall && act != Act.purr) wanted = cos(wanted) <= 0 ? -2.35f : -0.8f;
        }
        bool locked = (act == Act.fall || act == Act.purr) && (!anim.finished || petting);
        if (!locked)
        {
            float turn = wrapAngle(wanted - anim.heading);
            // Turn around through the front, so the face stays in view.
            if (abs(turn) > 2.2f && sin(wanted) < 0.4f && sin(anim.heading + turn / 2) > 0.1f) turn -= turn > 0 ? 2 * PI : -2 * PI;
            // Original turn: exponential smoothing 18/s, cap 15 rad/s.
            // Only a big turn at a slow, nearby pointer eases slower so
            // the walking steps show; fast sweeps keep the original turn.
            if (abs(turn) > 0.5f && mouseSpeed < 350 && err < 70 * k && !dragging && !m.ready && !m.pull) turnLatch = true;
            if (abs(turn) < 0.12f || mouseSpeed >= 700 || dragging || m.ready || m.pull) turnLatch = false;
            bool slowTurn = turnLatch;
            turningWalk = (turnLatch || abs(turn) > 0.35f) && !dragging && !m.ready && !m.pull;
            float maxTurn = (float)(dt * (slowTurn ? 6 : 15) * pers.turn);
            float now = clamp(turn * (float)(1 - Math.Exp(-(slowTurn ? 8 : 18) * pers.turn * dt)), -maxTurn, maxTurn);
            anim.heading = wrapAngle(anim.heading + now);
            anim.turnRate += (now / (float)dt - anim.turnRate) * (float)(1 - Math.Exp(-20 * dt));
        }
        else { anim.turnRate = 0; turningWalk = false; turnLatch = false; }
        ex = GoalX() - pos.x; ey = GoalY() - pos.y; err = hypot(ex, ey);
        double fade = fullCat ? 0 : Math.Max(0, Math.Min(1, (3 - sens) / 2.25));   // full-cat: no personality sway off the pointer; else fades out as sensitivity rises
        if (pers.zigzag > 0 && err > 0 && !dragging)
        {
            // A fox weaves: the goal sways sideways while it runs, settling back onto the pointer as it arrives.
            double sway = Math.Sin(clock * 8.5) * 9 * k * pers.zigzag * fade * Math.Max(0, Math.Min(1, velocity / 260)) * Math.Max(0, Math.Min(1, err / (50 * k)));
            ex += -sin(anim.heading) * sway; ey += cos(anim.heading) * 0.62 * sway; err = hypot(ex, ey);
        }
        gap = dist;
        // Dizzy (and getting up after it) and purring under a stroke: stay exactly
        // where it is, however far the pointer goes, until it is done.
        if ((recovering && (act == Act.fall || act == Act.wake)) || (petting && act == Act.purr)) { velX = 0; velY = 0; }
        double pullIn = (recovering && (act == Act.fall || act == Act.wake)) || (petting && act == Act.purr) ? 0 : locked && act == Act.fall ? Math.Max(0, 1 - 90 / Math.Max(err, 1)) : 1;
        if (pullIn > 0)
        {
            double sensRate = sens <= 1 ? Math.Pow(sens, 0.8) : Math.Pow(sens, 2.6);
            double rate = (m.left ? 52.0 : 26.0) * sensRate * (1 + (pers.rate - 1) * fade);
            // Hewan jadi mouse: nempel persis tiap frame, lag 0, sensitivitas
            // berapa pun. catchUp (lari balik habis pusing) tetap bertahap.
            double f = fullCat && !catchUp ? pullIn : (1 - Math.Exp(-rate * dt)) * pullIn;
            if (catchUp)
            {
                if (err <= 24 * k) catchUp = false;
                else
                {
                    catchUpT += dt;
                    double ramp = Math.Min(1, catchUpT / 0.6), ease = ramp * ramp * (3 - 2 * ramp);
                    double boost = Math.Min(2, 1 + Math.Max(0, catchUpT - 1.5) * 0.5);
                    double maxStep = 500 * (0.7 + 0.3 * pers.rate) * k * (0.6 + 0.4 * sens) * ease * boost * dt;
                    f = Math.Min(f, maxStep / Math.Max(err, 1));
                }
            }
            double stepCap = (1400 + 700 * sens) * k * dt;   // far gap: run, never leap a sixth of it in one frame
            if ((!fullCat || catchUp) && err * f > stepCap) f = stepCap / Math.Max(err, 1);
            pos.x += ex * f; pos.y += ey * f; speed = err * f / dt;
        }
        double unit = speed / k;        // rig units per second
        double push = (unit - velocity) * (1 - Math.Exp(-pers.react * dt)); velocity += push;
        anim.push = clamp((float)(push / dt) / 2200, -1, 1);

        // Pick the move, most urgent first.
        anim.held = m.left || m.right || m.other;
        scrollIdle = m.scroll != 0 ? 0 : scrollIdle + dt;
        bool moving = unit > 26 || err > 9 * k;
        void Hit(Act a) { anim.play(a, true); cue = a; }
        if (recovering && act == Act.wake && anim.finished) { recovering = false; catchUp = true; catchUpT = 0; }   // back on its feet: run back to the pointer below
        if (petting && act == Act.purr && clock >= petUntil && shake != Act.purr) { petting = false; if (err > 24 * k) { catchUp = true; catchUpT = 0; } }   // stroke over: run back at normal speed, no leap
        if (shake is Act s)
        {
            if (s == Act.fall) { anim.heading = cos(anim.heading) <= 0 ? -2.75f : -0.4f; wanted = anim.heading; recovering = true; petting = false; catchUp = false; Hit(s); }
            else if (petting && act == Act.purr) petUntil = clock + 2;   // still being stroked: enjoy it longer, no restart, no repeated sound
            else { petting = true; petUntil = clock + 2; catchUp = false; Hit(s); }
        }
        else if (recovering && act == Act.fall && anim.finished) { anim.dizzyWake = true; anim.play(Act.wake, true); }   // dizzy spell over: sit swaying, straighten, stand, then walk
        else if (recovering && (act == Act.fall || act == Act.wake)) { }   // still dizzy / getting up: clicks and scroll wait
        else if (petting && act == Act.purr && m.leftClicks + m.rightClicks + m.otherClicks == 0) { }   // still being stroked: stay enjoying it
        else if (m.leftClicks > 0) Hit(Act.leftPaw);
        else if (m.rightClicks > 0) Hit(Act.rightPaw);
        else if (m.otherClicks > 0) Hit(Act.bothPaws);
        else if (dragging) anim.play(err > 30 * k ? (unit > (act == Act.run ? pers.runKeep : pers.runAt) ? Act.run : Act.walk) : Act.drag);   // far: run to the pointer first; attached: push/pull pose
        else if (m.pull && !moving) anim.play(Act.drag);   // menarik pinggir: held pull pose, oriented to the edge
        else if (m.ready && !moving) anim.play(Act.drag);   // siap mendorong: same held push pose as left-click hold, while hovering clickable/text
        else if (m.volume is float v)
        {
            anim.loudness = v; bool again = act == Act.meow; Hit(Act.meow);
            if (again) anim.step(0.13f);        // already talking: skip the pop-in
        }
        else if (act.Duration() != null && !anim.finished && !(moving && (act == Act.stretch || act == Act.wake) && dist > 70 * k)) { }
        else if (scrollIdle < 0.32 && (Math.Abs(m.scroll) > 0 || act == Act.roll)) { if (act != Act.roll) cue = Act.roll; anim.play(Act.roll); }
        else if (moving || turningWalk)
        {
            if (act == Act.sleep && anim.t > 3 && dist < 90 * k) anim.play(Act.wake);
            else anim.play(unit > (act == Act.run ? pers.runKeep : pers.runAt) ? Act.run : Act.walk);
        }
        else if (m.busy) anim.play(Act.loading);
        else if (act == Act.sleep && idle < 0.1) anim.play(Act.wake);
        else if (idle > (toy == Plaything.none ? pers.sleepAfter : pers.sleepToy) && allowSleep) anim.play(Act.sleep);
        else if (toy != Plaything.none && calm > playFrom)
        {
            anim.toys = toy;
            if (calm < playFrom + playFor) anim.play(Act.play); else { playFrom = calm + random(8, 14) * pers.playFrom; playFor = random(14, 20) * pers.playFor; anim.play(Act.sit); }
        }
        else if (idle > pers.sitAfter) { if (idle > nextStretch) { nextStretch = idle + random(14, 24) * pers.stretch; anim.play(Act.stretch, true); } else anim.play(Act.sit); }
        else anim.play(Act.idle);

        anim.gait = (m.ready || m.pull) && anim.act == Act.drag && !dragging ? 0.12f : (float)(pers.gait * (anim.act == Act.run ? Math.Min(3.4, Math.Max(2, unit / 120)) : Math.Min(2.6, Math.Max(turningWalk && anim.act == Act.walk ? 1.6 : 1.1, unit / 55))));   // original gait; turning steps stay visible
        if (m.scroll != 0) anim.rollSpeed = clamp((float)Math.Abs(m.scroll) * 1.1f + 4, 4, 16) * (m.scroll > 0 ? -1 : 1);
        anim.step((float)dt);
    }
    public void jump(P2 p) { pos = p; last = p; trail = null; recovering = false; catchUp = false; petting = false; softGoal = null; leashLen = 0; mouseSpeed = 0; velX = 0; velY = 0; dragging = false; wasDragging = false; downAt = null; rightDownAt = null; }
}
