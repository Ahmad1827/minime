// Little Baker: the fourth ForYusef game, a first counting game. A felt-board bakery: a teddy-bear baker
// stands by a tray with ten spots (two rows of five, a "ten-frame"), and treats drop onto it one at a time.
//   Any letter or other key   one more treat drops on the tray; the big number counts up (1, 2, 3...)
//                             and every count has its own harp note, rising with the number
//   Numbers 1-9               the tray is cleared and exactly that many treats are counted out
//   0                         the tray is cleared: a big "0", nothing left
//   Space / Enter / wheel     count them all: each treat hops in turn with its number
//   Down / left arrow         the bear eats one (take away one); up / right arrow: one more
//   Mouse                     click a treat: it hops and shows its number. Click anywhere else: one more.
//                             Right click: the bear eats one.
//   Ten on the tray           a party (confetti, the bear cheers), then a countdown 10, 9, 8 ... 0
// Art style: a felt board: fuzzy felt pieces with stitched edges and soft shadows.
// Written for C# 5 (the csc.exe bundled with .NET Framework 4.x).

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace ForYusef.LittleBaker
{
    class Theme
    {
        public string Name; public int Kind; // 0 cookies, 1 cupcakes, 2 gingerbread
        public Color Wall, WallDark, Table, TableDark, Tray, Slot, TrayThread;
        public bool Night { get { return Kind == 2; } }
    }

    class Treat { public int Variant; public float Born, Hop = -100; }
    class Flyer { public int Variant, Mode; public float X, Y, TX, TY, Born, Dur; } // 0 eaten, 1 off after ten, 2 poof
    class Bit { public int Shape; public float X, Y, VX, VY, Age, Life, Size, Rot, Spin; public Color C; } // 0 puff, 1 confetti, 2 sparkle, 3 crumb
    class Popup { public string Text; public float X, Y, Born, Size; public Color C; }

    class Scenery : IDisposable
    {
        public Theme T; public Bitmap Back; public readonly Bitmap[] Treats = new Bitmap[3];
        public void Dispose()
        {
            if (Back != null) Back.Dispose();
            foreach (var b in Treats) if (b != null) b.Dispose();
        }
    }

    class BakerGame : IGame
    {
        public static readonly GameInfo Info = new GameInfo
        {
            Title = "Little Baker",
            Tagline = "Count cookies and cupcakes",
            Accent = Color.FromArgb(255, 143, 107),
            Create = (w, h, seed) => new BakerGame(w, h, seed),
            Demo = g => ((BakerGame)g).DemoScene(),
            ParentNextHint = "Ctrl + Alt + N changes the bakery",
        };

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        static Color A(int a, Color c) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c); }

        public static readonly Theme[] Themes =
        {
            new Theme { Name = "Cookie Kitchen", Kind = 0, Wall = C(0xA8D8C0), WallDark = C(0x98CDB3), Table = C(0xE0565B), TableDark = C(0xC24449),
                Tray = C(0x9DB3C9), Slot = C(0x88A0B9), TrayThread = C(0xFFF6DF) },
            new Theme { Name = "Cupcake Party", Kind = 1, Wall = C(0xF9CCD8), WallDark = C(0xF3B7C8), Table = C(0xF7D56A), TableDark = C(0xEDBF45),
                Tray = C(0xBFA8EC), Slot = C(0xAB92E0), TrayThread = C(0xFFFFFF) },
            new Theme { Name = "Snowy Night", Kind = 2, Wall = C(0x2F3B6E), WallDark = C(0x283363), Table = C(0xA36A40), TableDark = C(0x8A5533),
                Tray = C(0xF2E6CC), Slot = C(0xE3D2B0), TrayThread = C(0xC29A6B) },
        };

        // one color per number, the same everywhere: 1 red, 2 orange, 3 yellow ... (0 is gray)
        static readonly Color[] NumColors = { C(0xE84A5F), C(0xFF8C42), C(0xFFC22E), C(0x5DBB4A), C(0x22B8A8), C(0x3A86FF), C(0x7B6CF6), C(0xE85AAE), C(0xFF6F59), C(0xA94FD8) };
        static readonly Color Cream = C(0xFFF6DF), Dark = C(0x3A2A24), Fur = C(0xC98A4B), FurLight = C(0xF2D2A0), Pink = C(0xFF8FA3), White = C(0xFFFDF7);
        const float DropTime = 0.5f, AddEvery = 0.45f, CountEvery = 0.55f, WipeTime = 1.2f, ThemeSeconds = 240f;

        int W, H;
        public float Time;
        Action<int, float, float> play = delegate { };
        string startHint = "";
        readonly Random rnd;               // same seed on every screen: the same treats everywhere
        readonly Random fx = new Random(); // cosmetic only

        readonly List<Treat> treats = new List<Treat>();
        readonly List<Flyer> flyers = new List<Flyer>();
        readonly List<Bit> bits = new List<Bit>();
        readonly List<Popup> popups = new List<Popup>();
        Scenery scenery, oldScenery;
        int theme, target;
        float themeSince, wipeBorn = -100, nextAdd, lastInput, lastEat = -100;
        string caption; float captionBorn = -100;

        // counting along (space): which treat is next, and when
        int countIdx = -1, countN; float nextCount;
        // ten on the tray: the party, then the countdown
        bool locked; float clearAt = -1;
        // the big number
        int shown = -1; float shownBorn = -100; bool shownBig;
        readonly Dictionary<int, Bitmap> numerals = new Dictionary<int, Bitmap>();

        // layout
        float cell, pad, trayX, trayY, trayW, trayH, tableY, B, bearX, bearFeet, numX, numY, numH;
        // the bear
        Bitmap bearBody, bearArm; float bearOX, bearOY, armOX, armOY;
        float armL = 28, armR = -28, cheerFrom = -100, cheerUntil = -100, chompUntil = -100, reachUntil = -100, nodAt = -100;
        float mouseX = -1, mouseY = -1, trailX, trailY;

        Font uiFont;
        readonly Pen pen = new Pen(Color.White, 1) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        readonly Pen stitch = new Pen(Color.White, 1) { DashStyle = DashStyle.Custom, DashPattern = new[] { 2.2f, 1.7f }, DashCap = DashCap.Round, LineJoin = LineJoin.Round };
        readonly Dictionary<int, SolidBrush> brushes = new Dictionary<int, SolidBrush>();

        static readonly FontFamily Round = Find("Arial Rounded MT Bold", "Segoe UI Black", "Arial Black", "Arial");
        static readonly FontFamily Ui = Find("Segoe UI", "Arial");

        static FontFamily Find(params string[] names)
        {
            foreach (var n in names)
                foreach (var f in FontFamily.Families)
                    if (string.Equals(f.Name, n, StringComparison.OrdinalIgnoreCase)) return f;
            return FontFamily.GenericSansSerif;
        }

        public BakerGame(int w, int h, int seed)
        {
            rnd = new Random(seed);
            theme = Math.Abs(seed) % Themes.Length;
            W = Math.Max(1, w); H = Math.Max(1, h);
            uiFont = new Font(Ui, Math.Max(12, H * 0.024f), FontStyle.Bold, GraphicsUnit.Pixel);
            Layout();
            BuildBear();
            scenery = Build(Themes[theme]);
        }

        void Layout()
        {
            cell = Math.Min(W * 0.105f, H * 0.19f);
            pad = cell * 0.18f;
            trayW = cell * 5 + pad * 2; trayH = cell * 2 + pad * 2;
            float cx = W * 0.56f;
            trayX = cx - trayW / 2; trayY = H * 0.9f - trayH;
            tableY = H * 0.78f;
            float avail = trayX - W * 0.03f;
            B = Math.Min(H * 0.5f, avail / 0.75f);
            bearX = (W * 0.015f + trayX) / 2; bearFeet = H * 0.93f;
            numX = cx; numY = trayY * 0.5f; numH = Math.Min(trayY * 0.7f, H * 0.3f);
        }

        PointF SlotPos(int i) { return new PointF(trayX + pad + cell * (i % 5 + 0.5f), trayY + pad + cell * (i / 5 + 0.5f)); }
        PointF Mouth() { return new PointF(bearX, bearFeet - 0.69f * B); }

        // ================================================================== IGame
        int IGame.W { get { return W; } }
        int IGame.H { get { return H; } }
        public Action<int, float, float> Play { set { play = value ?? delegate { }; } }
        public string StartHint { set { startHint = value ?? ""; } }

        public void Start() { Tune(new[] { 0, 1, 2, 3, 4 }, 0.16f, 0.4f, 0); cheerFrom = Time; cheerUntil = Time + 0.9f; }

        public void OnKey(int vk)
        {
            lastInput = Time;
            if ((vk >= '0' && vk <= '9') || (vk >= 0x60 && vk <= 0x69)) CountOut(vk >= 0x60 ? vk - 0x60 : vk - '0');
            else if (vk == 0x20 || vk == 0x0D) CountAlong();
            else if (vk == 0x25 || vk == 0x28) Eat();
            else More();
        }

        public void OnMouseMove(int x, int y)
        {
            mouseX = x; mouseY = y;
            float dx = x - trailX, dy = y - trailY;
            if (dx * dx + dy * dy > H * H * 0.0009f)
            {
                trailX = x; trailY = y;
                bits.Add(new Bit { Shape = 2, X = x, Y = y, VX = (float)(fx.NextDouble() - 0.5) * H * 0.1f, VY = H * 0.05f, Size = H * 0.012f, Life = 0.7f, C = NumColors[fx.Next(10)] });
            }
        }

        public void OnWheel(int x, int y) { lastInput = Time; CountAlong(); }

        // decided on the screen that was clicked: { 0 one more, 1 a treat hops (which one), 2 the bear eats one }
        public object ResolveClick(int x, int y, bool right)
        {
            if (right) return new[] { 2, 0 };
            for (int i = treats.Count - 1; i >= 0; i--)
            {
                var c = SlotPos(i);
                if (Math.Abs(x - c.X) < cell * 0.5f && Math.Abs(y - c.Y) < cell * 0.5f) return new[] { 1, i };
            }
            return new[] { 0, 0 };
        }

        public void Click(object resolved, int x, int y)
        {
            var r = resolved as int[];
            if (r == null) return;
            lastInput = Time;
            if (r[0] == 2) Eat();
            else if (r[0] == 1 && r[1] < treats.Count) HopOne(r[1], true);
            else More();
        }

        public void ParentNext() { SetTheme(theme + 1, true, false); }

        // ================================================================== counting
        void More()
        {
            if (locked) { Twinkle(); return; }
            if (target < 10) target++;
            if (treats.Count == target - 1 && Time > nextAdd) nextAdd = Time; // nothing waiting: drop it right away
        }

        // the tray is cleared, then exactly n treats are counted out (0: just the empty tray and a big 0)
        void CountOut(int n)
        {
            if (locked) { Twinkle(); return; }
            countIdx = -1;
            Poof();
            target = n;
            nextAdd = Time + 0.45f;
            if (n == 0) { SetShown(0, true); play(0, 0.05f, 0.3f); }
        }

        void CountAlong()
        {
            if (locked || countIdx >= 0) { Twinkle(); return; }
            if (treats.Count == 0 || treats.Count < target) { More(); return; }
            countIdx = 0; countN = treats.Count; nextCount = Time + 0.15f;
        }

        void Eat()
        {
            if (locked) { Twinkle(); return; }
            if (Time - lastEat < 0.4f) return;
            if (treats.Count == 0)
            {
                cheerFrom = Time; cheerUntil = Time + 0.5f;
                play(2, 0, 0.3f);
                return;
            }
            lastEat = Time;
            countIdx = -1;
            int i = treats.Count - 1;
            var c = SlotPos(i); var m = Mouth();
            flyers.Add(new Flyer { Variant = treats[i].Variant, Mode = 0, X = c.X, Y = c.Y, TX = m.X, TY = m.Y, Born = Time, Dur = 0.55f });
            treats.RemoveAt(i);
            target = Math.Max(treats.Count, target - 1);
            reachUntil = Time + 0.5f;
            SetShown(treats.Count, false);
            play(treats.Count, 0, 0.35f);
        }

        void AddTreat()
        {
            int k = treats.Count; // its spot on the tray, 0..9
            treats.Add(new Treat { Variant = rnd.Next(3), Born = Time });
            nodAt = Time + DropTime * 0.6f;
            var c = SlotPos(k);
            popups.Add(new Popup { Text = (k + 1).ToString(), X = c.X, Y = c.Y, Born = Time + DropTime * 0.6f, Size = cell * 0.46f, C = NumColors[k] });
            SetShown(k + 1, false);
            play(k, DropTime * 0.6f, 0.5f);
            if (k == 9) Party();
        }

        void HopOne(int i, bool sound)
        {
            var t = treats[i];
            if (Time - t.Hop < 0.3f) return;
            t.Hop = Time;
            var c = SlotPos(i);
            popups.Add(new Popup { Text = (i + 1).ToString(), X = c.X, Y = c.Y - cell * 0.12f, Born = Time, Size = cell * 0.46f, C = NumColors[i] });
            if (sound) play(i, 0, 0.5f);
        }

        // ten! confetti, every treat hops in a wave, the bear cheers; then they go off one by one, counting down
        void Party()
        {
            locked = true;
            countIdx = -1;
            float d = DropTime * 0.6f + 0.25f;
            for (int i = 0; i < 10; i++) Tune(new[] { i }, 0, 0.32f, d + i * 0.07f);
            Tune(new[] { 7, 9, 11, 9, 11 }, 0.12f, 0.45f, d + 0.85f);
            for (int i = 0; i < treats.Count; i++) treats[i].Hop = Time + d + i * 0.07f;
            cheerFrom = Time + d; cheerUntil = Time + d + 2.2f;
            SetShown(10, true);
            shownBorn = Time + d * 0.4f;
            for (int i = 0; i < 90; i++)
            {
                double a = -Math.PI / 2 + (fx.NextDouble() - 0.5) * 2.4;
                float sp = H * (0.6f + 0.9f * (float)fx.NextDouble()), x = numX + (float)(fx.NextDouble() - 0.5) * trayW * 0.6f;
                bits.Add(new Bit { Shape = 1, X = x, Y = trayY + trayH * 0.3f, VX = (float)Math.Cos(a) * sp * 0.7f, VY = (float)Math.Sin(a) * sp, Size = H * (0.012f + 0.01f * (float)fx.NextDouble()),
                    Life = 2.6f, Age = -d, Rot = (float)fx.NextDouble() * 360, Spin = (float)(fx.NextDouble() - 0.5) * 900, C = NumColors[fx.Next(10)] });
            }
            clearAt = Time + d + 2.6f;
        }

        // the tray empties at once (a number key): each treat goes poof
        void Poof()
        {
            for (int i = 0; i < treats.Count; i++)
            {
                var c = SlotPos(i);
                flyers.Add(new Flyer { Variant = treats[i].Variant, Mode = 2, X = c.X, Y = c.Y, Born = Time, Dur = 0.25f });
                Puff(c.X, c.Y, cell * 0.4f, 5, Cream);
            }
            if (treats.Count > 0) play(9, 0, 0.25f);
            treats.Clear();
        }

        // something nice for a key while the bear is busy, so no key is ever ignored
        void Twinkle()
        {
            float x = trayX + trayW * (float)fx.NextDouble(), y = trayY + trayH * (float)fx.NextDouble();
            Sparkles(x, y, cell * 0.3f, 6);
            play(5 + fx.Next(7), 0, 0.2f);
        }

        void SetShown(int n, bool big) { shown = n; shownBorn = Time; shownBig = big; }

        void Tune(int[] steps, float spacing, float gain, float delay) { for (int i = 0; i < steps.Length; i++) play(steps[i], delay + i * spacing, gain); }

        // ================================================================== effects
        void Puff(float x, float y, float s, int n, Color c)
        {
            for (int i = 0; i < n; i++)
            {
                double a = fx.NextDouble() * Math.PI * 2;
                float sp = s * (1.2f + 1.5f * (float)fx.NextDouble());
                bits.Add(new Bit { Shape = 0, X = x, Y = y, VX = (float)Math.Cos(a) * sp, VY = (float)Math.Sin(a) * sp - s, Size = s * (0.18f + 0.12f * (float)fx.NextDouble()), Life = 0.6f, C = c });
            }
        }

        void Sparkles(float x, float y, float s, int n)
        {
            for (int i = 0; i < n; i++)
            {
                double a = i * Math.PI * 2 / n + fx.NextDouble() * 0.4;
                bits.Add(new Bit { Shape = 2, X = x, Y = y, VX = (float)Math.Cos(a) * s * 2.4f, VY = (float)Math.Sin(a) * s * 2.4f, Size = s * 0.22f, Life = 0.7f, C = i % 2 == 0 ? C(0xFFD23F) : White });
            }
        }

        void Crumbs(float x, float y, float s, Color c)
        {
            for (int i = 0; i < 8; i++)
            {
                double a = -Math.PI / 2 + (fx.NextDouble() - 0.5) * 2.6;
                float sp = s * (2f + 2.5f * (float)fx.NextDouble());
                bits.Add(new Bit { Shape = 3, X = x, Y = y, VX = (float)Math.Cos(a) * sp, VY = (float)Math.Sin(a) * sp, Size = s * (0.07f + 0.05f * (float)fx.NextDouble()), Life = 0.8f, C = c });
            }
        }

        static Color TreatColor(int kind) { return kind == 0 ? C(0xD9A05B) : kind == 1 ? C(0xFF8FB8) : C(0xC47A3F); }

        // ================================================================== update
        public void Update(float dt)
        {
            Time += dt;
            if (Time - themeSince > ThemeSeconds) SetTheme(theme + 1, true, false);

            if (!locked && treats.Count < target && Time >= nextAdd) { AddTreat(); nextAdd = Time + AddEvery; }

            // counting along: one treat after another
            if (countIdx >= 0 && Time >= nextCount)
            {
                if (countIdx < Math.Min(countN, treats.Count))
                {
                    HopOne(countIdx, true);
                    SetShown(countIdx + 1, false);
                    countIdx++;
                    nextCount = Time + CountEvery;
                }
                else
                {
                    countIdx = -1;
                    SetShown(treats.Count, true);
                    Tune(new[] { Math.Max(0, treats.Count - 1), 7, 9 }, 0.1f, 0.4f, 0);
                    cheerFrom = Time; cheerUntil = Time + 1.1f;
                }
            }

            // after the party: off they go, one by one, counting down
            if (clearAt >= 0 && Time >= clearAt)
            {
                if (treats.Count > 0)
                {
                    int i = treats.Count - 1;
                    var c = SlotPos(i);
                    flyers.Add(new Flyer { Variant = treats[i].Variant, Mode = 1, X = c.X, Y = c.Y, Born = Time, Dur = 0.7f });
                    treats.RemoveAt(i);
                    play(i, 0, 0.4f);
                    SetShown(i, i == 0);
                    clearAt = Time + 0.42f;
                }
                else { clearAt = -1; locked = false; target = 0; nextAdd = Time + 0.6f; }
            }

            for (int i = flyers.Count - 1; i >= 0; i--)
            {
                var f = flyers[i];
                float k = (Time - f.Born) / f.Dur;
                if (k < 1) continue;
                if (f.Mode == 0)
                {
                    chompUntil = Time + 0.75f;
                    Crumbs(f.TX, f.TY, B * 0.12f, TreatColor(Themes[theme].Kind));
                    play(1, 0.05f, 0.3f); play(0, 0.3f, 0.3f);
                }
                else if (f.Mode == 1) { Sparkles(f.X, f.Y - H * 0.5f, cell * 0.35f, 8); }
                flyers.RemoveAt(i);
            }

            for (int i = bits.Count - 1; i >= 0; i--)
            {
                var b = bits[i];
                b.Age += dt;
                if (b.Age >= b.Life) { bits.RemoveAt(i); continue; }
                if (b.Age < 0) continue;
                b.X += b.VX * dt; b.Y += b.VY * dt;
                switch (b.Shape)
                {
                    case 0: b.VX *= 1 - dt * 3; b.VY *= 1 - dt * 3; break;
                    case 1: b.VY = Math.Min(b.VY + H * 1.6f * dt, H * 0.25f); b.VX *= 1 - dt * 1.5f; b.Rot += b.Spin * dt; b.X += (float)Math.Sin(b.Age * 6 + b.Spin) * H * 0.1f * dt; break;
                    case 2: b.VX *= 1 - dt * 2.5f; b.VY *= 1 - dt * 2.5f; break;
                    default: b.VY += H * 2f * dt; break;
                }
            }
            if (bits.Count > 400) bits.RemoveRange(0, bits.Count - 400);
            popups.RemoveAll(p => Time - p.Born > 1.3f);

            // the bear's arms ease toward what he is doing
            float tl = 28, tr = -28;
            if (Time >= cheerFrom && Time < cheerUntil) { float w = (float)Math.Sin(Time * 12) * 12; tl = 150 + w; tr = -150 - w; }
            else if (Time < reachUntil) tr = -95;
            else if (Time - lastInput > 12 && (Time - lastInput) % 9 < 2.2f) tr = -150 + (float)Math.Sin(Time * 9) * 22; // waves hello when nobody plays
            armL += (tl - armL) * Math.Min(1, dt * 12);
            armR += (tr - armR) * Math.Min(1, dt * 12);

            if (oldScenery != null && Time - wipeBorn > WipeTime) { oldScenery.Dispose(); oldScenery = null; }
        }

        // ================================================================== scenes
        void SetTheme(int t, bool announce, bool instant)
        {
            t = ((t % Themes.Length) + Themes.Length) % Themes.Length;
            themeSince = Time;
            if (t == theme) return;
            theme = t;
            if (oldScenery != null) oldScenery.Dispose();
            oldScenery = null;
            if (instant) { scenery.Dispose(); scenery = Build(Themes[t]); return; }
            oldScenery = scenery;
            scenery = Build(Themes[t]);
            wipeBorn = Time;
            if (announce) { caption = Themes[t].Name; captionBorn = Time; Tune(new[] { 4, 2, 0, 2, 4, 7 }, 0.1f, 0.4f, 0); }
        }

        static Bitmap NewLayer(int w, int h, out Graphics g)
        {
            var b = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppPArgb);
            g = Graphics.FromImage(b);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            return b;
        }

        Scenery Build(Theme t)
        {
            var s = new Scenery { T = t };
            var r = new Random(500 + t.Kind);
            Graphics g;
            s.Back = NewLayer(W, H, out g);
            using (g)
            {
                g.FillRectangle(Br(t.Wall), 0, 0, W, H);
                Wallpaper(g, t, r);
                if (t.Kind == 0) { Window(g, t, r); Shelf(g, r); }
                else if (t.Kind == 1) { Bunting(g, -W * 0.02f, W * 0.36f, r, false); Bunting(g, W * 0.72f, W * 1.02f, r, false); Balloons(g, r); }
                else { Window(g, t, r); Bunting(g, -W * 0.02f, W * 0.36f, r, true); Snowflakes(g, r); }
                TableAndTray(g, t, r);
            }
            Fuzz(s.Back, 11 + t.Kind, 0.12f);
            for (int v = 0; v < 3; v++) s.Treats[v] = TreatSprite(t.Kind, v);
            return s;
        }

        // ---------------------------------------------------------- felt helpers
        static readonly float[] noise = MakeNoise();
        const int NT = 256;

        // smooth mottled noise, 256 x 256, tiles seamlessly
        static float[] MakeNoise()
        {
            var r = new Random(77);
            const int G = 32;
            var grid = new float[G * G];
            for (int i = 0; i < grid.Length; i++) grid[i] = (float)r.NextDouble();
            var t = new float[NT * NT];
            for (int y = 0; y < NT; y++)
                for (int x = 0; x < NT; x++)
                {
                    float gx = x * G / (float)NT, gy = y * G / (float)NT;
                    int ix = (int)gx, iy = (int)gy;
                    float u = gx - ix, v = gy - iy;
                    u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v);
                    float a = grid[iy * G + ix], b = grid[iy * G + (ix + 1) % G], c = grid[((iy + 1) % G) * G + ix], d = grid[((iy + 1) % G) * G + (ix + 1) % G];
                    t[y * NT + x] = (a + (b - a) * u) * (1 - v) + (c + (d - c) * u) * v;
                }
            return t;
        }

        static uint Hash(int x, int y)
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }

        // makes everything already drawn on a layer look like felt: a soft mottle plus a fine fuzz
        static void Fuzz(Bitmap b, int seed, float amt)
        {
            var data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            try
            {
                var row = new int[b.Width];
                int ox = (seed * 37) & 255, oy = (seed * 91) & 255;
                for (int y = 0; y < b.Height; y++)
                {
                    var p = new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride);
                    Marshal.Copy(p, row, 0, b.Width);
                    int nrow = ((y + oy) & 255) * NT;
                    for (int x = 0; x < b.Width; x++)
                    {
                        int v = row[x], a = (v >> 24) & 255;
                        if (a == 0) continue;
                        float n = noise[nrow + ((x + ox) & 255)] - 0.5f, m = (Hash(x + seed * 131, y) & 255) / 255f - 0.5f;
                        float k = 1 + amt * (n * 0.9f + m * 0.7f);
                        int rr = Math.Min(a, Math.Max(0, (int)(((v >> 16) & 255) * k)));
                        int gg = Math.Min(a, Math.Max(0, (int)(((v >> 8) & 255) * k)));
                        int bb = Math.Min(a, Math.Max(0, (int)((v & 255) * k)));
                        row[x] = (a << 24) | (rr << 16) | (gg << 8) | bb;
                    }
                    Marshal.Copy(row, 0, p, b.Width);
                }
            }
            finally { b.UnlockBits(data); }
        }

        // a closed, smooth outline through the points (a cardinal spline), as a path
        static GraphicsPath Curve(PointF[] pts, float tension)
        {
            var p = new GraphicsPath();
            int n = pts.Length;
            for (int i = 0; i < n; i++)
            {
                PointF p0 = pts[(i - 1 + n) % n], p1 = pts[i], p2 = pts[(i + 1) % n], p3 = pts[(i + 2) % n];
                p.AddBezier(p1,
                    new PointF(p1.X + (p2.X - p0.X) * tension / 3, p1.Y + (p2.Y - p0.Y) * tension / 3),
                    new PointF(p2.X - (p3.X - p1.X) * tension / 3, p2.Y - (p3.Y - p1.Y) * tension / 3), p2);
            }
            p.CloseFigure();
            return p;
        }

        // the same outline moved inward by d (for the stitching)
        static PointF[] Inset(PointF[] pts, float d)
        {
            int n = pts.Length;
            float area = 0;
            for (int i = 0; i < n; i++) { var a = pts[i]; var b = pts[(i + 1) % n]; area += a.X * b.Y - b.X * a.Y; }
            float s = area > 0 ? 1 : -1;
            var o = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                PointF a = pts[(i - 1 + n) % n], b = pts[(i + 1) % n];
                float tx = b.X - a.X, ty = b.Y - a.Y, l = (float)Math.Sqrt(tx * tx + ty * ty);
                if (l < 1e-6f) { o[i] = pts[i]; continue; }
                o[i] = new PointF(pts[i].X - ty / l * d * s, pts[i].Y + tx / l * d * s);
            }
            return o;
        }

        // a hand-cut ellipse
        static PointF[] Blob(float cx, float cy, float rx, float ry, int n, float jit, Random r)
        {
            var o = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                double a = -Math.PI / 2 + i * Math.PI * 2 / n;
                float k = 1 + (float)(r.NextDouble() - 0.5) * 2 * jit;
                o[i] = new PointF(cx + (float)Math.Cos(a) * rx * k, cy + (float)Math.Sin(a) * ry * k);
            }
            return o;
        }

        // a hand-cut rounded rectangle
        static PointF[] RoundPts(float x, float y, float w, float h, float rad, float jit, Random r)
        {
            rad = Math.Min(rad, Math.Min(w, h) / 2);
            var o = new List<PointF>();
            float[][] cs = { new[] { x + rad, y + rad, 180f }, new[] { x + w - rad, y + rad, 270f }, new[] { x + w - rad, y + h - rad, 0f }, new[] { x + rad, y + h - rad, 90f } };
            for (int c = 0; c < 4; c++)
            {
                for (int k = 0; k <= 2; k++)
                {
                    double a = (cs[c][2] + k * 45) * Math.PI / 180;
                    float j = 1 + (float)(r.NextDouble() - 0.5) * 2 * jit;
                    o.Add(new PointF(cs[c][0] + (float)Math.Cos(a) * rad * j, cs[c][1] + (float)Math.Sin(a) * rad * j));
                }
                var nc = cs[(c + 1) % 4];
                double a2 = (nc[2]) * Math.PI / 180, a1 = (cs[c][2] + 90) * Math.PI / 180;
                PointF e1 = new PointF(cs[c][0] + (float)Math.Cos(a1) * rad, cs[c][1] + (float)Math.Sin(a1) * rad), e2 = new PointF(nc[0] + (float)Math.Cos(a2) * rad, nc[1] + (float)Math.Sin(a2) * rad);
                float jj = (float)(r.NextDouble() - 0.5) * 2 * jit * rad;
                o.Add(new PointF((e1.X + e2.X) / 2 + jj, (e1.Y + e2.Y) / 2 + jj));
            }
            return o.ToArray();
        }

        // a felt piece: soft shadow, the fill, and a dashed stitch just inside the edge
        void Felt(Graphics g, PointF[] pts, float tension, Color fill, Color thread, float inset, float stitchW, float shadow)
        {
            Piece(g, pts, tension, fill, shadow);
            if (thread.A > 0 && inset > 0) Seam(g, pts, tension, thread, inset, stitchW);
        }

        void Piece(Graphics g, PointF[] pts, float tension, Color fill, float shadow)
        {
            using (var p = Curve(pts, tension))
            {
                if (shadow > 0) Shadow(g, p, shadow);
                g.FillPath(Br(fill), p);
            }
        }

        void Seam(Graphics g, PointF[] pts, float tension, Color thread, float inset, float width)
        {
            using (var ip = Curve(Inset(pts, inset), tension))
            {
                stitch.Color = thread; stitch.Width = width;
                g.DrawPath(stitch, ip);
            }
        }

        void Shadow(Graphics g, GraphicsPath p, float d)
        {
            var st = g.Save();
            g.TranslateTransform(d * 0.35f, d * 0.6f);
            g.FillPath(Br(Color.FromArgb(34, 40, 20, 30)), p);
            g.TranslateTransform(d * 0.4f, d * 0.5f);
            g.FillPath(Br(Color.FromArgb(30, 40, 20, 30)), p);
            g.Restore(st);
        }

        void StitchLine(Graphics g, Color thread, float width, float x0, float y0, float x1, float y1)
        {
            stitch.Color = thread; stitch.Width = width;
            g.DrawLine(stitch, x0, y0, x1, y1);
        }

        static PointF[] StarPts(float cx, float cy, float r, float inner, float rotDeg, int points)
        {
            var pts = new PointF[points * 2];
            for (int i = 0; i < pts.Length; i++)
            {
                double a = (rotDeg - 90) * Math.PI / 180 + i * Math.PI / points;
                float rr = i % 2 == 0 ? r : r * inner;
                pts[i] = new PointF(cx + (float)Math.Cos(a) * rr, cy + (float)Math.Sin(a) * rr);
            }
            return pts;
        }

        SolidBrush Br(Color c)
        {
            SolidBrush b;
            if (!brushes.TryGetValue(c.ToArgb(), out b)) { b = new SolidBrush(c); brushes[c.ToArgb()] = b; }
            return b;
        }

        // ---------------------------------------------------------- the room
        void Wallpaper(Graphics g, Theme t, Random r)
        {
            if (t.Kind == 0)
                for (float x = 0; x < W; x += H * 0.1f) g.FillRectangle(Br(t.WallDark), x, 0, H * 0.045f, tableY);
            else if (t.Kind == 1)
            {
                float step = H * 0.09f, rr = H * 0.014f;
                for (int j = 0; j * step < tableY + step; j++)
                    for (float x = (j % 2) * step / 2; x < W + step; x += step) g.FillEllipse(Br(t.WallDark), x - rr, j * step - rr, rr * 2, rr * 2);
            }
            else
                for (int i = 0; i < 90; i++)
                {
                    float x = (float)r.NextDouble() * W, y = (float)r.NextDouble() * tableY, z = H * 0.004f;
                    g.FillEllipse(Br(A(60, White)), x - z, y - z, z * 2, z * 2);
                }
        }

        void Window(Graphics g, Theme t, Random r)
        {
            float h = H * 0.3f, w = Math.Min(W * 0.16f, h * 1.05f), x0 = W * 0.875f - w / 2, y0 = H * 0.07f, fw = h * 0.07f;
            bool night = t.Night;
            Color frame = C(0xF7EEDC), thread = C(0xC9A77A), curtain = night ? C(0x5B67B0) : C(0xE0565B);
            // the curtain rod and curtains go behind and beside the window
            Felt(g, RoundPts(x0 - w * 0.22f, y0 - h * 0.08f, w * 1.44f, h * 0.045f, h * 0.02f, 0, r), 0.5f, C(0x9A6A43), C(0xD8B48A), h * 0.012f, h * 0.007f, h * 0.02f);
            Felt(g, new[] { new PointF(x0 - w * 0.2f, y0 - h * 0.04f), new PointF(x0 + w * 0.05f, y0 - h * 0.04f), new PointF(x0 + w * 0.08f, y0 + h * 0.5f), new PointF(x0 - w * 0.02f, y0 + h * 1.02f), new PointF(x0 - w * 0.22f, y0 + h * 1.02f), new PointF(x0 - w * 0.18f, y0 + h * 0.5f) },
                0.3f, curtain, A(180, White), h * 0.03f, h * 0.008f, h * 0.025f);
            Felt(g, new[] { new PointF(x0 + w * 0.95f, y0 - h * 0.04f), new PointF(x0 + w * 1.2f, y0 - h * 0.04f), new PointF(x0 + w * 1.18f, y0 + h * 0.5f), new PointF(x0 + w * 1.22f, y0 + h * 1.02f), new PointF(x0 + w * 1.02f, y0 + h * 1.02f), new PointF(x0 + w * 0.92f, y0 + h * 0.5f) },
                0.3f, curtain, A(180, White), h * 0.03f, h * 0.008f, h * 0.025f);
            Felt(g, RoundPts(x0, y0, w, h, h * 0.05f, 0.01f, r), 0.5f, frame, thread, h * 0.025f, h * 0.008f, h * 0.025f);
            float gx = x0 + fw, gy = y0 + fw, gw = w - fw * 2, gh = h - fw * 2;
            g.FillRectangle(Br(night ? C(0x1A2250) : C(0x9ED8F5)), gx, gy, gw, gh);
            var st = g.Save();
            g.SetClip(new RectangleF(gx, gy, gw, gh));
            if (night)
            {
                float mr = gh * 0.17f, mx = gx + gw * 0.3f, my = gy + gh * 0.28f;
                Felt(g, Blob(mx, my, mr, mr, 14, 0.02f, r), 0.5f, C(0xFFE58A), C(0xFFF6CF), mr * 0.12f, mr * 0.05f, 0);
                Piece(g, Blob(mx + mr * 0.5f, my - mr * 0.25f, mr * 0.85f, mr * 0.85f, 14, 0.02f, r), 0.5f, C(0x1A2250), 0);
                for (int i = 0; i < 6; i++)
                {
                    float sx = gx + gw * (0.15f + 0.75f * (float)r.NextDouble()), sy = gy + gh * (0.1f + 0.5f * (float)r.NextDouble());
                    if (Math.Abs(sx - mx) < mr * 1.4f && Math.Abs(sy - my) < mr * 1.4f) continue;
                    g.FillPolygon(Br(C(0xFFE58A)), StarPts(sx, sy, gh * 0.04f, 0.45f, (float)r.NextDouble() * 50, 5));
                }
                Piece(g, Blob(gx + gw * 0.5f, gy + gh * 1.02f, gw * 0.7f, gh * 0.2f, 12, 0.05f, r), 0.5f, White, 0); // snow outside
            }
            else
            {
                float sr = gh * 0.15f, sx = gx + gw * 0.3f, sy = gy + gh * 0.3f;
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    g.FillEllipse(Br(C(0xFFC93C)), sx + (float)Math.Cos(a) * sr * 1.5f - sr * 0.22f, sy + (float)Math.Sin(a) * sr * 1.5f - sr * 0.22f, sr * 0.44f, sr * 0.44f);
                }
                Felt(g, Blob(sx, sy, sr, sr, 14, 0.03f, r), 0.5f, C(0xFFD23F), C(0xFFF1B0), sr * 0.14f, sr * 0.06f, 0);
                Piece(g, Blob(gx + gw * 0.72f, gy + gh * 0.62f, gw * 0.26f, gh * 0.09f, 10, 0.12f, r), 0.6f, White, 0);
                Piece(g, Blob(gx + gw * 0.66f, gy + gh * 0.55f, gw * 0.14f, gh * 0.09f, 10, 0.1f, r), 0.6f, White, 0);
                Piece(g, Blob(gx + gw * 0.5f, gy + gh * 1.05f, gw * 0.8f, gh * 0.25f, 12, 0.05f, r), 0.5f, C(0x7BC86C), 0); // a green hill outside
            }
            g.Restore(st);
            g.FillRectangle(Br(frame), gx + gw / 2 - fw * 0.35f, gy, fw * 0.7f, gh);
            g.FillRectangle(Br(frame), gx, gy + gh / 2 - fw * 0.35f, gw, fw * 0.7f);
            Felt(g, RoundPts(x0 - w * 0.06f, y0 + h - h * 0.02f, w * 1.12f, h * 0.07f, h * 0.025f, 0.01f, r), 0.5f, frame, thread, h * 0.018f, h * 0.007f, h * 0.02f);
            if (night) Piece(g, Blob(x0 + w * 0.5f, y0 + h - h * 0.025f, w * 0.5f, h * 0.035f, 10, 0.1f, r), 0.6f, White, 0);
        }

        // a shelf with three cookie jars (the kitchen), up in the corner over the bear
        void Shelf(Graphics g, Random r)
        {
            float jh = H * 0.085f, jw = H * 0.07f, py = H * 0.2f, px = W * 0.02f, pw = Math.Max(W * 0.2f, jw * 4.2f);
            Color[] lids = { C(0xE84A5F), C(0xFFC22E), C(0x22B8A8) };
            for (int i = 0; i < 3; i++)
            {
                float jx = px + pw * (0.2f + 0.3f * i) - jw / 2, jy = py - jh;
                Felt(g, RoundPts(jx, jy, jw, jh, jw * 0.22f, 0.02f, r), 0.5f, C(0xD6EEF5), A(200, White), jw * 0.07f, jw * 0.03f, jh * 0.06f);
                for (int k = 0; k < 3; k++) // cookies inside
                    Felt(g, Blob(jx + jw * (0.28f + 0.22f * k), jy + jh * (0.72f - 0.12f * (k % 2)), jw * 0.15f, jw * 0.15f, 10, 0.05f, r), 0.5f, C(0xD9A05B), C(0xF6E1B5), jw * 0.03f, jw * 0.015f, 0);
                Felt(g, RoundPts(jx - jw * 0.06f, jy - jh * 0.12f, jw * 1.12f, jh * 0.17f, jh * 0.05f, 0.02f, r), 0.5f, lids[i], A(200, White), jh * 0.035f, jw * 0.025f, jh * 0.03f);
            }
            Felt(g, RoundPts(px, py, pw, H * 0.025f, H * 0.008f, 0.01f, r), 0.5f, C(0xB07A4A), C(0xE2BC8C), H * 0.007f, H * 0.003f, H * 0.012f);
        }

        // a garland across the top: felt flags (party) or little lights (night)
        void Bunting(Graphics g, float x0, float x1, Random r, bool lights)
        {
            float y0 = H * 0.04f, sag = H * 0.07f;
            int n = Math.Max(3, (int)((x1 - x0) / (H * 0.075f)));
            pen.Color = lights ? C(0x1C6B3A) : C(0x7A5A4A); pen.Width = Math.Max(2, H * 0.004f);
            var pts = new PointF[24];
            for (int i = 0; i < pts.Length; i++) { float u = i / (float)(pts.Length - 1); pts[i] = new PointF(x0 + (x1 - x0) * u, y0 + 4 * sag * u * (1 - u)); }
            g.DrawCurve(pen, pts);
            for (int i = 0; i < n; i++)
            {
                float u = (i + 0.5f) / n, x = x0 + (x1 - x0) * u, y = y0 + 4 * sag * u * (1 - u);
                var c = NumColors[(i * 3) % NumColors.Length];
                if (lights)
                {
                    float s = H * 0.02f;
                    g.FillEllipse(Br(A(60, c)), x - s * 1.8f, y + s * 0.2f, s * 3.6f, s * 3.8f);
                    g.FillRectangle(Br(C(0x2E3440)), x - s * 0.4f, y - s * 0.1f, s * 0.8f, s * 0.6f);
                    Felt(g, Blob(x, y + s * 1.4f, s * 0.75f, s * 1.0f, 10, 0.03f, r), 0.5f, c, A(180, White), s * 0.18f, s * 0.08f, s * 0.2f);
                }
                else
                {
                    float fw = H * 0.06f, fh = H * 0.075f;
                    Felt(g, new[] { new PointF(x - fw / 2, y), new PointF(x, y - fh * 0.02f), new PointF(x + fw / 2, y), new PointF(x + fw * 0.1f, y + fh * 0.6f), new PointF(x, y + fh), new PointF(x - fw * 0.1f, y + fh * 0.6f) },
                        0.15f, c, A(200, White), fw * 0.1f, fw * 0.04f, fw * 0.1f);
                }
            }
        }

        void Balloons(Graphics g, Random r)
        {
            float[][] spots = { new[] { 0.905f, 0.36f, 0 }, new[] { 0.955f, 0.44f, 1 }, new[] { 0.9f, 0.52f, 2 } };
            Color[] cs = { C(0x3A86FF), C(0xFFC22E), C(0xE84A5F) };
            float br = H * 0.055f;
            foreach (var sp in spots)
            {
                float x = W * sp[0], y = H * sp[1];
                pen.Color = C(0x7A5A4A); pen.Width = Math.Max(1.5f, H * 0.003f);
                g.DrawBezier(pen, x, y + br * 1.2f, x - br * 0.5f, y + br * 2.5f, x + br * 0.6f, y + br * 3.5f, x - br * 0.1f, tableY);
                var c = cs[(int)sp[2]];
                Felt(g, new[] { new PointF(x - br * 0.15f, y + br * 1.32f), new PointF(x, y + br * 1.1f), new PointF(x + br * 0.15f, y + br * 1.32f) }, 0.2f, c, Color.Empty, 0, 0, 0);
                Felt(g, Blob(x, y, br, br * 1.2f, 14, 0.02f, r), 0.5f, c, A(200, White), br * 0.12f, br * 0.05f, br * 0.15f);
                g.FillEllipse(Br(A(110, White)), x - br * 0.55f, y - br * 0.7f, br * 0.3f, br * 0.45f);
            }
        }

        void Snowflakes(Graphics g, Random r)
        {
            int made = 0;
            var numBox = new RectangleF(numX - numH * 0.8f, numY - numH * 0.65f, numH * 1.6f, numH * 1.3f);
            var placed = new List<PointF>();
            for (int tries = 0; tries < 300 && made < 12; tries++)
            {
                float x = W * (float)r.NextDouble(), y = tableY * 0.9f * (float)r.NextDouble() + H * 0.05f, s = H * (0.016f + 0.012f * (float)r.NextDouble());
                bool near = false;
                foreach (var q in placed) if (Math.Abs(q.X - x) + Math.Abs(q.Y - y) < H * 0.16f) near = true;
                if (near) continue;
                if (numBox.Contains(x, y) || (x > trayX - s && x < trayX + trayW + s && y > trayY - s) || x > W * 0.76f && y < H * 0.45f || x < bearX + B * 0.5f && y > bearFeet - B * 1.45f) continue;
                if (y < H * 0.2f && x < W * 0.38f) continue; // the lights
                placed.Add(new PointF(x, y));
                pen.Color = A(220, White); pen.Width = s * 0.15f;
                for (int k = 0; k < 3; k++)
                {
                    double a = k * Math.PI / 3 + 0.3;
                    float dx = (float)Math.Cos(a) * s, dy = (float)Math.Sin(a) * s;
                    g.DrawLine(pen, x - dx, y - dy, x + dx, y + dy);
                }
                g.FillEllipse(Br(White), x - s * 0.18f, y - s * 0.18f, s * 0.36f, s * 0.36f);
                made++;
            }
        }

        void TableAndTray(Graphics g, Theme t, Random r)
        {
            g.FillRectangle(Br(t.Table), 0, tableY, W, H - tableY);
            var st = g.Save();
            g.SetClip(new RectangleF(0, tableY, W, H - tableY));
            if (t.Kind == 0) // gingham
            {
                float step = H * 0.07f, w = step / 2;
                for (float x = 0; x < W; x += step) g.FillRectangle(Br(A(70, Cream)), x, tableY, w, H);
                for (float y = tableY + H * 0.025f; y < H; y += step) g.FillRectangle(Br(A(70, Cream)), 0, y, W, w);
            }
            else if (t.Kind == 1)
                for (float x = 0; x < W; x += H * 0.08f) g.FillRectangle(Br(t.TableDark), x, tableY, H * 0.03f, H);
            else
            {
                pen.Color = t.TableDark; pen.Width = Math.Max(2, H * 0.004f);
                for (float y = tableY + H * 0.06f; y < H; y += H * 0.06f) g.DrawLine(pen, 0, y, W, y);
                for (int i = 0; i < 6; i++)
                {
                    float x = W * (float)r.NextDouble(), y = tableY + (H - tableY) * (0.2f + 0.7f * (float)r.NextDouble());
                    g.DrawEllipse(pen, x - H * 0.015f, y - H * 0.007f, H * 0.03f, H * 0.014f);
                }
            }
            g.Restore(st);
            g.FillRectangle(Br(t.TableDark), 0, tableY, W, H * 0.012f);
            StitchLine(g, A(200, Cream), Math.Max(1.5f, H * 0.003f), 0, tableY + H * 0.025f, W, tableY + H * 0.025f);

            // the tray with its ten spots
            Felt(g, RoundPts(trayX, trayY, trayW, trayH, cell * 0.25f, 0.004f, r), 0.5f, t.Tray, t.TrayThread, cell * 0.07f, Math.Max(1.5f, cell * 0.02f), H * 0.016f);
            for (int i = 0; i < 10; i++)
            {
                var c = SlotPos(i);
                Felt(g, Blob(c.X, c.Y, cell * 0.39f, cell * 0.39f, 14, 0.02f, r), 0.5f, t.Slot, A(150, t.TrayThread), cell * 0.04f, Math.Max(1.2f, cell * 0.014f), 0);
            }
        }

        // ---------------------------------------------------------- treats (unit space: about -0.5 .. 0.5, center at 0)
        Bitmap TreatSprite(int kind, int v)
        {
            float ts = cell * 0.86f;
            int size = (int)Math.Ceiling(ts * 1.25f);
            Graphics g;
            var bmp = NewLayer(size, size, out g);
            using (g)
            {
                g.TranslateTransform(size / 2f, size / 2f);
                g.ScaleTransform(ts, ts);
                var r = new Random(kind * 10 + v);
                if (kind == 0) Cookie(g, v, r);
                else if (kind == 1) Cupcake(g, v, r);
                else Gingerbread(g, v, r);
            }
            Fuzz(bmp, 40 + kind * 3 + v, 0.14f);
            return bmp;
        }

        void Sprinkles(Graphics g, Random r, float cx, float cy, float rx, float ry, int n)
        {
            Color[] cs = { White, C(0xFFD23F), C(0x3A86FF), C(0x5DBB4A), C(0xE84A5F) };
            pen.Width = 0.035f;
            for (int i = 0; i < n; i++)
            {
                double a = r.NextDouble() * Math.PI * 2, d = Math.Sqrt(r.NextDouble()) * 0.85, ang = r.NextDouble() * Math.PI;
                float x = cx + (float)(Math.Cos(a) * d) * rx, y = cy + (float)(Math.Sin(a) * d) * ry, dx = (float)Math.Cos(ang) * 0.035f, dy = (float)Math.Sin(ang) * 0.035f;
                pen.Color = cs[i % cs.Length];
                g.DrawLine(pen, x - dx, y - dy, x + dx, y + dy);
            }
        }

        void Cookie(Graphics g, int v, Random r)
        {
            Color baseC = v == 2 ? C(0x7B4B2E) : C(0xD9A05B), thread = v == 2 ? C(0xC99A78) : C(0xF6E1B5), chip = v == 2 ? C(0xF7E8CF) : C(0x5A3420);
            Felt(g, Blob(0, 0, 0.44f, 0.44f, 16, 0.03f, r), 0.5f, baseC, thread, 0.06f, 0.022f, 0.04f);
            if (v == 1)
            {
                Felt(g, Blob(0, 0, 0.31f, 0.31f, 14, 0.07f, r), 0.5f, C(0xFF9EC4), White, 0.05f, 0.02f, 0.015f);
                Sprinkles(g, r, 0, 0, 0.26f, 0.26f, 9);
                return;
            }
            for (int i = 0; i < 6; i++)
            {
                double a = i * Math.PI * 2 / 6 + r.NextDouble() * 0.6, d = i == 0 ? 0 : 0.17 + r.NextDouble() * 0.1;
                Felt(g, Blob((float)(Math.Cos(a) * d), (float)(Math.Sin(a) * d), 0.055f, 0.05f, 7, 0.2f, r), 0.5f, chip, Color.Empty, 0, 0, 0.012f);
            }
        }

        void Cupcake(Graphics g, int v, Random r)
        {
            Color[] wraps = { C(0x3A86FF), C(0xFFB627), C(0x22B8A8) }, frosts = { C(0xFF9EC4), C(0xA7EBCF), C(0xC9B3F7) };
            Color wrap = wraps[v], frost = frosts[v];
            var wp = new[] { new PointF(-0.32f, 0.02f), new PointF(0, 0.02f), new PointF(0.32f, 0.02f), new PointF(0.28f, 0.24f), new PointF(0.23f, 0.46f), new PointF(0, 0.46f), new PointF(-0.23f, 0.46f), new PointF(-0.28f, 0.24f) };
            Piece(g, wp, 0.15f, wrap, 0.04f);
            var st = g.Save();
            using (var clip = Curve(wp, 0.15f)) g.SetClip(clip, CombineMode.Intersect);
            pen.Color = A(90, Dark); pen.Width = 0.035f;
            for (int i = -3; i <= 3; i++) g.DrawLine(pen, i * 0.09f, 0, i * 0.068f, 0.5f);
            g.Restore(st);
            Seam(g, wp, 0.15f, A(220, White), 0.045f, 0.02f);
            Felt(g, Blob(0, -0.04f, 0.4f, 0.15f, 14, 0.04f, r), 0.5f, frost, White, 0.045f, 0.02f, 0.03f);
            Felt(g, Blob(0, -0.17f, 0.3f, 0.12f, 12, 0.04f, r), 0.5f, frost, White, 0.04f, 0.02f, 0.025f);
            Felt(g, Blob(0, -0.29f, 0.18f, 0.09f, 10, 0.04f, r), 0.5f, frost, White, 0.035f, 0.018f, 0.02f);
            Sprinkles(g, r, 0, -0.12f, 0.3f, 0.12f, 7);
            pen.Color = C(0x3F7A3A); pen.Width = 0.025f;
            g.DrawBezier(pen, 0.02f, -0.44f, 0.03f, -0.5f, 0.07f, -0.55f, 0.11f, -0.57f);
            Felt(g, Blob(0.01f, -0.4f, 0.075f, 0.07f, 10, 0.03f, r), 0.5f, C(0xE8364F), C(0xFFB3C0), 0.02f, 0.012f, 0.015f);
            g.FillEllipse(Br(A(160, White)), -0.03f, -0.44f, 0.03f, 0.025f);
        }

        void Gingerbread(Graphics g, int v, Random r)
        {
            Color[] buttons = { C(0xE84A5F), C(0x5DBB4A), C(0x3A86FF) };
            var body = new[] {
                new PointF(0, -0.47f), new PointF(0.13f, -0.43f), new PointF(0.18f, -0.3f), new PointF(0.11f, -0.16f), new PointF(0.3f, -0.13f), new PointF(0.44f, -0.06f),
                new PointF(0.43f, 0.06f), new PointF(0.19f, 0.03f), new PointF(0.21f, 0.2f), new PointF(0.31f, 0.4f), new PointF(0.19f, 0.47f), new PointF(0.07f, 0.31f),
                new PointF(0, 0.29f), new PointF(-0.07f, 0.31f), new PointF(-0.19f, 0.47f), new PointF(-0.31f, 0.4f), new PointF(-0.21f, 0.2f), new PointF(-0.19f, 0.03f),
                new PointF(-0.43f, 0.06f), new PointF(-0.44f, -0.06f), new PointF(-0.3f, -0.13f), new PointF(-0.11f, -0.16f), new PointF(-0.18f, -0.3f), new PointF(-0.13f, -0.43f) };
            Felt(g, body, 0.5f, C(0xC47A3F), C(0xF8E7CC), 0.045f, 0.02f, 0.04f);
            pen.Color = White; pen.Width = 0.03f;
            foreach (float sx in new[] { -1f, 1f })
            {
                g.DrawBezier(pen, sx * 0.34f, -0.09f, sx * 0.37f, -0.04f, sx * 0.37f, 0.01f, sx * 0.34f, 0.05f);
                g.DrawBezier(pen, sx * 0.16f, 0.34f, sx * 0.2f, 0.38f, sx * 0.24f, 0.37f, sx * 0.28f, 0.33f);
            }
            g.FillEllipse(Br(Dark), -0.085f, -0.36f, 0.05f, 0.055f);
            g.FillEllipse(Br(Dark), 0.035f, -0.36f, 0.05f, 0.055f);
            g.FillEllipse(Br(A(150, Pink)), -0.14f, -0.28f, 0.06f, 0.04f);
            g.FillEllipse(Br(A(150, Pink)), 0.08f, -0.28f, 0.06f, 0.04f);
            pen.Width = 0.028f;
            g.DrawArc(pen, -0.07f, -0.33f, 0.14f, 0.1f, 20, 140);
            for (int i = 0; i < 2; i++)
                Felt(g, Blob(0, -0.03f + i * 0.14f, 0.045f, 0.045f, 8, 0.05f, r), 0.5f, buttons[v], Color.Empty, 0, 0, 0.012f);
        }

        // ---------------------------------------------------------- the bear (unit space: B tall-ish, feet at 0, up is negative)
        void BuildBear()
        {
            var r = new Random(9);
            Graphics g;
            bearOX = B * 0.45f; bearOY = B * 1.42f;
            bearBody = NewLayer((int)(B * 0.9f), (int)(B * 1.5f), out g);
            using (g)
            {
                g.TranslateTransform(bearOX, bearOY);
                g.ScaleTransform(B, B);
                const float sw = 0.008f, sh = 0.025f;
                Color thread = C(0xF6DDB4);
                Felt(g, Blob(-0.11f, -0.075f, 0.095f, 0.075f, 10, 0.03f, r), 0.5f, Fur, thread, 0.02f, sw, sh);
                Felt(g, Blob(0.11f, -0.075f, 0.095f, 0.075f, 10, 0.03f, r), 0.5f, Fur, thread, 0.02f, sw, sh);
                Felt(g, Blob(-0.11f, -0.06f, 0.05f, 0.04f, 8, 0.03f, r), 0.5f, FurLight, Color.Empty, 0, 0, 0);
                Felt(g, Blob(0.11f, -0.06f, 0.05f, 0.04f, 8, 0.03f, r), 0.5f, FurLight, Color.Empty, 0, 0, 0);
                Felt(g, Blob(0, -0.34f, 0.25f, 0.28f, 16, 0.015f, r), 0.5f, Fur, thread, 0.025f, sw, sh);
                // the apron, with a pocket
                Felt(g, RoundPts(-0.17f, -0.5f, 0.34f, 0.37f, 0.08f, 0.01f, r), 0.5f, White, C(0xE84A5F), 0.02f, sw, 0.012f);
                Felt(g, RoundPts(-0.08f, -0.29f, 0.16f, 0.1f, 0.03f, 0.01f, r), 0.5f, C(0xE84A5F), White, 0.014f, sw * 0.8f, 0.008f);
                // ears, head, face
                Felt(g, Blob(-0.2f, -0.98f, 0.085f, 0.085f, 10, 0.03f, r), 0.5f, Fur, thread, 0.018f, sw, sh);
                Felt(g, Blob(0.2f, -0.98f, 0.085f, 0.085f, 10, 0.03f, r), 0.5f, Fur, thread, 0.018f, sw, sh);
                Felt(g, Blob(-0.2f, -0.975f, 0.045f, 0.045f, 8, 0.03f, r), 0.5f, Pink, Color.Empty, 0, 0, 0);
                Felt(g, Blob(0.2f, -0.975f, 0.045f, 0.045f, 8, 0.03f, r), 0.5f, Pink, Color.Empty, 0, 0, 0);
                Felt(g, Blob(0, -0.8f, 0.26f, 0.23f, 16, 0.015f, r), 0.5f, Fur, thread, 0.025f, sw, sh);
                Felt(g, Blob(0, -0.71f, 0.115f, 0.08f, 12, 0.02f, r), 0.5f, FurLight, Color.Empty, 0, 0, 0.008f);
                Felt(g, Blob(0, -0.755f, 0.045f, 0.032f, 8, 0.03f, r), 0.5f, Dark, Color.Empty, 0, 0, 0);
                g.FillEllipse(Br(A(140, Pink)), -0.21f, -0.75f, 0.08f, 0.05f);
                g.FillEllipse(Br(A(140, Pink)), 0.13f, -0.75f, 0.08f, 0.05f);
                // the baker's hat
                Felt(g, Blob(-0.1f, -1.13f, 0.1f, 0.09f, 10, 0.03f, r), 0.5f, White, Color.Empty, 0, 0, sh);
                Felt(g, Blob(0.1f, -1.13f, 0.1f, 0.09f, 10, 0.03f, r), 0.5f, White, Color.Empty, 0, 0, sh);
                Felt(g, Blob(0, -1.2f, 0.12f, 0.1f, 10, 0.03f, r), 0.5f, White, Color.Empty, 0, 0, sh);
                Felt(g, Blob(0, -1.09f, 0.15f, 0.05f, 10, 0.02f, r), 0.5f, White, Color.Empty, 0, 0, 0);
                Felt(g, RoundPts(-0.17f, -1.07f, 0.34f, 0.085f, 0.03f, 0.01f, r), 0.5f, White, C(0xBFC6D8), 0.015f, sw, 0.012f);
            }
            Fuzz(bearBody, 3, 0.13f);

            armOX = B * 0.1f; armOY = B * 0.05f;
            bearArm = NewLayer((int)(B * 0.2f), (int)(B * 0.38f), out g);
            using (g)
            {
                g.TranslateTransform(armOX, armOY);
                g.ScaleTransform(B, B);
                Felt(g, Blob(0, 0.14f, 0.07f, 0.17f, 12, 0.02f, r), 0.5f, Fur, C(0xF6DDB4), 0.018f, 0.008f, 0.015f);
                Felt(g, Blob(0, 0.26f, 0.05f, 0.045f, 8, 0.03f, r), 0.5f, FurLight, Color.Empty, 0, 0, 0);
            }
            Fuzz(bearArm, 5, 0.13f);
        }

        void DrawBear(Graphics g)
        {
            float hop = 0;
            if (Time >= cheerFrom && Time < cheerUntil) hop = -Math.Abs((float)Math.Sin((Time - cheerFrom) * 8)) * 0.05f * B;
            float nk = (Time - nodAt) / 0.3f;
            if (nk >= 0 && nk < 1) hop -= (float)Math.Sin(Math.PI * nk) * 0.02f * B;
            float x = bearX, y = bearFeet + hop;
            g.DrawImageUnscaled(bearBody, (int)(x - bearOX), (int)(y - bearOY));
            Arm(g, x - 0.21f * B, y - 0.53f * B, armL);
            Arm(g, x + 0.21f * B, y - 0.53f * B, armR);

            // the face is drawn live: blinking eyes and a mouth that chomps and cheers
            var st = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(B, B);
            bool cheer = Time >= cheerFrom && Time < cheerUntil;
            pen.Color = Dark; pen.Width = 0.016f;
            if (cheer) { g.DrawArc(pen, -0.12f, -0.86f, 0.07f, 0.06f, 200, 140); g.DrawArc(pen, 0.05f, -0.86f, 0.07f, 0.06f, 200, 140); }
            else if (((Time + 1.3f) % 4.3f) < 0.14f) { g.DrawLine(pen, -0.12f, -0.84f, -0.05f, -0.84f); g.DrawLine(pen, 0.05f, -0.84f, 0.12f, -0.84f); }
            else
            {
                foreach (float ex in new[] { -0.085f, 0.085f })
                {
                    g.FillEllipse(Br(Dark), ex - 0.03f, -0.875f, 0.06f, 0.07f);
                    g.FillEllipse(Br(White), ex - 0.012f, -0.865f, 0.022f, 0.022f);
                }
            }
            float open = 0;
            if (Time < chompUntil) open = Math.Abs((float)Math.Sin((chompUntil - Time) * 13));
            else if (cheer) open = 0.8f;
            else
            {
                foreach (var f in flyers) if (f.Mode == 0 && (Time - f.Born) / f.Dur > 0.4f) open = 1; // opens wide for the treat coming
            }
            if (open > 0.1f)
            {
                float mh = 0.07f * open;
                g.FillEllipse(Br(C(0x8A2B3A)), -0.045f, -0.71f, 0.09f, mh + 0.01f);
                g.FillEllipse(Br(Pink), -0.025f, -0.71f + mh * 0.5f, 0.05f, mh * 0.5f + 0.005f);
            }
            else
            {
                pen.Width = 0.013f;
                g.DrawArc(pen, -0.05f, -0.735f, 0.05f, 0.04f, 0, 150);
                g.DrawArc(pen, 0f, -0.735f, 0.05f, 0.04f, 30, 150);
            }
            g.Restore(st);
        }

        void Arm(Graphics g, float sx, float sy, float angle)
        {
            var st = g.Save();
            g.TranslateTransform(sx, sy);
            g.RotateTransform(angle);
            g.DrawImage(bearArm, -armOX, -armOY, bearArm.Width, bearArm.Height);
            g.Restore(st);
        }

        // ---------------------------------------------------------- the big number (a felt cut-out on a cream backing)
        Bitmap Numeral(int n)
        {
            Bitmap bmp;
            if (numerals.TryGetValue(n, out bmp)) return bmp;
            Color c = n == 0 ? C(0xB4B8CC) : NumColors[(n - 1) % NumColors.Length];
            using (var path = new GraphicsPath())
            {
                path.AddString(n.ToString(), Round, (int)FontStyle.Bold, 100f, new PointF(0, 0), StringFormat.GenericDefault);
                var bb = path.GetBounds();
                float k = numH / Math.Max(bb.Height, 60f), edge = numH * 0.05f, m = edge * 2.5f;
                using (var mx = new Matrix())
                {
                    mx.Translate(m, m);
                    mx.Scale(k, k);
                    mx.Translate(-bb.X, -bb.Y);
                    path.Transform(mx);
                }
                Graphics g;
                bmp = NewLayer((int)(bb.Width * k + m * 2), (int)(bb.Height * k + m * 2), out g);
                using (g)
                using (var back = new Pen(Cream, edge * 2) { LineJoin = LineJoin.Round })
                {
                    var st = g.Save();
                    g.TranslateTransform(edge * 0.6f, edge * 0.9f);
                    back.Color = Color.FromArgb(60, 40, 20, 30);
                    g.DrawPath(back, path); g.FillPath(Br(back.Color), path);
                    g.Restore(st);
                    back.Color = Cream;
                    g.DrawPath(back, path); g.FillPath(Br(Cream), path);
                    g.FillPath(Br(c), path);
                    g.SetClip(path);
                    stitch.Color = A(230, White); stitch.Width = numH * 0.03f;
                    g.DrawPath(stitch, path);
                }
                Fuzz(bmp, 70 + n, 0.15f);
            }
            numerals[n] = bmp;
            return bmp;
        }

        void DrawNumber(Graphics g)
        {
            if (shown < 0) return;
            float t = Time - shownBorn;
            if (t < 0) return;
            if (shown == 0 && t > 2.2f) return;
            var spr = Numeral(shown);
            float s = t < 0.35f ? 0.55f + 0.45f * EaseOutBack(t / 0.35f) : 1;
            if (shownBig && t < 0.9f) s *= 1 + 0.25f * (float)Math.Sin(Math.PI * t / 0.9f);
            if (shown == 0 && t > 1.8f) s *= Math.Max(0, (2.2f - t) / 0.4f);
            if (s <= 0.01f) return;
            if (Math.Abs(s - 1) < 0.001f) g.DrawImageUnscaled(spr, (int)(numX - spr.Width / 2f), (int)(numY - spr.Height / 2f));
            else
            {
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.DrawImage(spr, new RectangleF(numX - spr.Width * s / 2, numY - spr.Height * s / 2, spr.Width * s, spr.Height * s));
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
            }
        }

        // ================================================================== drawing
        static float EaseOutBack(float x)
        {
            x = Math.Max(0, Math.Min(1, x));
            const float c1 = 1.70158f, c3 = c1 + 1;
            return 1 + c3 * (float)Math.Pow(x - 1, 3) + c1 * (float)Math.Pow(x - 1, 2);
        }

        static float EaseOutBounce(float x)
        {
            const float n1 = 7.5625f, d1 = 2.75f;
            if (x < 1 / d1) return n1 * x * x;
            if (x < 2 / d1) { x -= 1.5f / d1; return n1 * x * x + 0.75f; }
            if (x < 2.5f / d1) { x -= 2.25f / d1; return n1 * x * x + 0.9375f; }
            x -= 2.625f / d1; return n1 * x * x + 0.984375f;
        }

        void Sprite(Graphics g, Bitmap spr, float x, float y, float s)
        {
            if (Math.Abs(s - 1) < 0.001f) g.DrawImageUnscaled(spr, (int)(x - spr.Width / 2f), (int)(y - spr.Height / 2f));
            else if (s > 0.01f) g.DrawImage(spr, new RectangleF(x - spr.Width * s / 2, y - spr.Height * s / 2, spr.Width * s, spr.Height * s));
        }

        // everything that belongs to one scenery (so a scene change can wipe from one to the other)
        void World(Graphics g, Scenery s)
        {
            g.CompositingMode = CompositingMode.SourceCopy; // the room is opaque: a plain copy, no blending
            g.DrawImageUnscaled(s.Back, 0, 0);
            g.CompositingMode = CompositingMode.SourceOver;
            for (int i = 0; i < treats.Count; i++)
            {
                var t = treats[i];
                var c = SlotPos(i);
                float age = Time - t.Born, y = c.Y, sc = 1;
                if (age < DropTime) y -= (1 - EaseOutBounce(age / DropTime)) * H * 0.3f;
                float hk = (Time - t.Hop) / 0.42f;
                if (hk >= 0 && hk < 1) { y -= (float)Math.Sin(Math.PI * hk) * cell * 0.35f; sc = 1 + 0.12f * (float)Math.Sin(Math.PI * hk); }
                Sprite(g, s.Treats[t.Variant], c.X, y, sc);
            }
            foreach (var f in flyers)
            {
                float k = Math.Min(1, (Time - f.Born) / f.Dur);
                var spr = s.Treats[f.Variant];
                if (f.Mode == 0) Sprite(g, spr, f.X + (f.TX - f.X) * k, f.Y + (f.TY - f.Y) * k - (float)Math.Sin(Math.PI * k) * H * 0.15f, 1 - 0.7f * k);
                else if (f.Mode == 1) Sprite(g, spr, f.X, f.Y - H * 0.5f * k * k, 1 - k * k);
                else Sprite(g, spr, f.X, f.Y, k < 0.3f ? 1 + k : (1 - k) * 1.3f / 0.7f);
            }
        }

        public void Draw(Graphics g)
        {
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            if (oldScenery != null)
            {
                // the new room comes down from the top like a felt board being hung
                float k = Math.Min(1, (Time - wipeBorn) / WipeTime), e = k * k * (3 - 2 * k), edge = H * e;
                World(g, oldScenery);
                var st = g.Save();
                g.SetClip(new RectangleF(0, 0, W, edge));
                World(g, scenery);
                g.Restore(st);
                g.FillRectangle(Br(C(0x9A6A43)), 0, edge - H * 0.012f, W, H * 0.024f);
                StitchLine(g, Cream, Math.Max(2, H * 0.004f), 0, edge, W, edge);
            }
            else World(g, scenery);
            g.PixelOffsetMode = PixelOffsetMode.Default;

            try { DrawBear(g); } catch { }
            try { DrawNumber(g); } catch { }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            foreach (var b in bits) { try { DrawBit(g, b); } catch { } }
            foreach (var p in popups) { try { DrawPopup(g, p); } catch { } }
            try { DrawCaption(g); } catch { }
            try { DrawStartHint(g); } catch { }
        }

        void DrawBit(Graphics g, Bit b)
        {
            if (b.Age < 0) return;
            float k = b.Age / b.Life;
            int a = Math.Max(0, Math.Min(255, (int)(255 * (1 - k * k))));
            switch (b.Shape)
            {
                case 0:
                {
                    float r = b.Size * (1 + k);
                    g.FillEllipse(Br(A(a * 2 / 3, b.C)), b.X - r, b.Y - r, r * 2, r * 2);
                    break;
                }
                case 1:
                {
                    var st = g.Save();
                    g.TranslateTransform(b.X, b.Y);
                    g.RotateTransform(b.Rot);
                    g.ScaleTransform(1, (float)Math.Abs(Math.Cos(b.Age * 7 + b.Spin)) * 0.8f + 0.2f);
                    g.FillRectangle(Br(A(a, b.C)), -b.Size, -b.Size * 0.6f, b.Size * 2, b.Size * 1.2f);
                    g.Restore(st);
                    break;
                }
                case 2:
                    g.FillPolygon(Br(A(a, b.C)), StarPts(b.X, b.Y, b.Size * (1 - k * 0.5f), 0.4f, b.Age * 200, 4));
                    break;
                default:
                    g.FillEllipse(Br(A(a, b.C)), b.X - b.Size, b.Y - b.Size, b.Size * 2, b.Size * 2);
                    break;
            }
        }

        // a number with a thick cream edge, like a little felt cut-out, centered on (x, y), "size" tall
        void Label(Graphics g, string text, float x, float y, float size, Color fill, int alpha)
        {
            using (var path = new GraphicsPath())
            {
                path.AddString(text, Round, (int)FontStyle.Bold, 100f, new PointF(0, 0), StringFormat.GenericDefault);
                var bb = path.GetBounds();
                if (bb.Height <= 0) return;
                float k = size / Math.Max(bb.Height, 60f);
                using (var m = new Matrix())
                {
                    m.Translate(x, y);
                    m.Scale(k, k);
                    m.Translate(-(bb.X + bb.Width / 2), -(bb.Y + bb.Height / 2));
                    path.Transform(m);
                }
                pen.Color = A(alpha, Cream); pen.Width = size * 0.24f;
                g.DrawPath(pen, path);
                g.FillPath(Br(A(alpha, fill)), path);
            }
        }

        void DrawPopup(Graphics g, Popup p)
        {
            float t = Time - p.Born;
            if (t < 0) return;
            float s = t < 0.3f ? Math.Max(0.05f, EaseOutBack(t / 0.3f)) : 1f;
            int a = (int)(255 * Math.Max(0, Math.Min(1, (1.3f - t) / 0.4f)));
            if (a <= 0) return;
            Label(g, p.Text, p.X, p.Y - t * cell * 0.25f, p.Size * s, p.C, a);
        }

        // the bakery's name on a felt sign, when it changes
        void DrawCaption(Graphics g)
        {
            if (caption == null) return;
            float t = Time - captionBorn;
            const float life = 3.2f;
            if (t < 0 || t > life) return;
            int a = (int)(255 * Math.Min(1f, Math.Min(t * 5f, (life - t) * 2f)));
            using (var f = new Font(Round, H * 0.05f, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                SizeF sz = g.MeasureString(caption, f);
                float w = sz.Width + H * 0.08f, h = sz.Height + H * 0.04f;
                var st = g.Save();
                g.TranslateTransform(W / 2f, H * 0.5f);
                g.RotateTransform(-2f);
                using (var p = new GraphicsPath())
                {
                    float rr = h * 0.3f;
                    p.AddArc(-w / 2, -h / 2, rr * 2, rr * 2, 180, 90); p.AddArc(w / 2 - rr * 2, -h / 2, rr * 2, rr * 2, 270, 90);
                    p.AddArc(w / 2 - rr * 2, h / 2 - rr * 2, rr * 2, rr * 2, 0, 90); p.AddArc(-w / 2, h / 2 - rr * 2, rr * 2, rr * 2, 90, 90);
                    p.CloseFigure();
                    g.FillPath(Br(A(a, C(0xE84A5F))), p);
                    stitch.Color = A(a, White); stitch.Width = Math.Max(2, H * 0.004f);
                    using (var m = new Matrix()) { m.Scale((w - h * 0.22f) / w, (h - h * 0.22f) / h); p.Transform(m); }
                    g.DrawPath(stitch, p);
                }
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(caption, f, Br(A(a, White)), new RectangleF(-w / 2, -h / 2, w, h), sf);
                g.Restore(st);
            }
        }

        void DrawStartHint(Graphics g)
        {
            const float life = 8f;
            if (Time > life || startHint == "") return;
            int a = (int)(255 * Math.Min(1f, (life - Time) * 1.5f));
            SizeF sz = g.MeasureString(startHint, uiFont);
            float h = sz.Height + 14;
            var rect = new RectangleF((W - sz.Width) / 2 - h * 0.6f, H * 0.012f, sz.Width + h * 1.2f, h);
            g.FillRectangle(Br(Color.FromArgb(a * 235 / 255, 255, 250, 240)), rect);
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(startHint, uiFont, Br(Color.FromArgb(a, Dark)), rect, sf);
        }

        // ================================================================== previews
        void DemoScene()
        {
            SetTheme(0, false, true);
            treats.Clear(); flyers.Clear(); bits.Clear(); popups.Clear();
            for (int i = 0; i < 7; i++) treats.Add(new Treat { Variant = i % 3, Born = Time - 5 });
            target = 7;
            SetShown(7, false); shownBorn = Time - 5;
            cheerFrom = Time; cheerUntil = Time + 5;
            lastInput = Time;
            for (int i = 0; i < 20; i++) Update(0.03f);
        }

        static void Save(BakerGame gm, string file)
        {
            using (var bmp = new Bitmap(gm.W, gm.H, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(bmp)) { gm.Draw(g); bmp.Save(file, ImageFormat.Png); }
        }

        static void Run(BakerGame gm, float seconds) { for (float t = 0; t < seconds; t += 0.03f) gm.Update(0.03f); }

        public static void Snapshot(string prefix)
        {
            var log = new System.Text.StringBuilder();
            for (int t = 0; t < Themes.Length; t++)
            {
                var gm = new BakerGame(1920, 1080, t);
                gm.OnKey('6'); Run(gm, 3.5f);
                gm.OnKey(0x20); Run(gm, 1.4f);
                Save(gm, prefix + t + ".png");
                // frame time, drawn the way the game window draws (onto a 32bpp PArgb back buffer)
                using (var bmp = new Bitmap(1920, 1080, PixelFormat.Format32bppPArgb))
                using (var g = Graphics.FromImage(bmp))
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < 60; i++) { gm.Update(0.016f); gm.Draw(g); }
                    log.AppendLine(Themes[t].Name + ": " + (sw.ElapsedMilliseconds / 60.0).ToString("0.0") + " ms a frame");
                }
            }
            var p = new BakerGame(1920, 1080, 1);
            for (int i = 0; i < 10; i++) p.OnKey('A' + i);
            Run(p, 5.0f);
            Save(p, prefix + "party.png");
            var e = new BakerGame(1280, 1024, 2);
            e.OnKey('4'); Run(e, 2.5f); e.OnKey(0x28); Run(e, 0.45f);
            Save(e, prefix + "eat.png");
            var w = new BakerGame(1440, 900, 0);
            w.OnKey('3'); Run(w, 2f); w.ParentNext(); Run(w, 0.6f);
            Save(w, prefix + "wipe.png");
            var d = (BakerGame)Info.Create(1440, 900, 7);
            Info.Demo(d);
            Save(d, prefix + "demo.png");
            System.IO.File.WriteAllText(prefix + "perf.txt", log.ToString());
        }
    }
}
