// Dead Zone: makes a strip along one edge of a monitor act as if it does not exist.
//  - a black always-on-top bar covers the strip
//  - the cursor jumps straight over it to the next monitor
//  - maximize / snap stop at its edge (the monitor's work area is shrunk, maximized windows are held to it)
//  - windows dropped or opened into it are pushed back out
//  - the taskbar on that monitor is narrowed to the visible part
// Single file, .NET Framework 4.x, no dependencies. Build with build.ps1.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeadZone
{
    enum Side { Right = 0, Left = 1, Bottom = 2, Top = 3 }

    class Settings
    {
        public bool Enabled = true;
        public string Device = "";
        public Rectangle LastBounds = Rectangle.Empty;
        public Side Side = Side.Right;
        public int Size = 0;            // hidden strip, in physical pixels
        public bool Overlay = true;
        public bool SkipCursor = true;
        public bool KeepWindowsOut = true;
        public bool LimitWorkArea = true;
        public bool ShrinkTaskbar = true;
        // Cursor crossing to the monitor beyond the hidden edge is mapped proportionally instead of 1:1 by pixel.
        // MapStart/MapEnd: pixel on that monitor (from its top, or its left for Top/Bottom) where this
        // monitor's top and bottom edges physically line up. -1 = that monitor's own edge.
        public bool MapCursor = false;
        public int MapStart = -1, MapEnd = -1;

        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeadZone"); } }
        public static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }
        public static bool Exists { get { return File.Exists(FilePath); } }

        public Settings Clone() { return (Settings)MemberwiseClone(); }

        public static Settings Load()
        {
            var s = new Settings();
            if (!Exists) return s;
            foreach (var raw in File.ReadAllLines(FilePath))
            {
                int eq = raw.IndexOf('=');
                if (eq <= 0) continue;
                string k = raw.Substring(0, eq).Trim(), v = raw.Substring(eq + 1).Trim();
                try
                {
                    switch (k)
                    {
                        case "Enabled": s.Enabled = bool.Parse(v); break;
                        case "Device": s.Device = v; break;
                        case "LastBounds":
                            var p = v.Split(',');
                            s.LastBounds = new Rectangle(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]));
                            break;
                        case "Side": s.Side = (Side)Enum.Parse(typeof(Side), v); break;
                        case "Size": s.Size = int.Parse(v); break;
                        case "Overlay": s.Overlay = bool.Parse(v); break;
                        case "SkipCursor": s.SkipCursor = bool.Parse(v); break;
                        case "KeepWindowsOut": s.KeepWindowsOut = bool.Parse(v); break;
                        case "LimitWorkArea": s.LimitWorkArea = bool.Parse(v); break;
                        case "ShrinkTaskbar": s.ShrinkTaskbar = bool.Parse(v); break;
                        case "MapCursor": s.MapCursor = bool.Parse(v); break;
                        case "MapStart": s.MapStart = int.Parse(v); break;
                        case "MapEnd": s.MapEnd = int.Parse(v); break;
                    }
                }
                catch { }
            }
            return s;
        }

        public void Save()
        {
            Directory.CreateDirectory(Dir);
            var b = LastBounds;
            File.WriteAllLines(FilePath, new[] {
                "Enabled=" + Enabled,
                "Device=" + Device,
                "LastBounds=" + b.X + "," + b.Y + "," + b.Width + "," + b.Height,
                "Side=" + Side,
                "Size=" + Size,
                "Overlay=" + Overlay,
                "SkipCursor=" + SkipCursor,
                "KeepWindowsOut=" + KeepWindowsOut,
                "LimitWorkArea=" + LimitWorkArea,
                "ShrinkTaskbar=" + ShrinkTaskbar,
                "MapCursor=" + MapCursor,
                "MapStart=" + MapStart,
                "MapEnd=" + MapEnd,
            });
        }
    }

    static class N
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left, Top, Right, Bottom;
            public Rectangle ToRect() { return Rectangle.FromLTRB(Left, Top, Right, Bottom); }
            public static RECT From(Rectangle r) { RECT x; x.Left = r.Left; x.Top = r.Top; x.Right = r.Right; x.Bottom = r.Bottom; return x; }
        }
        [StructLayout(LayoutKind.Sequential)] public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
        [StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; }

        public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
        public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc fn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);
        [DllImport("user32.dll")] public static extern bool TranslateMessage(ref MSG msg);
        [DllImport("user32.dll")] public static extern IntPtr DispatchMessage(ref MSG msg);
        [DllImport("user32.dll")] public static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr hmon, ref MONITORINFO mi);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool SystemParametersInfo(uint action, uint param, ref RECT rect, uint winIni);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr hmod, WinEventProc fn, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc fn, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);
        [DllImport("kernel32.dll")] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT r, int size);

        public const int WH_MOUSE_LL = 14, WM_MOUSEMOVE = 0x200, GWL_STYLE = -16, GWL_EXSTYLE = -20;
        public const uint WM_QUIT = 0x12;
        public const int WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000, WS_CHILD = 0x40000000, WS_EX_TOOLWINDOW = 0x80;
        public const uint MONITOR_DEFAULTTONULL = 0, MONITOR_DEFAULTTONEAREST = 2;
        public const uint SPI_SETWORKAREA = 0x2F, SPIF_SENDCHANGE = 0x2;
        public const uint EVENT_SYSTEM_FOREGROUND = 0x3, EVENT_SYSTEM_MOVESIZEEND = 0xB, EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
        public const uint WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;
        public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40, SWP_NOOWNERZORDER = 0x200;
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

        public static POINT P(int x, int y) { POINT p; p.X = x; p.Y = y; return p; }
    }

    class OverlayForm : Form
    {
        bool preview;
        public OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black;
            TopMost = true;
            DoubleBuffered = true;
            Text = "Dead Zone overlay";
        }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80 /*TOOLWINDOW*/ | 0x08000000 /*NOACTIVATE*/ | 0x8 /*TOPMOST*/;
                return cp;
            }
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        public void SetPreview(bool on)
        {
            if (preview == on) return;
            preview = on;
            Invalidate();
        }
        // Black either way; while adjusting, a red outline shows exactly where the strip is.
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!preview) return;
            using (var pen = new Pen(Color.Red, 4))
            {
                pen.Alignment = PenAlignment.Inset;
                e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }
        }
        public void Place(Rectangle r)
        {
            if (!Visible) Show();
            N.SetWindowPos(Handle, N.HWND_TOPMOST, r.X, r.Y, r.Width, r.Height, N.SWP_NOACTIVATE | N.SWP_SHOWWINDOW);
            if (preview) Invalidate();
        }
    }

    // While adjusting: a click-through ruler over the monitor. A line every 50 px measured from the hidden
    // edge, labelled with that distance (= the hidden size if you stopped there), and the current edge in red.
    class RulerForm : Form
    {
        static readonly Color Key = Color.FromArgb(255, 0, 255);
        Side side; int size;
        public RulerForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Key; TransparencyKey = Key;
            TopMost = true;
            DoubleBuffered = true;
            Text = "Dead Zone ruler";
        }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // LAYERED | TRANSPARENT (clicks go through) | TOOLWINDOW | NOACTIVATE | TOPMOST
                cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000 | 0x8;
                return cp;
            }
        }
        protected override bool ShowWithoutActivation { get { return true; } }

        public void Place(Rectangle mon, Side s, int hidden)
        {
            bool changed = s != side || hidden != size;
            side = s; size = hidden;
            if (!Visible) Show();
            N.SetWindowPos(Handle, N.HWND_TOPMOST, mon.X, mon.Y, mon.Width, mon.Height, N.SWP_NOACTIVATE | N.SWP_SHOWWINDOW);
            if (changed) Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None;   // hard edges: anti-aliasing would fringe pink against the key colour
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
            int w = ClientSize.Width, h = ClientSize.Height;
            bool horiz = side == Side.Left || side == Side.Right;
            int dim = horiz ? w : h;
            int reach = Math.Min(dim, size + 400);
            using (var minor = new Pen(Color.Yellow, 1) { DashStyle = DashStyle.Dash })
            using (var major = new Pen(Color.Yellow, 2))
            using (var edge = new Pen(Color.Red, 3))
            using (var font = new Font("Segoe UI", 10f, FontStyle.Bold, GraphicsUnit.Point))
            {
                for (int d = 50; d <= reach; d += 50)
                {
                    DrawLine(g, d % 100 == 0 ? major : minor, d, w, h);
                    Label(g, font, d.ToString(), d, w, h, Brushes.Black, Brushes.Yellow);
                }
                if (size > 0)
                {
                    DrawLine(g, edge, size, w, h);
                    Label(g, font, size + " px", size, w, h, Brushes.Red, Brushes.White, true);
                }
            }
        }

        // d = distance from the hidden edge
        int Pos(int d, int w, int h)
        {
            switch (side)
            {
                case Side.Right: return w - d;
                case Side.Left: return d;
                case Side.Bottom: return h - d;
                default: return d;
            }
        }

        void DrawLine(Graphics g, Pen p, int d, int w, int h)
        {
            int v = Pos(d, w, h);
            if (side == Side.Left || side == Side.Right) g.DrawLine(p, v, 0, v, h);
            else g.DrawLine(p, 0, v, w, v);
        }

        void Label(Graphics g, Font f, string text, int d, int w, int h, Brush bg, Brush fg, bool current = false)
        {
            var sz = g.MeasureString(text, f);
            int v = Pos(d, w, h);
            bool horiz = side == Side.Left || side == Side.Right;
            // labels at 1/4, 1/2 and 3/4 down the line; the current edge's label sits a little apart
            foreach (float frac in new[] { 0.25f, 0.5f, 0.75f })
            {
                float x, y;
                if (horiz) { x = v - sz.Width / 2; y = h * frac - sz.Height / 2 + (current ? sz.Height + 4 : 0); }
                else { x = w * frac - sz.Width / 2 + (current ? sz.Width + 8 : 0); y = v - sz.Height / 2; }
                g.FillRectangle(bg, x - 2, y - 1, sz.Width + 4, sz.Height + 2);
                g.DrawString(text, f, fg, x, y);
            }
        }
    }

    // What the mouse-hook thread needs; replaced as a whole so it can be read without locks.
    class Geo
    {
        public Rectangle Mon, Dead, Usable, Nb;   // Nb: the monitor beyond the hidden edge (empty if none)
        public Side Side;
        public bool Skip, Map;                    // hop over the strip / map crossings proportionally
        public int B0, B1;                        // span on Nb (absolute) that lines up with Mon's edge
        public bool On { get { return Skip || Map; } }
    }

    class Engine : IDisposable
    {
        public Settings S;
        public bool Preview;
        public event Action Changed;

        Rectangle mon, dead, usable, previewRect;
        bool haveScreen;
        IntPtr hmon = IntPtr.Zero;
        readonly OverlayForm overlay = new OverlayForm();
        readonly RulerForm ruler = new RulerForm();
        Rectangle rulerMon; Side rulerSide; int rulerSize;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly uint myPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        int ticks;

        // Cursor: the low-level hook runs on its own thread. If it ran on the UI thread, any slow
        // moment there makes Windows silently remove the hook and the cursor stops being redirected.
        volatile Geo geo = new Geo();
        Thread hookThread; volatile uint hookThreadId; IntPtr mouseHook; readonly N.LowLevelMouseProc mouseProc; Point lastGood;

        IntPtr winHook, locHook; readonly N.WinEventProc winProc; readonly N.EnumWindowsProc enumProc;
        readonly Dictionary<IntPtr, int> fixCount = new Dictionary<IntPtr, int>();

        bool workAreaSet; Rectangle baseline, lastSet; int explorerResets;
        IntPtr taskbar; bool taskbarSet; Rectangle taskbarOrig, taskbarLast;

        public Engine(Settings s)
        {
            S = s;
            mouseProc = MouseCallback;
            winProc = WinEventCallback;
            enumProc = delegate (IntPtr h, IntPtr l) { FixWindow(h); return true; };
            hookThread = new Thread(HookThreadMain) { IsBackground = true, Name = "DeadZone mouse hook" };
            hookThread.Start();
            timer.Interval = 300;
            timer.Tick += delegate { Tick(); };
            timer.Start();
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        }

        public bool HaveScreen { get { return haveScreen; } }
        public bool Active { get { return S.Enabled && haveScreen && S.Size > 0; } }
        public int MaxHidden
        {
            get
            {
                if (!haveScreen) return 0;
                bool horiz = S.Side == Side.Left || S.Side == Side.Right;
                return (horiz ? mon.Width : mon.Height) - 100;
            }
        }

        void OnDisplayChanged(object sender, EventArgs e) { workAreaSet = false; taskbarSet = false; taskbar = IntPtr.Zero; Apply(); }

        static Screen FindScreen(Settings s)
        {
            // Position + size first: Windows renumbers DISPLAYn names, the layout is what the user means.
            foreach (var sc in Screen.AllScreens) if (sc.Bounds == s.LastBounds) return sc;
            foreach (var sc in Screen.AllScreens) if (sc.DeviceName == s.Device) return sc;
            return null;
        }

        // Works out the monitor, hidden strip and usable area for a set of settings (clamps s.Size).
        static Screen Compute(Settings s, out Rectangle mon, out Rectangle dead, out Rectangle usable)
        {
            mon = dead = usable = Rectangle.Empty;
            var sc = FindScreen(s);
            if (sc == null) return null;
            mon = sc.Bounds;
            s.Device = sc.DeviceName;
            s.LastBounds = mon;
            bool horiz = s.Side == Side.Left || s.Side == Side.Right;
            int dim = horiz ? mon.Width : mon.Height;
            if (s.Size < 0) s.Size = 0;
            if (s.Size > dim - 100) s.Size = dim - 100;
            int z = s.Size;
            switch (s.Side)
            {
                case Side.Right:
                    dead = new Rectangle(mon.Right - z, mon.Top, z, mon.Height);
                    usable = new Rectangle(mon.Left, mon.Top, mon.Width - z, mon.Height); break;
                case Side.Left:
                    dead = new Rectangle(mon.Left, mon.Top, z, mon.Height);
                    usable = new Rectangle(mon.Left + z, mon.Top, mon.Width - z, mon.Height); break;
                case Side.Bottom:
                    dead = new Rectangle(mon.Left, mon.Bottom - z, mon.Width, z);
                    usable = new Rectangle(mon.Left, mon.Top, mon.Width, mon.Height - z); break;
                default:
                    dead = new Rectangle(mon.Left, mon.Top, mon.Width, z);
                    usable = new Rectangle(mon.Left, mon.Top + z, mon.Width, mon.Height - z); break;
            }
            return sc;
        }

        // Cheap: only moves the preview bar. Nothing else changes until Apply().
        public void ShowPreview(Settings candidate)
        {
            Preview = true;
            var c = candidate.Clone();
            Rectangle m, d, u;
            if (Compute(c, out m, out d, out u) != null && c.Enabled && c.Size > 0)
            {
                previewRect = d;
                overlay.SetPreview(true);
                overlay.Place(d);
            }
            else { previewRect = Rectangle.Empty; overlay.Hide(); }
            if (!m.IsEmpty && c.Enabled) PlaceRuler(m, c.Side, c.Size); else ruler.Hide();
        }

        void PlaceRuler(Rectangle m, Side s, int size)
        {
            rulerMon = m; rulerSide = s; rulerSize = size;
            ruler.Place(m, s, size);   // after the strip, so the ruler is drawn over it
        }

        public void EndPreview() { Preview = false; overlay.SetPreview(false); ruler.Hide(); Apply(); }

        public void Apply()
        {
            explorerResets = 0;
            var sc = Compute(S, out mon, out dead, out usable);
            IntPtr newMon = IntPtr.Zero;
            if (sc != null)
            {
                var b = sc.Bounds;
                newMon = N.MonitorFromPoint(N.P(b.X + b.Width / 2, b.Y + b.Height / 2), N.MONITOR_DEFAULTTONEAREST);
            }
            if (newMon != hmon) { RestoreWorkArea(); RestoreTaskbar(); taskbar = IntPtr.Zero; hmon = newMon; }
            haveScreen = sc != null;

            bool active = Active;
            var nb = haveScreen ? FindNeighbor(mon, S.Side) : Rectangle.Empty;
            var g = new Geo { Mon = mon, Dead = dead, Usable = usable, Nb = nb, Side = S.Side, Skip = active && S.SkipCursor };
            if (S.Enabled && S.MapCursor && !nb.IsEmpty)
            {
                bool horiz = S.Side == Side.Left || S.Side == Side.Right;
                int start = horiz ? nb.Top : nb.Left, len = horiz ? nb.Height : nb.Width;
                int a = S.MapStart < 0 ? 0 : Math.Min(S.MapStart, len), b = S.MapEnd < 0 ? len : Math.Min(S.MapEnd, len);
                if (b - a >= 10) { g.Map = true; g.B0 = start + a; g.B1 = start + b; }
            }
            geo = g;

            if (Preview) previewRect = active ? dead : Rectangle.Empty;
            if (active && (S.Overlay || Preview)) { overlay.SetPreview(Preview); overlay.Place(dead); }
            else overlay.Hide();
            if (Preview && haveScreen && S.Enabled) PlaceRuler(mon, S.Side, S.Size);

            SetWinHooks(active && S.KeepWindowsOut);
            UpdateWorkArea();
            UpdateTaskbar();
            if (active && S.KeepWindowsOut) N.EnumWindows(enumProc, IntPtr.Zero);
            if (Changed != null) Changed();
        }

        void Tick()
        {
            fixCount.Clear();
            ticks++;
            if (ticks % 5 == 0)   // stay above other topmost windows
            {
                if (Preview)
                {
                    if (overlay.Visible && !previewRect.IsEmpty) overlay.Place(previewRect);
                    if (ruler.Visible) ruler.Place(rulerMon, rulerSide, rulerSize);
                }
                else if (Active && overlay.Visible) overlay.Place(dead);
            }
            UpdateWorkArea();     // Explorer sometimes recalculates these
            UpdateTaskbar();
        }

        // ---- cursor ----
        void HookThreadMain()
        {
            hookThreadId = N.GetCurrentThreadId();
            N.POINT c; N.GetCursorPos(out c); lastGood = new Point(c.X, c.Y);
            mouseHook = N.SetWindowsHookEx(N.WH_MOUSE_LL, mouseProc, N.GetModuleHandle(null), 0);
            N.MSG msg;
            while (N.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0) { N.TranslateMessage(ref msg); N.DispatchMessage(ref msg); }
            if (mouseHook != IntPtr.Zero) N.UnhookWindowsHookEx(mouseHook);
        }

        // The monitor that shares the hidden edge (the most overlap wins).
        public static Rectangle FindNeighbor(Rectangle m, Side side)
        {
            Rectangle best = Rectangle.Empty; int bestOverlap = 0;
            foreach (var sc in Screen.AllScreens)
            {
                var b = sc.Bounds;
                bool touches; int overlap;
                switch (side)
                {
                    case Side.Right: touches = b.Left == m.Right; overlap = Math.Min(b.Bottom, m.Bottom) - Math.Max(b.Top, m.Top); break;
                    case Side.Left: touches = b.Right == m.Left; overlap = Math.Min(b.Bottom, m.Bottom) - Math.Max(b.Top, m.Top); break;
                    case Side.Bottom: touches = b.Top == m.Bottom; overlap = Math.Min(b.Right, m.Right) - Math.Max(b.Left, m.Left); break;
                    default: touches = b.Bottom == m.Top; overlap = Math.Min(b.Right, m.Right) - Math.Max(b.Left, m.Left); break;
                }
                if (touches && overlap > bestOverlap) { best = b; bestOverlap = overlap; }
            }
            return best;
        }

        static bool Horiz(Side s) { return s == Side.Left || s == Side.Right; }
        static int Along(Point p, Side s) { return Horiz(s) ? p.Y : p.X; }
        static int AStart(Rectangle r, Side s) { return Horiz(s) ? r.Top : r.Left; }
        static int AEnd(Rectangle r, Side s) { return Horiz(s) ? r.Bottom : r.Right; }

        // p has gone past the usable area's hidden edge (into the strip, or onto the neighbor when there is no strip)
        static bool PastUsable(Point p, Geo g)
        {
            switch (g.Side)
            {
                case Side.Right: return p.X >= g.Usable.Right;
                case Side.Left: return p.X < g.Usable.Left;
                case Side.Bottom: return p.Y >= g.Usable.Bottom;
                default: return p.Y < g.Usable.Top;
            }
        }
        // p has gone past the neighbor's edge, toward this monitor
        static bool PastNeighbor(Point p, Geo g)
        {
            switch (g.Side)
            {
                case Side.Right: return p.X < g.Nb.Left;
                case Side.Left: return p.X >= g.Nb.Right;
                case Side.Bottom: return p.Y < g.Nb.Top;
                default: return p.Y >= g.Nb.Bottom;
            }
        }
        static Point OnNeighborEdge(int a, Geo g)
        {
            switch (g.Side)
            {
                case Side.Right: return new Point(g.Nb.Left, a);
                case Side.Left: return new Point(g.Nb.Right - 1, a);
                case Side.Bottom: return new Point(a, g.Nb.Top);
                default: return new Point(a, g.Nb.Bottom - 1);
            }
        }
        static Point OnUsableEdge(int a, Geo g)
        {
            switch (g.Side)
            {
                case Side.Right: return new Point(g.Usable.Right - 1, a);
                case Side.Left: return new Point(g.Usable.Left, a);
                case Side.Bottom: return new Point(a, g.Usable.Bottom - 1);
                default: return new Point(a, g.Usable.Top);
            }
        }

        // Proportional crossing. Returns true when it handled the move (t = where the cursor goes,
        // or block = keep it where it is).
        bool MapCrossing(Point p, Geo g, out Point t, out bool block)
        {
            t = Point.Empty; block = false;
            int a0 = AStart(g.Mon, g.Side), a1 = AEnd(g.Mon, g.Side);
            int along = Along(p, g.Side);
            if (g.Usable.Contains(lastGood) && PastUsable(p, g) && along >= a0 && along < a1)
            {
                // outward: this monitor -> neighbor
                long b = g.B0 + (long)(along - a0) * (g.B1 - g.B0) / (a1 - a0);
                int nbStart = AStart(g.Nb, g.Side), nbEnd = AEnd(g.Nb, g.Side);
                t = OnNeighborEdge(Clamp((int)b, nbStart, nbEnd - 1), g);
                return true;
            }
            if (g.Nb.Contains(lastGood) && PastNeighbor(p, g) && along >= AStart(g.Nb, g.Side) && along < AEnd(g.Nb, g.Side))
            {
                // inward: neighbor -> this monitor
                long a = a0 + (long)(along - g.B0) * (a1 - a0) / (g.B1 - g.B0);
                if (a >= a0 && a < a1) { t = OnUsableEdge((int)a, g); return true; }
                // that part of the neighbor isn't next to this monitor: don't let it into the strip
                if (g.Mon.Contains(p)) { block = true; return true; }
            }
            return false;
        }

        IntPtr MouseCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            var g = geo;
            if (nCode >= 0 && g.On && wParam.ToInt32() == N.WM_MOUSEMOVE)
            {
                var ms = (N.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(N.MSLLHOOKSTRUCT));
                var p = new Point(ms.pt.X, ms.pt.Y);
                Point mt; bool block;
                if (g.Map && MapCrossing(p, g, out mt, out block))
                {
                    if (!block) { lastGood = mt; N.SetCursorPos(mt.X, mt.Y); }
                    return new IntPtr(1);
                }
                if (g.Skip && g.Dead.Contains(p))
                {
                    var t = Redirect(p, g);
                    lastGood = t;
                    N.SetCursorPos(t.X, t.Y);
                    return new IntPtr(1);
                }
                lastGood = p;
            }
            return N.CallNextHookEx(mouseHook, nCode, wParam, lParam);
        }

        static int Clamp(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }

        // Entering the strip from the usable side: hop over it to the next monitor (if there is one).
        // Entering it from the other monitor: land on the usable side's edge.
        Point Redirect(Point p, Geo g)
        {
            Rectangle m = g.Mon, u = g.Usable;
            int cx = Clamp(p.X, m.Left, m.Right - 1), cy = Clamp(p.Y, m.Top, m.Bottom - 1);
            Point beyond, back;
            switch (g.Side)
            {
                case Side.Right: beyond = new Point(m.Right, p.Y); back = new Point(u.Right - 1, cy); break;
                case Side.Left: beyond = new Point(m.Left - 1, p.Y); back = new Point(u.Left, cy); break;
                case Side.Bottom: beyond = new Point(p.X, m.Bottom); back = new Point(cx, u.Bottom - 1); break;
                default: beyond = new Point(p.X, m.Top - 1); back = new Point(cx, u.Top); break;
            }
            bool fromUsable = u.Contains(lastGood);
            if (fromUsable && N.MonitorFromPoint(N.P(beyond.X, beyond.Y), N.MONITOR_DEFAULTTONULL) != IntPtr.Zero)
                return beyond;
            return back;
        }

        // ---- windows ----
        void SetWinHooks(bool on)
        {
            uint flags = N.WINEVENT_OUTOFCONTEXT | N.WINEVENT_SKIPOWNPROCESS;
            if (on && winHook == IntPtr.Zero)
            {
                winHook = N.SetWinEventHook(N.EVENT_SYSTEM_FOREGROUND, N.EVENT_SYSTEM_MOVESIZEEND, IntPtr.Zero, winProc, 0, 0, flags);
                locHook = N.SetWinEventHook(N.EVENT_OBJECT_LOCATIONCHANGE, N.EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, winProc, 0, 0, flags);
            }
            else if (!on && winHook != IntPtr.Zero)
            {
                N.UnhookWinEvent(winHook); winHook = IntPtr.Zero;
                N.UnhookWinEvent(locHook); locHook = IntPtr.Zero;
            }
        }

        void WinEventCallback(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (idObject != 0 || idChild != 0 || hwnd == IntPtr.Zero) return;
            if (ev == N.EVENT_OBJECT_LOCATIONCHANGE)
            {
                // Fires constantly; only maximized windows matter here (drags are handled at MOVESIZEEND).
                if (N.IsZoomed(hwnd)) FixWindow(hwnd);
                return;
            }
            if (ev == N.EVENT_SYSTEM_MOVESIZEEND || ev == N.EVENT_SYSTEM_FOREGROUND) FixWindow(hwnd);
        }

        Rectangle CurrentWorkArea()
        {
            var mi = new N.MONITORINFO(); mi.cbSize = Marshal.SizeOf(typeof(N.MONITORINFO));
            return N.GetMonitorInfo(hmon, ref mi) ? mi.rcWork.ToRect() : mon;
        }

        void FixWindow(IntPtr hwnd)
        {
            if (!Active || !S.KeepWindowsOut) return;
            if (!N.IsWindowVisible(hwnd) || N.IsIconic(hwnd)) return;
            uint pid; N.GetWindowThreadProcessId(hwnd, out pid);
            if (pid == myPid) return;
            int style = N.GetWindowLong(hwnd, N.GWL_STYLE), ex = N.GetWindowLong(hwnd, N.GWL_EXSTYLE);
            if ((style & N.WS_CHILD) != 0 || (ex & N.WS_EX_TOOLWINDOW) != 0) return;
            bool framed = (style & N.WS_CAPTION) == N.WS_CAPTION || (style & N.WS_THICKFRAME) != 0;
            if (!framed) return;
            if (N.MonitorFromWindow(hwnd, N.MONITOR_DEFAULTTONEAREST) != hmon) return;

            N.RECT wr; if (!N.GetWindowRect(hwnd, out wr)) return;
            N.RECT vr;
            if (N.DwmGetWindowAttribute(hwnd, N.DWMWA_EXTENDED_FRAME_BOUNDS, out vr, Marshal.SizeOf(typeof(N.RECT))) != 0) vr = wr;
            Rectangle w = wr.ToRect(), v = vr.ToRect();
            if (v.Contains(mon)) return;   // full-screen app/video: leave it alone

            Rectangle target;
            if (N.IsZoomed(hwnd))
            {
                // Windows maximizes to the work area Explorer last set; hold it to the usable part.
                target = Rectangle.Intersect(CurrentWorkArea(), usable);
                if (target.Width <= 0 || target.Height <= 0 || v == target) return;
            }
            else
            {
                if (!v.IntersectsWith(dead)) return;
                int nw = Math.Min(v.Width, usable.Width), nh = Math.Min(v.Height, usable.Height);
                target = new Rectangle(Clamp(v.Left, usable.Left, usable.Right - nw), Clamp(v.Top, usable.Top, usable.Bottom - nh), nw, nh);
            }

            int n; fixCount.TryGetValue(hwnd, out n);
            if (n >= 4) return;            // a window that keeps fighting back: give up until the next tick
            fixCount[hwnd] = n + 1;

            int ml = v.Left - w.Left, mt = v.Top - w.Top, mr = w.Right - v.Right, mb = w.Bottom - v.Bottom;
            uint flags = N.SWP_NOZORDER | N.SWP_NOACTIVATE | N.SWP_NOOWNERZORDER;
            if (target.Width == v.Width && target.Height == v.Height) flags |= N.SWP_NOSIZE;
            N.SetWindowPos(hwnd, IntPtr.Zero, target.X - ml, target.Y - mt, target.Width + ml + mr, target.Height + mt + mb, flags);
        }

        // ---- work area (maximize / snap) ----
        void UpdateWorkArea()
        {
            if (!Active || !S.LimitWorkArea || hmon == IntPtr.Zero) { RestoreWorkArea(); return; }
            var cur = CurrentWorkArea();
            if (workAreaSet && cur != lastSet)
            {
                // Explorer reset it. Re-take it, but don't fight forever.
                if (++explorerResets > 20) return;
            }
            if (!workAreaSet || cur != lastSet) baseline = cur;
            var desired = Rectangle.Intersect(baseline, usable);
            if (desired.Width <= 0 || desired.Height <= 0) return;
            if (cur != desired)
            {
                // No broadcast: telling every window makes Explorer recompute and undo it (the flicker).
                // New maximizes read it directly; already-maximized windows are fixed by FixWindow.
                var r = N.RECT.From(desired);
                N.SystemParametersInfo(N.SPI_SETWORKAREA, 0, ref r, 0);
            }
            lastSet = desired;
            workAreaSet = true;
        }

        void RestoreWorkArea()
        {
            if (!workAreaSet) return;
            workAreaSet = false;
            var r = N.RECT.From(baseline);
            N.SystemParametersInfo(N.SPI_SETWORKAREA, 0, ref r, N.SPIF_SENDCHANGE);
        }

        // ---- taskbar ----
        IntPtr FindTaskbar()
        {
            IntPtr found = IntPtr.Zero;
            var sb = new StringBuilder(64);
            N.EnumWindows(delegate (IntPtr h, IntPtr l)
            {
                sb.Length = 0;
                N.GetClassName(h, sb, sb.Capacity);
                string c = sb.ToString();
                if ((c == "Shell_SecondaryTrayWnd" || c == "Shell_TrayWnd") && N.MonitorFromWindow(h, N.MONITOR_DEFAULTTONEAREST) == hmon)
                { found = h; return false; }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        void UpdateTaskbar()
        {
            if (taskbar != IntPtr.Zero && !N.IsWindow(taskbar)) { taskbar = IntPtr.Zero; taskbarSet = false; }
            if (!Active || !S.ShrinkTaskbar || hmon == IntPtr.Zero) { RestoreTaskbar(); return; }
            if (taskbar == IntPtr.Zero) { taskbar = FindTaskbar(); taskbarSet = false; }
            if (taskbar == IntPtr.Zero) return;
            N.RECT r; if (!N.GetWindowRect(taskbar, out r)) return;
            var cur = r.ToRect();
            if (!taskbarSet || cur != taskbarLast) taskbarOrig = cur;   // first time, or Explorer moved it
            var want = Rectangle.Intersect(taskbarOrig, usable);
            if (want.Width < 50 || want.Height < 20) return;             // taskbar sits along the hidden edge
            if (cur != want)
                N.SetWindowPos(taskbar, IntPtr.Zero, want.X, want.Y, want.Width, want.Height, N.SWP_NOZORDER | N.SWP_NOACTIVATE | N.SWP_NOOWNERZORDER);
            taskbarLast = want;
            taskbarSet = true;
        }

        void RestoreTaskbar()
        {
            if (!taskbarSet) return;
            taskbarSet = false;
            if (taskbar != IntPtr.Zero && N.IsWindow(taskbar))
                N.SetWindowPos(taskbar, IntPtr.Zero, taskbarOrig.X, taskbarOrig.Y, taskbarOrig.Width, taskbarOrig.Height, N.SWP_NOZORDER | N.SWP_NOACTIVATE | N.SWP_NOOWNERZORDER);
        }

        public void Dispose()
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            timer.Stop();
            SetWinHooks(false);
            if (hookThreadId != 0) N.PostThreadMessage(hookThreadId, N.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            hookThread.Join(1000);
            RestoreTaskbar();
            RestoreWorkArea();
            ruler.Close();
            overlay.Close();
        }
    }

    static class Startup
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "DeadZone";
        public static bool Get()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Key)) return k != null && k.GetValue(Name) != null;
        }
        public static void Set(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Key))
            {
                if (on) k.SetValue(Name, "\"" + Application.ExecutablePath + "\"");
                else if (k.GetValue(Name) != null) k.DeleteValue(Name);
            }
        }
    }

    class SettingsForm : Form
    {
        readonly Engine eng;
        readonly Settings original;
        Settings work;          // what the controls show; only goes live on Apply / Save
        bool saved, loading;
        Button bApply;
        readonly ComboBox cbMon = new ComboBox(), cbSide = new ComboBox();
        readonly NumericUpDown nud = new NumericUpDown();
        readonly TrackBar tb = new TrackBar();
        readonly Label info = new Label();
        readonly CheckBox chkEnabled = new CheckBox(), chkOverlay = new CheckBox(), chkCursor = new CheckBox(),
            chkWindows = new CheckBox(), chkWork = new CheckBox(), chkTaskbar = new CheckBox(), chkStartup = new CheckBox(),
            chkMap = new CheckBox();
        readonly NumericUpDown nudMapStart = new NumericUpDown(), nudMapEnd = new NumericUpDown();
        readonly Label lblMapStart = new Label(), lblMapEnd = new Label(), lblMapInfo = new Label();

        class MonItem
        {
            public Screen S;
            public override string ToString()
            {
                var b = S.Bounds;
                return S.DeviceName.Replace(@"\\.\", "") + "  -  " + b.Width + " x " + b.Height + " at (" + b.X + ", " + b.Y + ")" + (S.Primary ? "  [primary]" : "");
            }
        }

        public SettingsForm(Engine e)
        {
            eng = e;
            original = e.S.Clone();
            work = e.S.Clone();
            Text = "Dead Zone " + Application.ProductVersion + " - monitor settings";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            Padding = new Padding(10);

            var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            Controls.Add(t);

            int em = Font.Height;
            cbMon.DropDownStyle = ComboBoxStyle.DropDownList; cbMon.Width = em * 24;
            cbSide.DropDownStyle = ComboBoxStyle.DropDownList; cbSide.Width = em * 24;
            cbSide.Items.AddRange(new object[] {
                "Right edge  (image aligned left)",
                "Left edge  (image aligned right)",
                "Bottom edge  (image aligned top)",
                "Top edge  (image aligned bottom)" });
            nud.Width = em * 6; nud.Minimum = 100; nud.Maximum = 10000;
            tb.Width = em * 32; tb.SmallChange = 1; tb.LargeChange = 10; tb.TickFrequency = 100; tb.TickStyle = TickStyle.BottomRight;
            info.AutoSize = true; info.Font = new Font(Font, FontStyle.Bold);

            chkEnabled.Text = "Enabled";
            chkOverlay.Text = "Black bar over the hidden strip";
            chkCursor.Text = "Cursor skips over the hidden strip";
            chkWindows.Text = "Keep windows (incl. maximized) out of the hidden strip";
            chkWork.Text = "Maximize / snap stop at the visible edge";
            chkTaskbar.Text = "Shrink the taskbar on this monitor to the visible part";
            chkStartup.Text = "Start with Windows";

            AddRow(t, "Monitor", cbMon);
            AddRow(t, "Hidden edge", cbSide);
            AddRow(t, "Visible size (px)", nud);
            AddWide(t, tb);
            AddWide(t, info);
            foreach (var c in new CheckBox[] { chkEnabled, chkOverlay, chkCursor, chkWindows, chkWork, chkTaskbar })
            { c.AutoSize = true; AddWide(t, c); }

            chkMap.Text = "Match the cursor across the edge (monitors with different resolutions)";
            chkMap.AutoSize = true; chkMap.Margin = new Padding(3, 10, 3, 3);
            AddWide(t, chkMap);
            foreach (var n in new[] { nudMapStart, nudMapEnd }) { n.Width = em * 6; n.Minimum = 0; n.Maximum = 10000; }
            foreach (var l in new[] { lblMapStart, lblMapEnd }) { l.AutoSize = true; l.Anchor = AnchorStyles.Left; l.Margin = new Padding(20, 7, 12, 3); }
            t.Controls.Add(lblMapStart); t.Controls.Add(nudMapStart);
            t.Controls.Add(lblMapEnd); t.Controls.Add(nudMapEnd);
            lblMapInfo.AutoSize = true; lblMapInfo.MaximumSize = new Size(em * 32, 0); lblMapInfo.ForeColor = SystemColors.GrayText;
            lblMapInfo.Margin = new Padding(20, 3, 3, 3);
            AddWide(t, lblMapInfo);

            chkStartup.AutoSize = true; chkStartup.Margin = new Padding(3, 10, 3, 3);
            AddWide(t, chkStartup);

            var hint = new Label
            {
                AutoSize = true, MaximumSize = new Size(em * 32, 0), ForeColor = SystemColors.GrayText,
                Text = "While this window is open the hidden strip has a red outline. Lower the visible size until " +
                       "the red edge just disappears behind the other monitor, then click Apply. " +
                       "Arrow keys on the slider move 1 px."
            };
            AddWide(t, hint);

            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
            var bCancel = new Button { Text = "Cancel", AutoSize = true };
            var bSave = new Button { Text = "Save && close", AutoSize = true };
            bApply = new Button { Text = "Apply", AutoSize = true, Enabled = false };
            buttons.Controls.Add(bCancel); buttons.Controls.Add(bSave); buttons.Controls.Add(bApply);
            AddWide(t, buttons);
            AcceptButton = bSave; CancelButton = bCancel;
            bApply.Click += delegate { ApplyNow(); };
            bSave.Click += delegate { ApplyNow(); Startup.Set(chkStartup.Checked); eng.S.Save(); saved = true; Close(); };
            bCancel.Click += delegate { Close(); };

            LoadValues();

            cbMon.SelectedIndexChanged += delegate { if (!loading) { UpdateRange(); Push(); } };
            cbSide.SelectedIndexChanged += delegate { if (!loading) { UpdateRange(); Push(); } };
            nud.ValueChanged += delegate { if (tb.Value != (int)nud.Value) tb.Value = (int)nud.Value; Push(); };
            tb.Scroll += delegate { nud.Value = tb.Value; };
            foreach (var c in new[] { chkEnabled, chkOverlay, chkCursor, chkWindows, chkWork, chkTaskbar, chkMap })
                c.CheckedChanged += delegate { Push(); };
            nudMapStart.ValueChanged += delegate { Push(); };
            nudMapEnd.ValueChanged += delegate { Push(); };

            Shown += delegate { eng.ShowPreview(work); };
            FormClosed += delegate
            {
                if (!saved) eng.S = original;
                eng.EndPreview();
            };
        }

        void ApplyNow()
        {
            eng.S = work.Clone();
            eng.Apply();
            eng.ShowPreview(work);
            bApply.Enabled = false;
        }

        static void AddRow(TableLayoutPanel t, string label, Control c)
        {
            t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 12, 3) });
            t.Controls.Add(c);
        }
        static void AddWide(TableLayoutPanel t, Control c)
        {
            t.Controls.Add(c);
            t.SetColumnSpan(c, 2);
        }

        Screen SelScreen { get { var m = cbMon.SelectedItem as MonItem; return m == null ? null : m.S; } }
        bool Horiz { get { return cbSide.SelectedIndex <= 1; } }
        int Dim { get { var s = SelScreen; return s == null ? 1000 : (Horiz ? s.Bounds.Width : s.Bounds.Height); } }

        void LoadValues()
        {
            loading = true;
            var s = work;
            cbMon.Items.Clear();
            int sel = -1;
            foreach (var sc in Screen.AllScreens)
            {
                cbMon.Items.Add(new MonItem { S = sc });
                if (sc.Bounds == s.LastBounds || (sel < 0 && sc.DeviceName == s.Device)) sel = cbMon.Items.Count - 1;
            }
            cbMon.SelectedIndex = sel >= 0 ? sel : 0;
            cbSide.SelectedIndex = (int)s.Side;
            UpdateRange();
            int visible = Dim - s.Size;
            nud.Value = Math.Max(nud.Minimum, Math.Min(nud.Maximum, visible));
            tb.Value = (int)nud.Value;
            chkEnabled.Checked = s.Enabled;
            chkOverlay.Checked = s.Overlay;
            chkCursor.Checked = s.SkipCursor;
            chkWindows.Checked = s.KeepWindowsOut;
            chkWork.Checked = s.LimitWorkArea;
            chkTaskbar.Checked = s.ShrinkTaskbar;
            chkMap.Checked = s.MapCursor;
            if (s.MapStart >= 0) nudMapStart.Value = Math.Min(nudMapStart.Maximum, s.MapStart);
            if (s.MapEnd >= 0) nudMapEnd.Value = Math.Min(nudMapEnd.Maximum, s.MapEnd);
            chkStartup.Checked = Startup.Get();
            loading = false;
            UpdateInfo();
        }

        void UpdateRange()
        {
            bool was = loading; loading = true;
            int dim = Dim;
            decimal v = Math.Min(nud.Value, dim);
            nud.Maximum = dim; tb.Minimum = 100; tb.Maximum = dim;
            nud.Value = Math.Max(100, v); tb.Value = (int)nud.Value;
            UpdateMapUi();
            loading = was;
        }

        // The edge-matching rows depend on which monitor touches the hidden edge.
        void UpdateMapUi()
        {
            var sc = SelScreen;
            var side = (Side)Math.Max(0, cbSide.SelectedIndex);
            var nb = sc == null ? Rectangle.Empty : Engine.FindNeighbor(sc.Bounds, side);
            bool has = !nb.IsEmpty;
            chkMap.Enabled = nudMapStart.Enabled = nudMapEnd.Enabled = has;
            lblMapStart.Text = "Other monitor's pixel at this one's " + (Horiz ? "top" : "left");
            lblMapEnd.Text = "Other monitor's pixel at this one's " + (Horiz ? "bottom" : "right");
            if (!has)
            {
                lblMapInfo.Text = "No monitor touches this edge in Windows' display layout.";
                return;
            }
            int len = Horiz ? nb.Height : nb.Width;
            bool fresh = nudMapEnd.Maximum != len;
            nudMapStart.Maximum = len; nudMapEnd.Maximum = len;
            if (fresh && work.MapEnd < 0) nudMapEnd.Value = len;
            lblMapInfo.Text = "Other monitor: " + nb.Width + " x " + nb.Height + ". 0 and " + len +
                " mean the two screens' " + (Horiz ? "top and bottom" : "left and right") + " edges line up. " +
                "If the cursor lands too low on the other monitor, lower the bottom value; too high, raise it.";
        }

        void Push()
        {
            if (loading) return;
            var s = work;
            var sc = SelScreen;
            if (sc != null) { s.Device = sc.DeviceName; s.LastBounds = sc.Bounds; }
            s.Side = (Side)cbSide.SelectedIndex;
            s.Size = Dim - (int)nud.Value;
            s.Enabled = chkEnabled.Checked;
            s.Overlay = chkOverlay.Checked;
            s.SkipCursor = chkCursor.Checked;
            s.KeepWindowsOut = chkWindows.Checked;
            s.LimitWorkArea = chkWork.Checked;
            s.ShrinkTaskbar = chkTaskbar.Checked;
            s.MapCursor = chkMap.Checked;
            s.MapStart = (int)nudMapStart.Value;
            s.MapEnd = (int)nudMapEnd.Value;
            eng.ShowPreview(work);
            bApply.Enabled = true;
            UpdateInfo();
        }

        void UpdateInfo()
        {
            var sc = SelScreen;
            if (sc == null) { info.Text = ""; return; }
            var b = sc.Bounds;
            int vis = (int)nud.Value, hidden = Dim - vis;
            info.Text = Horiz
                ? "Usable: " + vis + " x " + b.Height + "    hidden: " + hidden + " px"
                : "Usable: " + b.Width + " x " + vis + "    hidden: " + hidden + " px";
        }
    }

    // Left-click on the tray icon: [-] [hidden px] [+], an On switch and a link to the full settings.
    // The outline shows live; the real apply happens once you stop clicking (and is saved).
    class MiniForm : Form
    {
        readonly Engine eng;
        readonly Action openSettings;
        readonly TextBox txt = new TextBox();
        readonly CheckBox chkOn = new CheckBox();
        readonly System.Windows.Forms.Timer applyTimer = new System.Windows.Forms.Timer { Interval = 400 };
        readonly System.Windows.Forms.Timer repeat = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer outsideWatch = new System.Windows.Forms.Timer { Interval = 50 };
        DateTime shownAt = DateTime.Now;
        int repeatDir;
        bool updating;

        public MiniForm(Engine e, Action openSettings)
        {
            eng = e;
            this.openSettings = openSettings;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            BackColor = SystemColors.Window;
            Padding = new Padding(10, 8, 10, 8);
            KeyPreview = true;

            int em = Font.Height;
            var t = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = DockStyle.Fill };
            Controls.Add(t);

            var title = new Label { Text = "Hidden (px)", AutoSize = true, ForeColor = SystemColors.GrayText, Anchor = AnchorStyles.None };
            t.Controls.Add(title); t.SetColumnSpan(title, 3);

            var big = new Font(Font.FontFamily, Font.Size * 1.4f, FontStyle.Bold);
            Button minus = MakeButton("−", big, em, -1), plus = MakeButton("+", big, em, +1);
            txt.Font = big; txt.Width = em * 5; txt.TextAlign = HorizontalAlignment.Center; txt.Anchor = AnchorStyles.None;
            t.Controls.Add(minus); t.Controls.Add(txt); t.Controls.Add(plus);

            chkOn.Text = "On"; chkOn.AutoSize = true; chkOn.Checked = eng.S.Enabled;
            var more = new LinkLabel { Text = "More settings...", AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(3, 6, 3, 3) };
            t.Controls.Add(chkOn);
            t.Controls.Add(more); t.SetColumnSpan(more, 2);

            txt.Text = eng.S.Size.ToString();
            txt.TextChanged += delegate
            {
                if (updating) return;
                int v; if (int.TryParse(txt.Text.Trim(), out v)) SetSize(v, false);
            };
            txt.Leave += delegate { ShowValue(); };
            txt.KeyDown += (s, k) =>
            {
                int step = k.Shift ? 10 : 1;
                if (k.KeyCode == Keys.Up) { SetSize(eng.S.Size + step, true); k.SuppressKeyPress = true; }
                else if (k.KeyCode == Keys.Down) { SetSize(eng.S.Size - step, true); k.SuppressKeyPress = true; }
                else if (k.KeyCode == Keys.Enter) { ShowValue(); Flush(); k.SuppressKeyPress = true; }
            };
            KeyDown += (s, k) => { if (k.KeyCode == Keys.Escape) Close(); };
            chkOn.CheckedChanged += delegate { eng.S.Enabled = chkOn.Checked; eng.ShowPreview(eng.S); Schedule(); };
            more.LinkClicked += delegate { Close(); openSettings(); };

            applyTimer.Tick += delegate { Flush(); };
            repeat.Tick += delegate { if (IsDisposed) { repeat.Stop(); return; } repeat.Interval = 40; Step(repeatDir); };

            Load += delegate { eng.ShowPreview(eng.S); };
            // Closing: after a tray click the taskbar takes focus straight back, so "close when focus leaves"
            // would close it at once. Instead close on a mouse click outside the panel, or when focus leaves
            // well after it opened (Alt+Tab etc.).
            outsideWatch.Tick += delegate
            {
                if (IsDisposed) { outsideWatch.Stop(); return; }
                bool down = (N.GetAsyncKeyState(0x01) & 0x8000) != 0 || (N.GetAsyncKeyState(0x02) & 0x8000) != 0;
                if (down && (DateTime.Now - shownAt).TotalMilliseconds > 300 && !Bounds.Contains(Cursor.Position))
                { outsideWatch.Stop(); Close(); }
            };
            Deactivate += delegate
            {
                if ((DateTime.Now - shownAt).TotalMilliseconds < 1000) return;
                BeginInvoke(new Action(delegate { if (!IsDisposed) Close(); }));
            };
            FormClosed += delegate
            {
                outsideWatch.Stop();
                repeat.Stop();
                Flush();
                eng.EndPreview();
            };
        }

        Button MakeButton(string text, Font f, int em, int dir)
        {
            var b = new Button { Text = text, Font = f, Width = em * 3, Height = em * 2 + 6, Anchor = AnchorStyles.None, TabStop = false };
            b.MouseDown += (s, e) => { if (e.Button != MouseButtons.Left) return; repeatDir = dir; Step(dir); repeat.Interval = 400; repeat.Start(); };
            b.MouseUp += delegate { repeat.Stop(); };
            b.MouseLeave += delegate { repeat.Stop(); };
            return b;
        }

        void Step(int dir) { SetSize(eng.S.Size + dir * ((ModifierKeys & Keys.Shift) != 0 ? 10 : 1), true); }

        void SetSize(int v, bool rewriteText)
        {
            int max = Math.Max(0, eng.MaxHidden);
            if (v < 0) v = 0;
            if (v > max) v = max;
            eng.S.Size = v;
            if (rewriteText) ShowValue();
            eng.ShowPreview(eng.S);
            Schedule();
        }

        void ShowValue()
        {
            updating = true;
            txt.Text = eng.S.Size.ToString();
            txt.SelectionStart = txt.Text.Length;
            updating = false;
        }

        void Schedule() { applyTimer.Stop(); applyTimer.Start(); }

        void Flush()
        {
            if (!applyTimer.Enabled) return;
            applyTimer.Stop();
            eng.Apply();
            eng.S.Save();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.DrawRectangle(SystemPens.ControlDark, 0, 0, Width - 1, Height - 1);
        }

        // Open just above the click (the tray), kept inside that screen's usable area.
        public void ShowAt(Point click)
        {
            Load += delegate
            {
                var wa = Screen.FromPoint(click).WorkingArea;
                int x = click.X - Width / 2, y = click.Y - Height - 12;
                x = Math.Max(wa.Left + 4, Math.Min(x, wa.Right - Width - 4));
                y = Math.Max(wa.Top + 4, Math.Min(y, wa.Bottom - Height - 4));
                Location = new Point(x, y);
            };
            shownAt = DateTime.Now;
            Show();
            if (IsDisposed) return;
            outsideWatch.Start();
            N.SetForegroundWindow(Handle);
            if (IsDisposed) return;
            Activate();
            txt.Focus();
            txt.SelectAll();
        }
    }

    class TrayApp : ApplicationContext
    {
        MiniForm mini;
        DateTime miniClosedAt;
        readonly Engine eng;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ToolStripMenuItem miEnabled, miStartup;
        SettingsForm form;

        public TrayApp()
        {
            var s = Settings.Load();
            bool firstRun = !Settings.Exists;
            if (firstRun)
            {
                // default to the left-most non-primary monitor
                Screen pick = null;
                foreach (var sc in Screen.AllScreens)
                    if (!sc.Primary && (pick == null || sc.Bounds.X < pick.Bounds.X)) pick = sc;
                if (pick == null) pick = Screen.PrimaryScreen;
                s.Device = pick.DeviceName; s.LastBounds = pick.Bounds; s.Size = 0;
            }
            eng = new Engine(s);

            var menu = new ContextMenuStrip();
            menu.Items.Add("Settings...", null, delegate { ShowSettings(); });
            miEnabled = new ToolStripMenuItem("Enabled", null, delegate { eng.S.Enabled = !eng.S.Enabled; eng.S.Save(); eng.Apply(); });
            miStartup = new ToolStripMenuItem("Start with Windows", null, delegate { Startup.Set(!Startup.Get()); RefreshMenu(); });
            menu.Items.Add(miEnabled);
            menu.Items.Add(miStartup);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { ExitThread(); });
            menu.Opening += delegate { RefreshMenu(); };

            tray.Icon = MakeIcon();
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.MouseClick += (sender, e) => { if (e.Button == MouseButtons.Left) ToggleMini(); };
            eng.Changed += RefreshMenu;

            eng.Apply();
            if (firstRun) ShowSettings();

            // "DeadZone.exe --exit" (used by build.ps1) asks this copy to quit cleanly, restoring the
            // work area and taskbar, instead of being killed with them still shrunk.
            var sync = SynchronizationContext.Current;
            var exitEvt = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ExitEventName);
            ThreadPool.RegisterWaitForSingleObject(exitEvt, delegate { sync.Post(delegate { ExitThread(); }, null); }, null, -1, true);
        }

        void RefreshMenu()
        {
            miEnabled.Checked = eng.S.Enabled;
            miStartup.Checked = Startup.Get();
            string state = !eng.HaveScreen ? "monitor not found" : (eng.Active ? "hiding " + eng.S.Size + " px" : "off");
            string tip = "Dead Zone - " + state;
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        void ToggleMini()
        {
            if (mini != null && !mini.IsDisposed) { mini.Close(); return; }
            // the click on the icon already closed it (the panel loses focus first): don't reopen
            if ((DateTime.Now - miniClosedAt).TotalMilliseconds < 700) return;
            if (form != null && !form.IsDisposed) { form.Activate(); return; }
            mini = new MiniForm(eng, ShowSettings);
            mini.FormClosed += delegate { mini = null; miniClosedAt = DateTime.Now; };
            mini.ShowAt(Cursor.Position);
        }

        void ShowSettings()
        {
            if (mini != null && !mini.IsDisposed) mini.Close();
            if (form != null && !form.IsDisposed) { form.Activate(); return; }
            form = new SettingsForm(eng);
            form.FormClosed += delegate { form = null; };
            form.Show();
        }

        static Icon MakeIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (var frame = new SolidBrush(Color.FromArgb(220, 220, 220)))
                        g.FillRectangle(frame, 1, 4, 30, 20);
                    using (var screen = new SolidBrush(Color.FromArgb(40, 120, 220)))
                        g.FillRectangle(screen, 3, 6, 17, 16);
                    g.FillRectangle(Brushes.Black, 20, 6, 9, 16);
                    using (var stand = new SolidBrush(Color.FromArgb(220, 220, 220)))
                    { g.FillRectangle(stand, 13, 24, 6, 4); g.FillRectangle(stand, 8, 28, 16, 2); }
                }
                IntPtr h = bmp.GetHicon();
                var icon = (Icon)Icon.FromHandle(h).Clone();
                N.DestroyIcon(h);
                return icon;
            }
        }

        protected override void ExitThreadCore()
        {
            if (mini != null && !mini.IsDisposed) mini.Close();
            if (form != null && !form.IsDisposed) form.Close();
            eng.Dispose();
            tray.Visible = false;
            tray.Dispose();
            base.ExitThreadCore();
        }
    }

    static class Program
    {
        public const string ExitEventName = @"Local\DeadZoneExit";

        static void LogError(Exception ex)
        {
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                File.AppendAllText(Path.Combine(Settings.Dir, "error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + Application.ProductVersion + Environment.NewLine +
                    (ex == null ? "(unknown error)" : ex.ToString()) + Environment.NewLine + Environment.NewLine);
            }
            catch { }
        }

        [STAThread]
        static void Main(string[] args)
        {
            if (Array.IndexOf(args, "--exit") >= 0)
            {
                EventWaitHandle evt;
                if (EventWaitHandle.TryOpenExisting(ExitEventName, out evt)) { evt.Set(); evt.Dispose(); }
                return;
            }
            try { N.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }   // per-monitor v2: real pixels everywhere
            bool created;
            using (var m = new Mutex(true, @"Local\DeadZoneMonitorTool", out created))
            {
                if (!created) { MessageBox.Show("Dead Zone is already running - look for it in the system tray."); return; }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                // A tray app shouldn't stop on a stray error: log it and keep running.
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => LogError(e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => LogError(e.ExceptionObject as Exception);
                Application.Run(new TrayApp());
            }
        }
    }
}
