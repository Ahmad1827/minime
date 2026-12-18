package com.foryusef.littlesailor;

import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.LinearGradient;
import android.graphics.Matrix;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.PointF;
import android.graphics.Rect;
import android.graphics.RectF;
import android.graphics.Shader;
import android.graphics.Typeface;
import android.view.KeyEvent;

import com.foryusef.Game;
import com.foryusef.GameInfo;
import com.foryusef.Sound;

import java.util.ArrayList;
import java.util.List;
import java.util.Random;

/**
 * Little Sailor: a picture-book harbor where boats bob along on rolling waves, and every touch or key
 * puts something on the sea. Touch a boat: it toots and hops. Touch the water: a new boat pops up.
 * Touch the sky: a big friendly whale comes up and blows a fountain. A seagull follows your finger.
 * Keyboard: letters make sailboats with that letter, numbers make that many counting rubber ducks,
 * space makes the whale, arrows make fish jump.
 * Same game and art as windows/Games/LittleSailor/LittleSailor.cs.
 */
public final class SailorGame implements Game {
    public static final GameInfo INFO = new GameInfo(
        "Little Sailor", "Boats, fish and a friendly whale", Color.rgb(46, 196, 182),
        "both bottom corners to change the sea",
        SailorGame::new,
        g -> ((SailorGame) g).demo());

    // ================================================================== art data
    static final class Palette {
        final String name; final int land; // 0 lighthouse hill, 1 palm island, 2 lighthouse at night
        final int sky0, sky1, sky2, sun, dots, cloud, hill, hillDark, sand, foam, window, smoke;
        final int[] sea; // far to near
        Palette(String name, int land, int[] sea, int... c) {
            this.name = name; this.land = land; this.sea = sea;
            sky0 = c[0]; sky1 = c[1]; sky2 = c[2]; sun = c[3]; dots = c[4]; cloud = c[5]; hill = c[6]; hillDark = c[7];
            sand = c[8]; foam = c[9]; window = c[10]; smoke = c[11];
        }
        boolean night() { return land == 2; }
    }

    private static int C(int rgb) { return 0xFF000000 | rgb; }
    private static int A(int a, int c) { return (Math.max(0, Math.min(255, a)) << 24) | (c & 0xFFFFFF); }

    static final Palette[] PALETTES = {
        new Palette("Sunny Bay", 0, new int[] { C(0x86D2EE), C(0x58B8E5), C(0x3D9CD8), C(0x2F80C8) },
            C(0x7CC8F2), C(0x98D5F5), C(0xB9E4F8), C(0xFFD23F), A(80, Color.WHITE), C(0xFFFFFF),
            C(0x7BC86C), C(0x5AAE55), C(0xF6DFA4), C(0xDDF4FF), C(0x9AD8F5), C(0xF4F4F6)),
        new Palette("Palm Island", 1, new int[] { C(0x7BE3D7), C(0x45D0C7), C(0x25B4B6), C(0x1696A5) },
            C(0x55C9DE), C(0x84DBE5), C(0xBDEFE6), C(0xFFC93C), A(80, Color.WHITE), C(0xFFFFFF),
            C(0x3FB66B), C(0x2C9656), C(0xFBE3A6), C(0xE6FFF8), C(0xA6EEF0), C(0xF4F4F6)),
        new Palette("Moonlit Sea", 2, new int[] { C(0x3A6295), C(0x2F5488), C(0x264778), C(0x1E3A68) },
            C(0x1A2350), C(0x212C61), C(0x2A3873), C(0xFFF1B5), A(26, Color.WHITE), C(0x46558F),
            C(0x2E5064), C(0x244256), C(0x5D6B8A), C(0x86ACDD), C(0xFFD45E), C(0x9AA6C8)),
    };

    private static final int[] HULLS = { C(0xE84A5F), C(0xFFB627), C(0x2EC4B6), C(0x7B6CF6), C(0xFF7F51), C(0x3A86FF) };
    private static final int INK = C(0x1F2038), CREAM = C(0xFFF8E7), WOOD = C(0x9A6A43), DUCK = C(0xFFD23F), DUCK_DARK = C(0xF2B824),
        BEAK = C(0xFF8C42), WHALE = C(0x4F86D8), WHALE_LIGHT = C(0xA9D2F5), PINK = C(0xFF8FA3), TIRE = C(0x35364A);
    private static final float WIPE_TIME = 1.5f, THEME_SECONDS = 240f, RISE_TIME = 0.6f, WHALE_TIME = 3.4f;
    private static final Typeface ROUND = Typeface.create("sans-serif-black", Typeface.NORMAL);
    private static final Typeface UI = Typeface.create("sans-serif", Typeface.BOLD);

    // four bands of sea, far to near: |sin| waves (round tops, pointed dips). Boats sail in three lanes, on bands 1, 2 and 3.
    private static final float[] BAND_BASE = { 0.5f, 0.6f, 0.73f, 0.875f };
    private static final float[] BAND_AMP = { 0.007f, 0.014f, 0.02f, 0.026f };
    private static final float[] BAND_LEN = { 0.07f, 0.11f, 0.15f, 0.2f };
    private static final float[] BAND_SPEED = { 0.02f, -0.035f, 0.05f, -0.07f };
    private static final float[] LANE_SCALE = { 0.6f, 0.8f, 1.05f };

    static final class Boat {
        static final int SAIL = 0, TUG = 1, STEAMER = 2, DUCK = 3;
        int id, kind, lane, note, c, c2; float x, born, hop = -100, phase, smoke, scale = 1; boolean splashed; String label = "";
    }
    static final class Jumper { static final int FISH = 0, WHALE = 1; int kind, lane, c, c2; float x0, x1, born, dur, size, drip; }
    static final class Bit { int shape; float x, y, vx, vy, age, life, size, grow; int c; } // 0 smoke, 1 droplet, 2 sparkle, 3 ripple
    static final class Popup { String text; float x, y, born, size; int c; }
    static final class CloudSpot { float x, y, speed; int kind; }

    static final class Scenery {
        Palette p; Bitmap back, front; int frontY; final Bitmap[] clouds = new Bitmap[3]; float lampX, lampY;
        void recycle() {
            if (back != null) back.recycle();
            if (front != null) front.recycle();
            for (Bitmap b : clouds) if (b != null) b.recycle();
        }
    }

    // ================================================================== state
    private int W, H;
    private float time;
    private final Sound sound;
    private String startHint = "";
    private final Random rnd = new Random();
    private final Random fx = new Random();

    private final ArrayList<Boat> boats = new ArrayList<>();
    private final ArrayList<Jumper> jumpers = new ArrayList<>();
    private final ArrayList<Bit> bits = new ArrayList<>();
    private final ArrayList<Popup> popups = new ArrayList<>();
    private final ArrayList<CloudSpot> clouds = new ArrayList<>();
    private Scenery scenery, oldScenery;
    private int theme, nextId = 1; private float themeSince, wipeBorn = -100, idleAt = 5;
    private String caption; private float captionBorn = -100;

    private float gullX, gullY, gullVX, gullVY, gullFace = 1, flap;
    private float followX = -1, followY = -1, followUntil = -100;

    private final Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint ink = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint line = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint text = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final RectF rect = new RectF();
    private final Rect bounds = new Rect();
    private final Path path = new Path(), path2 = new Path();
    private float curS = 1; // the size of the boat being drawn: labels go back to pixel units with it

    private SailorGame(int w, int h, Sound sound) {
        this.sound = sound;
        theme = rnd.nextInt(PALETTES.length);
        ink.setStyle(Paint.Style.STROKE); ink.setColor(INK);
        ink.setStrokeJoin(Paint.Join.ROUND); ink.setStrokeCap(Paint.Cap.ROUND);
        line.setStyle(Paint.Style.STROKE); line.setStrokeJoin(Paint.Join.ROUND); line.setStrokeCap(Paint.Cap.ROUND);
        text.setTypeface(ROUND);
        for (int i = 0; i < 6; i++) {
            CloudSpot c = new CloudSpot();
            c.x = rnd.nextFloat(); c.y = 0.04f + 0.24f * rnd.nextFloat(); c.speed = 0.008f + 0.008f * (i % 3); c.kind = i % 3;
            clouds.add(c);
        }
        resize(w, h);
    }

    // ================================================================== Game
    @Override public void resize(int w, int h) {
        W = Math.max(1, w); H = Math.max(1, h);
        boats.clear(); jumpers.clear(); bits.clear(); popups.clear();
        if (scenery != null) scenery.recycle();
        if (oldScenery != null) { oldScenery.recycle(); oldScenery = null; }
        scenery = build(PALETTES[theme]);
        for (CloudSpot c : clouds) c.x = rnd.nextFloat() * W;
        gullX = W * 0.35f; gullY = H * 0.2f;
        addBoat(Boat.SAIL, 1, W * 0.26f, "", 0, 0, 0, true);
        addBoat(Boat.TUG, 2, W * 0.58f, "", 1, 0, 0, true);
        addBoat(Boat.STEAMER, 0, W * 0.8f, "", 2, 0, 0, true);
    }

