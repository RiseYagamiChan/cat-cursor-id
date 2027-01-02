using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

/// A see-through window that always stays on top.
class Layer : NativeWindow, IDisposable
{
    Surface s;
    public Layer(bool clickable) => CreateHandle(new CreateParams { Caption = "Meow Cursor layer", Style = unchecked((int)0x80000000), ExStyle = 0x80000 | 0x8 | 0x80 | 0x08000000 | (clickable ? 0 : 0x20) });
    public Surface Canvas(int w, int h) { if (s == null || s.w != w || s.h != h) { s?.Dispose(); s = new Surface(w, h); } return s; }
    public void Present(int x, int y, double alpha)
    {
        var at = new Native.POINT { x = x, y = y }; var zero = new Native.POINT(); var size = new Native.SIZE { w = s.w, h = s.h };
        var b = new Native.BLEND { alpha = (byte)Math.Round(255 * Math.Max(0, Math.Min(1, alpha))), format = 1 };
        Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref at, ref size, s.dc, ref zero, 0, ref b, 2);
    }
    public void Show(bool on) => Native.ShowWindow(Handle, on ? 8 : 0);
    public void Raise() => Native.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x413);        // other always-on-top windows may have covered us
    public void Dispose() { DestroyHandle(); s?.Dispose(); s = null; }
}

/// Hears clicks and scrolling anywhere on the screen. It never registers for the keyboard.
sealed class Ears : NativeWindow, IDisposable
{
    public int left, right, other, events; public double scroll;
    readonly byte[] buf = new byte[128];
    public Ears()
    {
        CreateHandle(new CreateParams { Parent = (IntPtr)(-3) });
        Native.RegisterRawInputDevices(new[] { new Native.RAWDEVICE { page = 1, usage = 2, flags = 0x100, target = Handle } }, 1, 8 + IntPtr.Size);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0xFF)
        {
            int n = buf.Length, head = 8 + 2 * IntPtr.Size;
            if (Native.GetRawInputData(m.LParam, 0x10000003, buf, ref n, head) > 0 && BitConverter.ToInt32(buf, 0) == 0)
            {
                events++; int f = BitConverter.ToUInt16(buf, head + 4); short d = BitConverter.ToInt16(buf, head + 6);
                if ((f & 1) != 0) left++; if ((f & 4) != 0) right++; if ((f & 0x10) != 0) other++;
                if ((f & 0xC00) != 0) scroll += d / 120.0 * 6;
            }
        }
        base.WndProc(ref m);
    }
    public void Dispose() => DestroyHandle();
}

/// The cat on the screen. Runs on its own thread, so a busy settings window never makes it stutter.
sealed class Overlay
{
    /// The three pointer modes: the animal is the whole mouse (no dot), the
    /// arrow becomes a small dot the animal chases (the original repo's dot,
    /// following the pointer the whole time), or the normal arrow stays.
    public static string PointerWant(bool hideArrow, bool showDot, bool typing, bool away, bool scripted, double scale) =>
        PointerWant(hideArrow, showDot, typing, away, scripted, false, scale);
    /// shell: Start/Search/taskbar flyout is in front and covers the animal,
    /// so the normal arrow returns there whatever mode was chosen; the chosen
    /// mode is re-applied as soon as the shell surface closes.
    public static string PointerWant(bool hideArrow, bool showDot, bool typing, bool away, bool scripted, bool shell, double scale) =>
        PointerWant(hideArrow, showDot, false, typing, away, scripted, shell, scale);
    /// full: replace hand/I-beam/etc too; the animal's ready-push pose is the
    /// indicator instead. Shell (Start/Search) still wins: normal arrow there.
    public static string PointerWant(bool hideArrow, bool showDot, bool full, bool typing, bool away, bool scripted, bool shell, double scale) =>
        scripted || away || shell ? "own" : hideArrow ? "none" + (full ? "full" : "") + scale : showDot ? (typing ? "none" : "dot") + (full ? "full" : "") + scale : "own";
    readonly Model model; Thread thread; volatile bool stop; int generation;
    /// Typing hides the animal, but only while keys keep coming: after this
    /// long with no input it returns even if the mouse never moves. (Before,
    /// typing then leaving the mouse still hid it indefinitely.)
    public static bool TypingExpired(double now, double lastTyped) => now - lastTyped > 2.5;
    readonly ConcurrentQueue<Action> todo = new ConcurrentQueue<Action>();
    public Follower follower; public Yarn yarn;
    public volatile bool HasYarn;
    /// Self-test only: replaces the real mouse, and sees every finished frame.
    public Func<double, MouseSample?> script; public Func<Hearing> hearing = Reach.Now; public Action<double, Surface, Follower> watch; public Action done;
    public Exception failed;

