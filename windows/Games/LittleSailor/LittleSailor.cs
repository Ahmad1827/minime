// Little Sailor: the third ForYusef game. A picture-book harbor where boats bob along on rolling waves,
// and everything the baby does puts something on the sea:
//   Letters A-Z   a sailboat pops up out of the water with that letter on its sail (and the letter, big)
//   Numbers 0-9   that many rubber ducks pop up in a row, numbered 1, 2, 3..., in rising notes
//   Space / Enter / mouse wheel   a big friendly whale comes up and blows a fountain
//   Arrow keys    a fish jumps out of the water (left / right arrow: that way)
//   Other keys    boats, fish, the whale
//   Mouse         a seagull follows it. Click a boat: it toots and hops. Click the water: a new boat pops up
//                 (right click: a fish jumps right there)
// Boats also sail in by themselves now and then, so the sea is never empty.
// Art style: a picture book: thick ink outlines, flat bright colors, halftone dots in the sky.
// Written for C# 5 (the csc.exe bundled with .NET Framework 4.x).

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace ForYusef.LittleSailor
{
    class Palette
    {
        public string Name; public int Land; // 0 lighthouse hill, 1 palm island, 2 lighthouse at night
        public Color Sky0, Sky1, Sky2, Sun, Dots, Cloud, Hill, HillDark, Sand, Foam, Window, Smoke;
        public Color[] Sea; // far to near
        public bool Night { get { return Land == 2; } }
    }

    class Boat
    {
        public const int Sail = 0, Tug = 1, Steamer = 2, Duck = 3;
        public int Id, Kind, Lane, Note; public float X, Born, Hop = -100, Phase, Smoke, Scale = 1; public bool Splashed;
        public Color C, C2; public string Label = "";
        public Bitmap Day, Night; // the boat drawn once (it never changes shape), for each kind of light
        public void Free() { if (Day != null) Day.Dispose(); if (Night != null) Night.Dispose(); Day = Night = null; }
    }

    class Jumper { public const int Fish = 0, Whale = 1; public int Kind, Lane; public float X0, X1, Born, Dur, Size, Drip; public Color C, C2; }
    class Bit { public int Shape; public float X, Y, VX, VY, Age, Life, Size, Grow; public Color C; } // 0 smoke, 1 droplet, 2 sparkle, 3 ripple
    class Popup { public string Text; public float X, Y, Born, Size; public Color C; }
    class CloudSpot { public float X, Y, Speed; public int Kind; }

    class Scenery : IDisposable
    {
        public Palette P; public Bitmap Back, Front; public int FrontY; public List<Rectangle> FrontParts = new List<Rectangle>(); public Bitmap[] Clouds = new Bitmap[3]; public float LampX, LampY;
        public void Dispose()
        {
            if (Back != null) Back.Dispose();
            if (Front != null) Front.Dispose();
            foreach (var b in Clouds) if (b != null) b.Dispose();
        }
    }

    class SailorGame : IGame
    {
        public static readonly GameInfo Info = new GameInfo
        {
            Title = "Little Sailor",
            Tagline = "Boats, fish and a friendly whale",
            Accent = Color.FromArgb(46, 196, 182),
            Create = (w, h, seed) => new SailorGame(w, h, seed),
            Demo = g => ((SailorGame)g).DemoScene(),
            ParentNextHint = "Ctrl + Alt + N changes the sea",
        };

        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
        static Color A(int a, Color c) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c); }

        public static readonly Palette[] Palettes =
        {
            new Palette { Name = "Sunny Bay", Land = 0, Sky0 = C(0x7CC8F2), Sky1 = C(0x98D5F5), Sky2 = C(0xB9E4F8), Sun = C(0xFFD23F), Dots = A(80, Color.White), Cloud = C(0xFFFFFF),
                Hill = C(0x7BC86C), HillDark = C(0x5AAE55), Sand = C(0xF6DFA4), Foam = C(0xDDF4FF), Window = C(0x9AD8F5), Smoke = C(0xF4F4F6),
                Sea = new[] { C(0x86D2EE), C(0x58B8E5), C(0x3D9CD8), C(0x2F80C8) } },
            new Palette { Name = "Palm Island", Land = 1, Sky0 = C(0x55C9DE), Sky1 = C(0x84DBE5), Sky2 = C(0xBDEFE6), Sun = C(0xFFC93C), Dots = A(80, Color.White), Cloud = C(0xFFFFFF),
                Hill = C(0x3FB66B), HillDark = C(0x2C9656), Sand = C(0xFBE3A6), Foam = C(0xE6FFF8), Window = C(0xA6EEF0), Smoke = C(0xF4F4F6),
                Sea = new[] { C(0x7BE3D7), C(0x45D0C7), C(0x25B4B6), C(0x1696A5) } },
            new Palette { Name = "Moonlit Sea", Land = 2, Sky0 = C(0x1A2350), Sky1 = C(0x212C61), Sky2 = C(0x2A3873), Sun = C(0xFFF1B5), Dots = A(26, Color.White), Cloud = C(0x46558F),
                Hill = C(0x2E5064), HillDark = C(0x244256), Sand = C(0x5D6B8A), Foam = C(0x86ACDD), Window = C(0xFFD45E), Smoke = C(0x9AA6C8),
                Sea = new[] { C(0x3A6295), C(0x2F5488), C(0x264778), C(0x1E3A68) } },
        };

        static readonly Color[] Hulls = { C(0xE84A5F), C(0xFFB627), C(0x2EC4B6), C(0x7B6CF6), C(0xFF7F51), C(0x3A86FF) };
        static readonly Color Ink = C(0x1F2038), Cream = C(0xFFF8E7), Wood = C(0x9A6A43), DuckYellow = C(0xFFD23F), DuckDark = C(0xF2B824),
                              Beak = C(0xFF8C42), WhaleBlue = C(0x4F86D8), WhaleLight = C(0xA9D2F5), Pink = C(0xFF8FA3), Tire = C(0x35364A);
        const float WipeTime = 1.5f, ThemeSeconds = 240f, RiseTime = 0.6f, WhaleTime = 3.4f;

        // four bands of sea, far to near: |sin| waves (round tops, pointed dips), like a picture book.
        // Boats sail in three lanes, on bands 1, 2 and 3.
        static readonly float[] BandBase = { 0.5f, 0.6f, 0.73f, 0.875f };
        static readonly float[] BandAmp = { 0.007f, 0.014f, 0.02f, 0.026f };
        static readonly float[] BandLen = { 0.07f, 0.11f, 0.15f, 0.2f };
        static readonly float[] BandSpeed = { 0.02f, -0.035f, 0.05f, -0.07f };
        static readonly float[] LaneScale = { 0.6f, 0.8f, 1.05f };

        int W, H;
        public float Time;
        Action<int, float, float> play = delegate { };
        string startHint = "";
        readonly Random rnd;               // same seed on every screen: things appear in the same places
        readonly Random fx = new Random(); // cosmetic only

        readonly List<Boat> boats = new List<Boat>();
        readonly List<Jumper> jumpers = new List<Jumper>();
        readonly List<Bit> bits = new List<Bit>();
        readonly List<Popup> popups = new List<Popup>();
        readonly List<CloudSpot> clouds = new List<CloudSpot>();
        Scenery scenery, oldScenery;
        int theme, nextId = 1; float themeSince, wipeBorn = -100, idleAt = 5;
        string caption; float captionBorn = -100;

        float gullX, gullY, gullVX, gullVY, gullFace = 1, flap;
        float mouseX = -1, mouseY = -1, mouseUntil = -100;
        Font uiFont;
        readonly Pen ink = new Pen(Ink, 1) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        readonly Pen pen = new Pen(Color.White, 1) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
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

        public SailorGame(int w, int h, int seed)
        {
            rnd = new Random(seed);
            theme = Math.Abs(seed) % Palettes.Length;
            W = Math.Max(1, w); H = Math.Max(1, h);
            for (int i = 0; i < 6; i++)
                clouds.Add(new CloudSpot { X = (float)rnd.NextDouble() * W, Y = 0.04f + 0.24f * (float)rnd.NextDouble(), Speed = H * (0.008f + 0.008f * (i % 3)), Kind = i % 3 });
            uiFont = new Font(Ui, Math.Max(12, H * 0.024f), FontStyle.Bold, GraphicsUnit.Pixel);
            scenery = Build(Palettes[theme]);
            gullX = W * 0.35f; gullY = H * 0.2f;
            // a few boats out already
            AddBoat(Boat.Sail, 1, W * 0.26f, "", 0, 0, 0, true);
            AddBoat(Boat.Tug, 2, W * 0.58f, "", 1, 0, 0, true);
            AddBoat(Boat.Steamer, 0, W * 0.8f, "", 2, 0, 0, true);
        }

        // ================================================================== IGame
        int IGame.W { get { return W; } }
        int IGame.H { get { return H; } }
        public Action<int, float, float> Play { set { play = value ?? delegate { }; } }
        public string StartHint { set { startHint = value ?? ""; } }

        public void Start() { Tune(new[] { 0, 4, 2, 7, 4, 9 }, 0.13f, 0.45f); }

        public void OnKey(int vk)
        {
            if (vk >= 'A' && vk <= 'Z')
            {
                int i = vk - 'A', lane; float x;
                BestSpot(out lane, out x);
                AddBoat(Boat.Sail, lane, x, ((char)vk).ToString(), i % Hulls.Length, i % 12, 0, false);
            }
            else if ((vk >= '0' && vk <= '9') || (vk >= 0x60 && vk <= 0x69)) Count(vk >= 0x60 ? vk - 0x60 : vk - '0');
            else if (vk == 0x20 || vk == 0x0D) { if (!Whale()) Fish(0, -1, -1); }
            else if (vk >= 0x25 && vk <= 0x28) Fish(vk == 0x25 ? -1 : vk == 0x27 ? 1 : 0, -1, -1);
            else
            {
                int r = rnd.Next(10);
                if (r < 4) RandomBoat(-1, -1);
                else if (r < 8) Fish(0, -1, -1);
                else if (!Whale()) Fish(0, -1, -1);
            }
        }

        public void OnMouseMove(int x, int y)
        {
            if (Math.Abs(x - mouseX) + Math.Abs(y - mouseY) > 2) mouseUntil = Time + 2.5f;
            mouseX = x; mouseY = y;
        }

        public void OnWheel(int x, int y) { Whale(); }

        // decided on the screen that was clicked: which boat (by id), if any
        public object ResolveClick(int x, int y, bool right)
        {
            for (int lane = 2; lane >= 0; lane--)
                for (int i = boats.Count - 1; i >= 0; i--)
                {
                    var b = boats[i];
                    if (b.Lane != lane || Time < b.Born) continue;
                    float bx, by, ang, S;
                    BoatPose(b, out bx, out by, out ang, out S);
                    float top = b.Kind == Boat.Duck ? S * 0.75f : b.Kind == Boat.Sail ? S * 1.15f : S * 0.9f;
                    if (Math.Abs(x - bx) < S * 0.6f && y > by - top && y < by + S * 0.2f) return new[] { b.Id, right ? 1 : 0 };
                }
            return new[] { 0, right ? 1 : 0 };
        }

        public void Click(object resolved, int x, int y)
        {
            var r = resolved as int[];
            if (r == null) return;
            if (r[0] > 0)
            {
                foreach (var b in boats) if (b.Id == r[0]) { Toot(b); break; }
                return;
            }
            int lane = LaneAt(y);
            float cx = Math.Max(W * 0.05f, Math.Min(W * 0.95f, x));
            if (r[1] == 1) Fish(0, cx, lane);
            else RandomBoat(lane, cx);
        }

        public void ParentNext() { SetTheme(theme + 1, true, false); }

        // ================================================================== spawning
        float BoatSize(Boat b) { return H * 0.2f * LaneScale[b.Lane] * b.Scale; }
        float LaneSpeed(int lane) { return H * (0.05f + 0.02f * lane); }
        int LaneAt(float y) { return y < H * 0.66f ? 0 : y < H * 0.8f ? 1 : 2; }

        // where a new boat has the most room: a lane and a place on screen, away from the others
        void BestSpot(out int lane, out float x)
        {
            lane = 1; x = W * 0.4f; float best = -1;
            for (int L = 0; L < 3; L++)
                for (int i = 0; i < 7; i++)
                {
                    float cx = W * (0.12f + 0.1f * i), s = H * 0.2f * LaneScale[L], room = 3f;
                    foreach (var b in boats) if (b.Lane == L) room = Math.Min(room, Math.Abs(b.X - cx) / s);
                    if (L == 2) foreach (var j in jumpers) if (j.Kind == Jumper.Whale) room = Math.Min(room, Math.Abs(j.X0 - cx) / s);
                    float score = room + (L == 0 ? 0 : 0.35f) + (6 - i) * 0.06f + (float)rnd.NextDouble() * 0.6f;
                    if (score > best) { best = score; lane = L; x = cx; }
                }
        }

        Boat AddBoat(int kind, int lane, float x, string label, int color, int note, float delay, bool settled)
        {
            if (boats.Count >= 18) { boats[0].Free(); boats.RemoveAt(0); }
            int ci = ((color % Hulls.Length) + Hulls.Length) % Hulls.Length;
            var b = new Boat
            {
                Id = nextId++, Kind = kind, Lane = lane, X = x, Label = label, C = Hulls[ci], C2 = Hulls[(ci + 2) % Hulls.Length],
                Note = Math.Max(0, Math.Min(11, note)), Born = settled ? Time - 5 : Time + Math.Max(0, delay), Splashed = settled,
                Phase = (float)(rnd.NextDouble() * 6.28), Smoke = (float)rnd.NextDouble(),
            };
            if (kind == Boat.Duck) b.Scale = 0.5f;
            boats.Add(b);
            return b;
        }

        void RandomBoat(int lane, float x)
        {
            int kind = rnd.Next(3), color = rnd.Next(Hulls.Length), note = rnd.Next(12), l; float bx;
            BestSpot(out l, out bx);
            if (lane >= 0) { l = lane; bx = x; }
            AddBoat(kind, l, bx, "", color, note, 0, false);
        }

        void Count(int n)
        {
            if (n == 0) n = 10;
            for (int i = boats.Count - 1; i >= 0; i--)
                if (boats[i].Kind == Boat.Duck)
                {
                    float x, y, a, S;
                    BoatPose(boats[i], out x, out y, out a, out S);
                    Splash(x, y, S, 6);
                    boats[i].Free();
                    boats.RemoveAt(i);
                }
            float s = H * 0.2f * LaneScale[2] * 0.5f, sp = Math.Min(s * 1.15f, W * 0.84f / n), x0 = W * 0.5f - sp * (n - 1) / 2;
            for (int i = 0; i < n; i++) AddBoat(Boat.Duck, 2, x0 + i * sp, (i + 1).ToString(), i, i, i * 0.16f, false);
        }

        // false if a whale is already up
        bool Whale()
        {
            foreach (var j in jumpers) if (j.Kind == Jumper.Whale) return false;
            jumpers.Add(new Jumper { Kind = Jumper.Whale, Lane = 2, X0 = W * (0.3f + 0.4f * (float)rnd.NextDouble()), Born = Time, Dur = WhaleTime, Size = H * 0.38f });
            Tune(new[] { 0, 2, 4 }, 0.18f, 0.4f);
            Tune(new[] { 7, 9, 11, 9, 11 }, 0.1f, 0.3f, 0.75f);
            return true;
        }

        void Fish(int dir, float x, int lane)
        {
            if (jumpers.Count >= 10) return;
            if (lane < 0) lane = rnd.Next(3);
            if (dir == 0) dir = rnd.Next(2) == 0 ? -1 : 1;
            float x0 = x >= 0 ? x : W * (0.15f + 0.7f * (float)rnd.NextDouble()), dist = H * (0.25f + 0.1f * (float)rnd.NextDouble()) * LaneScale[lane];
            if (x0 + dir * dist < W * 0.04f || x0 + dir * dist > W * 0.96f) dir = -dir;
            int c = rnd.Next(Hulls.Length);
            jumpers.Add(new Jumper { Kind = Jumper.Fish, Lane = lane, X0 = x0, X1 = x0 + dir * dist, Born = Time, Dur = 1.0f, Size = H * 0.085f * LaneScale[lane], C = Hulls[c], C2 = Hulls[(c + 1) % Hulls.Length] });
            Splash(x0, Crest(lane + 1, x0), H * 0.1f * LaneScale[lane], 6);
            Tune(new[] { 4, 7, 9 }, 0.07f, 0.3f);
        }

        void Toot(Boat b)
        {
            if (Time - b.Hop < 0.4f) return;
            b.Hop = Time;
            float x, y, ang, S;
            BoatPose(b, out x, out y, out ang, out S);
            switch (b.Kind)
            {
                case Boat.Sail:
                    Tune(new[] { b.Note, Math.Min(11, b.Note + 2), Math.Min(11, b.Note + 4) }, 0.08f, 0.4f);
                    Sparkles(x + S * 0.2f, y - S * 0.6f, S, 10);
                    break;
                case Boat.Tug:
                    play(0, 0, 0.5f); play(0, 0.28f, 0.5f);
                    for (int i = 0; i < 3; i++) SmokeFrom(b, 0.07f, -0.86f, 1.4f, i * 0.1f);
                    break;
                case Boat.Steamer:
                    play(2, 0, 0.45f); play(0, 0.05f, 0.45f); play(2, 0.4f, 0.45f); play(0, 0.45f, 0.45f);
                    for (int i = 0; i < 2; i++) { SmokeFrom(b, -0.155f, -0.8f, 1.5f, i * 0.12f); SmokeFrom(b, 0.125f, -0.8f, 1.5f, i * 0.12f); }
                    break;
                default:
                    play(9, 0, 0.4f); play(7, 0.12f, 0.35f);
                    Sparkles(x, y - S * 0.5f, S, 6);
                    break;
            }
        }

        void Tune(int[] steps, float spacing, float gain) { Tune(steps, spacing, gain, 0); }
        void Tune(int[] steps, float spacing, float gain, float delay) { for (int i = 0; i < steps.Length; i++) play(steps[i], delay + i * spacing, gain); }

        // ================================================================== effects
        void Splash(float x, float y, float s, int n)
        {
            var p = Palettes[theme];
            for (int i = 0; i < n; i++)
            {
                double a = -Math.PI / 2 + (fx.NextDouble() - 0.5) * 2.2;
                float sp = s * (2.2f + 2.5f * (float)fx.NextDouble());
                bits.Add(new Bit { Shape = 1, X = x + (float)(fx.NextDouble() - 0.5) * s * 0.6f, Y = y, VX = (float)Math.Cos(a) * sp, VY = (float)Math.Sin(a) * sp, Size = s * (0.05f + 0.04f * (float)fx.NextDouble()), Life = 0.9f, C = i % 3 == 0 ? Color.White : p.Foam });
            }
            bits.Add(new Bit { Shape = 3, X = x, Y = y, Size = s * 0.35f, Life = 0.8f, C = Color.White });
        }

        void Sparkles(float x, float y, float s, int n)
        {
            for (int i = 0; i < n; i++)
            {
                double a = i * Math.PI * 2 / n;
                bits.Add(new Bit { Shape = 2, X = x, Y = y, VX = (float)Math.Cos(a) * s * 2.2f, VY = (float)Math.Sin(a) * s * 2.2f, Size = s * 0.09f, Life = 0.8f, C = i % 2 == 0 ? C(0xFFD23F) : Color.White });
            }
        }

        // a smoke puff from a point on the boat (boat units), "age" lets a few puffs come out one after another
        void SmokeFrom(Boat b, float ux, float uy, float size, float age)
        {
            float x, y, ang, S;
            BoatPose(b, out x, out y, out ang, out S);
            double rad = ang * Math.PI / 180;
            float wx = x + (float)(ux * Math.Cos(rad) - uy * Math.Sin(rad)) * S, wy = y + (float)(ux * Math.Sin(rad) + uy * Math.Cos(rad)) * S;
            bits.Add(new Bit { Shape = 0, X = wx, Y = wy, VX = H * 0.03f, VY = -H * (0.07f + 0.04f * age), Size = S * 0.07f * size, Grow = 1.6f, Life = 1.6f, Age = -age, C = Palettes[theme].Smoke });
        }

        // ================================================================== update
        float Crest(int b, float x)
        {
            float u = (x - Time * BandSpeed[b] * H) / (BandLen[b] * H);
            return H * BandBase[b] - H * BandAmp[b] * (float)Math.Abs(Math.Sin(Math.PI * u));
        }

        void BoatPose(Boat b, out float x, out float y, out float ang, out float S)
        {
            S = BoatSize(b);
            int band = b.Lane + 1;
            float d = S * 0.3f, yl = Crest(band, b.X - d), yr = Crest(band, b.X + d), ym = Crest(band, b.X);
            x = b.X;
            y = (yl + yr + ym * 2) / 4 + S * 0.03f;
            ang = Math.Max(-14f, Math.Min(14f, (float)(Math.Atan2(yr - yl, 2 * d) * 180 / Math.PI)));
            float age = Time - b.Born;
            if (age < RiseTime) y += (1 - EaseOutBack(age / RiseTime)) * S * 0.95f;
            float hk = (Time - b.Hop) / 0.5f;
            if (hk >= 0 && hk < 1) y -= (float)Math.Sin(Math.PI * hk) * S * 0.28f;
        }

        void FishPose(Jumper j, out float x, out float y, out float ang, out float dir)
        {
            float k = Math.Max(0, Math.Min(1, (Time - j.Born) / j.Dur)), height = H * 0.22f * LaneScale[j.Lane];
            x = j.X0 + (j.X1 - j.X0) * k;
            y = Crest(j.Lane + 1, x) + j.Size * 0.35f - (float)Math.Sin(Math.PI * k) * height;
            float vx = Math.Abs(j.X1 - j.X0) / j.Dur, vy = -(float)(Math.PI * Math.Cos(Math.PI * k)) * height / j.Dur;
            ang = (float)(Math.Atan2(vy, vx) * 180 / Math.PI);
            dir = j.X1 >= j.X0 ? 1 : -1;
        }

        void WhalePose(Jumper j, out float x, out float y)
        {
            float a = Time - j.Born, L = j.Size;
            x = j.X0 + a * H * 0.015f;
            y = Crest(3, x) + L * 0.02f;
            if (a < RiseTime) y += (1 - EaseOutBack(a / RiseTime)) * L * 0.55f;
            else if (a > j.Dur - 0.6f) { float k = (a - (j.Dur - 0.6f)) / 0.6f; y += k * k * L * 0.6f; }
        }

        float Spout(Jumper j)
        {
            float a = Time - j.Born;
            if (a < 0.7f || a > j.Dur - 0.8f) return 0;
            float k = Math.Min(1, Math.Min((a - 0.7f) / 0.25f, (j.Dur - 0.8f - a) / 0.3f));
            return k * (0.85f + 0.15f * (float)Math.Sin(a * 18));
        }

        public void Update(float dt)
        {
            Time += dt;
            if (Time - themeSince > ThemeSeconds) SetTheme(theme + 1, true, false);

            // now and then a boat sails in from the left by itself, in the lane with the most room
            if (Time >= idleAt)
            {
                idleAt = Time + 9;
                int kind = rnd.Next(3), color = rnd.Next(Hulls.Length), lane = -1; float most = 0;
                for (int L = 0; L < 3; L++)
                {
                    float s = H * 0.2f * LaneScale[L], first = W * 2;
                    foreach (var b in boats) if (b.Lane == L) first = Math.Min(first, b.X);
                    if (first > s * 1.4f && first > most) { most = first; lane = L; }
                }
                if (lane >= 0) { var nb = AddBoat(kind, lane, 0, "", color, 0, 0, true); nb.X = -BoatSize(nb) * 0.7f; }
            }

            for (int i = boats.Count - 1; i >= 0; i--)
            {
                var b = boats[i];
                if (Time < b.Born) continue;
                b.X += LaneSpeed(b.Lane) * dt;
                float S = BoatSize(b);
                if (b.X > W + S) { b.Free(); boats.RemoveAt(i); continue; }
                if (!b.Splashed)
                {
                    b.Splashed = true;
                    float y = Crest(b.Lane + 1, b.X);
                    Splash(b.X, y, S, 10);
                    play(b.Note, 0, 0.5f);
                    if (b.Kind == Boat.Duck) popups.Add(new Popup { Text = b.Label, X = b.X, Y = y - S * 1.05f, Born = Time, Size = H * 0.07f, C = b.C });
                    else if (b.Label != "") popups.Add(new Popup { Text = b.Label, X = b.X + S * 0.2f, Y = Math.Max(H * 0.16f, y - S * 1.5f), Born = Time, Size = H * 0.2f, C = b.C });
                }
                if (b.Kind == Boat.Tug || b.Kind == Boat.Steamer)
                {
                    b.Smoke -= dt;
                    if (b.Smoke <= 0 && Time - b.Born > RiseTime)
                    {
                        b.Smoke = 1.1f;
                        if (b.Kind == Boat.Tug) SmokeFrom(b, 0.07f, -0.86f, 1f, 0);
                        else SmokeFrom(b, (b.Id % 2 == 0) ? -0.155f : 0.125f, -0.8f, 1f, 0);
                    }
                }
            }

            for (int i = jumpers.Count - 1; i >= 0; i--)
            {
                var j = jumpers[i];
                float a = Time - j.Born;
                if (j.Kind == Jumper.Fish)
                {
                    if (a >= j.Dur)
                    {
                        Splash(j.X1, Crest(j.Lane + 1, j.X1), j.Size * 1.2f, 7);
                        play(2, 0, 0.25f);
                        jumpers.RemoveAt(i);
                    }
                    continue;
                }
                if (a >= j.Dur) { jumpers.RemoveAt(i); continue; }
                float sp = Spout(j);
                if (sp > 0)
                {
                    j.Drip -= dt;
                    while (j.Drip <= 0)
                    {
                        j.Drip += 0.05f;
                        float x, y;
                        WhalePose(j, out x, out y);
                        float L = j.Size;
                        double ang = -Math.PI / 2 + (fx.NextDouble() - 0.5) * 1.3;
                        float v = L * (1.6f + 0.8f * (float)fx.NextDouble());
                        bits.Add(new Bit { Shape = 1, X = x + L * 0.06f, Y = y - L * 0.45f - L * 0.42f * sp, VX = (float)Math.Cos(ang) * v * 0.8f, VY = (float)Math.Sin(ang) * v * 0.6f, Size = L * (0.02f + 0.018f * (float)fx.NextDouble()), Life = 1.0f, C = fx.Next(3) == 0 ? Color.White : Palettes[theme].Foam });
                    }
                }
                if (a >= 0.1f && a - dt < 0.1f) { float x, y; WhalePose(j, out x, out y); Splash(x, Crest(3, x), j.Size * 0.6f, 12); }
            }

            for (int i = bits.Count - 1; i >= 0; i--)
            {
                var b = bits[i];
                b.Age += dt;
                if (b.Age >= b.Life) { bits.RemoveAt(i); continue; }
                if (b.Age < 0) continue;
                b.X += b.VX * dt; b.Y += b.VY * dt;
                if (b.Shape == 1) b.VY += H * 1.8f * dt;
                if (b.Shape == 2) { b.VX *= 1 - dt * 2.5f; b.VY *= 1 - dt * 2.5f; }
            }
            if (bits.Count > 500) bits.RemoveRange(0, bits.Count - 500);
            popups.RemoveAll(p => Time - p.Born > 1.4f);

            // the seagull: follows the mouse while it moves, otherwise glides around the sky
            float tx, ty;
            if (Time < mouseUntil && mouseX >= 0) { tx = mouseX; ty = Math.Min(mouseY, H * 0.9f); }
            else { tx = W * (0.36f + 0.2f * (float)Math.Sin(Time * 0.21)); ty = H * (0.2f + 0.06f * (float)Math.Sin(Time * 0.47)); }
            float dvx = (tx - gullX) * 2.6f, dvy = (ty - gullY) * 2.6f, mag = (float)Math.Sqrt(dvx * dvx + dvy * dvy), max = H * 1.2f;
            if (mag > max) { dvx *= max / mag; dvy *= max / mag; }
            gullVX += (dvx - gullVX) * Math.Min(1, dt * 4); gullVY += (dvy - gullVY) * Math.Min(1, dt * 4);
            gullX += gullVX * dt; gullY += gullVY * dt;
            if (gullVX > H * 0.03f) gullFace = 1; else if (gullVX < -H * 0.03f) gullFace = -1;
            flap += dt * (5f + Math.Min(7f, (float)Math.Sqrt(gullVX * gullVX + gullVY * gullVY) / H * 9f));

            float margin = H * 0.3f;
            foreach (var c in clouds) { c.X += c.Speed * dt; if (c.X > W + margin) c.X = -margin; }
            if (oldScenery != null && Time - wipeBorn > WipeTime) { oldScenery.Dispose(); oldScenery = null; }
        }

        // ================================================================== scenes
        void SetTheme(int t, bool announce, bool instant)
        {
            t = ((t % Palettes.Length) + Palettes.Length) % Palettes.Length;
            themeSince = Time;
            if (t == theme) return;
            theme = t;
            if (oldScenery != null) oldScenery.Dispose();
            oldScenery = null;
            if (instant) { scenery.Dispose(); scenery = Build(Palettes[t]); return; }
            oldScenery = scenery;
            scenery = Build(Palettes[t]);
            wipeBorn = Time;
            if (announce) { caption = Palettes[t].Name; captionBorn = Time; Tune(new[] { 9, 7, 4, 7, 9, 11 }, 0.1f, 0.4f); }
        }

        static Bitmap NewLayer(int w, int h, out Graphics g)
        {
            var b = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppPArgb);
            g = Graphics.FromImage(b);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            return b;
        }

        Scenery Build(Palette p)
        {
            var s = new Scenery { P = p };
            var r = new Random(2000 + Array.IndexOf(Palettes, p));
            float ow = Math.Max(2f, H * 0.0045f);
            Graphics g;
            int backH = (int)(H * BandBase[0]) + 3;
            s.Back = NewLayer(W, backH, out g);
            using (g)
            {
                ink.Width = ow;
                // three flat bands of sky, like a printed picture book
                float b1 = H * 0.2f, b2 = H * 0.36f;
                g.FillRectangle(Br(p.Sky0), 0, 0, W, b1 + 1);
                g.FillRectangle(Br(p.Sky1), 0, b1, W, b2 - b1 + 1);
                g.FillRectangle(Br(p.Sky2), 0, b2, W, backH - b2);
                // halftone dots, bigger near the horizon
                float step = H * 0.024f;
                for (float y = step / 2; y < backH; y += step)
                {
                    float rr = step * (0.1f + 0.2f * y / backH);
                    bool odd = ((int)(y / step)) % 2 == 1;
                    for (float x = odd ? step / 2 : 0; x < W + step; x += step) g.FillEllipse(Br(p.Dots), x - rr, y - rr, rr * 2, rr * 2);
                }
                if (p.Night) // stars live in the sky layer, so the clouds drift in front of them
                    for (int i = 0; i < 18; i++)
                    {
                        float x = (float)r.NextDouble() * W, y = H * (0.03f + 0.36f * (float)r.NextDouble()), z = H * (0.008f + 0.008f * (float)r.NextDouble());
                        if (Math.Abs(x - W * 0.8f) < H * 0.12f && y < H * 0.3f) continue;
                        var pts = StarPts(x, y, z, 0.45f, (float)r.NextDouble() * 40, 5);
                        ink.Width = ow * 0.7f;
                        g.DrawPolygon(ink, pts);
                        g.FillPolygon(Br(C(0xFFE88A)), pts);
                    }
            }

            // ---- sun or moon and the land: a see-through layer drawn over the clouds, so clouds never hide them
            s.FrontY = (int)(H * 0.04f);
            s.Front = NewLayer(W, backH - s.FrontY, out g);
            using (g)
            {
                g.TranslateTransform(0, -s.FrontY);
                if (p.Night)
                {
                    float mx = W * 0.8f, my = H * 0.17f, mr = H * 0.07f;
                    ink.Width = ow;
                    g.FillEllipse(Br(A(40, p.Sun)), mx - mr * 1.6f, my - mr * 1.6f, mr * 3.2f, mr * 3.2f);
                    InkEllipse(g, p.Sun, mx - mr, my - mr, mr * 2, mr * 2);
                    g.FillEllipse(Br(C(0xF1DE97)), mx + mr * 0.25f, my + mr * 0.2f, mr * 0.35f, mr * 0.3f);
                    g.FillEllipse(Br(C(0xF1DE97)), mx - mr * 0.6f, my - mr * 0.65f, mr * 0.28f, mr * 0.24f);
                    Face(g, mx, my, mr, true);
                }
                else
                {
                    float sx = W * 0.82f, sy = H * 0.17f, sr = H * 0.07f;
                    ink.Width = ow;
                    for (int i = 0; i < 10; i++)
                    {
                        double a = i * Math.PI / 5, w = 0.17;
                        var ray = new[] {
                            new PointF(sx + (float)Math.Cos(a - w) * sr * 1.22f, sy + (float)Math.Sin(a - w) * sr * 1.22f),
                            new PointF(sx + (float)Math.Cos(a) * sr * 1.72f, sy + (float)Math.Sin(a) * sr * 1.72f),
                            new PointF(sx + (float)Math.Cos(a + w) * sr * 1.22f, sy + (float)Math.Sin(a + w) * sr * 1.22f) };
                        g.FillPolygon(Br(C(0xFFE07A)), ray); g.DrawPolygon(ink, ray);
                    }
                    InkEllipse(g, p.Sun, sx - sr, sy - sr, sr * 2, sr * 2);
                    Face(g, sx, sy, sr, false);
                }

                // the land on the horizon
                float hy = H * BandBase[0] + 2;
                ink.Width = ow;
                if (p.Land == 1)
                {
                    using (var isl = new GraphicsPath())
                    {
                        isl.AddBezier(W * 0.1f, hy, W * 0.16f, hy - H * 0.05f, W * 0.34f, hy - H * 0.05f, W * 0.4f, hy);
                        isl.CloseFigure();
                        InkPath(g, isl, p.Sand);
                    }
                    Palm(g, W * 0.2f, hy - H * 0.03f, H * 0.17f, -1, p, ow);
                    Palm(g, W * 0.29f, hy - H * 0.035f, H * 0.21f, 1, p, ow);
                    Palm(g, W * 0.35f, hy - H * 0.02f, H * 0.12f, 1, p, ow);
                    using (var rock = new GraphicsPath())
                    {
                        rock.AddBezier(W * 0.62f, hy, W * 0.63f, hy - H * 0.025f, W * 0.68f, hy - H * 0.025f, W * 0.69f, hy);
                        rock.CloseFigure();
                        InkPath(g, rock, p.Sand);
                    }
                    Palm(g, W * 0.655f, hy - H * 0.018f, H * 0.1f, -1, p, ow);
                }
                else
                {
                    using (var hill = new GraphicsPath())
                    {
                        hill.AddBezier(W * 0.04f, hy, W * 0.1f, hy - H * 0.1f, W * 0.34f, hy - H * 0.11f, W * 0.44f, hy);
                        hill.CloseFigure();
                        g.FillPath(Br(p.Hill), hill);
                        var st = g.Save();
                        g.SetClip(hill, CombineMode.Intersect);
                        g.FillRectangle(Br(p.Sand), 0, hy - H * 0.018f, W, H * 0.03f);
                        for (int i = 0; i < 6; i++)
                        {
                            float bx = W * (0.08f + 0.06f * i), by = hy - H * (0.03f + 0.02f * (float)r.NextDouble());
                            g.FillEllipse(Br(p.HillDark), bx, by, H * 0.035f, H * 0.022f);
                        }
                        g.Restore(st);
                        g.DrawPath(ink, hill);
                    }
                    // a little house
                    float hx = W * 0.3f, hb = hy - H * 0.05f, hs = H * 0.04f;
                    InkRect(g, p.Night ? C(0x5B6B94) : Cream, hx - hs / 2, hb - hs * 0.8f, hs, hs * 0.8f);
                    InkPoly(g, p.Night ? C(0x3B3F6E) : C(0xE84A5F), new PointF(hx - hs * 0.65f, hb - hs * 0.75f), new PointF(hx, hb - hs * 1.35f), new PointF(hx + hs * 0.65f, hb - hs * 0.75f));
                    InkRect(g, p.Window, hx - hs * 0.15f, hb - hs * 0.55f, hs * 0.3f, hs * 0.3f);
                    // the lighthouse
                    float lx = W * 0.17f, lb = hy - H * 0.065f, lh = H * 0.13f, wb = H * 0.04f, wt = H * 0.028f;
                    var tower = new[] { new PointF(lx - wb / 2, lb), new PointF(lx - wt / 2, lb - lh), new PointF(lx + wt / 2, lb - lh), new PointF(lx + wb / 2, lb) };
                    g.FillPolygon(Br(p.Night ? C(0xC9CFE6) : Color.White), tower);
                    var st2 = g.Save();
                    using (var tp = new GraphicsPath()) { tp.AddPolygon(tower); g.SetClip(tp, CombineMode.Intersect); }
                    for (int i = 0; i < 3; i++) g.FillRectangle(Br(p.Night ? C(0xA8475A) : C(0xE84A5F)), lx - wb, lb - lh * (0.28f + 0.3f * i), wb * 2, lh * 0.14f);
                    g.Restore(st2);
                    g.DrawPolygon(ink, tower);
                    InkRect(g, p.Night ? C(0xFFE27A) : C(0xFFE9A0), lx - wt * 0.45f, lb - lh - wt * 0.75f, wt * 0.9f, wt * 0.75f);
                    InkRect(g, p.Night ? C(0x3B3F6E) : C(0x3A3B55), lx - wt * 0.65f, lb - lh - wt * 0.08f, wt * 1.3f, wt * 0.16f);
                    using (var dome = new GraphicsPath())
                    {
                        dome.AddPie(lx - wt * 0.6f, lb - lh - wt * 1.3f, wt * 1.2f, wt * 1.1f, 180, 180);
                        InkPath(g, dome, p.Night ? C(0xA8475A) : C(0xE84A5F));
                    }
                    s.LampX = lx; s.LampY = lb - lh - wt * 0.38f;
                }
            }

            s.FrontParts = Opaque(s.Front);

            // ---- clouds: draw every puff's outline twice as thick first, then fill them all: one outline around the whole cloud
            for (int i = 0; i < 3; i++)
            {
                float cw = H * (0.16f + 0.05f * i), ch = cw * 0.45f, pad = ow * 2;
                s.Clouds[i] = NewLayer((int)(cw + pad * 2), (int)(ch + pad * 2), out g);
                using (g)
                {
                    g.TranslateTransform(pad, pad);
                    var puffs = new[] {
                        new RectangleF(0, ch * 0.45f, cw, ch * 0.55f), new RectangleF(cw * 0.1f, ch * 0.2f, cw * 0.4f, ch * 0.7f),
                        new RectangleF(cw * 0.36f, 0, cw * 0.38f, ch * 0.85f), new RectangleF(cw * 0.6f, ch * 0.28f, cw * 0.32f, ch * 0.6f) };
                    ink.Width = ow * 2;
                    foreach (var pr in puffs) g.DrawEllipse(ink, pr);
                    foreach (var pr in puffs) g.FillEllipse(Br(p.Cloud), pr);
                    g.FillEllipse(Br(A(p.Night ? 30 : 255, Color.White)), cw * 0.42f, ch * 0.12f, cw * 0.1f, ch * 0.14f);
                }
            }
            return s;
        }

        // the parts of a mostly see-through layer that have something in them, in 64 pixel wide strips,
        // so drawing it every frame skips the empty sky
        static List<Rectangle> Opaque(Bitmap b)
        {
            var list = new List<Rectangle>();
            var data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                var row = new int[b.Width];
                int[] top = new int[(b.Width + 63) / 64], bottom = new int[top.Length];
                for (int i = 0; i < top.Length; i++) { top[i] = int.MaxValue; bottom[i] = -1; }
                for (int y = 0; y < b.Height; y++)
                {
                    System.Runtime.InteropServices.Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), row, 0, b.Width);
                    for (int x = 0; x < b.Width; x++)
                        if ((row[x] >> 24) != 0) { int k = x / 64; if (y < top[k]) top[k] = y; bottom[k] = y; }
                }
                for (int k = 0; k < top.Length; k++)
                    if (bottom[k] >= 0) list.Add(new Rectangle(k * 64, top[k], Math.Min(64, b.Width - k * 64), bottom[k] - top[k] + 1));
            }
            finally { b.UnlockBits(data); }
            return list;
        }

        // a smiling face for the sun (eyes open, cheeks) or a sleepy one for the moon (eyes closed)
        void Face(Graphics g, float x, float y, float r, bool sleepy)
        {
            float ew = r * 0.24f;
            if (sleepy)
            {
                g.DrawArc(ink, x - r * 0.42f, y - r * 0.25f, ew, ew * 0.7f, 0, 180);
                g.DrawArc(ink, x + r * 0.16f, y - r * 0.25f, ew, ew * 0.7f, 0, 180);
            }
            else
            {
                g.FillEllipse(Br(Ink), x - r * 0.36f, y - r * 0.3f, r * 0.15f, r * 0.2f);
                g.FillEllipse(Br(Ink), x + r * 0.2f, y - r * 0.3f, r * 0.15f, r * 0.2f);
                g.FillEllipse(Br(Color.White), x - r * 0.32f, y - r * 0.28f, r * 0.06f, r * 0.06f);
                g.FillEllipse(Br(Color.White), x + r * 0.24f, y - r * 0.28f, r * 0.06f, r * 0.06f);
            }
            g.FillEllipse(Br(A(110, Pink)), x - r * 0.62f, y + r * 0.02f, r * 0.26f, r * 0.18f);
            g.FillEllipse(Br(A(110, Pink)), x + r * 0.36f, y + r * 0.02f, r * 0.26f, r * 0.18f);
            g.DrawArc(ink, x - r * 0.3f, y - r * 0.1f, r * 0.6f, r * 0.45f, 20, 140);
        }

        void Palm(Graphics g, float x, float y, float h, int lean, Palette p, float ow)
        {
            float tx = x + lean * h * 0.22f, ty = y - h;
            using (var trunk = new GraphicsPath())
            {
                trunk.AddBezier(x, y, x + lean * h * 0.02f, y - h * 0.5f, tx - lean * h * 0.1f, ty + h * 0.15f, tx, ty);
                ink.Width = h * 0.1f + ow * 2;
                g.DrawPath(ink, trunk);
                pen.Color = C(0xB07A4A); pen.Width = h * 0.1f;
                g.DrawPath(pen, trunk);
            }
            ink.Width = ow;
            for (int i = 0; i < 5; i++)
            {
                double a = Math.PI * (1.05 + 0.225 * i);
                float ex = tx + (float)Math.Cos(a) * h * 0.42f, ey = ty + (float)Math.Sin(a) * h * 0.22f + h * 0.14f;
                float mx = tx + (float)Math.Cos(a) * h * 0.22f, my = ty + (float)Math.Sin(a) * h * 0.3f - h * 0.02f;
                using (var leaf = new GraphicsPath())
                {
                    leaf.AddBezier(tx, ty, mx, my - h * 0.07f, ex, ey - h * 0.04f, ex, ey);
                    leaf.AddBezier(ex, ey, mx + h * 0.02f, my + h * 0.04f, tx, ty + h * 0.03f, tx, ty);
                    leaf.CloseFigure();
                    InkPath(g, leaf, i % 2 == 0 ? p.Hill : p.HillDark);
                }
            }
            for (int i = 0; i < 3; i++) InkEllipse(g, C(0x8A5A3A), tx - h * 0.055f + i * h * 0.04f - h * 0.02f, ty + h * 0.0f + (i == 1 ? h * 0.03f : 0), h * 0.05f, h * 0.05f);
        }

        // ================================================================== drawing helpers
        SolidBrush Br(Color c)
        {
            SolidBrush b;
            if (!brushes.TryGetValue(c.ToArgb(), out b)) { b = new SolidBrush(c); brushes[c.ToArgb()] = b; }
            return b;
        }

        void InkPath(Graphics g, GraphicsPath p, Color fill) { g.FillPath(Br(fill), p); g.DrawPath(ink, p); }
        void InkEllipse(Graphics g, Color fill, float x, float y, float w, float h) { g.FillEllipse(Br(fill), x, y, w, h); g.DrawEllipse(ink, x, y, w, h); }
        void InkRect(Graphics g, Color fill, float x, float y, float w, float h) { g.FillRectangle(Br(fill), x, y, w, h); g.DrawRectangle(ink, x, y, w, h); }
        void InkPoly(Graphics g, Color fill, params PointF[] pts) { g.FillPolygon(Br(fill), pts); g.DrawPolygon(ink, pts); }

        static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
        {
            var p = new GraphicsPath();
            r = Math.Min(r, Math.Min(w, h) / 2);
            p.AddArc(x, y, r * 2, r * 2, 180, 90);
            p.AddArc(x + w - r * 2, y, r * 2, r * 2, 270, 90);
            p.AddArc(x + w - r * 2, y + h - r * 2, r * 2, r * 2, 0, 90);
            p.AddArc(x, y + h - r * 2, r * 2, r * 2, 90, 90);
            p.CloseFigure();
            return p;
        }

        void InkRound(Graphics g, Color fill, float x, float y, float w, float h, float r) { using (var p = RoundRect(x, y, w, h, r)) InkPath(g, p, fill); }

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

        static float EaseOutBack(float x)
        {
            x = Math.Max(0, Math.Min(1, x));
            const float c1 = 1.70158f, c3 = c1 + 1;
            return 1 + c3 * (float)Math.Pow(x - 1, 3) + c1 * (float)Math.Pow(x - 1, 2);
        }

        // a letter or number with a thick ink outline, centered on (x, y), "size" tall
        void Label(Graphics g, string text, float x, float y, float size, Color fill, float outline)
        {
            using (var path = new GraphicsPath())
            {
                path.AddString(text, Round, (int)FontStyle.Bold, 100f, new PointF(0, 0), StringFormat.GenericDefault);
                var bb = path.GetBounds();
                if (bb.Height <= 0) return;
                float k = size / Math.Max(bb.Height, 72f);
                using (var m = new Matrix())
                {
                    m.Translate(x, y);
                    m.Scale(k, k);
                    m.Translate(-(bb.X + bb.Width / 2), -(bb.Y + bb.Height / 2));
                    path.Transform(m);
                }
                float old = ink.Width;
                ink.Width = outline;
                g.DrawPath(ink, path);
                g.FillPath(Br(fill), path);
                ink.Width = old;
            }
        }

        // ================================================================== the sea
        PointF[] WaveLine(int b, float x0, float x1)
        {
            float step = Math.Max(3f, Math.Min(BandLen[b] * H / 6, (x1 - x0) / 6));
            int n = (int)Math.Ceiling((x1 - x0) / step) + 1;
            var pts = new PointF[n];
            for (int i = 0; i < n; i++) { float x = Math.Min(x1, x0 + i * step); pts[i] = new PointF(x, Crest(b, x)); }
            return pts;
        }

        float BandBottom(int b) { return b < 3 ? H * BandBase[b + 1] + 2 : H + 2; }

        // a band of sea from x0 to x1: water down to where the next band surely covers it, then foam and ink on top
        void Water(Graphics g, int b, float x0, float x1, Palette p)
        {
            var top = WaveLine(b, x0, x1);
            var poly = new PointF[top.Length + 2];
            Array.Copy(top, poly, top.Length);
            float bottom = BandBottom(b);
            poly[top.Length] = new PointF(x1, bottom); poly[top.Length + 1] = new PointF(x0, bottom);
            var sm = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None; // the ink line covers the edge: no need to smooth a big fill
            g.FillPolygon(Br(p.Sea[b]), poly);
            g.SmoothingMode = sm;
            float ow = H * (0.0028f + 0.0009f * b);
            pen.Color = p.Foam; pen.Width = ow;
            var st = g.Save();
            g.TranslateTransform(0, ow * 1.6f);
            g.DrawLines(pen, top);
            g.Restore(st);
            ink.Width = ow;
            g.DrawLines(ink, top);
        }

        void Beam(Graphics g, Scenery s)
        {
            float c = (float)Math.Cos(Time * 0.9), len = W * 0.55f * c, spread = H * 0.05f;
            if (Math.Abs(len) < H * 0.02f) return;
            var pts = new[] { new PointF(s.LampX, s.LampY), new PointF(s.LampX + len, s.LampY - spread), new PointF(s.LampX + len, s.LampY + spread * 0.8f) };
            using (var b = new LinearGradientBrush(new PointF(s.LampX - 1, 0), new PointF(s.LampX + len, 0), Color.FromArgb(120, 255, 236, 150), Color.FromArgb(0, 255, 236, 150)))
                g.FillPolygon(b, pts);
            g.FillEllipse(Br(Color.FromArgb(90, 255, 236, 150)), s.LampX - H * 0.02f, s.LampY - H * 0.02f, H * 0.04f, H * 0.04f);
        }

        // everything that belongs to one scenery (so a scene change can wipe from one to the other)
        void World(Graphics g, Scenery s)
        {
            var p = s.P;
            g.CompositingMode = CompositingMode.SourceCopy; // the sky is opaque: a plain copy, no blending
            g.DrawImageUnscaled(s.Back, 0, 0);
            g.CompositingMode = CompositingMode.SourceOver;
            foreach (var c in clouds) g.DrawImageUnscaled(s.Clouds[c.Kind], (int)c.X - s.Clouds[c.Kind].Width / 2, (int)(c.Y * H));
            foreach (var r in s.FrontParts) g.DrawImage(s.Front, new Rectangle(r.X, r.Y + s.FrontY, r.Width, r.Height), r, GraphicsUnit.Pixel);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (p.Night) try { Beam(g, s); } catch { }
            Water(g, 0, -4, W + 4, p);
            for (int lane = 0; lane < 3; lane++)
            {
                int band = lane + 1;
                Water(g, band, -4, W + 4, p);
                foreach (var b in boats) if (b.Lane == lane && b.Kind != Boat.Duck) { try { DrawBoat(g, b, p); } catch { } }
                foreach (var b in boats) if (b.Lane == lane && b.Kind == Boat.Duck) { try { DrawBoat(g, b, p); } catch { } }
                foreach (var j in jumpers) if (j.Lane == lane) { try { if (j.Kind == Jumper.Fish) DrawFish(g, j); else DrawWhale(g, j); } catch { } }
                // the sea in front of what's floating in this lane: hulls sit in the water, things rise out of it
                foreach (var b in boats)
                    if (b.Lane == lane && Time >= b.Born)
                    {
                        float S = BoatSize(b);
                        Water(g, band, b.X - S * 0.68f, b.X + S * 0.68f, p);
                    }
                foreach (var j in jumpers)
                    if (j.Lane == lane)
                    {
                        if (j.Kind == Jumper.Whale) { float x, y; WhalePose(j, out x, out y); Water(g, band, x - j.Size * 0.72f, x + j.Size * 0.72f, p); continue; }
                        float k = (Time - j.Born) / j.Dur, r = j.Size * 0.75f;
                        if (k < 0.3f) Water(g, band, j.X0 - r, j.X0 + r, p);
                        if (k > 0.7f) Water(g, band, j.X1 - r, j.X1 + r, p);
                    }
                if (lane == 2) Curls(g, p);
            }
        }

        // little foam curls drifting along in the near water, like waves drawn in a picture book
        void Curls(Graphics g, Palette p)
        {
            float sp = H * 0.32f, w = H * 0.06f;
            pen.Color = A(170, p.Foam); pen.Width = Math.Max(2, H * 0.004f);
            for (int row = 0; row < 2; row++)
            {
                float y = H * (0.925f + 0.045f * row), off = ((Time * BandSpeed[3] * H * (row == 0 ? 0.8f : 1.2f)) % sp + sp) % sp + row * sp * 0.5f;
                for (float x = off - sp; x < W + sp; x += sp)
                {
                    g.DrawArc(pen, x - w / 2, y - w * 0.3f, w, w * 0.6f, 20, 140);
                    g.DrawArc(pen, x + w * 0.35f, y - w * 0.18f, w * 0.5f, w * 0.36f, 30, 120);
                }
            }
        }

        public void Draw(Graphics g)
        {
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.SmoothingMode = SmoothingMode.None;
            if (oldScenery != null)
            {
                float k = Math.Min(1, (Time - wipeBorn) / WipeTime), e = k * k * (3 - 2 * k);
                World(g, oldScenery);
                float edge = W * (1 - e);
                var st = g.Save();
                g.SetClip(new RectangleF(edge, 0, W - edge + 1, H));
                g.SmoothingMode = SmoothingMode.None;
                World(g, scenery);
                g.Restore(st);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                ink.Width = Math.Max(3, H * 0.006f);
                g.DrawLine(ink, edge, 0, edge, H);
            }
            else World(g, scenery);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            foreach (var b in bits) { try { DrawBit(g, b); } catch { } }
            try { DrawGull(g); } catch { }
            foreach (var p in popups) { try { DrawPopup(g, p); } catch { } }
            try { DrawCaption(g); } catch { }
            try { DrawStartHint(g); } catch { }
        }

        // ---------------------------------------------------------- boats (unit space: hull about 1 long, waterline at y = 0, up is negative)
        void DrawBoat(Graphics g, Boat b, Palette p)
        {
            if (Time < b.Born) return;
            float x, y, ang, S;
            BoatPose(b, out x, out y, out ang, out S);
            var spr = p.Night ? b.Night : b.Day;
            if (spr == null)
            {
                spr = BoatSprite(b, p, S);
                if (p.Night) b.Night = spr; else b.Day = spr;
            }
            var st = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(ang);
            g.ScaleTransform(S, S);
            ink.Width = b.Kind == Boat.Duck ? 0.045f : 0.03f;
            if (b.Kind == Boat.Sail) Flag(g, b);  // the moving bits are drawn live, the rest is the picture
            g.ScaleTransform(1 / S, 1 / S);
            var im = g.InterpolationMode; var sm = g.SmoothingMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.SmoothingMode = SmoothingMode.None; // smoothing the picture's edges too would be very slow; the picture is already smooth
            g.DrawImage(spr, new RectangleF(-SpriteLeft * S - SpritePad, -SpriteTop * S - SpritePad, spr.Width, spr.Height));
            g.InterpolationMode = im; g.SmoothingMode = sm;
            g.ScaleTransform(S, S);
            if (b.Kind == Boat.Duck) DuckHead(g, b);
            g.Restore(st);
        }

        const float SpriteLeft = 0.66f, SpriteTop = 1.22f, SpriteRight = 0.68f, SpriteBottom = 0.26f, SpritePad = 3;

        Bitmap BoatSprite(Boat b, Palette p, float S)
        {
            Graphics g;
            var bmp = NewLayer((int)Math.Ceiling((SpriteLeft + SpriteRight) * S + SpritePad * 2), (int)Math.Ceiling((SpriteTop + SpriteBottom) * S + SpritePad * 2), out g);
            using (g)
            {
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.TranslateTransform(SpriteLeft * S + SpritePad, SpriteTop * S + SpritePad);
                g.ScaleTransform(S, S);
                ink.Width = b.Kind == Boat.Duck ? 0.045f : 0.03f;
                switch (b.Kind)
                {
                    case Boat.Sail: DrawSail(g, b); break;
                    case Boat.Tug: DrawTug(g, b, p); break;
                    case Boat.Steamer: DrawSteamer(g, b, p); break;
                    default: DrawDuck(g, b); break;
                }
            }
            return bmp;
        }

        void Hull(Graphics g, Color fill, Color band, float sternX, float sternY, float bowX, float bowY, float keelY, float bandY, float bandH)
        {
            using (var h = new GraphicsPath())
            {
                h.AddLine(sternX, sternY, bowX, bowY);
                h.AddBezier(bowX, bowY, bowX - 0.04f, 0.02f, bowX - 0.14f, keelY, bowX - 0.28f, keelY);
                h.AddLine(bowX - 0.28f, keelY, sternX + 0.14f, keelY);
                h.AddBezier(sternX + 0.14f, keelY, sternX + 0.02f, keelY - 0.02f, sternX, 0.02f, sternX, sternY);
                h.CloseFigure();
                g.FillPath(Br(fill), h);
                var st = g.Save();
                g.SetClip(h, CombineMode.Intersect);
                g.FillRectangle(Br(band), sternX - 0.1f, bandY, bowX - sternX + 0.2f, bandH);
                g.FillRectangle(Br(Color.FromArgb(45, 255, 255, 255)), sternX - 0.1f, Math.Min(sternY, bowY) - 0.05f, bowX - sternX + 0.2f, 0.09f);
                g.Restore(st);
                g.DrawPath(ink, h);
            }
        }

        void Porthole(Graphics g, float x, float y, float r, Palette p)
        {
            if (p.Night) g.FillEllipse(Br(A(70, p.Window)), x - r * 1.9f, y - r * 1.9f, r * 3.8f, r * 3.8f);
            InkEllipse(g, p.Window, x - r, y - r, r * 2, r * 2);
            if (!p.Night) g.FillEllipse(Br(Color.FromArgb(200, 255, 255, 255)), x - r * 0.55f, y - r * 0.55f, r * 0.5f, r * 0.5f);
        }

        void DrawSail(Graphics g, Boat b)
        {
            InkRect(g, Wood, -0.025f, -1.12f, 0.05f, 1.0f);
            using (var jib = new GraphicsPath())
            {
                jib.AddLine(-0.06f, -0.96f, -0.06f, -0.28f);
                jib.AddLine(-0.06f, -0.28f, -0.42f, -0.28f);
                jib.AddBezier(-0.42f, -0.28f, -0.32f, -0.52f, -0.2f, -0.8f, -0.06f, -0.96f);
                jib.CloseFigure();
                InkPath(g, jib, b.C2);
            }
            using (var sail = new GraphicsPath())
            {
                sail.AddLine(0.06f, -1.06f, 0.06f, -0.28f);
                sail.AddLine(0.06f, -0.28f, 0.54f, -0.28f);
                sail.AddBezier(0.54f, -0.28f, 0.5f, -0.6f, 0.32f, -0.92f, 0.06f, -1.06f);
                sail.CloseFigure();
                InkPath(g, sail, Cream);
            }
            if (b.Label != "") Label(g, b.Label, 0.25f, -0.5f, 0.3f, b.C, 0.045f);
            Hull(g, b.C, Cream, -0.5f, -0.16f, 0.58f, -0.2f, 0.19f, -0.11f, 0.055f);
        }

        void Flag(Graphics g, Boat b)
        {
            float f = (float)Math.Sin(Time * 6 + b.Phase) * 0.035f;
            InkPoly(g, b.C2, new PointF(0.02f, -1.13f), new PointF(0.12f, -1.1f - f), new PointF(0.23f, -1.08f + f), new PointF(0.02f, -1.02f));
        }

        void DrawTug(Graphics g, Boat b, Palette p)
        {
            InkRect(g, b.C2, 0.0f, -0.86f, 0.15f, 0.36f);
            InkRect(g, Tire, 0.0f, -0.86f, 0.15f, 0.08f);
            InkRound(g, Cream, -0.32f, -0.54f, 0.5f, 0.42f, 0.06f);
            InkRound(g, b.C2, -0.37f, -0.61f, 0.6f, 0.09f, 0.04f);
            Porthole(g, -0.19f, -0.34f, 0.075f, p);
            Porthole(g, 0.04f, -0.34f, 0.075f, p);
            Hull(g, b.C, Cream, -0.52f, -0.14f, 0.52f, -0.17f, 0.18f, -0.09f, 0.05f);
            InkEllipse(g, Tire, 0.42f, -0.13f, 0.15f, 0.15f);
            g.FillEllipse(Br(C(0x5A5B70)), 0.465f, -0.085f, 0.06f, 0.06f);
        }

        void DrawSteamer(Graphics g, Boat b, Palette p)
        {
            foreach (float fxu in new[] { -0.22f, 0.06f })
            {
                InkRect(g, b.C2, fxu, -0.8f, 0.13f, 0.42f);
                InkRect(g, Tire, fxu, -0.8f, 0.13f, 0.08f);
            }
            InkRound(g, Cream, -0.42f, -0.46f, 0.74f, 0.27f, 0.05f);
            for (int i = 0; i < 4; i++) InkRound(g, p.Window, -0.35f + i * 0.17f, -0.4f, 0.1f, 0.12f, 0.03f);
            Hull(g, Cream, b.C, -0.56f, -0.22f, 0.6f, -0.26f, 0.18f, -0.04f, 0.3f);
            for (int i = 0; i < 4; i++) Porthole(g, -0.34f + i * 0.2f, -0.13f, 0.042f, p);
        }

        void DrawDuck(Graphics g, Boat b)
        {
            var tail = new[] { new PointF(-0.3f, -0.3f), new PointF(-0.54f, -0.46f), new PointF(-0.36f, -0.1f) };
            var body = new RectangleF(-0.44f, -0.38f, 0.86f, 0.5f);
            float w = ink.Width;
            ink.Width = w * 2;
            g.DrawPolygon(ink, tail); g.DrawEllipse(ink, body);
            ink.Width = w;
            g.FillPolygon(Br(DuckYellow), tail); g.FillEllipse(Br(DuckYellow), body);
            if (b.Label != "")
            {
                InkEllipse(g, Color.White, -0.2f, -0.33f, 0.32f, 0.32f);
                Label(g, b.Label, -0.04f, -0.17f, b.Label.Length > 1 ? 0.15f : 0.19f, b.C, 0.05f);
            }
            else InkEllipse(g, DuckDark, -0.24f, -0.3f, 0.36f, 0.2f);
        }

        void DuckHead(Graphics g, Boat b)
        {
            var st = g.Save();
            g.TranslateTransform(0.2f, -0.36f);
            g.RotateTransform((float)Math.Sin(Time * 3 + b.Phase) * 8);
            g.TranslateTransform(-0.2f, 0.36f);
            InkPoly(g, Beak, new PointF(0.38f, -0.55f), new PointF(0.6f, -0.48f), new PointF(0.38f, -0.42f));
            InkEllipse(g, DuckYellow, 0.07f, -0.69f, 0.38f, 0.38f);
            g.FillEllipse(Br(Ink), 0.28f, -0.6f, 0.07f, 0.08f);
            g.FillEllipse(Br(Color.White), 0.295f, -0.59f, 0.025f, 0.025f);
            g.FillEllipse(Br(A(120, Pink)), 0.2f, -0.5f, 0.1f, 0.06f);
            g.Restore(st);
        }

        void DrawFish(Graphics g, Jumper j)
        {
            float x, y, ang, dir;
            FishPose(j, out x, out y, out ang, out dir);
            var st = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(dir * j.Size, j.Size);
            g.RotateTransform(ang);
            ink.Width = 0.05f;
            float wag = (float)Math.Sin(Time * 16) * 0.06f;
            InkPoly(g, j.C2, new PointF(-0.28f, 0), new PointF(-0.58f, -0.24f + wag), new PointF(-0.5f, 0), new PointF(-0.58f, 0.24f + wag));
            InkPoly(g, j.C2, new PointF(-0.12f, -0.16f), new PointF(0.02f, -0.32f), new PointF(0.14f, -0.17f));
            using (var body = new GraphicsPath())
            {
                body.AddEllipse(-0.36f, -0.2f, 0.76f, 0.4f);
                g.FillPath(Br(j.C), body);
                var s2 = g.Save();
                g.SetClip(body, CombineMode.Intersect);
                g.FillRectangle(Br(j.C2), -0.1f, -0.3f, 0.08f, 0.6f);
                g.FillRectangle(Br(Color.FromArgb(60, 255, 255, 255)), -0.4f, -0.22f, 0.8f, 0.1f);
                g.Restore(s2);
                g.DrawPath(ink, body);
            }
            InkEllipse(g, Color.White, 0.14f, -0.12f, 0.13f, 0.13f);
            g.FillEllipse(Br(Ink), 0.19f, -0.09f, 0.06f, 0.07f);
            g.DrawArc(ink, 0.24f, -0.02f, 0.1f, 0.08f, 20, 120);
            g.Restore(st);
        }

        void DrawWhale(Graphics g, Jumper j)
        {
            float x, y;
            WhalePose(j, out x, out y);
            var st = g.Save();
            g.TranslateTransform(x, y);
            g.ScaleTransform(j.Size, j.Size);
            ink.Width = 0.022f;
            float sp = Spout(j);
            if (sp > 0.02f)
            {
                float top = -0.44f - 0.42f * sp, r = 0.085f * sp;
                Color water = C(0xCDEEFF);
                var stem = new RectangleF(0.035f, top + r * 0.5f, 0.055f, -0.44f - (top + r * 0.5f) + 0.02f);
                var puffs = new[] {
                    new RectangleF(-0.11f - r, top + 0.03f - r, r * 2, r * 2), new RectangleF(0.0625f - r * 1.15f, top - 0.05f - r * 1.15f, r * 2.3f, r * 2.3f),
                    new RectangleF(0.235f - r, top + 0.03f - r, r * 2, r * 2), new RectangleF(0.0625f - r * 1.3f, top + 0.02f - r * 0.8f, r * 2.6f, r * 1.6f) };
                ink.Width = 0.044f;
                g.DrawRectangle(ink, stem.X, stem.Y, stem.Width, stem.Height);
                foreach (var pr in puffs) g.DrawEllipse(ink, pr);
                g.FillRectangle(Br(water), stem);
                foreach (var pr in puffs) g.FillEllipse(Br(water), pr);
                ink.Width = 0.022f;
            }
            // tail and body as one cartoon shape: thick outlines first, then the fill
            var parts = new List<GraphicsPath>();
            var tailSt = new Matrix();
            tailSt.RotateAt((float)Math.Sin(Time * 3) * 9, new PointF(-0.32f, -0.08f));
            var stalk = new GraphicsPath();
            stalk.AddBezier(-0.3f, -0.02f, -0.42f, -0.06f, -0.5f, -0.2f, -0.5f, -0.33f);
            stalk.AddLine(-0.5f, -0.33f, -0.43f, -0.33f);
            stalk.AddBezier(-0.43f, -0.33f, -0.43f, -0.22f, -0.36f, -0.14f, -0.26f, -0.12f);
            stalk.CloseFigure();
            stalk.Transform(tailSt);
            parts.Add(stalk);
            foreach (var f in new[] { new { cx = -0.58f, a = -28f }, new { cx = -0.36f, a = 28f } })
            {
                var fl = new GraphicsPath();
                fl.AddEllipse(f.cx - 0.12f, -0.4f - 0.05f, 0.24f, 0.1f);
                using (var m = new Matrix()) { m.RotateAt(f.a, new PointF(f.cx, -0.4f)); fl.Transform(m); }
                fl.Transform(tailSt);
                parts.Add(fl);
            }
            var bodyP = new GraphicsPath();
            bodyP.AddEllipse(-0.44f, -0.46f, 0.94f, 0.66f);
            parts.Add(bodyP);
            ink.Width = 0.044f;
            foreach (var pp in parts) g.DrawPath(ink, pp);
            foreach (var pp in parts) g.FillPath(Br(WhaleBlue), pp);
            ink.Width = 0.022f;
            var s2 = g.Save();
            g.SetClip(bodyP, CombineMode.Intersect);
            g.FillEllipse(Br(WhaleLight), -0.02f, -0.15f, 0.66f, 0.46f);
            g.FillEllipse(Br(Color.FromArgb(60, 255, 255, 255)), -0.25f, -0.43f, 0.4f, 0.12f);
            g.Restore(s2);
            g.DrawArc(ink, -0.02f, -0.15f, 0.66f, 0.46f, 190, 75);
            InkEllipse(g, Color.White, 0.25f, -0.31f, 0.1f, 0.1f);
            g.FillEllipse(Br(Ink), 0.285f, -0.29f, 0.05f, 0.06f);
            g.FillEllipse(Br(A(140, Pink)), 0.3f, -0.18f, 0.09f, 0.05f);
            g.FillEllipse(Br(Ink), 0.035f, -0.46f, 0.05f, 0.025f);
            foreach (var pp in parts) pp.Dispose();
            tailSt.Dispose();
            g.Restore(st);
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
                    float r = b.Size * (1 + b.Grow * k);
                    ink.Width = Math.Max(1.5f, H * 0.003f);
                    ink.Color = A(a * 3 / 4, Ink);
                    g.FillEllipse(Br(A(a, b.C)), b.X - r, b.Y - r, r * 2, r * 2);
                    g.DrawEllipse(ink, b.X - r, b.Y - r, r * 2, r * 2);
                    ink.Color = Ink;
                    break;
                }
                case 1:
                {
                    float r = b.Size;
                    ink.Width = Math.Max(1.2f, r * 0.45f);
                    ink.Color = A(a, Ink);
                    g.DrawEllipse(ink, b.X - r, b.Y - r, r * 2, r * 2);
                    g.FillEllipse(Br(A(a, b.C)), b.X - r, b.Y - r, r * 2, r * 2);
                    ink.Color = Ink;
                    break;
                }
                case 2:
                    g.FillPolygon(Br(A(a, b.C)), StarPts(b.X, b.Y, b.Size * (1 - k * 0.5f), 0.35f, b.Age * 200, 4));
                    break;
                default:
                {
                    float r = b.Size * (1 + k * 2.2f);
                    pen.Color = A(a * 3 / 4, Color.White); pen.Width = Math.Max(1, H * 0.006f * (1 - k));
                    g.DrawEllipse(pen, b.X - r, b.Y - r * 0.3f, r * 2, r * 0.6f);
                    break;
                }
            }
        }

        // ---------------------------------------------------------- the seagull (unit space, facing right)
        void DrawGull(Graphics g)
        {
            float G = H * 0.1f;
            var st = g.Save();
            g.TranslateTransform(gullX, gullY);
            g.ScaleTransform(gullFace * G, G);
            g.RotateTransform(Math.Max(-20, Math.Min(20, gullVY / H * 25f)) * gullFace);
            ink.Width = 0.05f;
            float s = (float)Math.Sin(flap);
            Wing(g, -s * 0.8f, C(0xD9DEE8));
            InkPoly(g, Color.White, new PointF(-0.26f, -0.05f), new PointF(-0.46f, -0.13f), new PointF(-0.44f, 0.04f));
            InkEllipse(g, Color.White, -0.32f, -0.12f, 0.62f, 0.22f);
            InkPoly(g, Beak, new PointF(0.38f, -0.12f), new PointF(0.56f, -0.07f), new PointF(0.38f, -0.03f));
            InkEllipse(g, Color.White, 0.18f, -0.2f, 0.22f, 0.2f);
            g.FillEllipse(Br(Ink), 0.29f, -0.15f, 0.045f, 0.05f);
            Wing(g, s, Color.White);
            g.Restore(st);
        }

        void Wing(Graphics g, float s, Color c)
        {
            float tipY = -0.06f - 0.48f * s;
            using (var w = new GraphicsPath())
            {
                w.AddBezier(0.08f, -0.06f, 0.04f, -0.06f + (tipY + 0.06f) * 0.7f, -0.08f, tipY, -0.3f, tipY - 0.02f);
                w.AddBezier(-0.3f, tipY - 0.02f, -0.16f, tipY * 0.5f + 0.02f, -0.1f, -0.02f, -0.12f, -0.03f);
                w.CloseFigure();
                InkPath(g, w, c);
            }
        }

        void DrawPopup(Graphics g, Popup p)
        {
            float t = Time - p.Born;
            if (t < 0) return;
            float s = t < 0.3f ? Math.Max(0.05f, EaseOutBack(t / 0.3f)) : 1f;
            int a = (int)(255 * Math.Max(0, Math.Min(1, (1.4f - t) / 0.4f)));
            if (a <= 0) return;
            ink.Color = A(a, Ink);
            Label(g, p.Text, p.X, p.Y - t * H * 0.05f, p.Size * s, A(a, p.C), p.Size * s * 0.1f);
            ink.Color = Ink;
        }

        // the scene's name on a sign, when the sea changes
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
                float w = sz.Width + H * 0.08f, h = sz.Height + H * 0.03f;
                var st = g.Save();
                g.TranslateTransform(W / 2f, H * 0.12f);
                g.RotateTransform(-2f);
                ink.Width = Math.Max(3, H * 0.005f);
                ink.Color = A(a, Ink);
                InkRound(g, A(a, Cream), -w / 2, -h / 2, w, h, h * 0.3f);
                ink.Color = Ink;
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(caption, f, Br(A(a, Ink)), new RectangleF(-w / 2, -h / 2, w, h), sf);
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
                g.DrawString(startHint, uiFont, Br(Color.FromArgb(a, Ink)), rect, sf);
        }

        // ================================================================== previews
        void DemoScene()
        {
            SetTheme(0, false, true);
            foreach (var b in boats) b.Free();
            boats.Clear(); jumpers.Clear();
            AddBoat(Boat.Sail, 1, W * 0.17f, "Y", 0, 0, 0, true);
            AddBoat(Boat.Steamer, 0, W * 0.4f, "", 2, 0, 0, true);
            AddBoat(Boat.Tug, 1, W * 0.84f, "", 1, 0, 0, true);
            for (int i = 0; i < 3; i++) AddBoat(Boat.Duck, 2, W * (0.12f + 0.075f * i), "", 0, 0, 0, true);
            jumpers.Add(new Jumper { Kind = Jumper.Whale, Lane = 2, X0 = W * 0.58f, Born = Time - 1.3f, Dur = WhaleTime, Size = H * 0.38f });
            idleAt = 1000;
            gullX = W * 0.4f; gullY = H * 0.2f;
            for (int i = 0; i < 20; i++) Update(0.03f);
        }

        public static void Snapshot(string prefix)
        {
            for (int t = 0; t < Palettes.Length; t++)
            {
                var gm = new SailorGame(1920, 1080, t);
                gm.OnKey('Y'); gm.OnKey('3'); gm.Update(0.5f);
                for (int i = 0; i < 20; i++) gm.Update(0.03f);
                gm.OnKey(0x20); gm.OnKey(0x27);
                for (int i = 0; i < 35; i++) gm.Update(0.03f);
                gm.OnKey('S');
                for (int i = 0; i < 8; i++) gm.Update(0.03f);
                using (var bmp = new Bitmap(1920, 1080))
                using (var g = Graphics.FromImage(bmp)) { gm.Draw(g); bmp.Save(prefix + t + ".png", ImageFormat.Png); }
            }
            var w = new SailorGame(1280, 1024, 0);
            w.Update(0.5f); w.ParentNext(); w.Update(0.7f);
            using (var bmp = new Bitmap(1280, 1024))
            using (var g = Graphics.FromImage(bmp)) { w.Draw(g); bmp.Save(prefix + "wipe.png", ImageFormat.Png); }
        }
    }
}