    @Override public void setStartHint(String hint) { startHint = hint == null ? "" : hint; }
    @Override public void start() { tune(new int[] { 0, 4, 2, 7, 4, 9 }, 0.13f, 0.45f, 0); }
    @Override public void parentNext() { setTheme(theme + 1, true, false); }

    @Override public void touchDown(float x, float y) {
        follow(x, y);
        Boat b = boatAt(x, y);
        if (b != null) { toot(b); return; }
        if (y < H * BAND_BASE[0]) { if (!whale()) fish(0, -1, -1); return; } // the sky: the whale comes up
        randomBoat(laneAt(y), Math.max(W * 0.05f, Math.min(W * 0.95f, x)));
    }

    @Override public void touchDrag(float x, float y) { follow(x, y); }

    private void follow(float x, float y) { followX = x; followY = y; followUntil = time + 1.5f; }

    @Override public void key(int code) {
        if (code >= KeyEvent.KEYCODE_A && code <= KeyEvent.KEYCODE_Z) {
            int i = code - KeyEvent.KEYCODE_A;
            float[] spot = bestSpot();
            addBoat(Boat.SAIL, (int) spot[0], spot[1], String.valueOf((char) ('A' + i)), i % HULLS.length, i % 12, 0, false);
        } else if (code >= KeyEvent.KEYCODE_0 && code <= KeyEvent.KEYCODE_9) count(code - KeyEvent.KEYCODE_0);
        else if (code >= KeyEvent.KEYCODE_NUMPAD_0 && code <= KeyEvent.KEYCODE_NUMPAD_9) count(code - KeyEvent.KEYCODE_NUMPAD_0);
        else if (code == KeyEvent.KEYCODE_SPACE || code == KeyEvent.KEYCODE_ENTER) { if (!whale()) fish(0, -1, -1); }
        else if (code == KeyEvent.KEYCODE_DPAD_LEFT) fish(-1, -1, -1);
        else if (code == KeyEvent.KEYCODE_DPAD_RIGHT) fish(1, -1, -1);
        else if (code == KeyEvent.KEYCODE_DPAD_UP || code == KeyEvent.KEYCODE_DPAD_DOWN) fish(0, -1, -1);
        else if (!KeyEvent.isModifierKey(code)) {
            int r = rnd.nextInt(10);
            if (r < 4) randomBoat(-1, -1);
            else if (r < 8) fish(0, -1, -1);
            else if (!whale()) fish(0, -1, -1);
        }
    }

    // ================================================================== spawning
    private float boatSize(Boat b) { return H * 0.2f * LANE_SCALE[b.lane] * b.scale; }
    private float laneSpeed(int lane) { return H * (0.05f + 0.02f * lane); }
    private int laneAt(float y) { return y < H * 0.66f ? 0 : y < H * 0.8f ? 1 : 2; }

    private Boat boatAt(float x, float y) {
        for (int lane = 2; lane >= 0; lane--)
            for (int i = boats.size() - 1; i >= 0; i--) {
                Boat b = boats.get(i);
                if (b.lane != lane || time < b.born) continue;
                boatPose(b);
                float S = pose[3], top = b.kind == Boat.DUCK ? S * 0.75f : b.kind == Boat.SAIL ? S * 1.15f : S * 0.9f;
                if (Math.abs(x - pose[0]) < S * 0.6f && y > pose[1] - top && y < pose[1] + S * 0.2f) return b;
            }
        return null;
    }

    // where a new boat has the most room: { lane, x }
    private float[] bestSpot() {
        int lane = 1; float x = W * 0.4f, best = -1;
        for (int L = 0; L < 3; L++)
            for (int i = 0; i < 7; i++) {
                float cx = W * (0.12f + 0.1f * i), s = H * 0.2f * LANE_SCALE[L], room = 3f;
                for (Boat b : boats) if (b.lane == L) room = Math.min(room, Math.abs(b.x - cx) / s);
                if (L == 2) for (Jumper j : jumpers) if (j.kind == Jumper.WHALE) room = Math.min(room, Math.abs(j.x0 - cx) / s);
                float score = room + (L == 0 ? 0 : 0.35f) + (6 - i) * 0.06f + rnd.nextFloat() * 0.6f;
                if (score > best) { best = score; lane = L; x = cx; }
            }
        return new float[] { lane, x };
    }

    private Boat addBoat(int kind, int lane, float x, String label, int color, int note, float delay, boolean settled) {
        if (boats.size() >= 18) boats.remove(0);
        int ci = ((color % HULLS.length) + HULLS.length) % HULLS.length;
        Boat b = new Boat();
        b.id = nextId++; b.kind = kind; b.lane = lane; b.x = x; b.label = label; b.c = HULLS[ci]; b.c2 = HULLS[(ci + 2) % HULLS.length];
        b.note = Math.max(0, Math.min(11, note)); b.born = settled ? time - 5 : time + Math.max(0, delay); b.splashed = settled;
        b.phase = rnd.nextFloat() * 6.28f; b.smoke = rnd.nextFloat();
        if (kind == Boat.DUCK) b.scale = 0.5f;
        boats.add(b);
        return b;
    }

    private void randomBoat(int lane, float x) {
        int kind = rnd.nextInt(3), color = rnd.nextInt(HULLS.length), note = rnd.nextInt(12);
        float[] spot = bestSpot();
        if (lane >= 0) { spot[0] = lane; spot[1] = x; }
        addBoat(kind, (int) spot[0], spot[1], "", color, note, 0, false);
    }

    private void count(int n) {
        if (n == 0) n = 10;
        for (int i = boats.size() - 1; i >= 0; i--)
            if (boats.get(i).kind == Boat.DUCK) {
                boatPose(boats.get(i));
                splash(pose[0], pose[1], pose[3], 6);
                boats.remove(i);
            }
        float s = H * 0.2f * LANE_SCALE[2] * 0.5f, sp = Math.min(s * 1.15f, W * 0.84f / n), x0 = W * 0.5f - sp * (n - 1) / 2;
        for (int i = 0; i < n; i++) addBoat(Boat.DUCK, 2, x0 + i * sp, String.valueOf(i + 1), i, i, i * 0.16f, false);
    }

    // false if a whale is already up
    private boolean whale() {
        for (Jumper j : jumpers) if (j.kind == Jumper.WHALE) return false;
        Jumper j = new Jumper();
        j.kind = Jumper.WHALE; j.lane = 2; j.x0 = W * (0.3f + 0.4f * rnd.nextFloat()); j.born = time; j.dur = WHALE_TIME; j.size = H * 0.38f;
        jumpers.add(j);
        tune(new int[] { 0, 2, 4 }, 0.18f, 0.4f, 0);
        tune(new int[] { 7, 9, 11, 9, 11 }, 0.1f, 0.3f, 0.75f);
        return true;
    }

    private void fish(int dir, float x, int lane) {
        if (jumpers.size() >= 10) return;
        if (lane < 0) lane = rnd.nextInt(3);
        if (dir == 0) dir = rnd.nextBoolean() ? -1 : 1;
        float x0 = x >= 0 ? x : W * (0.15f + 0.7f * rnd.nextFloat()), dist = H * (0.25f + 0.1f * rnd.nextFloat()) * LANE_SCALE[lane];
        if (x0 + dir * dist < W * 0.04f || x0 + dir * dist > W * 0.96f) dir = -dir;
        int c = rnd.nextInt(HULLS.length);
        Jumper j = new Jumper();
        j.kind = Jumper.FISH; j.lane = lane; j.x0 = x0; j.x1 = x0 + dir * dist; j.born = time; j.dur = 1.0f;
        j.size = H * 0.085f * LANE_SCALE[lane]; j.c = HULLS[c]; j.c2 = HULLS[(c + 1) % HULLS.length];
        jumpers.add(j);
        splash(x0, crest(lane + 1, x0), H * 0.1f * LANE_SCALE[lane], 6);
        tune(new int[] { 4, 7, 9 }, 0.07f, 0.3f, 0);
    }

    private void toot(Boat b) {
        if (time - b.hop < 0.4f) return;
        b.hop = time;
        boatPose(b);
        float x = pose[0], y = pose[1], S = pose[3];
        switch (b.kind) {
            case Boat.SAIL:
                tune(new int[] { b.note, Math.min(11, b.note + 2), Math.min(11, b.note + 4) }, 0.08f, 0.4f, 0);
                sparkles(x + S * 0.2f, y - S * 0.6f, S, 10);
                break;
            case Boat.TUG:
                sound.play(0, 0, 0.5f); sound.play(0, 0.28f, 0.5f);
                for (int i = 0; i < 3; i++) smokeFrom(b, 0.07f, -0.86f, 1.4f, i * 0.1f);
                break;
            case Boat.STEAMER:
                sound.play(2, 0, 0.45f); sound.play(0, 0.05f, 0.45f); sound.play(2, 0.4f, 0.45f); sound.play(0, 0.45f, 0.45f);
                for (int i = 0; i < 2; i++) { smokeFrom(b, -0.155f, -0.8f, 1.5f, i * 0.12f); smokeFrom(b, 0.125f, -0.8f, 1.5f, i * 0.12f); }
                break;
            default:
                sound.play(9, 0, 0.4f); sound.play(7, 0.12f, 0.35f);
                sparkles(x, y - S * 0.5f, S, 6);
                break;
        }
    }

