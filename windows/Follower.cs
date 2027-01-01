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
        var p = new Personality { rate = 1, turn = 1, gait = 1, runAt = 260, runKeep = 190, sitAfter = 6, sleepAfter = 40, sleepToy = 80, stretch = 1, playFrom = 1, playFor = 1, react = 18, zigzag = 0 };
        if (a == Animal.dog) { p.rate = 1.45; p.turn = 1.35; p.gait = 1.3; p.runAt = 170; p.runKeep = 120; p.sitAfter = 3.5; p.sleepAfter = 55; p.sleepToy = 95; p.stretch = 0.6; p.playFrom = 0.6; p.playFor = 1.25; p.react = 24; }        // lincah: quick off the mark, eager to sit, stretch and play
        else if (a == Animal.bear) { p.rate = 0.55; p.turn = 0.55; p.gait = 0.7; p.runAt = 380; p.runKeep = 300; p.sitAfter = 10; p.sleepAfter = 22; p.sleepToy = 45; p.stretch = 1.6; p.playFrom = 1.8; p.playFor = 0.7; p.react = 10; }     // lambat berat: slow to start and turn, heavy steps, naps sooner
        else if (a == Animal.fox) { p.rate = 1.25; p.turn = 1.6; p.gait = 1.15; p.runAt = 220; p.runKeep = 160; p.sitAfter = 4.5; p.sleepAfter = 35; p.sleepToy = 70; p.stretch = 0.8; p.playFrom = 0.85; p.react = 26; p.zigzag = 1; } // gesit: fastest turn, weaves side to side at speed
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
    public bool dotMode;                // arrow is a small dot the animal chases (full-cat mode: false, exact mouse)
    public double dotDistance = 72;     // soft leash behind the dot, 0 = old glued-on behaviour .. 140 far
    public bool allowSleep = true;
    public Animal animal = Animal.cat;  // whose personality moves it; set from the current style
    public Plaything toy = Plaything.none;      // what it plays with when nothing happens
    public double calm; double playFrom = 12, playFor = 15;   // calm: no mouse and no keyboard
    public double shrink = 1, idle, gap;
    public Act? cue;                    // set for the one frame where a move with a sound begins
    P2? last, trail, downAt, rightDownAt; bool wasDragging;            // trail: dragged behind the pointer like a leash, so the cat faces where it is going
    double velocity, scrollIdle = 9, dirX, runX, runStart, clock, cooldown, nextStretch = 14;
    float wanted = -2.3f; bool dragging, recovering, catchUp, petting; double catchUpT, petUntil;   // catchUp: running back after a dizzy spell or a purr, at normal run speed   // recovering: dizzy from a hard shake, then getting up   // petting: enjoying being stroked, stays put until petUntil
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
        bool carve = dotMode && dotDistance > 0 || dragging || mouseSpeed > 420 || err > 110 * k;   // fast flick carves loops in every mode, like the reference; calm full-cat still sticks exact
        // Face where the body is going; only once settled face the dot itself
        // (ready/pull keep their poses). This is what stops backwards walking.
        if (act != Act.fall && act != Act.purr)
        {
            if (m.pull && err < 60 * k) wanted = (float)(m.pullAngle + Math.PI);   // pulling the edge: paws grip it, body leans away
            else if (err > 9 * k) wanted = (float)Math.Atan2(ey / 0.62, ex);
            else if (m.ready || dragging || dotMode && dotDistance > 0) wanted = (float)Math.Atan2(to.y / 0.62, to.x);   // settled: face the dot / clickable thing
            else if (idle > 0.35 && !m.left) wanted = cos(wanted) <= 0 ? -2.35f : -0.8f;   // settle facing the viewer
        }
        // Fast chase: heading must not run ahead of the body's travel
        // direction (reference: body axis follows travel, carving loops).
        if (carve && hypot(velX, velY) > 200 * k && err > 180 * k && act != Act.fall && act != Act.purr)
        {
            double gd = Math.Atan2(velY, velX);
            float velHeading = (float)Math.Atan2(Math.Sin(gd) / 0.62, Math.Cos(gd));
            float ahead = wrapAngle(wanted - velHeading);
            if (abs(ahead) > 1.25f) wanted = wrapAngle(velHeading + (ahead > 0 ? 1.25f : -1.25f));
        }
        bool locked = (act == Act.fall || act == Act.purr) && (!anim.finished || petting);
        float turnLeft = 0;
        if (!locked)
        {
            float turn = wrapAngle(wanted - anim.heading);
            // Turn around through the front, so the face stays in view.
            if (!(carve && err > 9 * k) && abs(turn) > 2.2f && sin(wanted) < 0.4f && sin(anim.heading + turn / 2) > 0.1f) turn -= turn > 0 ? 2 * PI : -2 * PI;
            // Natural cat turn, original repo feel: angular velocity eases
            // in and out (head leads, spine bends via turnRate in Pose,
            // tail lags), walking an arc -- not the stiff constant-rate
            // turn, and not a flip on the spot either.
            double fastTurn = Math.Max(0, Math.Min(1, (err / k - 190) / 220 + Math.Max(0, mouseSpeed - 500) / 1600));   // fast flick (reference video): carve wide loops at speed; slow settle stays calm
            float turnCap = (float)((4.4 + 0.9 * pers.turn) * (1 + 1.25 * fastTurn));
            float wantVel = clamp(turn * (float)(5.2 + 4 * fastTurn), -turnCap, turnCap);
            turnVel += (wantVel - turnVel) * (float)(1 - Math.Exp(-(7 + 11 * fastTurn) * dt));
            float now = turnVel * (float)dt;
            if (abs(now) > abs(turn)) { now = turn; turnVel = turn / (float)dt; }
            anim.heading = wrapAngle(anim.heading + now);
            anim.turnRate += (turnVel - anim.turnRate) * (float)(1 - Math.Exp(-(9 + 7 * fastTurn) * dt));   // bend builds and releases gradually, tail lags
            turnLeft = turn - now;
        }
        else { anim.turnRate = 0; turnVel = 0; }
        bool turningWalk = !locked && abs(turnLeft) > 0.35f && act != Act.sleep && !m.ready && !m.pull && !dragging;
        ex = GoalX() - pos.x; ey = GoalY() - pos.y; err = hypot(ex, ey);
        double fade = Math.Max(0, Math.Min(1, (3 - sens) / 2.25));   // personality fades out as sensitivity rises, so at full the animal is glued to the pointer exactly as before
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
            double rate = (m.left ? 46.0 : 30.0) * sens * Math.Max(1, sens) * (1 + (pers.rate - 1) * fade);   // above 1 it grows quadratically, so full sensitivity lands on the pointer with no visible lag
            double f = (1 - Math.Exp(-rate * dt)) * pullIn;
            // Back on its feet after a dizzy spell: run to the pointer at a normal
            // run speed instead of closing a far gap in one exponential leap.
            if (catchUp)
            {
                if (err <= 24 * k) catchUp = false;
                else
                {
                    catchUpT += dt;
                    double ramp = Math.Min(1, catchUpT / 0.6), ease = ramp * ramp * (3 - 2 * ramp);   // stands, walks, then runs: no instant dash
                    double boost = Math.Min(2, 1 + Math.Max(0, catchUpT - 1.5) * 0.5);   // pointer keeps fleeing: cap rises slowly, still no leap
                    double maxStep = 500 * (0.7 + 0.3 * pers.rate) * k * (0.6 + 0.4 * sens) * ease * boost * dt;
                    f = Math.Min(f, maxStep / Math.Max(err, 1));
                }
            }
            if (carve)
            {
                // Continuous velocity with a run-speed cap: the body can never
                // jump to a swung goal in one frame, however hard the flick.
                double dvx = ex * f / dt, dvy = ey * f / dt;
                // Goal behind it: creep, do not slide backwards -- the body
                // arcs forward while the heading walks around to the goal.
                { double ha = Math.Atan2(sin(anim.heading) * 0.62, cos(anim.heading));
                  double da = wrapAngle((float)(Math.Atan2(dvy, dvx) - ha)), dv0 = hypot(dvx, dvy);
                  if (dv0 > 0.001) { double al = Math.Max(0, Math.Cos(da)), fastGoal = Math.Max(0, Math.Min(1, (err / k - 90) / 260)), sc = Math.Min(1, (120 + 1100 * fastGoal + 1500 * al * al) * k / dv0); dvx *= sc; dvy *= sc; }   // far goal behind: still run the loop, do not creep
                }
                double dv = hypot(dvx, dvy);
                double cap = (840 + 460 * sens) * k * (0.7 + 0.3 * pers.rate);
                if (dv > cap && dv > 0.001) { dvx *= cap / dv; dvy *= cap / dv; }
                // Carve, do not snap: desired velocity direction rotates
                // gradually from current travel direction (reference loops).
                { double vs0 = hypot(velX, velY), dvMag = hypot(dvx, dvy);
                  if (vs0 > 200 * k && dvMag > 0.001)
                  { double limA = (4.5 + Math.Abs(turnVel)) * dt;
                    double dda = wrapAngle((float)(Math.Atan2(dvy, dvx) - Math.Atan2(velY, velX)));
                    if (abs((float)dda) > limA) { double na2 = Math.Atan2(velY, velX) + clamp((float)dda, (float)-limA, (float)limA); dvx = Math.Cos(na2) * dvMag; dvy = Math.Sin(na2) * dvMag; } } }
                double vb = 1 - Math.Exp(-28 * dt);   // snappier chase, velocity still continuous
                velX += (dvx - velX) * vb; velY += (dvy - velY) * vb;
                double vs = hypot(velX, velY);
                if (vs > 60 * k)
                {
                    double va = Math.Atan2(velY, velX), ha2 = Math.Atan2(sin(anim.heading) * 0.62, cos(anim.heading));
                    double da2 = wrapAngle((float)(ha2 - va));
                    if (abs((float)da2) > 0.15) { double vrot = Math.Abs(turnVel) * 1.6 + 6 + 0.8 * pers.turn; double na = va + clamp((float)da2, (float)(-vrot * dt), (float)(vrot * dt)); double vsc = 0.88 + 0.12 * Math.Max(0, Math.Cos(da2));   // keep speed through the turn like the reference, barely ease off
                        velX = Math.Cos(na) * vs * vsc; velY = Math.Sin(na) * vs * vsc; }   // fast turn: velocity rotates with the body and eases off, no sideways slide
                }
                pos.x += velX * dt; pos.y += velY * dt; speed = hypot(velX, velY);
            }
            else { pos.x += ex * f; pos.y += ey * f; speed = err * f / dt; }
            if (turningWalk && err < 70 * k)
            {
                // Step forward along the heading while turning: a small
                // walking arc, then the goal pull settles it back.
                double arc = Math.Min(56, 20 + 6 * Math.Abs(turnVel)) * k * Math.Sin(Math.Min(abs(turnLeft), Math.PI / 2)) * pers.gait;   // small step-around only; original had no forced arc   // arc speed breathes with the turn, not one rigid radius
                double ax = cos(anim.heading) * arc * dt, ay = sin(anim.heading) * 0.62 * arc * dt;
                pos.x += ax; pos.y += ay;
                if (softGoal is P2 sg2) softGoal = new P2(sg2.x + ax, sg2.y + ay);
                speed = Math.Max(speed, arc);
            }
        }
        double unit = speed / k;        // rig units per second
        double push = (unit - velocity) * (1 - Math.Exp(-pers.react * dt)); velocity += push;
        anim.push = clamp((float)(push / dt) / 2200, -1, 1);

        // Pick the move, most urgent first.
        anim.held = m.left || m.right || m.other;
        scrollIdle = m.scroll != 0 ? 0 : scrollIdle + dt;
        bool moving = unit > 26 || err > 9 * k || turningWalk;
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
        else if (moving)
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

        anim.gait = turningWalk && anim.act == Act.walk ? Math.Max(1.6f * (float)pers.gait, (float)(pers.gait * Math.Min(2.6, Math.Max(1.1, unit / 55)))) : (m.ready || m.pull) && anim.act == Act.drag && !dragging ? 0.12f : (float)(pers.gait * (anim.act == Act.run ? Math.Min(4.2, Math.Max(2, unit / 100)) : Math.Min(2.6, Math.Max(1.1, unit / 55))));   // ready-push holds still, breathing only
        if (m.scroll != 0) anim.rollSpeed = clamp((float)Math.Abs(m.scroll) * 1.1f + 4, 4, 16) * (m.scroll > 0 ? -1 : 1);
        anim.step((float)dt);
    }
    public void jump(P2 p) { pos = p; last = p; trail = null; recovering = false; catchUp = false; petting = false; softGoal = null; leashLen = 0; mouseSpeed = 0; velX = 0; velY = 0; dragging = false; wasDragging = false; downAt = null; rightDownAt = null; }
}
