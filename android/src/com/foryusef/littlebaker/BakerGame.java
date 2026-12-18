package com.foryusef.littlebaker;

import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.DashPathEffect;
import android.graphics.Matrix;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.PointF;
import android.graphics.RectF;
import android.graphics.Typeface;
import android.util.SparseArray;
import android.view.KeyEvent;

import com.foryusef.Game;
import com.foryusef.GameInfo;
import com.foryusef.Sound;

import java.util.ArrayList;
import java.util.List;
import java.util.Random;

/**
 * Little Baker: a first counting game on a felt board. A teddy-bear baker stands by a tray with ten spots
 * (two rows of five), and treats drop onto it one at a time while the big number counts up.
 * Touch the tray or the table: one more treat. Touch a treat: it hops and shows its number.
 * Touch the bear: he eats one (take away one). Touch the wall: the bear counts them all.
 * Ten on the tray: a party, then a countdown 10, 9, 8 ... 0.
 * Keyboard: any key one more, numbers count out that many (0 clears), space counts them all, left / down arrow eats one.
 * Same game and art as windows/Games/LittleBaker/LittleBaker.cs.
 */
public final class BakerGame implements Game {
    public static final GameInfo INFO = new GameInfo(
        "Little Baker", "Count cookies and cupcakes", Color.rgb(255, 143, 107),
        "both bottom corners to change the bakery",
        BakerGame::new,
        g -> ((BakerGame) g).demo());

    // ================================================================== art data
    static final class Theme {
        final String name; final int kind; // 0 cookies, 1 cupcakes, 2 gingerbread
        final int wall, wallDark, table, tableDark, tray, slot, trayThread;
        Theme(String name, int kind, int... c) {
            this.name = name; this.kind = kind;
            wall = c[0]; wallDark = c[1]; table = c[2]; tableDark = c[3]; tray = c[4]; slot = c[5]; trayThread = c[6];
        }
        boolean night() { return kind == 2; }
    }

    private static int C(int rgb) { return 0xFF000000 | rgb; }
    private static int A(int a, int c) { return (Math.max(0, Math.min(255, a)) << 24) | (c & 0xFFFFFF); }

    static final Theme[] THEMES = {
        new Theme("Cookie Kitchen", 0, C(0xA8D8C0), C(0x98CDB3), C(0xE0565B), C(0xC24449), C(0x9DB3C9), C(0x88A0B9), C(0xFFF6DF)),
        new Theme("Cupcake Party", 1, C(0xF9CCD8), C(0xF3B7C8), C(0xF7D56A), C(0xEDBF45), C(0xBFA8EC), C(0xAB92E0), C(0xFFFFFF)),
        new Theme("Snowy Night", 2, C(0x2F3B6E), C(0x283363), C(0xA36A40), C(0x8A5533), C(0xF2E6CC), C(0xE3D2B0), C(0xC29A6B)),
    };

    // one color per number, the same everywhere: 1 red, 2 orange, 3 yellow ... (0 is gray)
    private static final int[] NUM_COLORS = { C(0xE84A5F), C(0xFF8C42), C(0xFFC22E), C(0x5DBB4A), C(0x22B8A8), C(0x3A86FF), C(0x7B6CF6), C(0xE85AAE), C(0xFF6F59), C(0xA94FD8) };
    private static final int CREAM = C(0xFFF6DF), DARK = C(0x3A2A24), FUR = C(0xC98A4B), FUR_LIGHT = C(0xF2D2A0), PINK = C(0xFF8FA3), WHITE = C(0xFFFDF7), NONE = 0;
    private static final float DROP_TIME = 0.5f, ADD_EVERY = 0.45f, COUNT_EVERY = 0.55f, WIPE_TIME = 1.2f, THEME_SECONDS = 240f;
    private static final Typeface ROUND = Typeface.create("sans-serif-black", Typeface.NORMAL);
    private static final Typeface UI = Typeface.create("sans-serif", Typeface.BOLD);

    static final class Treat { int variant; float born, hop = -100; }
    static final class Flyer { int variant, mode; float x, y, tx, ty, born, dur; } // 0 eaten, 1 off after ten, 2 poof
    static final class Bit { int shape; float x, y, vx, vy, age, life, size, rot, spin; int c; } // 0 puff, 1 confetti, 2 sparkle, 3 crumb
    static final class Popup { String text; float x, y, born, size; int c; }

    static final class Scenery {
        Theme t; Bitmap back; final Bitmap[] treats = new Bitmap[3];
        void recycle() {
            if (back != null) back.recycle();
            for (Bitmap b : treats) if (b != null) b.recycle();
        }
    }

    // ================================================================== state
    private int W, H;
    private float time;
    private final Sound sound;
    private String startHint = "";
    private final Random rnd = new Random();
    private final Random fx = new Random();

    private final ArrayList<Treat> treats = new ArrayList<>();
    private final ArrayList<Flyer> flyers = new ArrayList<>();
    private final ArrayList<Bit> bits = new ArrayList<>();
    private final ArrayList<Popup> popups = new ArrayList<>();
    private Scenery scenery, oldScenery;
    private int theme, target;
    private float themeSince, wipeBorn = -100, nextAdd, lastInput, lastEat = -100;
    private String caption; private float captionBorn = -100;

    private int countIdx = -1, countN; private float nextCount;
    private boolean locked; private float clearAt = -1;
    private int shown = -1; private float shownBorn = -100; private boolean shownBig;
    private final SparseArray<Bitmap> numerals = new SparseArray<>();

    private float cell, pad, trayX, trayY, trayW, trayH, tableY, B, bearX, bearFeet, numX, numY, numH;
    private Bitmap bearBody, bearArm; private float bearOX, bearOY, armOX, armOY;
    private float armL = 28, armR = -28, cheerFrom = -100, cheerUntil = -100, chompUntil = -100, reachUntil = -100, nodAt = -100;
    private float trailX, trailY;

    private final Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint pen = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint stitch = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint text = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint bmpPaint = new Paint(Paint.FILTER_BITMAP_FLAG);
    private final RectF rect = new RectF();
    private final Path path = new Path();

    private BakerGame(int w, int h, Sound sound) {
        this.sound = sound;
        theme = rnd.nextInt(THEMES.length);
        pen.setStyle(Paint.Style.STROKE); pen.setStrokeJoin(Paint.Join.ROUND); pen.setStrokeCap(Paint.Cap.ROUND);
        stitch.setStyle(Paint.Style.STROKE); stitch.setStrokeJoin(Paint.Join.ROUND); stitch.setStrokeCap(Paint.Cap.ROUND);
        text.setTypeface(ROUND);
        resize(w, h);
    }

    // ================================================================== Game
    @Override public void resize(int w, int h) {
        W = Math.max(1, w); H = Math.max(1, h);
        layout();
        if (bearBody != null) bearBody.recycle();
        if (bearArm != null) bearArm.recycle();
        buildBear();
        for (int i = 0; i < numerals.size(); i++) numerals.valueAt(i).recycle();
        numerals.clear();
        if (scenery != null) scenery.recycle();
        if (oldScenery != null) { oldScenery.recycle(); oldScenery = null; }
        scenery = build(THEMES[theme]);
        flyers.clear(); bits.clear(); popups.clear();
    }

    private void layout() {
        cell = Math.min(W * 0.105f, H * 0.19f);
        pad = cell * 0.18f;
        trayW = cell * 5 + pad * 2; trayH = cell * 2 + pad * 2;
        float cx = W * 0.56f;
        trayX = cx - trayW / 2; trayY = H * 0.9f - trayH;
        tableY = H * 0.78f;
        float avail = trayX - W * 0.03f;
        B = Math.min(H * 0.5f, avail / 0.75f);
        bearX = (W * 0.015f + trayX) / 2; bearFeet = H * 0.93f;
        numX = cx; numY = trayY * 0.5f; numH = Math.min(trayY * 0.7f, H * 0.3f);
    }

    private float slotX(int i) { return trayX + pad + cell * (i % 5 + 0.5f); }
    private float slotY(int i) { return trayY + pad + cell * (i / 5 + 0.5f); }
    private float mouthY() { return bearFeet - 0.69f * B; }

    @Override public void setStartHint(String hint) { startHint = hint == null ? "" : hint; }
    @Override public void start() { tune(new int[] { 0, 1, 2, 3, 4 }, 0.16f, 0.4f, 0); cheerFrom = time; cheerUntil = time + 0.9f; }
    @Override public void parentNext() { setTheme(theme + 1, true, false); }

    @Override public void touchDown(float x, float y) {
        lastInput = time;
        trail(x, y, true);
        for (int i = treats.size() - 1; i >= 0; i--)
            if (Math.abs(x - slotX(i)) < cell * 0.5f && Math.abs(y - slotY(i)) < cell * 0.5f) { hopOne(i, true); return; }
        if (Math.abs(x - bearX) < B * 0.38f && y > bearFeet - B * 1.35f && y < bearFeet + B * 0.05f) { eat(); return; }
        if (y < trayY - cell * 0.1f) { countAlong(); return; }
        more();
    }

    @Override public void touchDrag(float x, float y) { trail(x, y, false); }