    private void tune(int[] steps, float spacing, float gain, float delay) { for (int i = 0; i < steps.length; i++) sound.play(steps[i], delay + i * spacing, gain); }

    // ================================================================== effects
    private Bit bit(int shape, float x, float y, float vx, float vy, float size, float life, int c) {
        Bit b = new Bit();
        b.shape = shape; b.x = x; b.y = y; b.vx = vx; b.vy = vy; b.size = size; b.life = life; b.c = c;
        bits.add(b);
        return b;
    }

    private void splash(float x, float y, float s, int n) {
        Palette p = PALETTES[theme];
        for (int i = 0; i < n; i++) {
            double a = -Math.PI / 2 + (fx.nextDouble() - 0.5) * 2.2;
            float sp = s * (2.2f + 2.5f * fx.nextFloat());
            bit(1, x + (fx.nextFloat() - 0.5f) * s * 0.6f, y, (float) Math.cos(a) * sp, (float) Math.sin(a) * sp, s * (0.05f + 0.04f * fx.nextFloat()), 0.9f, i % 3 == 0 ? Color.WHITE : p.foam);
        }
        bit(3, x, y, 0, 0, s * 0.35f, 0.8f, Color.WHITE);
    }

    private void sparkles(float x, float y, float s, int n) {
        for (int i = 0; i < n; i++) {
            double a = i * Math.PI * 2 / n;
            bit(2, x, y, (float) Math.cos(a) * s * 2.2f, (float) Math.sin(a) * s * 2.2f, s * 0.09f, 0.8f, i % 2 == 0 ? C(0xFFD23F) : Color.WHITE);
        }
    }

    // a smoke puff from a point on the boat (boat units); "age" lets a few puffs come out one after another
    private void smokeFrom(Boat b, float ux, float uy, float size, float age) {
        boatPose(b);
        float x = pose[0], y = pose[1], S = pose[3];
        double rad = Math.toRadians(pose[2]);
        float wx = x + (float) (ux * Math.cos(rad) - uy * Math.sin(rad)) * S, wy = y + (float) (ux * Math.sin(rad) + uy * Math.cos(rad)) * S;
        Bit p = bit(0, wx, wy, H * 0.03f, -H * (0.07f + 0.04f * age), S * 0.07f * size, 1.6f, PALETTES[theme].smoke);
        p.grow = 1.6f; p.age = -age;
    }

    // ================================================================== update
    private float crest(int b, float x) {
        float u = (x - time * BAND_SPEED[b] * H) / (BAND_LEN[b] * H);
        return H * BAND_BASE[b] - H * BAND_AMP[b] * (float) Math.abs(Math.sin(Math.PI * u));
    }

    private final float[] pose = new float[4]; // x, y, angle, size

    private void boatPose(Boat b) {
        float S = boatSize(b);
        int band = b.lane + 1;
        float d = S * 0.3f, yl = crest(band, b.x - d), yr = crest(band, b.x + d), ym = crest(band, b.x);
        float y = (yl + yr + ym * 2) / 4 + S * 0.03f;
        float ang = Math.max(-14f, Math.min(14f, (float) Math.toDegrees(Math.atan2(yr - yl, 2 * d))));
        float age = time - b.born;
        if (age < RISE_TIME) y += (1 - easeOutBack(age / RISE_TIME)) * S * 0.95f;
        float hk = (time - b.hop) / 0.5f;
        if (hk >= 0 && hk < 1) y -= (float) Math.sin(Math.PI * hk) * S * 0.28f;
        pose[0] = b.x; pose[1] = y; pose[2] = ang; pose[3] = S;
    }

    private void fishPose(Jumper j) {
        float k = Math.max(0, Math.min(1, (time - j.born) / j.dur)), height = H * 0.22f * LANE_SCALE[j.lane];
        float x = j.x0 + (j.x1 - j.x0) * k;
        float y = crest(j.lane + 1, x) + j.size * 0.35f - (float) Math.sin(Math.PI * k) * height;
        float vx = Math.abs(j.x1 - j.x0) / j.dur, vy = -(float) (Math.PI * Math.cos(Math.PI * k)) * height / j.dur;
        pose[0] = x; pose[1] = y; pose[2] = (float) Math.toDegrees(Math.atan2(vy, vx)); pose[3] = j.x1 >= j.x0 ? 1 : -1;
    }

    private void whalePose(Jumper j) {
        float a = time - j.born, L = j.size, x = j.x0 + a * H * 0.015f, y = crest(3, x) + L * 0.02f;
        if (a < RISE_TIME) y += (1 - easeOutBack(a / RISE_TIME)) * L * 0.55f;
        else if (a > j.dur - 0.6f) { float k = (a - (j.dur - 0.6f)) / 0.6f; y += k * k * L * 0.6f; }
        pose[0] = x; pose[1] = y;
    }

    private float spout(Jumper j) {
        float a = time - j.born;
        if (a < 0.7f || a > j.dur - 0.8f) return 0;
        float k = Math.min(1, Math.min((a - 0.7f) / 0.25f, (j.dur - 0.8f - a) / 0.3f));
        return k * (0.85f + 0.15f * (float) Math.sin(a * 18));
    }

    @Override public void update(float dt) {
        time += dt;
        if (time - themeSince > THEME_SECONDS) setTheme(theme + 1, true, false);

        // now and then a boat sails in from the left by itself, in the lane with the most room
        if (time >= idleAt) {
            idleAt = time + 9;
            int kind = rnd.nextInt(3), color = rnd.nextInt(HULLS.length), lane = -1; float most = 0;
            for (int L = 0; L < 3; L++) {
                float s = H * 0.2f * LANE_SCALE[L], first = W * 2;
                for (Boat b : boats) if (b.lane == L) first = Math.min(first, b.x);
                if (first > s * 1.4f && first > most) { most = first; lane = L; }
            }
            if (lane >= 0) { Boat nb = addBoat(kind, lane, 0, "", color, 0, 0, true); nb.x = -boatSize(nb) * 0.7f; }
        }

        for (int i = boats.size() - 1; i >= 0; i--) {
            Boat b = boats.get(i);
            if (time < b.born) continue;
            b.x += laneSpeed(b.lane) * dt;
            float S = boatSize(b);
            if (b.x > W + S) { boats.remove(i); continue; }
            if (!b.splashed) {
                b.splashed = true;
                float y = crest(b.lane + 1, b.x);
                splash(b.x, y, S, 10);
                sound.play(b.note, 0, 0.5f);
                Popup p = null;
                if (b.kind == Boat.DUCK) { p = new Popup(); p.x = b.x; p.y = y - S * 1.05f; p.size = H * 0.07f; }
                else if (!b.label.isEmpty()) { p = new Popup(); p.x = b.x + S * 0.2f; p.y = Math.max(H * 0.16f, y - S * 1.5f); p.size = H * 0.2f; }
                if (p != null) { p.text = b.label; p.born = time; p.c = b.c; popups.add(p); }
            }
            if (b.kind == Boat.TUG || b.kind == Boat.STEAMER) {
                b.smoke -= dt;
                if (b.smoke <= 0 && time - b.born > RISE_TIME) {
                    b.smoke = 1.1f;
                    if (b.kind == Boat.TUG) smokeFrom(b, 0.07f, -0.86f, 1f, 0);
                    else smokeFrom(b, (b.id % 2 == 0) ? -0.155f : 0.125f, -0.8f, 1f, 0);
                }
            }
        }

        for (int i = jumpers.size() - 1; i >= 0; i--) {
            Jumper j = jumpers.get(i);
            float a = time - j.born;
            if (j.kind == Jumper.FISH) {
                if (a >= j.dur) {
                    splash(j.x1, crest(j.lane + 1, j.x1), j.size * 1.2f, 7);
                    sound.play(2, 0, 0.25f);
                    jumpers.remove(i);
                }
                continue;
            }
            if (a >= j.dur) { jumpers.remove(i); continue; }
            float sp = spout(j);
            if (sp > 0) {
                j.drip -= dt;
                while (j.drip <= 0) {
                    j.drip += 0.05f;
                    whalePose(j);
                    float L = j.size;
                    double ang = -Math.PI / 2 + (fx.nextDouble() - 0.5) * 1.3;
                    float v = L * (1.6f + 0.8f * fx.nextFloat());
                    bit(1, pose[0] + L * 0.06f, pose[1] - L * 0.45f - L * 0.42f * sp, (float) Math.cos(ang) * v * 0.8f, (float) Math.sin(ang) * v * 0.6f,
                        L * (0.02f + 0.018f * fx.nextFloat()), 1.0f, fx.nextInt(3) == 0 ? Color.WHITE : PALETTES[theme].foam);
                }
            }
            if (a >= 0.1f && a - dt < 0.1f) { whalePose(j); splash(pose[0], crest(3, pose[0]), j.size * 0.6f, 12); }
        }

        for (int i = bits.size() - 1; i >= 0; i--) {
            Bit b = bits.get(i);
            b.age += dt;
            if (b.age >= b.life) { bits.remove(i); continue; }
            if (b.age < 0) continue;
            b.x += b.vx * dt; b.y += b.vy * dt;
            if (b.shape == 1) b.vy += H * 1.8f * dt;
            if (b.shape == 2) { b.vx *= 1 - dt * 2.5f; b.vy *= 1 - dt * 2.5f; }
        }
        while (bits.size() > 400) bits.remove(0);
        for (int i = popups.size() - 1; i >= 0; i--) if (time - popups.get(i).born > 1.4f) popups.remove(i);

        // the seagull: follows a finger, otherwise glides around the sky
        float tx, ty;
        if (time < followUntil && followX >= 0) { tx = followX; ty = Math.min(followY, H * 0.9f); }
        else { tx = W * (0.36f + 0.2f * (float) Math.sin(time * 0.21)); ty = H * (0.2f + 0.06f * (float) Math.sin(time * 0.47)); }
        float dvx = (tx - gullX) * 2.6f, dvy = (ty - gullY) * 2.6f, mag = (float) Math.sqrt(dvx * dvx + dvy * dvy), max = H * 1.2f;
        if (mag > max) { dvx *= max / mag; dvy *= max / mag; }
        gullVX += (dvx - gullVX) * Math.min(1, dt * 4); gullVY += (dvy - gullVY) * Math.min(1, dt * 4);
        gullX += gullVX * dt; gullY += gullVY * dt;
        if (gullVX > H * 0.03f) gullFace = 1; else if (gullVX < -H * 0.03f) gullFace = -1;
        flap += dt * (5f + Math.min(7f, (float) Math.sqrt(gullVX * gullVX + gullVY * gullVY) / H * 9f));

        float margin = H * 0.3f;
        for (CloudSpot c : clouds) { c.x += c.speed * H * dt; if (c.x > W + margin) c.x = -margin; }
        if (oldScenery != null && time - wipeBorn > WIPE_TIME) { oldScenery.recycle(); oldScenery = null; }
    }