    public Overlay(Model m) { model = m; }
    public void Start()
    {
        if (thread != null && thread.IsAlive) return;
        stop = false; int gen = ++generation;
        thread = new Thread(() =>
        {
            try { Loop(); }
            catch (Exception e)
            {
                failed = e; SystemPointer.Restore(true); Program.Oops(e);
                // A dead overlay thread used to leave the app running with no
                // animal until toggled off/on. Restart it (unless stopped or
                // superseded) so a transient failure heals itself.
                Thread.Sleep(1000);
                if (!stop && gen == generation) { thread = null; Start(); }
            }
        }) { IsBackground = true, Name = "cat", Priority = ThreadPriority.AboveNormal };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
    }
    public void Stop() { generation++; if (thread == null) { SystemPointer.Restore(); return; } stop = true; if (Thread.CurrentThread != thread) thread.Join(3000); thread = null; HasYarn = false; SystemPointer.Restore(); }
    public void ToggleYarn() => todo.Enqueue(() => { if (yarn.Present) yarn.Remove(); else yarn.Toss(); });

    static bool Down(int key) => (Native.GetAsyncKeyState(key) & 0x8000) != 0;

    void Loop()
    {
        Native.timeBeginPeriod(1);
        using (var win = new Layer(false)) using (var ears = new Ears())
        {
            yarn = new Yarn(); follower = new Follower();
            Native.GetCursorPos(out var at); double S = Native.Scale(at), before = 0, slow = 1, raise = 0, fade = 1, scripted = 0;
            follower.jump(new P2(at.x / S + 60, -at.y / S + 30)); win.Canvas(8, 8).Clear(); win.Present(at.x, at.y, 0); win.Show(true);
            float? volume = SystemVolume.Read(), said = null; bool busy = false, ready = false, pull = false, menu = false; double pullAngle = 0; bool typing = false, away = false, shell = false, swapped = false, deaf = false; uint lastInput = 0; string pointer = ""; double lastTyped = -99;
            int shownX = 0, shownY = 0; double shownAlpha = 0; bool haveShown = false; var shownMouse = at;   // last presented window spot + the mouse it was glued to
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!stop)
            {
                while (Native.PeekMessage(out var msg, IntPtr.Zero, 0, 0, 1)) { Native.TranslateMessage(ref msg); Native.DispatchMessage(ref msg); }
                while (todo.TryDequeue(out var job)) job();
                double now = clock.Elapsed.TotalSeconds, dt = Math.Max(0.001, Math.Min(0.05, now - before)); before = now; slow += dt; raise += dt;
                if (Native.GetCursorPos(out var spot)) at = spot;       // refused on the permission screen: stay where we were
                var ci = new Native.CURSORINFO { size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.CURSORINFO)) }; bool known = Native.GetCursorInfo(ref ci);