    private void trail(float x, float y, boolean always) {
        float dx = x - trailX, dy = y - trailY;
        if (!always && dx * dx + dy * dy < H * H * 0.0009f) return;
        trailX = x; trailY = y;
        Bit b = bit(2, x, y, (fx.nextFloat() - 0.5f) * H * 0.1f, H * 0.05f, H * 0.012f, 0.7f, NUM_COLORS[fx.nextInt(10)]);
        b.age = 0;
    }

    @Override public void key(int code) {
        lastInput = time;
        if (code >= KeyEvent.KEYCODE_0 && code <= KeyEvent.KEYCODE_9) countOut(code - KeyEvent.KEYCODE_0);
        else if (code >= KeyEvent.KEYCODE_NUMPAD_0 && code <= KeyEvent.KEYCODE_NUMPAD_9) countOut(code - KeyEvent.KEYCODE_NUMPAD_0);
        else if (code == KeyEvent.KEYCODE_SPACE || code == KeyEvent.KEYCODE_ENTER) countAlong();
        else if (code == KeyEvent.KEYCODE_DPAD_LEFT || code == KeyEvent.KEYCODE_DPAD_DOWN) eat();
        else if (!KeyEvent.isModifierKey(code)) more();
    }

    // ================================================================== counting
    private void more() {
        if (locked) { twinkle(); return; }
        if (target < 10) target++;
        if (treats.size() == target - 1 && time > nextAdd) nextAdd = time; // nothing waiting: drop it right away
    }

    // the tray is cleared, then exactly n treats are counted out (0: just the empty tray and a big 0)
    private void countOut(int n) {
        if (locked) { twinkle(); return; }
        countIdx = -1;
        poof();
        target = n;
        nextAdd = time + 0.45f;
        if (n == 0) { setShown(0, true); sound.play(0, 0.05f, 0.3f); }
    }

    private void countAlong() {
        if (locked || countIdx >= 0) { twinkle(); return; }
        if (treats.isEmpty() || treats.size() < target) { more(); return; }
        countIdx = 0; countN = treats.size(); nextCount = time + 0.15f;
    }

    private void eat() {
        if (locked) { twinkle(); return; }
        if (time - lastEat < 0.4f) return;
        if (treats.isEmpty()) {
            cheerFrom = time; cheerUntil = time + 0.5f;
            sound.play(2, 0, 0.3f);
            return;
        }
        lastEat = time;
        countIdx = -1;
        int i = treats.size() - 1;
        Flyer f = new Flyer();
        f.variant = treats.get(i).variant; f.mode = 0; f.x = slotX(i); f.y = slotY(i); f.tx = bearX; f.ty = mouthY(); f.born = time; f.dur = 0.55f;
        flyers.add(f);
        treats.remove(i);
        target = Math.max(treats.size(), target - 1);
        reachUntil = time + 0.5f;
        setShown(treats.size(), false);
        sound.play(treats.size(), 0, 0.35f);
    }

    private void addTreat() {
        int k = treats.size(); // its spot on the tray, 0..9
        Treat t = new Treat();
        t.variant = rnd.nextInt(3); t.born = time;
        treats.add(t);
        nodAt = time + DROP_TIME * 0.6f;
        popup(String.valueOf(k + 1), slotX(k), slotY(k), time + DROP_TIME * 0.6f, NUM_COLORS[k]);
        setShown(k + 1, false);
        sound.play(k, DROP_TIME * 0.6f, 0.5f);
        if (k == 9) party();
    }

    private void popup(String s, float x, float y, float born, int c) {
        Popup p = new Popup();
        p.text = s; p.x = x; p.y = y; p.born = born; p.size = cell * 0.46f; p.c = c;
        popups.add(p);
    }

    private void hopOne(int i, boolean withSound) {
        Treat t = treats.get(i);
        if (time - t.hop < 0.3f) return;
        t.hop = time;
        popup(String.valueOf(i + 1), slotX(i), slotY(i) - cell * 0.12f, time, NUM_COLORS[i]);
        if (withSound) sound.play(i, 0, 0.5f);
    }

    // ten! confetti, every treat hops in a wave, the bear cheers; then they go off one by one, counting down
    private void party() {
        locked = true;
        countIdx = -1;
        float d = DROP_TIME * 0.6f + 0.25f;
        for (int i = 0; i < 10; i++) sound.play(i, d + i * 0.07f, 0.32f);
        tune(new int[] { 7, 9, 11, 9, 11 }, 0.12f, 0.45f, d + 0.85f);
        for (int i = 0; i < treats.size(); i++) treats.get(i).hop = time + d + i * 0.07f;
        cheerFrom = time + d; cheerUntil = time + d + 2.2f;
        setShown(10, true);
        shownBorn = time + d * 0.4f;
        for (int i = 0; i < 90; i++) {
            double a = -Math.PI / 2 + (fx.nextDouble() - 0.5) * 2.4;
            float sp = H * (0.6f + 0.9f * fx.nextFloat()), x = numX + (fx.nextFloat() - 0.5f) * trayW * 0.6f;
            Bit b = bit(1, x, trayY + trayH * 0.3f, (float) Math.cos(a) * sp * 0.7f, (float) Math.sin(a) * sp, H * (0.012f + 0.01f * fx.nextFloat()), 2.6f, NUM_COLORS[fx.nextInt(10)]);
            b.age = -d; b.rot = fx.nextFloat() * 360; b.spin = (fx.nextFloat() - 0.5f) * 900;
        }
        clearAt = time + d + 2.6f;
    }

    // the tray empties at once (a number key): each treat goes poof
    private void poof() {
        for (int i = 0; i < treats.size(); i++) {
            Flyer f = new Flyer();
            f.variant = treats.get(i).variant; f.mode = 2; f.x = slotX(i); f.y = slotY(i); f.born = time; f.dur = 0.25f;
            flyers.add(f);
            puff(f.x, f.y, cell * 0.4f, 5, CREAM);
        }
        if (!treats.isEmpty()) sound.play(9, 0, 0.25f);
        treats.clear();
    }

    // something nice for a touch while the bear is busy, so nothing is ever ignored
    private void twinkle() {
        sparkles(trayX + trayW * fx.nextFloat(), trayY + trayH * fx.nextFloat(), cell * 0.3f, 6);
        sound.play(5 + fx.nextInt(7), 0, 0.2f);
    }

    private void setShown(int n, boolean big) { shown = n; shownBorn = time; shownBig = big; }

    private void tune(int[] steps, float spacing, float gain, float delay) { for (int i = 0; i < steps.length; i++) sound.play(steps[i], delay + i * spacing, gain); }

    // ================================================================== effects
    private Bit bit(int shape, float x, float y, float vx, float vy, float size, float life, int c) {
        Bit b = new Bit();
        b.shape = shape; b.x = x; b.y = y; b.vx = vx; b.vy = vy; b.size = size; b.life = life; b.c = c;
        bits.add(b);
        return b;
    }

    private void puff(float x, float y, float s, int n, int c) {
        for (int i = 0; i < n; i++) {
            double a = fx.nextDouble() * Math.PI * 2;
            float sp = s * (1.2f + 1.5f * fx.nextFloat());
            bit(0, x, y, (float) Math.cos(a) * sp, (float) Math.sin(a) * sp - s, s * (0.18f + 0.12f * fx.nextFloat()), 0.6f, c);
        }
    }

    private void sparkles(float x, float y, float s, int n) {
        for (int i = 0; i < n; i++) {
            double a = i * Math.PI * 2 / n + fx.nextDouble() * 0.4;
            bit(2, x, y, (float) Math.cos(a) * s * 2.4f, (float) Math.sin(a) * s * 2.4f, s * 0.22f, 0.7f, i % 2 == 0 ? C(0xFFD23F) : WHITE);
        }
    }

    private void crumbs(float x, float y, float s, int c) {
        for (int i = 0; i < 8; i++) {
            double a = -Math.PI / 2 + (fx.nextDouble() - 0.5) * 2.6;
            float sp = s * (2f + 2.5f * fx.nextFloat());
            bit(3, x, y, (float) Math.cos(a) * sp, (float) Math.sin(a) * sp, s * (0.07f + 0.05f * fx.nextFloat()), 0.8f, c);
        }
    }

    private static int treatColor(int kind) { return kind == 0 ? C(0xD9A05B) : kind == 1 ? C(0xFF8FB8) : C(0xC47A3F); }