    // ================================================================== scenes
    private void setTheme(int t, boolean announce, boolean instant) {
        t = ((t % PALETTES.length) + PALETTES.length) % PALETTES.length;
        themeSince = time;
        if (t == theme) return;
        theme = t;
        if (oldScenery != null) { oldScenery.recycle(); oldScenery = null; }
        if (instant) { scenery.recycle(); scenery = build(PALETTES[t]); return; }
        oldScenery = scenery;
        scenery = build(PALETTES[t]);
        wipeBorn = time;
        if (announce) { caption = PALETTES[t].name; captionBorn = time; tune(new int[] { 9, 7, 4, 7, 9, 11 }, 0.1f, 0.4f, 0); }
    }

    private Scenery build(Palette p) {
        Scenery s = new Scenery();
        s.p = p;
        Random r = new Random(2000 + indexOf(p));
        float ow = Math.max(2f, H * 0.0045f);
        int backH = (int) (H * BAND_BASE[0]) + 3;
        s.back = Bitmap.createBitmap(W, backH, Bitmap.Config.ARGB_8888);
        Canvas g = new Canvas(s.back);
        // three flat bands of sky, like a printed picture book
        float b1 = H * 0.2f, b2 = H * 0.36f;
        fillRect(g, p.sky0, 0, 0, W, b1 + 1);
        fillRect(g, p.sky1, 0, b1, W, b2 - b1 + 1);
        fillRect(g, p.sky2, 0, b2, W, backH - b2);
        // halftone dots, bigger near the horizon
        float step = H * 0.024f;
        paint.setColor(p.dots);
        for (float y = step / 2; y < backH; y += step) {
            float rr = step * (0.1f + 0.2f * y / backH);
            boolean odd = ((int) (y / step)) % 2 == 1;
            for (float x = odd ? step / 2 : 0; x < W + step; x += step) g.drawCircle(x, y, rr, paint);
        }
        if (p.night()) // stars live in the sky layer, so the clouds drift in front of them
            for (int i = 0; i < 18; i++) {
                float x = r.nextFloat() * W, y = H * (0.03f + 0.36f * r.nextFloat()), z = H * (0.008f + 0.008f * r.nextFloat());
                if (Math.abs(x - W * 0.8f) < H * 0.12f && y < H * 0.3f) continue;
                starPath(path, x, y, z, 0.45f, r.nextFloat() * 40, 5);
                ink.setStrokeWidth(ow * 0.7f);
                inkPath(g, path, C(0xFFE88A));
            }

        // ---- sun or moon and the land: a see-through layer drawn over the clouds, so clouds never hide them
        s.frontY = (int) (H * 0.04f);
        s.front = Bitmap.createBitmap(W, backH - s.frontY, Bitmap.Config.ARGB_8888);
        g = new Canvas(s.front);
        g.translate(0, -s.frontY);
        ink.setStrokeWidth(ow);
        if (p.night()) {
            float mx = W * 0.8f, my = H * 0.17f, mr = H * 0.07f;
            paint.setColor(A(40, p.sun)); g.drawCircle(mx, my, mr * 1.6f, paint);
            inkOval(g, p.sun, mx - mr, my - mr, mr * 2, mr * 2);
            fillOval(g, C(0xF1DE97), mx + mr * 0.25f, my + mr * 0.2f, mr * 0.35f, mr * 0.3f);
            fillOval(g, C(0xF1DE97), mx - mr * 0.6f, my - mr * 0.65f, mr * 0.28f, mr * 0.24f);
            face(g, mx, my, mr, true);
        } else {
            float sx = W * 0.82f, sy = H * 0.17f, sr = H * 0.07f;
            for (int i = 0; i < 10; i++) {
                double a = i * Math.PI / 5, w = 0.17;
                poly(path, sx + (float) Math.cos(a - w) * sr * 1.22f, sy + (float) Math.sin(a - w) * sr * 1.22f,
                    sx + (float) Math.cos(a) * sr * 1.72f, sy + (float) Math.sin(a) * sr * 1.72f,
                    sx + (float) Math.cos(a + w) * sr * 1.22f, sy + (float) Math.sin(a + w) * sr * 1.22f);
                inkPath(g, path, C(0xFFE07A));
            }
            inkOval(g, p.sun, sx - sr, sy - sr, sr * 2, sr * 2);
            face(g, sx, sy, sr, false);
        }

        // the land on the horizon
        float hy = H * BAND_BASE[0] + 2;
        if (p.land == 1) {
            path.reset(); path.moveTo(W * 0.1f, hy); path.cubicTo(W * 0.16f, hy - H * 0.05f, W * 0.34f, hy - H * 0.05f, W * 0.4f, hy); path.close();
            inkPath(g, path, p.sand);
            palm(g, W * 0.2f, hy - H * 0.03f, H * 0.17f, -1, p, ow);
            palm(g, W * 0.29f, hy - H * 0.035f, H * 0.21f, 1, p, ow);
            palm(g, W * 0.35f, hy - H * 0.02f, H * 0.12f, 1, p, ow);
            path.reset(); path.moveTo(W * 0.62f, hy); path.cubicTo(W * 0.63f, hy - H * 0.025f, W * 0.68f, hy - H * 0.025f, W * 0.69f, hy); path.close();
            inkPath(g, path, p.sand);
            palm(g, W * 0.655f, hy - H * 0.018f, H * 0.1f, -1, p, ow);
        } else {
            path.reset(); path.moveTo(W * 0.04f, hy); path.cubicTo(W * 0.1f, hy - H * 0.1f, W * 0.34f, hy - H * 0.11f, W * 0.44f, hy); path.close();
            paint.setColor(p.hill); g.drawPath(path, paint);
            g.save();
            g.clipPath(path);
            fillRect(g, p.sand, 0, hy - H * 0.018f, W, H * 0.03f);
            for (int i = 0; i < 6; i++) fillOval(g, p.hillDark, W * (0.08f + 0.06f * i), hy - H * (0.03f + 0.02f * r.nextFloat()), H * 0.035f, H * 0.022f);
            g.restore();
            g.drawPath(path, ink);
            // a little house
            float hx = W * 0.3f, hb = hy - H * 0.05f, hs = H * 0.04f;
            inkRect(g, p.night() ? C(0x5B6B94) : CREAM, hx - hs / 2, hb - hs * 0.8f, hs, hs * 0.8f);
            poly(path, hx - hs * 0.65f, hb - hs * 0.75f, hx, hb - hs * 1.35f, hx + hs * 0.65f, hb - hs * 0.75f);
            inkPath(g, path, p.night() ? C(0x3B3F6E) : C(0xE84A5F));
            inkRect(g, p.window, hx - hs * 0.15f, hb - hs * 0.55f, hs * 0.3f, hs * 0.3f);
            // the lighthouse
            float lx = W * 0.17f, lb = hy - H * 0.065f, lh = H * 0.13f, wb = H * 0.04f, wt = H * 0.028f;
            poly(path, lx - wb / 2, lb, lx - wt / 2, lb - lh, lx + wt / 2, lb - lh, lx + wb / 2, lb);
            paint.setColor(p.night() ? C(0xC9CFE6) : Color.WHITE); g.drawPath(path, paint);
            g.save();
            g.clipPath(path);
            for (int i = 0; i < 3; i++) fillRect(g, p.night() ? C(0xA8475A) : C(0xE84A5F), lx - wb, lb - lh * (0.28f + 0.3f * i), wb * 2, lh * 0.14f);
            g.restore();
            g.drawPath(path, ink);
            inkRect(g, p.night() ? C(0xFFE27A) : C(0xFFE9A0), lx - wt * 0.45f, lb - lh - wt * 0.75f, wt * 0.9f, wt * 0.75f);
            inkRect(g, p.night() ? C(0x3B3F6E) : C(0x3A3B55), lx - wt * 0.65f, lb - lh - wt * 0.08f, wt * 1.3f, wt * 0.16f);
            path.reset();
            rect.set(lx - wt * 0.6f, lb - lh - wt * 1.3f, lx + wt * 0.6f, lb - lh - wt * 0.2f);
            path.arcTo(rect, 180, 180, true); path.close();
            inkPath(g, path, p.night() ? C(0xA8475A) : C(0xE84A5F));
            s.lampX = lx; s.lampY = lb - lh - wt * 0.38f;
        }

        // ---- clouds: every puff's outline twice as thick first, then fill them all: one outline around the whole cloud
        for (int i = 0; i < 3; i++) {
            float cw = H * (0.16f + 0.05f * i), ch = cw * 0.45f, pad = ow * 2;
            s.clouds[i] = Bitmap.createBitmap((int) (cw + pad * 2), (int) (ch + pad * 2), Bitmap.Config.ARGB_8888);
            g = new Canvas(s.clouds[i]);
            g.translate(pad, pad);
            float[][] puffs = { { 0, ch * 0.45f, cw, ch * 0.55f }, { cw * 0.1f, ch * 0.2f, cw * 0.4f, ch * 0.7f },
                { cw * 0.36f, 0, cw * 0.38f, ch * 0.85f }, { cw * 0.6f, ch * 0.28f, cw * 0.32f, ch * 0.6f } };
            ink.setStrokeWidth(ow * 2);
            for (float[] q : puffs) { rect.set(q[0], q[1], q[0] + q[2], q[1] + q[3]); g.drawOval(rect, ink); }
            paint.setColor(p.cloud);
            for (float[] q : puffs) { rect.set(q[0], q[1], q[0] + q[2], q[1] + q[3]); g.drawOval(rect, paint); }
            fillOval(g, A(p.night() ? 30 : 255, Color.WHITE), cw * 0.42f, ch * 0.12f, cw * 0.1f, ch * 0.14f);
        }
        return s;
    }