                if (slow > 0.2)     // things that only need checking a few times a second
                {
                    slow = 0; swapped = Native.GetSystemMetrics(23) != 0;
                    double s2 = Native.Scale(at); if (s2 != S) { follower.jump(new P2(follower.pos.x * S / s2, follower.pos.y * S / s2)); S = s2; }     // moved to a screen with another zoom level
                    var v = SystemVolume.Read(); if (v is float a && volume is float b && Math.Abs(a - b) > 0.004f) said = a; volume = v;
                    uint kind = known ? SystemPointer.Kind(ci.cursor) : 0; busy = SystemPointer.IsBusyKind(kind); ready = model.set.fullPointer && !shell && SystemPointer.IsReadyKind(kind); pull = model.set.fullPointer && !shell && SystemPointer.IsResizeKind(kind); if (pull) pullAngle = SystemPointer.EdgePullAngle(at, kind);
                    var gt = new Native.GUITHREAD { size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.GUITHREAD)) };
                    menu = Native.GetGUIThreadInfo(0, ref gt) && (gt.flags & 0x14) != 0;
                    away = script == null && Native.SHQueryUserNotificationState(out int q) == 0 && q == 3;       // a full-screen game
                    var hears = script == null ? hearing() : Hearing.all; deaf = hears != Hearing.all; away |= hears == Hearing.elsewhere;
                    shell = script == null && ShellUi.Foreground();   // Start/Search covers the animal: arrow back while it is open
                    if (!away) win.Raise();     // the taskbar comes forward whenever it is used
                }
                // Something was typed if Windows saw input and the mouse did nothing. No key is ever read.
                // Windows hides clicks in administrator programs from us, so there the guess would be wrong.
                var li = new Native.LASTINPUT { size = 8 }; Native.GetLastInputInfo(ref li); bool typed = li.time != lastInput && ears.events == 0; lastInput = li.time;
                MouseSample m;
                if (script != null) { scripted += dt; if (!(script(scripted) is MouseSample x)) { done?.Invoke(); return; } m = x; }
                else
                {
                    m = new MouseSample { p = new P2(at.x / S, -at.y / S), left = Down(swapped ? 2 : 1), right = Down(swapped ? 1 : 2), other = Down(4), leftClicks = swapped ? ears.right : ears.left, rightClicks = swapped ? ears.left : ears.right, otherClicks = ears.other, scroll = ears.scroll, volume = said, busy = busy, small = menu, typed = typed, ready = ready && !typing, pull = pull && !typing, pullAngle = pullAngle };
                    said = null;
                }
                if (typed) lastTyped = now;
                if (typed && !deaf && model.set.hideTyping && follower.idle > 0.3) typing = true;
                if (typing && TypingExpired(now, lastTyped)) typing = false;   // stopped typing: come back even if the mouse is still
                ears.left = ears.right = ears.other = ears.events = 0; ears.scroll = 0;

                double k = model.set.size / 100; follower.size = k; follower.sensitivity = model.set.sensitivity; follower.dotMode = model.set.showDot && !model.set.hidePointer; follower.fullCat = model.set.hidePointer; follower.dotDistance = model.set.dotDistance; follower.allowSleep = model.set.naps; follower.toy = Toys.Read(model.set.toy); follower.animal = model.Current.animal;
                var was = follower.pos; follower.step(dt, m);
                if (script == null && follower.cue is Act cue) model.Sound(cue);
                if (follower.idle < 0.05 || deaf || follower.calm > 30 && follower.anim.act == Act.play) typing = false;     // long over: come back and play

                // Asked again now and then, because Windows reloads its pointers when the theme changes.
                string want = PointerWant(model.set.hidePointer, model.set.showDot, model.set.fullPointer, typing, away, script != null, shell, S);
                if (want != pointer || raise > 2)
                {
                    if (want == "own") SystemPointer.Restore();
                    else { if (pointer.Contains("full") && !want.Contains("full")) SystemPointer.Restore();   // full off: bring hand/I-beam back before re-applying the plain mode
                           SystemPointer.Replace(want.StartsWith("dot"), S, want.Contains("full")); }
                    pointer = want;
                }
                if (raise > 2) raise = 0;

                fade += ((typing || away ? 0 : 1) - fade) * (1 - Math.Exp(-10 * dt));
                double z = S * k * follower.shrink, x0 = follower.pos.x * S - Rig.OriginX * z, y0 = -follower.pos.y * S + Rig.OriginY * z;
                int left = (int)Math.Floor(x0), bottom = (int)Math.Ceiling(y0), w = (int)Math.Ceiling(Rig.CanvasW * z) + 1, h = (int)Math.Ceiling(Rig.CanvasH * z) + 1;
                if (fade > 0.01 || script != null)
                {
                    var c = win.Canvas(w, h); Still.Live(c, follower.anim, model.Current, (float)z, (float)((left - x0) / z), (float)((y0 - bottom) / z));
                    // The render took time and the mouse kept moving: re-sample
                    // it now and shift the finished picture onto the live
                    // pointer, so the animal is never a frame behind.
                    if (script == null && follower.Glued && Native.GetCursorPos(out var live)) { left += live.x - at.x; bottom += live.y - at.y; at = live; }
                    shownAlpha = fade * model.set.opacity;
                    win.Present(left, bottom - h, shownAlpha); watch?.Invoke(scripted, c, follower);
                }
                else { shownAlpha = 0; win.Present(left, bottom - h, 0); }
                shownX = left; shownY = bottom - h; shownMouse = at; haveShown = true;
                yarn.Step(dt, at, m.left, S); HasYarn = yarn.Present;

                // Napping costs next to nothing: drop the frame rate when little is happening.
                bool quiet = follower.idle > 1.5 && M.hypot(follower.pos.x - was.x, follower.pos.y - was.y) < 0.05 && !yarn.Moving && follower.anim.act != Act.play;
                if (script != null) Thread.Sleep(8);
                else if (follower.anim.act == Act.sleep && follower.idle > 45 || fade < 0.01) Thread.Sleep(16);
                else if (quiet && !follower.Glued) Thread.Sleep(8);
                else
                {
                    // Pose renders at display pace, but the window position
                    // follows the mouse every millisecond in between: the
                    // same finished picture is re-presented shifted, never
                    // re-rendered, so full-cat has no frame of delay.
                    double until = clock.Elapsed.TotalSeconds + 1.0 / 60;
                    while (!stop && clock.Elapsed.TotalSeconds < until)
                    {
                        while (Native.PeekMessage(out var m2, IntPtr.Zero, 0, 0, 1)) { Native.TranslateMessage(ref m2); Native.DispatchMessage(ref m2); }
                        if (haveShown && follower.Glued && Native.GetCursorPos(out var live) && (live.x != shownMouse.x || live.y != shownMouse.y))
                        {
                            shownX += live.x - shownMouse.x; shownY += live.y - shownMouse.y; shownMouse = live;
                            win.Present(shownX, shownY, shownAlpha);
                        }
                        Thread.Sleep(1);
                    }
                }
            }
            yarn.Remove();
        }
    }
}