    // ================================================================== update
    @Override public void update(float dt) {
        time += dt;
        if (time - themeSince > THEME_SECONDS) setTheme(theme + 1, true, false);

        if (!locked && treats.size() < target && time >= nextAdd) { addTreat(); nextAdd = time + ADD_EVERY; }

        // counting along: one treat after another
        if (countIdx >= 0 && time >= nextCount) {
            if (countIdx < Math.min(countN, treats.size())) {
                hopOne(countIdx, true);
                setShown(countIdx + 1, false);
                countIdx++;
                nextCount = time + COUNT_EVERY;
            } else {
                countIdx = -1;
                setShown(treats.size(), true);
                tune(new int[] { Math.max(0, treats.size() - 1), 7, 9 }, 0.1f, 0.4f, 0);
                cheerFrom = time; cheerUntil = time + 1.1f;
            }
        }

        // after the party: off they go, one by one, counting down
        if (clearAt >= 0 && time >= clearAt) {
            if (!treats.isEmpty()) {
                int i = treats.size() - 1;
                Flyer f = new Flyer();
                f.variant = treats.get(i).variant; f.mode = 1; f.x = slotX(i); f.y = slotY(i); f.born = time; f.dur = 0.7f;
                flyers.add(f);
                treats.remove(i);
                sound.play(i, 0, 0.4f);
                setShown(i, i == 0);
                clearAt = time + 0.42f;
            } else { clearAt = -1; locked = false; target = 0; nextAdd = time + 0.6f; }
        }

        for (int i = flyers.size() - 1; i >= 0; i--) {
            Flyer f = flyers.get(i);
            if ((time - f.born) / f.dur < 1) continue;
            if (f.mode == 0) {
                chompUntil = time + 0.75f;
                crumbs(f.tx, f.ty, B * 0.12f, treatColor(THEMES[theme].kind));
                sound.play(1, 0.05f, 0.3f); sound.play(0, 0.3f, 0.3f);
            } else if (f.mode == 1) sparkles(f.x, f.y - H * 0.5f, cell * 0.35f, 8);
            flyers.remove(i);
        }

        for (int i = bits.size() - 1; i >= 0; i--) {
            Bit b = bits.get(i);
            b.age += dt;
            if (b.age >= b.life) { bits.remove(i); continue; }
            if (b.age < 0) continue;
            b.x += b.vx * dt; b.y += b.vy * dt;
            switch (b.shape) {
                case 0: b.vx *= 1 - dt * 3; b.vy *= 1 - dt * 3; break;
                case 1: b.vy = Math.min(b.vy + H * 1.6f * dt, H * 0.25f); b.vx *= 1 - dt * 1.5f; b.rot += b.spin * dt; b.x += (float) Math.sin(b.age * 6 + b.spin) * H * 0.1f * dt; break;
                case 2: b.vx *= 1 - dt * 2.5f; b.vy *= 1 - dt * 2.5f; break;
                default: b.vy += H * 2f * dt; break;
            }
        }
        while (bits.size() > 400) bits.remove(0);
        for (int i = popups.size() - 1; i >= 0; i--) if (time - popups.get(i).born > 1.3f) popups.remove(i);

        // the bear's arms ease toward what he is doing
        float tl = 28, tr = -28;
        if (time >= cheerFrom && time < cheerUntil) { float w = (float) Math.sin(time * 12) * 12; tl = 150 + w; tr = -150 - w; }
        else if (time < reachUntil) tr = -95;
        else if (time - lastInput > 12 && (time - lastInput) % 9 < 2.2f) tr = -150 + (float) Math.sin(time * 9) * 22; // waves hello when nobody plays
        armL += (tl - armL) * Math.min(1, dt * 12);
        armR += (tr - armR) * Math.min(1, dt * 12);

        if (oldScenery != null && time - wipeBorn > WIPE_TIME) { oldScenery.recycle(); oldScenery = null; }
    }

    // ================================================================== scenes
    private void setTheme(int t, boolean announce, boolean instant) {
        t = ((t % THEMES.length) + THEMES.length) % THEMES.length;
        themeSince = time;
        if (t == theme) return;
        theme = t;
        if (oldScenery != null) oldScenery.recycle();
        oldScenery = null;
        if (instant) { scenery.recycle(); scenery = build(THEMES[t]); return; }
        oldScenery = scenery;
        scenery = build(THEMES[t]);
        wipeBorn = time;
        if (announce) { caption = THEMES[t].name; captionBorn = time; tune(new int[] { 4, 2, 0, 2, 4, 7 }, 0.1f, 0.4f, 0); }
    }

    private Scenery build(Theme t) {
        Scenery s = new Scenery();
        s.t = t;
        Random r = new Random(500 + t.kind);
        s.back = Bitmap.createBitmap(W, H, Bitmap.Config.ARGB_8888);
        Canvas g = new Canvas(s.back);
        fill(g, t.wall); g.drawRect(0, 0, W, H, paint);
        wallpaper(g, t, r);
        if (t.kind == 0) { window(g, t, r); shelf(g, r); }
        else if (t.kind == 1) { bunting(g, -W * 0.02f, W * 0.36f, r, false); bunting(g, W * 0.72f, W * 1.02f, r, false); balloons(g, r); }
        else { window(g, t, r); bunting(g, -W * 0.02f, W * 0.36f, r, true); snowflakes(g, r); }
        tableAndTray(g, t, r);
        fuzz(s.back, 11 + t.kind, 0.12f);
        for (int v = 0; v < 3; v++) s.treats[v] = treatSprite(t.kind, v);
        return s;
    }

    // ---------------------------------------------------------- felt helpers
    private static final int NT = 256;
    private static float[] noise;