    private static int indexOf(Palette p) { for (int i = 0; i < PALETTES.length; i++) if (PALETTES[i] == p) return i; return 0; }

    // a smiling face for the sun (eyes open, cheeks) or a sleepy one for the moon (eyes closed)
    private void face(Canvas g, float x, float y, float r, boolean sleepy) {
        float ew = r * 0.24f;
        if (sleepy) {
            arc(g, x - r * 0.42f, y - r * 0.25f, ew, ew * 0.7f, 0, 180);
            arc(g, x + r * 0.16f, y - r * 0.25f, ew, ew * 0.7f, 0, 180);
        } else {
            fillOval(g, INK, x - r * 0.36f, y - r * 0.3f, r * 0.15f, r * 0.2f);
            fillOval(g, INK, x + r * 0.2f, y - r * 0.3f, r * 0.15f, r * 0.2f);
            fillOval(g, Color.WHITE, x - r * 0.32f, y - r * 0.28f, r * 0.06f, r * 0.06f);
            fillOval(g, Color.WHITE, x + r * 0.24f, y - r * 0.28f, r * 0.06f, r * 0.06f);
        }
        fillOval(g, A(110, PINK), x - r * 0.62f, y + r * 0.02f, r * 0.26f, r * 0.18f);
        fillOval(g, A(110, PINK), x + r * 0.36f, y + r * 0.02f, r * 0.26f, r * 0.18f);
        arc(g, x - r * 0.3f, y - r * 0.1f, r * 0.6f, r * 0.45f, 20, 140);
    }

    private void palm(Canvas g, float x, float y, float h, int lean, Palette p, float ow) {
        float tx = x + lean * h * 0.22f, ty = y - h;
        path.reset(); path.moveTo(x, y); path.cubicTo(x + lean * h * 0.02f, y - h * 0.5f, tx - lean * h * 0.1f, ty + h * 0.15f, tx, ty);
        ink.setStrokeWidth(h * 0.1f + ow * 2);
        g.drawPath(path, ink);
        line.setColor(C(0xB07A4A)); line.setStrokeWidth(h * 0.1f);
        g.drawPath(path, line);
        ink.setStrokeWidth(ow);
        for (int i = 0; i < 5; i++) {
            double a = Math.PI * (1.05 + 0.225 * i);
            float ex = tx + (float) Math.cos(a) * h * 0.42f, ey = ty + (float) Math.sin(a) * h * 0.22f + h * 0.14f;
            float mx = tx + (float) Math.cos(a) * h * 0.22f, my = ty + (float) Math.sin(a) * h * 0.3f - h * 0.02f;
            path.reset(); path.moveTo(tx, ty);
            path.cubicTo(mx, my - h * 0.07f, ex, ey - h * 0.04f, ex, ey);
            path.cubicTo(mx + h * 0.02f, my + h * 0.04f, tx, ty + h * 0.03f, tx, ty);
            path.close();
            inkPath(g, path, i % 2 == 0 ? p.hill : p.hillDark);
        }
        for (int i = 0; i < 3; i++) inkOval(g, C(0x8A5A3A), tx - h * 0.075f + i * h * 0.04f, ty + (i == 1 ? h * 0.03f : 0), h * 0.05f, h * 0.05f);
    }

    // ================================================================== drawing helpers
    private void fillRect(Canvas g, int color, float x, float y, float w, float h) { paint.setColor(color); g.drawRect(x, y, x + w, y + h, paint); }
    private void fillOval(Canvas g, int color, float x, float y, float w, float h) { paint.setColor(color); rect.set(x, y, x + w, y + h); g.drawOval(rect, paint); }
    private void inkPath(Canvas g, Path p, int fill) { paint.setColor(fill); g.drawPath(p, paint); g.drawPath(p, ink); }
    private void inkOval(Canvas g, int fill, float x, float y, float w, float h) { rect.set(x, y, x + w, y + h); paint.setColor(fill); g.drawOval(rect, paint); g.drawOval(rect, ink); }
    private void inkRect(Canvas g, int fill, float x, float y, float w, float h) { rect.set(x, y, x + w, y + h); paint.setColor(fill); g.drawRect(rect, paint); g.drawRect(rect, ink); }
    private void inkRound(Canvas g, int fill, float x, float y, float w, float h, float r) {
        rect.set(x, y, x + w, y + h); r = Math.min(r, Math.min(w, h) / 2);
        paint.setColor(fill); g.drawRoundRect(rect, r, r, paint); g.drawRoundRect(rect, r, r, ink);
    }
    private void arc(Canvas g, float x, float y, float w, float h, float start, float sweep) { rect.set(x, y, x + w, y + h); g.drawArc(rect, start, sweep, false, ink); }

    private static void poly(Path p, float... xy) {
        p.reset(); p.moveTo(xy[0], xy[1]);
        for (int i = 2; i < xy.length; i += 2) p.lineTo(xy[i], xy[i + 1]);
        p.close();
    }

    private static void starPath(Path p, float cx, float cy, float r, float inner, float rotDeg, int points) {
        p.reset();
        for (int i = 0; i < points * 2; i++) {
            double a = Math.toRadians(rotDeg - 90) + i * Math.PI / points;
            float rr = i % 2 == 0 ? r : r * inner, x = cx + (float) Math.cos(a) * rr, y = cy + (float) Math.sin(a) * rr;
            if (i == 0) p.moveTo(x, y); else p.lineTo(x, y);
        }
        p.close();
    }