/// A ball of yarn that lives on the screen. Drag it, throw it, or let the cat bump into it. Screen pixels, y down.
sealed class Yarn
{
    sealed class Ball : Layer
    {
        public Action grab, away; public Ball() : base(true) { }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x201) grab(); else if (m.Msg == 0x204) { away(); return; } base.WndProc(ref m); }
    }
    Ball win; double x, y, vx, vy, spin, lx, ly, S = 1; bool grabbed, gone, red;
    const double R = 17;
    public bool Present => win != null;
    public bool Moving => win != null && (grabbed || M.hypot(vx, vy) > 3);

    public void Toss()
    {
        Native.GetCursorPos(out var p); S = Native.Scale(p); gone = false;
        if (win == null) win = new Ball { grab = () => { grabbed = true; vx = vy = 0; }, away = () => gone = true };
        x = lx = p.x; y = ly = p.y; vx = M.random(380, 620) * (M.random(0, 1) < 0.5 ? 1 : -1) * S; vy = M.random(-300, 300) * S;
        Paint(); win.Show(true); win.Raise();
    }
    public void Remove() { win?.Dispose(); win = null; grabbed = false; }

    public void Step(double dt, Native.POINT p, bool held, double scale)
    {
        if (win == null) return;
        if (gone) { Remove(); return; }
        double px = (p.x - lx) / dt, py = (p.y - ly) / dt, r = R * S; lx = p.x; ly = p.y; bool was = Moving;
        if (grabbed)
        {
            if (held) { vx += (px - vx) * 0.35; vy += (py - vy) * 0.35; spin += (p.x - x) / r; x = p.x; y = p.y; }
            else { grabbed = false; double s = M.hypot(vx, vy), top = 1600 * S; if (s > top) { vx *= top / s; vy *= top / s; } }
        }
        else
        {
            double ox = x - p.x, oy = y - p.y, d = M.hypot(ox, oy), sp = M.hypot(px, py);
            if (!held && d < r + 4 && sp > 420 * S) { double n = Math.Max(d, 1), push = Math.Min(700 * S, sp * 0.45); vx = ox / n * push * 0.4 + px / sp * push; vy = oy / n * push * 0.4 + py / sp * push; }
            x += vx * dt; y += vy * dt; spin += vx * dt / r; double f = Math.Exp(-1.5 * dt); vx *= f; vy *= f;
            if (M.hypot(vx, vy) < 3) vx = vy = 0;
            var i = new Native.MONITORINFO { size = 40 }; Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.POINT { x = (int)x, y = (int)y }, 2), ref i); var b = i.work;
            if (x < b.l + r) { x = b.l + r; vx = Math.Abs(vx) * 0.7; } if (x > b.r - r) { x = b.r - r; vx = -Math.Abs(vx) * 0.7; }
            if (y < b.t + r) { y = b.t + r; vy = Math.Abs(vy) * 0.7; } if (y > b.b - r) { y = b.b - r; vy = -Math.Abs(vy) * 0.7; }
        }
        if (Moving || was || red != Model.Red) Paint();
    }
    void Paint()
    {
        red = Model.Red; int n = (int)(64 * S); var c = win.Canvas(n, n); c.Clear(); var beforeYarn = c.Snapshot();
        using (var g = Graphics.FromImage(c.bmp)) using (var gold = new SolidBrush(Style.Rgb(red ? "C23A54" : "E5B437"))) using (var ground = new SolidBrush(Color.FromArgb(36, 0, 0, 0)))
        using (var white = new Pen(Color.White, 4.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) using (var thread = new Pen(gold, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round }) using (var dark = new Pen(Style.Rgb(red ? "8E2239" : "B98A1E"), 1.1f)) using (var clip = new GraphicsPath())
        {
            Effects.Setup(g, n, (float)S); const float r = 16;
            g.FillEllipse(ground, 20, 11, 34, 11);
            g.DrawBezier(white, 38, 18, 48, 8, 52, 22, 61, 15); g.FillEllipse(Brushes.White, 32 - r - 1.8f, 32 - r - 1.8f, 2 * r + 3.6f, 2 * r + 3.6f); g.DrawBezier(thread, 38, 18, 48, 8, 52, 22, 61, 15);
            g.FillEllipse(gold, 32 - r, 32 - r, 2 * r, 2 * r);
            clip.AddEllipse(32 - r + 0.4f, 32 - r + 0.4f, 2 * r - 0.8f, 2 * r - 0.8f); g.SetClip(clip);
            foreach (var (turn, lines) in new[] { (0.5, 5), (-1.0, 4), (2.2, 4) })
            {
                var st = g.Save(); g.TranslateTransform(32, 32); g.RotateTransform((float)((turn - spin) * 57.29578));
                for (int i = 0; i < lines; i++) { float q = 3 + i * 3.2f; g.DrawBezier(dark, -r, q - 5, -r / 3, q + 3, r * 0.23f, q + 3.7f, r * 0.7f, q - 3); }
                g.Restore(st);
            }
        }
        c.RestoreTransparent(beforeYarn); win.Present((int)(x - n / 2.0), (int)(y - n / 2.0), 1);
    }
}