    // smooth mottled noise, 256 x 256, tiles seamlessly
    private static float[] noise() {
        if (noise != null) return noise;
        Random r = new Random(77);
        final int G = 32;
        float[] grid = new float[G * G];
        for (int i = 0; i < grid.length; i++) grid[i] = r.nextFloat();
        float[] t = new float[NT * NT];
        for (int y = 0; y < NT; y++)
            for (int x = 0; x < NT; x++) {
                float gx = x * G / (float) NT, gy = y * G / (float) NT;
                int ix = (int) gx, iy = (int) gy;
                float u = gx - ix, v = gy - iy;
                u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v);
                float a = grid[iy * G + ix], b = grid[iy * G + (ix + 1) % G], c = grid[((iy + 1) % G) * G + ix], d = grid[((iy + 1) % G) * G + (ix + 1) % G];
                t[y * NT + x] = (a + (b - a) * u) * (1 - v) + (c + (d - c) * u) * v;
            }
        noise = t;
        return t;
    }

    private static int hash(int x, int y) {
        int h = x * 374761393 + y * 668265263;
        h = (h ^ (h >>> 13)) * 1274126177;
        return h ^ (h >>> 16);
    }

    // makes everything already drawn on a layer look like felt: a soft mottle plus a fine fuzz
    private static void fuzz(Bitmap b, int seed, float amt) {
        float[] nz = noise();
        int w = b.getWidth(), h = b.getHeight(), ox = (seed * 37) & 255, oy = (seed * 91) & 255;
        int[] row = new int[w];
        for (int y = 0; y < h; y++) {
            b.getPixels(row, 0, w, 0, y, w, 1);
            int nrow = ((y + oy) & 255) * NT;
            for (int x = 0; x < w; x++) {
                int v = row[x], a = v >>> 24;
                if (a == 0) continue;
                float n = nz[nrow + ((x + ox) & 255)] - 0.5f, m = (hash(x + seed * 131, y) & 255) / 255f - 0.5f;
                float k = 1 + amt * (n * 0.9f + m * 0.7f);
                int rr = Math.min(255, Math.max(0, (int) (((v >> 16) & 255) * k)));
                int gg = Math.min(255, Math.max(0, (int) (((v >> 8) & 255) * k)));
                int bb = Math.min(255, Math.max(0, (int) ((v & 255) * k)));
                row[x] = (a << 24) | (rr << 16) | (gg << 8) | bb;
            }
            b.setPixels(row, 0, w, 0, y, w, 1);
        }
    }

    // a closed, smooth outline through the points { x0, y0, x1, y1, ... } (a cardinal spline)
    private static Path curve(float[] pts, float tension) {
        Path p = new Path();
        int n = pts.length / 2;
        p.moveTo(pts[0], pts[1]);
        for (int i = 0; i < n; i++) {
            int i0 = (i - 1 + n) % n, i2 = (i + 1) % n, i3 = (i + 2) % n;
            float x0 = pts[i0 * 2], y0 = pts[i0 * 2 + 1], x1 = pts[i * 2], y1 = pts[i * 2 + 1], x2 = pts[i2 * 2], y2 = pts[i2 * 2 + 1], x3 = pts[i3 * 2], y3 = pts[i3 * 2 + 1];
            p.cubicTo(x1 + (x2 - x0) * tension / 3, y1 + (y2 - y0) * tension / 3, x2 - (x3 - x1) * tension / 3, y2 - (y3 - y1) * tension / 3, x2, y2);
        }
        p.close();
        return p;
    }

    // the same outline moved inward by d (for the stitching)
    private static float[] inset(float[] pts, float d) {
        int n = pts.length / 2;
        float area = 0;
        for (int i = 0; i < n; i++) { int j = (i + 1) % n; area += pts[i * 2] * pts[j * 2 + 1] - pts[j * 2] * pts[i * 2 + 1]; }
        float s = area > 0 ? 1 : -1;
        float[] o = new float[pts.length];
        for (int i = 0; i < n; i++) {
            int a = (i - 1 + n) % n, b = (i + 1) % n;
            float tx = pts[b * 2] - pts[a * 2], ty = pts[b * 2 + 1] - pts[a * 2 + 1], l = (float) Math.sqrt(tx * tx + ty * ty);
            if (l < 1e-6f) { o[i * 2] = pts[i * 2]; o[i * 2 + 1] = pts[i * 2 + 1]; continue; }
            o[i * 2] = pts[i * 2] - ty / l * d * s;
            o[i * 2 + 1] = pts[i * 2 + 1] + tx / l * d * s;
        }
        return o;
    }

    // a hand-cut ellipse
    private static float[] blob(float cx, float cy, float rx, float ry, int n, float jit, Random r) {
        float[] o = new float[n * 2];
        for (int i = 0; i < n; i++) {
            double a = -Math.PI / 2 + i * Math.PI * 2 / n;
            float k = 1 + (float) (r.nextDouble() - 0.5) * 2 * jit;
            o[i * 2] = cx + (float) Math.cos(a) * rx * k;
            o[i * 2 + 1] = cy + (float) Math.sin(a) * ry * k;
        }
        return o;
    }

    // a hand-cut rounded rectangle
    private static float[] roundPts(float x, float y, float w, float h, float rad, float jit, Random r) {
        rad = Math.min(rad, Math.min(w, h) / 2);
        float[][] cs = { { x + rad, y + rad, 180f }, { x + w - rad, y + rad, 270f }, { x + w - rad, y + h - rad, 0f }, { x + rad, y + h - rad, 90f } };
        float[] o = new float[16 * 2];
        int k = 0;
        for (int c = 0; c < 4; c++) {
            for (int s = 0; s <= 2; s++) {
                double a = (cs[c][2] + s * 45) * Math.PI / 180;
                float j = 1 + (float) (r.nextDouble() - 0.5) * 2 * jit;
                o[k++] = cs[c][0] + (float) Math.cos(a) * rad * j;
                o[k++] = cs[c][1] + (float) Math.sin(a) * rad * j;
            }
            float[] nc = cs[(c + 1) % 4];
            double a2 = nc[2] * Math.PI / 180, a1 = (cs[c][2] + 90) * Math.PI / 180;
            float e1x = cs[c][0] + (float) Math.cos(a1) * rad, e1y = cs[c][1] + (float) Math.sin(a1) * rad;
            float e2x = nc[0] + (float) Math.cos(a2) * rad, e2y = nc[1] + (float) Math.sin(a2) * rad;
            float jj = (float) (r.nextDouble() - 0.5) * 2 * jit * rad;
            o[k++] = (e1x + e2x) / 2 + jj;
            o[k++] = (e1y + e2y) / 2 + jj;
        }
        return o;
    }

    private static float[] pts(float... xy) { return xy; }

    private void fill(Canvas g, int c) { paint.setStyle(Paint.Style.FILL); paint.setColor(c); }

    // a felt piece: soft shadow, the fill, and a dashed stitch just inside the edge
    private void felt(Canvas g, float[] pts, float tension, int fill, int thread, float inset, float stitchW, float shadow) {
        piece(g, pts, tension, fill, shadow);
        if (Color.alpha(thread) > 0 && inset > 0) seam(g, pts, tension, thread, inset, stitchW);
    }

    private void piece(Canvas g, float[] pts, float tension, int fill, float shadow) {
        Path p = curve(pts, tension);
        if (shadow > 0) shadow(g, p, shadow);
        fill(g, fill);
        g.drawPath(p, paint);
    }

    private void seam(Canvas g, float[] pts, float tension, int thread, float inset, float width) {
        stitchStyle(thread, width);
        g.drawPath(curve(inset(pts, inset), tension), stitch);
    }

    private void stitchStyle(int thread, float width) {
        stitch.setColor(thread);
        stitch.setStrokeWidth(width);
        stitch.setPathEffect(new DashPathEffect(new float[] { width * 1.4f, width * 2.5f }, 0));
    }

    private void shadow(Canvas g, Path p, float d) {
        g.save();
        g.translate(d * 0.35f, d * 0.6f);
        fill(g, Color.argb(34, 40, 20, 30)); g.drawPath(p, paint);
        g.translate(d * 0.4f, d * 0.5f);
        fill(g, Color.argb(30, 40, 20, 30)); g.drawPath(p, paint);
        g.restore();
    }

    private void stitchLine(Canvas g, int thread, float width, float x0, float y0, float x1, float y1) {
        stitchStyle(thread, width);
        g.drawLine(x0, y0, x1, y1, stitch);
    }

    private static void starPath(Path p, float cx, float cy, float r, float inner, float rotDeg, int points) {
        p.reset();
        for (int i = 0; i < points * 2; i++) {
            double a = (rotDeg - 90) * Math.PI / 180 + i * Math.PI / points;
            float rr = i % 2 == 0 ? r : r * inner;
            float x = cx + (float) Math.cos(a) * rr, y = cy + (float) Math.sin(a) * rr;
            if (i == 0) p.moveTo(x, y); else p.lineTo(x, y);
        }
        p.close();
    }

    private void oval(Canvas g, int c, float x, float y, float w, float h) { fill(g, c); rect.set(x, y, x + w, y + h); g.drawOval(rect, paint); }
    private void box(Canvas g, int c, float x, float y, float w, float h) { fill(g, c); g.drawRect(x, y, x + w, y + h, paint); }
    private void line(Canvas g, int c, float w, float x0, float y0, float x1, float y1) { pen.setColor(c); pen.setStrokeWidth(w); g.drawLine(x0, y0, x1, y1, pen); }
    private void arc(Canvas g, float x, float y, float w, float h, float start, float sweep) { rect.set(x, y, x + w, y + h); g.drawArc(rect, start, sweep, false, pen); }
    private void bezier(Canvas g, float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3) {
        path.reset(); path.moveTo(x0, y0); path.cubicTo(x1, y1, x2, y2, x3, y3); g.drawPath(path, pen);
    }

    // ---------------------------------------------------------- the room
    private void wallpaper(Canvas g, Theme t, Random r) {
        if (t.kind == 0) {
            for (float x = 0; x < W; x += H * 0.1f) box(g, t.wallDark, x, 0, H * 0.045f, tableY);
        } else if (t.kind == 1) {
            float step = H * 0.09f, rr = H * 0.014f;
            fill(g, t.wallDark);
            for (int j = 0; j * step < tableY + step; j++)
                for (float x = (j % 2) * step / 2; x < W + step; x += step) g.drawCircle(x, j * step, rr, paint);
        } else {
            fill(g, A(60, WHITE));
            for (int i = 0; i < 90; i++) g.drawCircle((float) r.nextDouble() * W, (float) r.nextDouble() * tableY, H * 0.004f, paint);
        }
    }

    private void window(Canvas g, Theme t, Random r) {
        float h = H * 0.3f, w = Math.min(W * 0.16f, h * 1.05f), x0 = W * 0.875f - w / 2, y0 = H * 0.07f, fw = h * 0.07f;
        boolean night = t.night();
        int frame = C(0xF7EEDC), thread = C(0xC9A77A), curtain = night ? C(0x5B67B0) : C(0xE0565B);
        felt(g, roundPts(x0 - w * 0.22f, y0 - h * 0.08f, w * 1.44f, h * 0.045f, h * 0.02f, 0, r), 0.5f, C(0x9A6A43), C(0xD8B48A), h * 0.012f, h * 0.007f, h * 0.02f);
        felt(g, pts(x0 - w * 0.2f, y0 - h * 0.04f, x0 + w * 0.05f, y0 - h * 0.04f, x0 + w * 0.08f, y0 + h * 0.5f, x0 - w * 0.02f, y0 + h * 1.02f, x0 - w * 0.22f, y0 + h * 1.02f, x0 - w * 0.18f, y0 + h * 0.5f),
            0.3f, curtain, A(180, WHITE), h * 0.03f, h * 0.008f, h * 0.025f);
        felt(g, pts(x0 + w * 0.95f, y0 - h * 0.04f, x0 + w * 1.2f, y0 - h * 0.04f, x0 + w * 1.18f, y0 + h * 0.5f, x0 + w * 1.22f, y0 + h * 1.02f, x0 + w * 1.02f, y0 + h * 1.02f, x0 + w * 0.92f, y0 + h * 0.5f),
            0.3f, curtain, A(180, WHITE), h * 0.03f, h * 0.008f, h * 0.025f);
        felt(g, roundPts(x0, y0, w, h, h * 0.05f, 0.01f, r), 0.5f, frame, thread, h * 0.025f, h * 0.008f, h * 0.025f);
        float gx = x0 + fw, gy = y0 + fw, gw = w - fw * 2, gh = h - fw * 2;
        box(g, night ? C(0x1A2250) : C(0x9ED8F5), gx, gy, gw, gh);
        g.save();
        g.clipRect(gx, gy, gx + gw, gy + gh);
        if (night) {
            float mr = gh * 0.17f, mx = gx + gw * 0.3f, my = gy + gh * 0.28f;
            felt(g, blob(mx, my, mr, mr, 14, 0.02f, r), 0.5f, C(0xFFE58A), C(0xFFF6CF), mr * 0.12f, mr * 0.05f, 0);
            piece(g, blob(mx + mr * 0.5f, my - mr * 0.25f, mr * 0.85f, mr * 0.85f, 14, 0.02f, r), 0.5f, C(0x1A2250), 0);
            fill(g, C(0xFFE58A));
            for (int i = 0; i < 6; i++) {
                float sx = gx + gw * (0.15f + 0.75f * (float) r.nextDouble()), sy = gy + gh * (0.1f + 0.5f * (float) r.nextDouble());
                if (Math.abs(sx - mx) < mr * 1.4f && Math.abs(sy - my) < mr * 1.4f) continue;
                starPath(path, sx, sy, gh * 0.04f, 0.45f, (float) r.nextDouble() * 50, 5);
                g.drawPath(path, paint);
            }
            piece(g, blob(gx + gw * 0.5f, gy + gh * 1.02f, gw * 0.7f, gh * 0.2f, 12, 0.05f, r), 0.5f, WHITE, 0); // snow outside
        } else {
            float sr = gh * 0.15f, sx = gx + gw * 0.3f, sy = gy + gh * 0.3f;
            fill(g, C(0xFFC93C));
            for (int i = 0; i < 8; i++) {
                double a = i * Math.PI / 4;
                g.drawCircle(sx + (float) Math.cos(a) * sr * 1.5f, sy + (float) Math.sin(a) * sr * 1.5f, sr * 0.22f, paint);
            }
            felt(g, blob(sx, sy, sr, sr, 14, 0.03f, r), 0.5f, C(0xFFD23F), C(0xFFF1B0), sr * 0.14f, sr * 0.06f, 0);
            piece(g, blob(gx + gw * 0.72f, gy + gh * 0.62f, gw * 0.26f, gh * 0.09f, 10, 0.12f, r), 0.6f, WHITE, 0);
            piece(g, blob(gx + gw * 0.66f, gy + gh * 0.55f, gw * 0.14f, gh * 0.09f, 10, 0.1f, r), 0.6f, WHITE, 0);
            piece(g, blob(gx + gw * 0.5f, gy + gh * 1.05f, gw * 0.8f, gh * 0.25f, 12, 0.05f, r), 0.5f, C(0x7BC86C), 0); // a green hill outside
        }
        g.restore();
        box(g, frame, gx + gw / 2 - fw * 0.35f, gy, fw * 0.7f, gh);
        box(g, frame, gx, gy + gh / 2 - fw * 0.35f, gw, fw * 0.7f);
        felt(g, roundPts(x0 - w * 0.06f, y0 + h - h * 0.02f, w * 1.12f, h * 0.07f, h * 0.025f, 0.01f, r), 0.5f, frame, thread, h * 0.018f, h * 0.007f, h * 0.02f);
        if (night) piece(g, blob(x0 + w * 0.5f, y0 + h - h * 0.025f, w * 0.5f, h * 0.035f, 10, 0.1f, r), 0.6f, WHITE, 0);
    }

    // a shelf with three cookie jars (the kitchen), up in the corner over the bear
    private void shelf(Canvas g, Random r) {
        float jh = H * 0.085f, jw = H * 0.07f, py = H * 0.2f, px = W * 0.02f, pw = Math.max(W * 0.2f, jw * 4.2f);
        int[] lids = { C(0xE84A5F), C(0xFFC22E), C(0x22B8A8) };
        for (int i = 0; i < 3; i++) {
            float jx = px + pw * (0.2f + 0.3f * i) - jw / 2, jy = py - jh;
            felt(g, roundPts(jx, jy, jw, jh, jw * 0.22f, 0.02f, r), 0.5f, C(0xD6EEF5), A(200, WHITE), jw * 0.07f, jw * 0.03f, jh * 0.06f);
            for (int k = 0; k < 3; k++)
                felt(g, blob(jx + jw * (0.28f + 0.22f * k), jy + jh * (0.72f - 0.12f * (k % 2)), jw * 0.15f, jw * 0.15f, 10, 0.05f, r), 0.5f, C(0xD9A05B), C(0xF6E1B5), jw * 0.03f, jw * 0.015f, 0);
            felt(g, roundPts(jx - jw * 0.06f, jy - jh * 0.12f, jw * 1.12f, jh * 0.17f, jh * 0.05f, 0.02f, r), 0.5f, lids[i], A(200, WHITE), jh * 0.035f, jw * 0.025f, jh * 0.03f);
        }
        felt(g, roundPts(px, py, pw, H * 0.025f, H * 0.008f, 0.01f, r), 0.5f, C(0xB07A4A), C(0xE2BC8C), H * 0.007f, H * 0.003f, H * 0.012f);
    }

    // a garland across the top: felt flags (party) or little lights (night)
    private void bunting(Canvas g, float x0, float x1, Random r, boolean lights) {
        float y0 = H * 0.04f, sag = H * 0.07f;
        int n = Math.max(3, (int) ((x1 - x0) / (H * 0.075f)));
        pen.setColor(lights ? C(0x1C6B3A) : C(0x7A5A4A)); pen.setStrokeWidth(Math.max(2, H * 0.004f));
        path.reset();
        for (int i = 0; i <= 24; i++) {
            float u = i / 24f, x = x0 + (x1 - x0) * u, y = y0 + 4 * sag * u * (1 - u);
            if (i == 0) path.moveTo(x, y); else path.lineTo(x, y);
        }
        g.drawPath(path, pen);
        for (int i = 0; i < n; i++) {
            float u = (i + 0.5f) / n, x = x0 + (x1 - x0) * u, y = y0 + 4 * sag * u * (1 - u);
            int c = NUM_COLORS[(i * 3) % NUM_COLORS.length];
            if (lights) {
                float s = H * 0.02f;
                oval(g, A(60, c), x - s * 1.8f, y + s * 0.2f, s * 3.6f, s * 3.8f);
                box(g, C(0x2E3440), x - s * 0.4f, y - s * 0.1f, s * 0.8f, s * 0.6f);
                felt(g, blob(x, y + s * 1.4f, s * 0.75f, s * 1.0f, 10, 0.03f, r), 0.5f, c, A(180, WHITE), s * 0.18f, s * 0.08f, s * 0.2f);
            } else {
                float fw = H * 0.06f, fh = H * 0.075f;
                felt(g, pts(x - fw / 2, y, x, y - fh * 0.02f, x + fw / 2, y, x + fw * 0.1f, y + fh * 0.6f, x, y + fh, x - fw * 0.1f, y + fh * 0.6f),
                    0.15f, c, A(200, WHITE), fw * 0.1f, fw * 0.04f, fw * 0.1f);
            }
        }
    }

    private void balloons(Canvas g, Random r) {
        float[][] spots = { { 0.905f, 0.36f }, { 0.955f, 0.44f }, { 0.9f, 0.52f } };
        int[] cs = { C(0x3A86FF), C(0xFFC22E), C(0xE84A5F) };
        float br = H * 0.055f;
        for (int i = 0; i < 3; i++) {
            float x = W * spots[i][0], y = H * spots[i][1];
            pen.setColor(C(0x7A5A4A)); pen.setStrokeWidth(Math.max(1.5f, H * 0.003f));
            bezier(g, x, y + br * 1.2f, x - br * 0.5f, y + br * 2.5f, x + br * 0.6f, y + br * 3.5f, x - br * 0.1f, tableY);
            felt(g, pts(x - br * 0.15f, y + br * 1.32f, x, y + br * 1.1f, x + br * 0.15f, y + br * 1.32f), 0.2f, cs[i], NONE, 0, 0, 0);
            felt(g, blob(x, y, br, br * 1.2f, 14, 0.02f, r), 0.5f, cs[i], A(200, WHITE), br * 0.12f, br * 0.05f, br * 0.15f);
            oval(g, A(110, WHITE), x - br * 0.55f, y - br * 0.7f, br * 0.3f, br * 0.45f);
        }
    }

    private void snowflakes(Canvas g, Random r) {
        int made = 0;
        ArrayList<float[]> placed = new ArrayList<>();
        for (int tries = 0; tries < 300 && made < 12; tries++) {
            float x = W * (float) r.nextDouble(), y = tableY * 0.9f * (float) r.nextDouble() + H * 0.05f, s = H * (0.016f + 0.012f * (float) r.nextDouble());
            boolean near = false;
            for (float[] q : placed) if (Math.abs(q[0] - x) + Math.abs(q[1] - y) < H * 0.16f) near = true;
            if (near) continue;
            if (Math.abs(x - numX) < numH * 0.8f && Math.abs(y - numY) < numH * 0.65f) continue;
            if (x > trayX - s && x < trayX + trayW + s && y > trayY - s) continue;
            if (x > W * 0.76f && y < H * 0.45f || x < bearX + B * 0.5f && y > bearFeet - B * 1.45f) continue;
            if (y < H * 0.2f && x < W * 0.38f) continue; // the lights
            placed.add(new float[] { x, y });
            for (int k = 0; k < 3; k++) {
                double a = k * Math.PI / 3 + 0.3;
                float dx = (float) Math.cos(a) * s, dy = (float) Math.sin(a) * s;
                line(g, A(220, WHITE), s * 0.15f, x - dx, y - dy, x + dx, y + dy);
            }
            fill(g, WHITE);
            g.drawCircle(x, y, s * 0.18f, paint);
            made++;
        }
    }

    private void tableAndTray(Canvas g, Theme t, Random r) {
        box(g, t.table, 0, tableY, W, H - tableY);
        g.save();
        g.clipRect(0, tableY, W, H);
        if (t.kind == 0) { // gingham
            float step = H * 0.07f, w = step / 2;
            for (float x = 0; x < W; x += step) box(g, A(70, CREAM), x, tableY, w, H);
            for (float y = tableY + H * 0.025f; y < H; y += step) box(g, A(70, CREAM), 0, y, W, w);
        } else if (t.kind == 1) {
            for (float x = 0; x < W; x += H * 0.08f) box(g, t.tableDark, x, tableY, H * 0.03f, H);
        } else {
            pen.setColor(t.tableDark); pen.setStrokeWidth(Math.max(2, H * 0.004f));
            for (float y = tableY + H * 0.06f; y < H; y += H * 0.06f) g.drawLine(0, y, W, y, pen);
            for (int i = 0; i < 6; i++) {
                float x = W * (float) r.nextDouble(), y = tableY + (H - tableY) * (0.2f + 0.7f * (float) r.nextDouble());
                rect.set(x - H * 0.015f, y - H * 0.007f, x + H * 0.015f, y + H * 0.007f);
                g.drawOval(rect, pen);
            }
        }
        g.restore();
        box(g, t.tableDark, 0, tableY, W, H * 0.012f);
        stitchLine(g, A(200, CREAM), Math.max(1.5f, H * 0.003f), 0, tableY + H * 0.025f, W, tableY + H * 0.025f);

        // the tray with its ten spots
        felt(g, roundPts(trayX, trayY, trayW, trayH, cell * 0.25f, 0.004f, r), 0.5f, t.tray, t.trayThread, cell * 0.07f, Math.max(1.5f, cell * 0.02f), H * 0.016f);
        for (int i = 0; i < 10; i++)
            felt(g, blob(slotX(i), slotY(i), cell * 0.39f, cell * 0.39f, 14, 0.02f, r), 0.5f, t.slot, A(150, t.trayThread), cell * 0.04f, Math.max(1.2f, cell * 0.014f), 0);
    }

    // ---------------------------------------------------------- treats (unit space: about -0.5 .. 0.5, center at 0)
    private Bitmap treatSprite(int kind, int v) {
        float ts = cell * 0.86f;
        int size = Math.max(1, (int) Math.ceil(ts * 1.25f));
        Bitmap bmp = Bitmap.createBitmap(size, size, Bitmap.Config.ARGB_8888);
        Canvas g = new Canvas(bmp);
        g.translate(size / 2f, size / 2f);
        g.scale(ts, ts);
        Random r = new Random(kind * 10 + v);
        if (kind == 0) cookie(g, v, r);
        else if (kind == 1) cupcake(g, v, r);
        else gingerbread(g, v, r);
        fuzz(bmp, 40 + kind * 3 + v, 0.14f);
        return bmp;
    }

    private void sprinkles(Canvas g, Random r, float cx, float cy, float rx, float ry, int n) {
        int[] cs = { WHITE, C(0xFFD23F), C(0x3A86FF), C(0x5DBB4A), C(0xE84A5F) };
        for (int i = 0; i < n; i++) {
            double a = r.nextDouble() * Math.PI * 2, d = Math.sqrt(r.nextDouble()) * 0.85, ang = r.nextDouble() * Math.PI;
            float x = cx + (float) (Math.cos(a) * d) * rx, y = cy + (float) (Math.sin(a) * d) * ry, dx = (float) Math.cos(ang) * 0.035f, dy = (float) Math.sin(ang) * 0.035f;
            line(g, cs[i % cs.length], 0.035f, x - dx, y - dy, x + dx, y + dy);
        }
    }

    private void cookie(Canvas g, int v, Random r) {
        int base = v == 2 ? C(0x7B4B2E) : C(0xD9A05B), thread = v == 2 ? C(0xC99A78) : C(0xF6E1B5), chip = v == 2 ? C(0xF7E8CF) : C(0x5A3420);
        felt(g, blob(0, 0, 0.44f, 0.44f, 16, 0.03f, r), 0.5f, base, thread, 0.06f, 0.022f, 0.04f);
        if (v == 1) {
            felt(g, blob(0, 0, 0.31f, 0.31f, 14, 0.07f, r), 0.5f, C(0xFF9EC4), WHITE, 0.05f, 0.02f, 0.015f);
            sprinkles(g, r, 0, 0, 0.26f, 0.26f, 9);
            return;
        }
        for (int i = 0; i < 6; i++) {
            double a = i * Math.PI * 2 / 6 + r.nextDouble() * 0.6, d = i == 0 ? 0 : 0.17 + r.nextDouble() * 0.1;
            felt(g, blob((float) (Math.cos(a) * d), (float) (Math.sin(a) * d), 0.055f, 0.05f, 7, 0.2f, r), 0.5f, chip, NONE, 0, 0, 0.012f);
        }
    }

    private void cupcake(Canvas g, int v, Random r) {
        int[] wraps = { C(0x3A86FF), C(0xFFB627), C(0x22B8A8) }, frosts = { C(0xFF9EC4), C(0xA7EBCF), C(0xC9B3F7) };
        int wrap = wraps[v], frost = frosts[v];
        float[] wp = pts(-0.32f, 0.02f, 0, 0.02f, 0.32f, 0.02f, 0.28f, 0.24f, 0.23f, 0.46f, 0, 0.46f, -0.23f, 0.46f, -0.28f, 0.24f);
        piece(g, wp, 0.15f, wrap, 0.04f);
        g.save();
        g.clipPath(curve(wp, 0.15f));
        for (int i = -3; i <= 3; i++) line(g, A(90, DARK), 0.035f, i * 0.09f, 0, i * 0.068f, 0.5f);
        g.restore();
        seam(g, wp, 0.15f, A(220, WHITE), 0.045f, 0.02f);
        felt(g, blob(0, -0.04f, 0.4f, 0.15f, 14, 0.04f, r), 0.5f, frost, WHITE, 0.045f, 0.02f, 0.03f);
        felt(g, blob(0, -0.17f, 0.3f, 0.12f, 12, 0.04f, r), 0.5f, frost, WHITE, 0.04f, 0.02f, 0.025f);
        felt(g, blob(0, -0.29f, 0.18f, 0.09f, 10, 0.04f, r), 0.5f, frost, WHITE, 0.035f, 0.018f, 0.02f);
        sprinkles(g, r, 0, -0.12f, 0.3f, 0.12f, 7);
        pen.setColor(C(0x3F7A3A)); pen.setStrokeWidth(0.025f);
        bezier(g, 0.02f, -0.44f, 0.03f, -0.5f, 0.07f, -0.55f, 0.11f, -0.57f);
        felt(g, blob(0.01f, -0.4f, 0.075f, 0.07f, 10, 0.03f, r), 0.5f, C(0xE8364F), C(0xFFB3C0), 0.02f, 0.012f, 0.015f);
        oval(g, A(160, WHITE), -0.03f, -0.44f, 0.03f, 0.025f);
    }

    private void gingerbread(Canvas g, int v, Random r) {
        int[] buttons = { C(0xE84A5F), C(0x5DBB4A), C(0x3A86FF) };
        float[] body = pts(
            0, -0.47f, 0.13f, -0.43f, 0.18f, -0.3f, 0.11f, -0.16f, 0.3f, -0.13f, 0.44f, -0.06f,
            0.43f, 0.06f, 0.19f, 0.03f, 0.21f, 0.2f, 0.31f, 0.4f, 0.19f, 0.47f, 0.07f, 0.31f,
            0, 0.29f, -0.07f, 0.31f, -0.19f, 0.47f, -0.31f, 0.4f, -0.21f, 0.2f, -0.19f, 0.03f,
            -0.43f, 0.06f, -0.44f, -0.06f, -0.3f, -0.13f, -0.11f, -0.16f, -0.18f, -0.3f, -0.13f, -0.43f);
        felt(g, body, 0.5f, C(0xC47A3F), C(0xF8E7CC), 0.045f, 0.02f, 0.04f);
        pen.setColor(WHITE); pen.setStrokeWidth(0.03f);
        for (float sx = -1; sx <= 1; sx += 2) {
            bezier(g, sx * 0.34f, -0.09f, sx * 0.37f, -0.04f, sx * 0.37f, 0.01f, sx * 0.34f, 0.05f);
            bezier(g, sx * 0.16f, 0.34f, sx * 0.2f, 0.38f, sx * 0.24f, 0.37f, sx * 0.28f, 0.33f);
        }
        oval(g, DARK, -0.085f, -0.36f, 0.05f, 0.055f);
        oval(g, DARK, 0.035f, -0.36f, 0.05f, 0.055f);
        oval(g, A(150, PINK), -0.14f, -0.28f, 0.06f, 0.04f);
        oval(g, A(150, PINK), 0.08f, -0.28f, 0.06f, 0.04f);
        pen.setColor(WHITE); pen.setStrokeWidth(0.028f);
        arc(g, -0.07f, -0.33f, 0.14f, 0.1f, 20, 140);
        for (int i = 0; i < 2; i++)
            felt(g, blob(0, -0.03f + i * 0.14f, 0.045f, 0.045f, 8, 0.05f, r), 0.5f, buttons[v], NONE, 0, 0, 0.012f);
    }

    // ---------------------------------------------------------- the bear (unit space: B tall-ish, feet at 0, up is negative)
    private void buildBear() {
        Random r = new Random(9);
        bearOX = B * 0.45f; bearOY = B * 1.42f;
        bearBody = Bitmap.createBitmap(Math.max(1, (int) (B * 0.9f)), Math.max(1, (int) (B * 1.5f)), Bitmap.Config.ARGB_8888);
        Canvas g = new Canvas(bearBody);
        g.translate(bearOX, bearOY);
        g.scale(B, B);
        final float sw = 0.008f, sh = 0.025f;
        int thread = C(0xF6DDB4);
        felt(g, blob(-0.11f, -0.075f, 0.095f, 0.075f, 10, 0.03f, r), 0.5f, FUR, thread, 0.02f, sw, sh);
        felt(g, blob(0.11f, -0.075f, 0.095f, 0.075f, 10, 0.03f, r), 0.5f, FUR, thread, 0.02f, sw, sh);
        felt(g, blob(-0.11f, -0.06f, 0.05f, 0.04f, 8, 0.03f, r), 0.5f, FUR_LIGHT, NONE, 0, 0, 0);
        felt(g, blob(0.11f, -0.06f, 0.05f, 0.04f, 8, 0.03f, r), 0.5f, FUR_LIGHT, NONE, 0, 0, 0);
        felt(g, blob(0, -0.34f, 0.25f, 0.28f, 16, 0.015f, r), 0.5f, FUR, thread, 0.025f, sw, sh);
        // the apron, with a pocket
        felt(g, roundPts(-0.17f, -0.5f, 0.34f, 0.37f, 0.08f, 0.01f, r), 0.5f, WHITE, C(0xE84A5F), 0.02f, sw, 0.012f);
        felt(g, roundPts(-0.08f, -0.29f, 0.16f, 0.1f, 0.03f, 0.01f, r), 0.5f, C(0xE84A5F), WHITE, 0.014f, sw * 0.8f, 0.008f);
        // ears, head, face
        felt(g, blob(-0.2f, -0.98f, 0.085f, 0.085f, 10, 0.03f, r), 0.5f, FUR, thread, 0.018f, sw, sh);
        felt(g, blob(0.2f, -0.98f, 0.085f, 0.085f, 10, 0.03f, r), 0.5f, FUR, thread, 0.018f, sw, sh);
        felt(g, blob(-0.2f, -0.975f, 0.045f, 0.045f, 8, 0.03f, r), 0.5f, PINK, NONE, 0, 0, 0);
        felt(g, blob(0.2f, -0.975f, 0.045f, 0.045f, 8, 0.03f, r), 0.5f, PINK, NONE, 0, 0, 0);
        felt(g, blob(0, -0.8f, 0.26f, 0.23f, 16, 0.015f, r), 0.5f, FUR, thread, 0.025f, sw, sh);
        felt(g, blob(0, -0.71f, 0.115f, 0.08f, 12, 0.02f, r), 0.5f, FUR_LIGHT, NONE, 0, 0, 0.008f);
        felt(g, blob(0, -0.755f, 0.045f, 0.032f, 8, 0.03f, r), 0.5f, DARK, NONE, 0, 0, 0);
        oval(g, A(140, PINK), -0.21f, -0.75f, 0.08f, 0.05f);
        oval(g, A(140, PINK), 0.13f, -0.75f, 0.08f, 0.05f);
        // the baker's hat
        felt(g, blob(-0.1f, -1.13f, 0.1f, 0.09f, 10, 0.03f, r), 0.5f, WHITE, NONE, 0, 0, sh);
        felt(g, blob(0.1f, -1.13f, 0.1f, 0.09f, 10, 0.03f, r), 0.5f, WHITE, NONE, 0, 0, sh);
        felt(g, blob(0, -1.2f, 0.12f, 0.1f, 10, 0.03f, r), 0.5f, WHITE, NONE, 0, 0, sh);
        felt(g, blob(0, -1.09f, 0.15f, 0.05f, 10, 0.02f, r), 0.5f, WHITE, NONE, 0, 0, 0);
        felt(g, roundPts(-0.17f, -1.07f, 0.34f, 0.085f, 0.03f, 0.01f, r), 0.5f, WHITE, C(0xBFC6D8), 0.015f, sw, 0.012f);
        fuzz(bearBody, 3, 0.13f);

        armOX = B * 0.1f; armOY = B * 0.05f;
        bearArm = Bitmap.createBitmap(Math.max(1, (int) (B * 0.2f)), Math.max(1, (int) (B * 0.38f)), Bitmap.Config.ARGB_8888);
        g = new Canvas(bearArm);
        g.translate(armOX, armOY);
        g.scale(B, B);
        felt(g, blob(0, 0.14f, 0.07f, 0.17f, 12, 0.02f, r), 0.5f, FUR, C(0xF6DDB4), 0.018f, 0.008f, 0.015f);
        felt(g, blob(0, 0.26f, 0.05f, 0.045f, 8, 0.03f, r), 0.5f, FUR_LIGHT, NONE, 0, 0, 0);
        fuzz(bearArm, 5, 0.13f);
    }

    private void drawBear(Canvas g) {
        float hop = 0;
        boolean cheer = time >= cheerFrom && time < cheerUntil;
        if (cheer) hop = -Math.abs((float) Math.sin((time - cheerFrom) * 8)) * 0.05f * B;
        float nk = (time - nodAt) / 0.3f;
        if (nk >= 0 && nk < 1) hop -= (float) Math.sin(Math.PI * nk) * 0.02f * B;
        float x = bearX, y = bearFeet + hop;
        g.drawBitmap(bearBody, x - bearOX, y - bearOY, bmpPaint);
        arm(g, x - 0.21f * B, y - 0.53f * B, armL);
        arm(g, x + 0.21f * B, y - 0.53f * B, armR);

        // the face is drawn live: blinking eyes and a mouth that chomps and cheers
        g.save();
        g.translate(x, y);
        g.scale(B, B);
        pen.setColor(DARK); pen.setStrokeWidth(0.016f);
        if (cheer) { arc(g, -0.12f, -0.86f, 0.07f, 0.06f, 200, 140); arc(g, 0.05f, -0.86f, 0.07f, 0.06f, 200, 140); }
        else if (((time + 1.3f) % 4.3f) < 0.14f) { g.drawLine(-0.12f, -0.84f, -0.05f, -0.84f, pen); g.drawLine(0.05f, -0.84f, 0.12f, -0.84f, pen); }
        else
            for (int s = -1; s <= 1; s += 2) {
                float ex = s * 0.085f;
                oval(g, DARK, ex - 0.03f, -0.875f, 0.06f, 0.07f);
                oval(g, WHITE, ex - 0.012f, -0.865f, 0.022f, 0.022f);
            }
        float open = 0;
        if (time < chompUntil) open = Math.abs((float) Math.sin((chompUntil - time) * 13));
        else if (cheer) open = 0.8f;
        else for (Flyer f : flyers) if (f.mode == 0 && (time - f.born) / f.dur > 0.4f) open = 1; // opens wide for the treat coming
        if (open > 0.1f) {
            float mh = 0.07f * open;
            oval(g, C(0x8A2B3A), -0.045f, -0.71f, 0.09f, mh + 0.01f);
            oval(g, PINK, -0.025f, -0.71f + mh * 0.5f, 0.05f, mh * 0.5f + 0.005f);
        } else {
            pen.setStrokeWidth(0.013f);
            arc(g, -0.05f, -0.735f, 0.05f, 0.04f, 0, 150);
            arc(g, 0f, -0.735f, 0.05f, 0.04f, 30, 150);
        }
        g.restore();
    }

    private void arm(Canvas g, float sx, float sy, float angle) {
        g.save();
        g.translate(sx, sy);
        g.rotate(angle);
        g.drawBitmap(bearArm, -armOX, -armOY, bmpPaint);
        g.restore();
    }

    // ---------------------------------------------------------- the big number (a felt cut-out on a cream backing)
    private Bitmap numeral(int n) {
        Bitmap bmp = numerals.get(n);
        if (bmp != null) return bmp;
        int c = n == 0 ? C(0xB4B8CC) : NUM_COLORS[(n - 1) % NUM_COLORS.length];
        String s = String.valueOf(n);
        text.setTypeface(ROUND); text.setTextSize(100); text.setTextAlign(Paint.Align.LEFT);
        Path p = new Path();
        text.getTextPath(s, 0, s.length(), 0, 0, p);
        RectF bb = new RectF();
        p.computeBounds(bb, true);
        float k = numH / Math.max(bb.height(), 60f), edge = numH * 0.05f, m = edge * 2.5f;
        Matrix mx = new Matrix();
        mx.setTranslate(-bb.left, -bb.top);
        mx.postScale(k, k);
        mx.postTranslate(m, m);
        p.transform(mx);
        bmp = Bitmap.createBitmap(Math.max(1, (int) (bb.width() * k + m * 2)), Math.max(1, (int) (bb.height() * k + m * 2)), Bitmap.Config.ARGB_8888);
        Canvas g = new Canvas(bmp);
        Paint back = new Paint(Paint.ANTI_ALIAS_FLAG);
        back.setStyle(Paint.Style.FILL_AND_STROKE); back.setStrokeJoin(Paint.Join.ROUND); back.setStrokeWidth(edge * 2);
        g.save();
        g.translate(edge * 0.6f, edge * 0.9f);
        back.setColor(Color.argb(60, 40, 20, 30));
        g.drawPath(p, back);
        g.restore();
        back.setColor(CREAM);
        g.drawPath(p, back);
        fill(g, c);
        g.drawPath(p, paint);
        g.save();
        g.clipPath(p);
        stitchStyle(A(230, WHITE), numH * 0.03f);
        g.drawPath(p, stitch);
        g.restore();
        fuzz(bmp, 70 + n, 0.15f);
        numerals.put(n, bmp);
        return bmp;
    }

    private void drawNumber(Canvas g) {
        if (shown < 0) return;
        float t = time - shownBorn;
        if (t < 0) return;
        if (shown == 0 && t > 2.2f) return;
        Bitmap spr = numeral(shown);
        float s = t < 0.35f ? 0.55f + 0.45f * easeOutBack(t / 0.35f) : 1;
        if (shownBig && t < 0.9f) s *= 1 + 0.25f * (float) Math.sin(Math.PI * t / 0.9f);
        if (shown == 0 && t > 1.8f) s *= Math.max(0, (2.2f - t) / 0.4f);
        sprite(g, spr, numX, numY, s);
    }

    // ================================================================== drawing
    private static float easeOutBack(float x) {
        x = Math.max(0, Math.min(1, x));
        final float c1 = 1.70158f, c3 = c1 + 1;
        return 1 + c3 * (float) Math.pow(x - 1, 3) + c1 * (float) Math.pow(x - 1, 2);
    }

    private static float easeOutBounce(float x) {
        final float n1 = 7.5625f, d1 = 2.75f;
        if (x < 1 / d1) return n1 * x * x;
        if (x < 2 / d1) { x -= 1.5f / d1; return n1 * x * x + 0.75f; }
        if (x < 2.5f / d1) { x -= 2.25f / d1; return n1 * x * x + 0.9375f; }
        x -= 2.625f / d1; return n1 * x * x + 0.984375f;
    }

    private void sprite(Canvas g, Bitmap spr, float x, float y, float s) {
        if (s <= 0.01f) return;
        float w = spr.getWidth() * s, h = spr.getHeight() * s;
        rect.set(x - w / 2, y - h / 2, x + w / 2, y + h / 2);
        g.drawBitmap(spr, null, rect, bmpPaint);
    }

    // everything that belongs to one scenery (so a scene change can wipe from one to the other)
    private void world(Canvas g, Scenery s) {
        g.drawBitmap(s.back, 0, 0, null);
        for (int i = 0; i < treats.size(); i++) {
            Treat t = treats.get(i);
            float age = time - t.born, y = slotY(i), sc = 1;
            if (age < DROP_TIME) y -= (1 - easeOutBounce(age / DROP_TIME)) * H * 0.3f;
            float hk = (time - t.hop) / 0.42f;
            if (hk >= 0 && hk < 1) { y -= (float) Math.sin(Math.PI * hk) * cell * 0.35f; sc = 1 + 0.12f * (float) Math.sin(Math.PI * hk); }
            sprite(g, s.treats[t.variant], slotX(i), y, sc);
        }
        for (Flyer f : flyers) {
            float k = Math.min(1, (time - f.born) / f.dur);
            Bitmap spr = s.treats[f.variant];
            if (f.mode == 0) sprite(g, spr, f.x + (f.tx - f.x) * k, f.y + (f.ty - f.y) * k - (float) Math.sin(Math.PI * k) * H * 0.15f, 1 - 0.7f * k);
            else if (f.mode == 1) sprite(g, spr, f.x, f.y - H * 0.5f * k * k, 1 - k * k);
            else sprite(g, spr, f.x, f.y, k < 0.3f ? 1 + k : (1 - k) * 1.3f / 0.7f);
        }
    }

    @Override public void draw(Canvas g, List<PointF> fingers) {
        if (oldScenery != null) {
            // the new room comes down from the top like a felt board being hung
            float k = Math.min(1, (time - wipeBorn) / WIPE_TIME), e = k * k * (3 - 2 * k), edge = H * e;
            world(g, oldScenery);
            g.save();
            g.clipRect(0, 0, W, edge);
            world(g, scenery);
            g.restore();
            box(g, C(0x9A6A43), 0, edge - H * 0.012f, W, H * 0.024f);
            stitchLine(g, CREAM, Math.max(2, H * 0.004f), 0, edge, W, edge);
        } else world(g, scenery);

        drawBear(g);
        drawNumber(g);
        for (Bit b : bits) drawBit(g, b);
        for (Popup p : popups) drawPopup(g, p);
        drawCaption(g);
        drawStartHint(g);
        for (PointF f : fingers) { // a soft ring under each finger
            pen.setStrokeWidth(H * 0.008f);
            pen.setColor(Color.argb(200, 255, 255, 255));
            g.drawCircle(f.x, f.y, H * 0.03f, pen);
        }
    }

    private void drawBit(Canvas g, Bit b) {
        if (b.age < 0) return;
        float k = b.age / b.life;
        int a = Math.max(0, Math.min(255, (int) (255 * (1 - k * k))));
        switch (b.shape) {
            case 0:
                fill(g, A(a * 2 / 3, b.c));
                g.drawCircle(b.x, b.y, b.size * (1 + k), paint);
                break;
            case 1:
                g.save();
                g.translate(b.x, b.y);
                g.rotate(b.rot);
                g.scale(1, (float) Math.abs(Math.cos(b.age * 7 + b.spin)) * 0.8f + 0.2f);
                box(g, A(a, b.c), -b.size, -b.size * 0.6f, b.size * 2, b.size * 1.2f);
                g.restore();
                break;
            case 2:
                fill(g, A(a, b.c));
                starPath(path, b.x, b.y, b.size * (1 - k * 0.5f), 0.4f, b.age * 200, 4);
                g.drawPath(path, paint);
                break;
            default:
                fill(g, A(a, b.c));
                g.drawCircle(b.x, b.y, b.size, paint);
                break;
        }
    }

    // a number with a thick cream edge, like a little felt cut-out, centered on (x, y), "size" tall
    private void label(Canvas g, String s, float x, float y, float size, int fill, int alpha) {
        text.setTypeface(ROUND);
        text.setTextAlign(Paint.Align.CENTER);
        text.setTextSize(size * 1.38f); // digit height is about 0.72 of the text size
        float cy = y + size / 2;
        text.setStyle(Paint.Style.STROKE); text.setStrokeJoin(Paint.Join.ROUND);
        text.setStrokeWidth(size * 0.24f); text.setColor(A(alpha, CREAM));
        g.drawText(s, x, cy, text);
        text.setStyle(Paint.Style.FILL); text.setColor(A(alpha, fill));
        g.drawText(s, x, cy, text);
    }

    private void drawPopup(Canvas g, Popup p) {
        float t = time - p.born;
        if (t < 0) return;
        float s = t < 0.3f ? Math.max(0.05f, easeOutBack(t / 0.3f)) : 1f;
        int a = (int) (255 * Math.max(0, Math.min(1, (1.3f - t) / 0.4f)));
        if (a <= 0) return;
        label(g, p.text, p.x, p.y - t * cell * 0.25f, p.size * s, p.c, a);
    }

    // the bakery's name on a felt sign, when it changes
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
        float w = text.measureText(caption) + H * 0.08f, h = H * 0.05f * 1.25f + H * 0.04f;
        g.save();
        g.translate(W / 2f, H * 0.5f);
        g.rotate(-2f);
        fill(g, A(a, C(0xE84A5F)));
        rect.set(-w / 2, -h / 2, w / 2, h / 2);
        g.drawRoundRect(rect, h * 0.3f, h * 0.3f, paint);
        stitchStyle(A(a, WHITE), Math.max(2, H * 0.004f));
        rect.inset(h * 0.11f, h * 0.11f);
        g.drawRoundRect(rect, h * 0.22f, h * 0.22f, stitch);
        text.setColor(A(a, WHITE));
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
        box(g, Color.argb(a * 235 / 255, 255, 250, 240), (W - tw) / 2 - h * 0.6f, H * 0.012f, tw + h * 1.2f, h);
        text.setColor(A(a, DARK));
        g.drawText(startHint, W / 2f, H * 0.012f + h / 2 - (text.ascent() + text.descent()) / 2, text);
    }

    // ================================================================== menu card
    private void demo() {
        setTheme(0, false, true);
        treats.clear(); flyers.clear(); bits.clear(); popups.clear();
        for (int i = 0; i < 7; i++) { Treat t = new Treat(); t.variant = i % 3; t.born = time - 5; treats.add(t); }
        target = 7;
        setShown(7, false); shownBorn = time - 5;
        cheerFrom = time; cheerUntil = time + 5;
        lastInput = time;
        for (int i = 0; i < 20; i++) update(0.03f);
    }
}