    private static float easeOutBack(float x) {
        x = Math.max(0, Math.min(1, x));
        final float c1 = 1.70158f, c3 = c1 + 1;
        return 1 + c3 * (float) Math.pow(x - 1, 3) + c1 * (float) Math.pow(x - 1, 2);
    }

    // a letter or number with a thick ink outline, centered on (x, y), "size" tall.
    // Drawn in pixel units (scale = pixels per unit here), so the text stays crisp inside a scaled boat.
    private void label(Canvas g, String s, float x, float y, float size, int fill, float outline, float scale) {
        g.save();
        g.translate(x, y);
        g.scale(1 / scale, 1 / scale);
        float px = size * scale;
        text.setTypeface(ROUND);
        text.setTextAlign(Paint.Align.LEFT);
        text.setTextSize(100);
        text.getTextBounds(s, 0, s.length(), bounds);
        float k = px / Math.max(bounds.height(), 72f);
        text.setTextSize(100 * k);
        float cx = -bounds.exactCenterX() * k, cy = -bounds.exactCenterY() * k;
        text.setStyle(Paint.Style.STROKE); text.setStrokeJoin(Paint.Join.ROUND);
        text.setStrokeWidth(outline * scale); text.setColor(A(Color.alpha(fill), INK));
        g.drawText(s, cx, cy, text);
        text.setStyle(Paint.Style.FILL); text.setColor(fill);
        g.drawText(s, cx, cy, text);
        g.restore();
    }

    // ================================================================== the sea
    private float bandBottom(int b) { return b < 3 ? H * BAND_BASE[b + 1] + 2 : H + 2; }

    // a band of sea from x0 to x1: water down to where the next band surely covers it, then foam and ink on top
    private void water(Canvas g, int b, float x0, float x1, Palette p) {
        float step = Math.max(3f, Math.min(BAND_LEN[b] * H / 6, (x1 - x0) / 6));
        path.reset(); path2.reset();
        for (float x = x0; ; x += step) {
            float xx = Math.min(x1, x), y = crest(b, xx);
            if (x == x0) { path.moveTo(xx, y); path2.moveTo(xx, y); } else { path.lineTo(xx, y); path2.lineTo(xx, y); }
            if (xx >= x1) break;
        }
        float bottom = bandBottom(b);
        path2.lineTo(x1, bottom); path2.lineTo(x0, bottom); path2.close();
        paint.setColor(p.sea[b]);
        g.drawPath(path2, paint);
        float ow = H * (0.0028f + 0.0009f * b);
        line.setColor(p.foam); line.setStrokeWidth(ow);
        g.save(); g.translate(0, ow * 1.6f); g.drawPath(path, line); g.restore();
        ink.setStrokeWidth(ow);
        g.drawPath(path, ink);
    }

    private void beam(Canvas g, Scenery s) {
        float c = (float) Math.cos(time * 0.9), len = W * 0.55f * c, spread = H * 0.05f;
        if (Math.abs(len) < H * 0.02f) return;
        poly(path, s.lampX, s.lampY, s.lampX + len, s.lampY - spread, s.lampX + len, s.lampY + spread * 0.8f);
        paint.setShader(new LinearGradient(s.lampX, 0, s.lampX + len, 0, Color.argb(120, 255, 236, 150), Color.argb(0, 255, 236, 150), Shader.TileMode.CLAMP));
        g.drawPath(path, paint);
        paint.setShader(null);
        paint.setColor(Color.argb(90, 255, 236, 150));
        g.drawCircle(s.lampX, s.lampY, H * 0.02f, paint);
    }

    // everything that belongs to one scenery (so a scene change can wipe from one to the other)
    private void world(Canvas g, Scenery s) {
        Palette p = s.p;
        g.drawBitmap(s.back, 0, 0, null);
        for (CloudSpot c : clouds) g.drawBitmap(s.clouds[c.kind], (int) c.x - s.clouds[c.kind].getWidth() / 2, (int) (c.y * H), null);
        g.drawBitmap(s.front, 0, s.frontY, null);
        if (p.night()) beam(g, s);
        water(g, 0, -4, W + 4, p);
        for (int lane = 0; lane < 3; lane++) {
            int band = lane + 1;
            water(g, band, -4, W + 4, p);
            for (Boat b : boats) if (b.lane == lane && b.kind != Boat.DUCK) drawBoat(g, b, p);
            for (Boat b : boats) if (b.lane == lane && b.kind == Boat.DUCK) drawBoat(g, b, p);
            for (Jumper j : jumpers) if (j.lane == lane) { if (j.kind == Jumper.FISH) drawFish(g, j); else drawWhale(g, j); }
            // the sea in front of what's floating in this lane: hulls sit in the water, things rise out of it
            for (Boat b : boats)
                if (b.lane == lane && time >= b.born) { float S = boatSize(b); water(g, band, b.x - S * 0.68f, b.x + S * 0.68f, p); }
            for (Jumper j : jumpers)
                if (j.lane == lane) {
                    if (j.kind == Jumper.WHALE) { whalePose(j); water(g, band, pose[0] - j.size * 0.72f, pose[0] + j.size * 0.72f, p); continue; }
                    float k = (time - j.born) / j.dur, r = j.size * 0.75f;
                    if (k < 0.3f) water(g, band, j.x0 - r, j.x0 + r, p);
                    if (k > 0.7f) water(g, band, j.x1 - r, j.x1 + r, p);
                }
            if (lane == 2) curls(g, p);
        }
    }

    // little foam curls drifting along in the near water, like waves drawn in a picture book
    private void curls(Canvas g, Palette p) {
        float sp = H * 0.32f, w = H * 0.06f;
        line.setColor(A(170, p.foam)); line.setStrokeWidth(Math.max(2, H * 0.004f));
        for (int row = 0; row < 2; row++) {
            float y = H * (0.925f + 0.045f * row), off = ((time * BAND_SPEED[3] * H * (row == 0 ? 0.8f : 1.2f)) % sp + sp) % sp + row * sp * 0.5f;
            for (float x = off - sp; x < W + sp; x += sp) {
                rect.set(x - w / 2, y - w * 0.3f, x + w / 2, y + w * 0.3f); g.drawArc(rect, 20, 140, false, line);
                rect.set(x + w * 0.35f, y - w * 0.18f, x + w * 0.85f, y + w * 0.18f); g.drawArc(rect, 30, 120, false, line);
            }
        }
    }

    @Override public void draw(Canvas g, List<PointF> fingers) {
        if (!fingers.isEmpty()) follow(fingers.get(0).x, fingers.get(0).y);
        if (oldScenery != null) {
            float k = Math.min(1, (time - wipeBorn) / WIPE_TIME), e = k * k * (3 - 2 * k);
            world(g, oldScenery);
            float edge = W * (1 - e);
            g.save();
            g.clipRect(edge, 0, W, H);
            world(g, scenery);
            g.restore();
            fillRect(g, INK, edge - Math.max(1.5f, H * 0.003f), 0, Math.max(3, H * 0.006f), H);
        } else world(g, scenery);

        for (Bit b : bits) drawBit(g, b);
        drawGull(g);
        for (Popup p : popups) drawPopup(g, p);
        drawCaption(g);
        drawStartHint(g);
        for (PointF f : fingers) { // a soft ring under each finger
            line.setStrokeWidth(H * 0.008f);
            line.setColor(Color.argb(200, 255, 255, 255));
            g.drawCircle(f.x, f.y, H * 0.03f, line);
        }
    }

    // ---------------------------------------------------------- boats (unit space: hull about 1 long, waterline at y = 0, up is negative)
    private void drawBoat(Canvas g, Boat b, Palette p) {
        if (time < b.born) return;
        boatPose(b);
        float S = pose[3];
        curS = S;
        g.save();
        g.translate(pose[0], pose[1]);
        g.rotate(pose[2]);
        g.scale(S, S);
        ink.setStrokeWidth(b.kind == Boat.DUCK ? 0.045f : 0.03f);
        switch (b.kind) {
            case Boat.SAIL: drawSail(g, b); break;
            case Boat.TUG: drawTug(g, b, p); break;
            case Boat.STEAMER: drawSteamer(g, b, p); break;
            default: drawDuck(g, b); break;
        }
        g.restore();
    }

    private void hull(Canvas g, int fill, int band, float sternX, float sternY, float bowX, float bowY, float keelY, float bandY, float bandH) {
        Path h = path2;
        h.reset();
        h.moveTo(sternX, sternY);
        h.lineTo(bowX, bowY);
        h.cubicTo(bowX - 0.04f, 0.02f, bowX - 0.14f, keelY, bowX - 0.28f, keelY);
        h.lineTo(sternX + 0.14f, keelY);
        h.cubicTo(sternX + 0.02f, keelY - 0.02f, sternX, 0.02f, sternX, sternY);
        h.close();
        paint.setColor(fill); g.drawPath(h, paint);
        g.save();
        g.clipPath(h);
        fillRect(g, band, sternX - 0.1f, bandY, bowX - sternX + 0.2f, bandH);
        fillRect(g, Color.argb(45, 255, 255, 255), sternX - 0.1f, Math.min(sternY, bowY) - 0.05f, bowX - sternX + 0.2f, 0.09f);
        g.restore();
        g.drawPath(h, ink);
    }

    private void porthole(Canvas g, float x, float y, float r, Palette p) {
        if (p.night()) fillOval(g, A(70, p.window), x - r * 1.9f, y - r * 1.9f, r * 3.8f, r * 3.8f);
        inkOval(g, p.window, x - r, y - r, r * 2, r * 2);
        if (!p.night()) fillOval(g, Color.argb(200, 255, 255, 255), x - r * 0.55f, y - r * 0.55f, r * 0.5f, r * 0.5f);
    }

    private void drawSail(Canvas g, Boat b) {
        inkRect(g, WOOD, -0.025f, -1.12f, 0.05f, 1.0f);
        float f = (float) Math.sin(time * 6 + b.phase) * 0.035f;
        poly(path, 0.02f, -1.13f, 0.12f, -1.1f - f, 0.23f, -1.08f + f, 0.02f, -1.02f);
        inkPath(g, path, b.c2);
        path.reset(); path.moveTo(-0.06f, -0.96f); path.lineTo(-0.06f, -0.28f); path.lineTo(-0.42f, -0.28f);
        path.cubicTo(-0.32f, -0.52f, -0.2f, -0.8f, -0.06f, -0.96f); path.close();
        inkPath(g, path, b.c2);
        path.reset(); path.moveTo(0.06f, -1.06f); path.lineTo(0.06f, -0.28f); path.lineTo(0.54f, -0.28f);
        path.cubicTo(0.5f, -0.6f, 0.32f, -0.92f, 0.06f, -1.06f); path.close();
        inkPath(g, path, CREAM);
        if (!b.label.isEmpty()) label(g, b.label, 0.25f, -0.5f, 0.3f, b.c, 0.045f, curS);
        hull(g, b.c, CREAM, -0.5f, -0.16f, 0.58f, -0.2f, 0.19f, -0.11f, 0.055f);
    }

    private void drawTug(Canvas g, Boat b, Palette p) {
        inkRect(g, b.c2, 0.0f, -0.86f, 0.15f, 0.36f);
        inkRect(g, TIRE, 0.0f, -0.86f, 0.15f, 0.08f);
        inkRound(g, CREAM, -0.32f, -0.54f, 0.5f, 0.42f, 0.06f);
        inkRound(g, b.c2, -0.37f, -0.61f, 0.6f, 0.09f, 0.04f);
        porthole(g, -0.19f, -0.34f, 0.075f, p);
        porthole(g, 0.04f, -0.34f, 0.075f, p);
        hull(g, b.c, CREAM, -0.52f, -0.14f, 0.52f, -0.17f, 0.18f, -0.09f, 0.05f);
        inkOval(g, TIRE, 0.42f, -0.13f, 0.15f, 0.15f);
        fillOval(g, C(0x5A5B70), 0.465f, -0.085f, 0.06f, 0.06f);
    }

    private void drawSteamer(Canvas g, Boat b, Palette p) {
        for (float fxu : new float[] { -0.22f, 0.06f }) {
            inkRect(g, b.c2, fxu, -0.8f, 0.13f, 0.42f);
            inkRect(g, TIRE, fxu, -0.8f, 0.13f, 0.08f);
        }
        inkRound(g, CREAM, -0.42f, -0.46f, 0.74f, 0.27f, 0.05f);
        for (int i = 0; i < 4; i++) inkRound(g, p.window, -0.35f + i * 0.17f, -0.4f, 0.1f, 0.12f, 0.03f);
        hull(g, CREAM, b.c, -0.56f, -0.22f, 0.6f, -0.26f, 0.18f, -0.04f, 0.3f);
        for (int i = 0; i < 4; i++) porthole(g, -0.34f + i * 0.2f, -0.13f, 0.042f, p);
    }

    private void drawDuck(Canvas g, Boat b) {
        poly(path, -0.3f, -0.3f, -0.54f, -0.46f, -0.36f, -0.1f);
        rect.set(-0.44f, -0.38f, 0.42f, 0.12f);
        float w = ink.getStrokeWidth();
        ink.setStrokeWidth(w * 2);
        g.drawPath(path, ink); g.drawOval(rect, ink);
        ink.setStrokeWidth(w);
        paint.setColor(DUCK); g.drawPath(path, paint); g.drawOval(rect, paint);
        if (!b.label.isEmpty()) {
            inkOval(g, Color.WHITE, -0.2f, -0.33f, 0.32f, 0.32f);
            label(g, b.label, -0.04f, -0.17f, b.label.length() > 1 ? 0.15f : 0.19f, b.c, 0.05f, curS);
        } else inkOval(g, DUCK_DARK, -0.24f, -0.3f, 0.36f, 0.2f);
        g.save();
        g.rotate((float) Math.sin(time * 3 + b.phase) * 8, 0.2f, -0.36f);
        poly(path, 0.38f, -0.55f, 0.6f, -0.48f, 0.38f, -0.42f);
        inkPath(g, path, BEAK);
        inkOval(g, DUCK, 0.07f, -0.69f, 0.38f, 0.38f);
        fillOval(g, INK, 0.28f, -0.6f, 0.07f, 0.08f);
        fillOval(g, Color.WHITE, 0.295f, -0.59f, 0.025f, 0.025f);
        fillOval(g, A(120, PINK), 0.2f, -0.5f, 0.1f, 0.06f);
        g.restore();
    }

    private void drawFish(Canvas g, Jumper j) {
        fishPose(j);
        g.save();
        g.translate(pose[0], pose[1]);
        g.scale(pose[3] * j.size, j.size);
        g.rotate(pose[2]);
        ink.setStrokeWidth(0.05f);
        float wag = (float) Math.sin(time * 16) * 0.06f;
        poly(path, -0.28f, 0, -0.58f, -0.24f + wag, -0.5f, 0, -0.58f, 0.24f + wag);
        inkPath(g, path, j.c2);
        poly(path, -0.12f, -0.16f, 0.02f, -0.32f, 0.14f, -0.17f);
        inkPath(g, path, j.c2);
        path.reset(); rect.set(-0.36f, -0.2f, 0.4f, 0.2f); path.addOval(rect, Path.Direction.CW);
        paint.setColor(j.c); g.drawPath(path, paint);
        g.save();
        g.clipPath(path);
        fillRect(g, j.c2, -0.1f, -0.3f, 0.08f, 0.6f);
        fillRect(g, Color.argb(60, 255, 255, 255), -0.4f, -0.22f, 0.8f, 0.1f);
        g.restore();
        g.drawPath(path, ink);
        inkOval(g, Color.WHITE, 0.14f, -0.12f, 0.13f, 0.13f);
        fillOval(g, INK, 0.19f, -0.09f, 0.06f, 0.07f);
        arc(g, 0.24f, -0.02f, 0.1f, 0.08f, 20, 120);
        g.restore();
    }

    private final Matrix tailM = new Matrix(), flukeM = new Matrix();
    private final Path stalk = new Path(), fluke1 = new Path(), fluke2 = new Path(), whaleBody = new Path();

    private void drawWhale(Canvas g, Jumper j) {
        whalePose(j);
        g.save();
        g.translate(pose[0], pose[1]);
        g.scale(j.size, j.size);
        float sp = spout(j);
        if (sp > 0.02f) {
            float top = -0.44f - 0.42f * sp, r = 0.085f * sp;
            int water = C(0xCDEEFF);
            float sy = top + r * 0.5f, sh = -0.44f - sy + 0.02f;
            float[][] puffs = { { -0.11f - r, top + 0.03f - r, r * 2, r * 2 }, { 0.0625f - r * 1.15f, top - 0.05f - r * 1.15f, r * 2.3f, r * 2.3f },
                { 0.235f - r, top + 0.03f - r, r * 2, r * 2 }, { 0.0625f - r * 1.3f, top + 0.02f - r * 0.8f, r * 2.6f, r * 1.6f } };
            ink.setStrokeWidth(0.044f);
            rect.set(0.035f, sy, 0.09f, sy + sh); g.drawRect(rect, ink);
            for (float[] q : puffs) { rect.set(q[0], q[1], q[0] + q[2], q[1] + q[3]); g.drawOval(rect, ink); }
            paint.setColor(water);
            rect.set(0.035f, sy, 0.09f, sy + sh); g.drawRect(rect, paint);
            for (float[] q : puffs) { rect.set(q[0], q[1], q[0] + q[2], q[1] + q[3]); g.drawOval(rect, paint); }
        }
        // tail and body as one cartoon shape: thick outlines first, then the fill
        tailM.setRotate((float) Math.sin(time * 3) * 9, -0.32f, -0.08f);
        stalk.reset();
        stalk.moveTo(-0.3f, -0.02f); stalk.cubicTo(-0.42f, -0.06f, -0.5f, -0.2f, -0.5f, -0.33f);
        stalk.lineTo(-0.43f, -0.33f); stalk.cubicTo(-0.43f, -0.22f, -0.36f, -0.14f, -0.26f, -0.12f); stalk.close();
        stalk.transform(tailM);
        fluke(fluke1, -0.58f, -28f); fluke(fluke2, -0.36f, 28f);
        whaleBody.reset(); rect.set(-0.44f, -0.46f, 0.5f, 0.2f); whaleBody.addOval(rect, Path.Direction.CW);
        Path[] parts = { stalk, fluke1, fluke2, whaleBody };
        ink.setStrokeWidth(0.044f);
        for (Path pp : parts) g.drawPath(pp, ink);
        paint.setColor(WHALE);
        for (Path pp : parts) g.drawPath(pp, paint);
        ink.setStrokeWidth(0.022f);
        g.save();
        g.clipPath(whaleBody);
        fillOval(g, WHALE_LIGHT, -0.02f, -0.15f, 0.66f, 0.46f);
        fillOval(g, Color.argb(60, 255, 255, 255), -0.25f, -0.43f, 0.4f, 0.12f);
        g.restore();
        arc(g, -0.02f, -0.15f, 0.66f, 0.46f, 190, 75);
        inkOval(g, Color.WHITE, 0.25f, -0.31f, 0.1f, 0.1f);
        fillOval(g, INK, 0.285f, -0.29f, 0.05f, 0.06f);
        fillOval(g, A(140, PINK), 0.3f, -0.18f, 0.09f, 0.05f);
        fillOval(g, INK, 0.035f, -0.46f, 0.05f, 0.025f);
        g.restore();
    }

    private void fluke(Path p, float cx, float angle) {
        p.reset(); rect.set(cx - 0.12f, -0.45f, cx + 0.12f, -0.35f); p.addOval(rect, Path.Direction.CW);
        flukeM.setRotate(angle, cx, -0.4f);
        p.transform(flukeM);
        p.transform(tailM);
    }

    private void drawBit(Canvas g, Bit b) {
        if (b.age < 0) return;
        float k = b.age / b.life;
        int a = Math.max(0, Math.min(255, (int) (255 * (1 - k * k))));
        switch (b.shape) {
            case 0: {
                float r = b.size * (1 + b.grow * k);
                paint.setColor(A(a, b.c)); g.drawCircle(b.x, b.y, r, paint);
                ink.setStrokeWidth(Math.max(1.5f, H * 0.003f)); ink.setColor(A(a * 3 / 4, INK));
                g.drawCircle(b.x, b.y, r, ink);
                ink.setColor(INK);
                break;
            }
            case 1: {
                float r = b.size;
                ink.setStrokeWidth(Math.max(1.2f, r * 0.45f)); ink.setColor(A(a, INK));
                g.drawCircle(b.x, b.y, r, ink);
                ink.setColor(INK);
                paint.setColor(A(a, b.c)); g.drawCircle(b.x, b.y, r, paint);
                break;
            }
            case 2:
                starPath(path, b.x, b.y, b.size * (1 - k * 0.5f), 0.35f, b.age * 200, 4);
                paint.setColor(A(a, b.c)); g.drawPath(path, paint);
                break;
            default: {
                float r = b.size * (1 + k * 2.2f);
                line.setColor(A(a * 3 / 4, Color.WHITE)); line.setStrokeWidth(Math.max(1, H * 0.006f * (1 - k)));
                rect.set(b.x - r, b.y - r * 0.3f, b.x + r, b.y + r * 0.3f);
                g.drawOval(rect, line);
                break;
            }
        }
    }

    // ---------------------------------------------------------- the seagull (unit space, facing right)
    private void drawGull(Canvas g) {
        float G = H * 0.1f;
        g.save();
        g.translate(gullX, gullY);
        g.scale(gullFace * G, G);
        g.rotate(Math.max(-20, Math.min(20, gullVY / H * 25f)) * gullFace);
        ink.setStrokeWidth(0.05f);
        float s = (float) Math.sin(flap);
        wing(g, -s * 0.8f, C(0xD9DEE8));
        poly(path, -0.26f, -0.05f, -0.46f, -0.13f, -0.44f, 0.04f);
        inkPath(g, path, Color.WHITE);
        inkOval(g, Color.WHITE, -0.32f, -0.12f, 0.62f, 0.22f);
        poly(path, 0.38f, -0.12f, 0.56f, -0.07f, 0.38f, -0.03f);
        inkPath(g, path, BEAK);
        inkOval(g, Color.WHITE, 0.18f, -0.2f, 0.22f, 0.2f);
        fillOval(g, INK, 0.29f, -0.15f, 0.045f, 0.05f);
        wing(g, s, Color.WHITE);
        g.restore();
    }

    private void wing(Canvas g, float s, int c) {
        float tipY = -0.06f - 0.48f * s;
        path.reset();
        path.moveTo(0.08f, -0.06f);
        path.cubicTo(0.04f, -0.06f + (tipY + 0.06f) * 0.7f, -0.08f, tipY, -0.3f, tipY - 0.02f);
        path.cubicTo(-0.16f, tipY * 0.5f + 0.02f, -0.1f, -0.02f, -0.12f, -0.03f);
        path.close();
        inkPath(g, path, c);
    }

    private void drawPopup(Canvas g, Popup p) {
        float t = time - p.born;
        if (t < 0) return;
        float s = t < 0.3f ? Math.max(0.05f, easeOutBack(t / 0.3f)) : 1f;
        int a = (int) (255 * Math.max(0, Math.min(1, (1.4f - t) / 0.4f)));
        if (a <= 0) return;
        label(g, p.text, p.x, p.y - t * H * 0.05f, p.size * s, A(a, p.c), p.size * s * 0.1f, 1);
    }

    // the scene's name on a sign, when the sea changes
    private void drawCaption(Canvas g) {
        if (caption == null) return;
        float t = time - captionBorn;
        final float life = 3.2f;
        if (t < 0 || t > life) return;
        int a = (int) (255 * Math.min(1f, Math.min(t * 5f, (life - t) * 2f)));
        text.setTypeface(ROUND);
        text.setStyle(Paint.Style.FILL);
        text.setTextAlign(Paint.Align.CENTER);
        text.setTextSize(H * 0.05f);
        float w = text.measureText(caption) + H * 0.08f, h = H * 0.05f * 1.25f + H * 0.03f;
        g.save();
        g.translate(W / 2f, H * 0.12f);
        g.rotate(-2f);
        ink.setStrokeWidth(Math.max(3, H * 0.005f)); ink.setColor(A(a, INK));
        inkRound(g, A(a, CREAM), -w / 2, -h / 2, w, h, h * 0.3f);
        ink.setColor(INK);
        text.setColor(A(a, INK));
        g.drawText(caption, 0, -(text.ascent() + text.descent()) / 2, text);
        g.restore();
    }

    private void drawStartHint(Canvas g) {
        final float life = 8f;
        if (time > life || startHint.isEmpty()) return;
        int a = (int) (255 * Math.min(1f, (life - time) * 1.5f));
        text.setTypeface(UI);
        text.setStyle(Paint.Style.FILL);
        text.setTextAlign(Paint.Align.CENTER);
        text.setTextSize(Math.max(12, H * 0.03f));
        float tw = text.measureText(startHint);
        if (tw > W * 0.85f) { text.setTextSize(text.getTextSize() * W * 0.85f / tw); tw = text.measureText(startHint); }
        float h = text.getTextSize() * 1.8f;
        paint.setColor(Color.argb(a * 235 / 255, 255, 250, 240));
        g.drawRect((W - tw) / 2 - h * 0.6f, H * 0.012f, (W + tw) / 2 + h * 0.6f, H * 0.012f + h, paint);
        text.setColor(A(a, INK));
        g.drawText(startHint, W / 2f, H * 0.012f + h / 2 - (text.ascent() + text.descent()) / 2, text);
    }

    // ================================================================== menu card
    private void demo() {
        setTheme(0, false, true);
        boats.clear(); jumpers.clear();
        addBoat(Boat.SAIL, 1, W * 0.17f, "Y", 0, 0, 0, true);
        addBoat(Boat.STEAMER, 0, W * 0.4f, "", 2, 0, 0, true);
        addBoat(Boat.TUG, 1, W * 0.84f, "", 1, 0, 0, true);
        for (int i = 0; i < 3; i++) addBoat(Boat.DUCK, 2, W * (0.12f + 0.075f * i), "", 0, 0, 0, true);
        Jumper j = new Jumper();
        j.kind = Jumper.WHALE; j.lane = 2; j.x0 = W * 0.58f; j.born = time - 1.3f; j.dur = WHALE_TIME; j.size = H * 0.38f;
        jumpers.add(j);
        idleAt = 1000;
        gullX = W * 0.4f; gullY = H * 0.2f;
        for (int i = 0; i < 20; i++) update(0.03f);
    }
}
