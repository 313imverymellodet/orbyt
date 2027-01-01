using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// ORBYT — one tap, two orbits, no mercy.
public class Game : MonoBehaviour
{
    enum State { Menu, Playing, Dead }
    public enum Mode { Endless, Daily, Duel }

    // ---------- tuning ----------
    const float R_IN = 1.75f, R_OUT = 2.85f;
    const float VIEW = 2.7f;            // radians of look-ahead
    const float HIT_ARC = 0.34f;        // world units along the ring
    const float HIT_RAD = 0.42f;        // world units across rings
    const float PERFECT_ARC = 0.7f;     // swap this close to a spike = PERFECT
    const int FLIP_EVERY = 25;
    static readonly float[] Lanes = { R_IN, R_OUT };

    // ---------- palettes ----------
    struct Pal { public Color bg, ring, core, danger, accent; }
    static Pal P(string bg, string ring, string core, string danger, string accent) => new Pal
    { bg = Gfx.Hex(bg), ring = Gfx.Hex(ring), core = Gfx.Hex(core), danger = Gfx.Hex(danger), accent = Gfx.Hex(accent) };

    static readonly Pal[] Palettes =
    {
        P("#0B0620", "#4A3A9A", "#7B4DFF", "#FF2E63", "#25F4EE"), // synth
        P("#03161B", "#16757A", "#12B5A6", "#FF8A00", "#C6FF3B"), // reef
        P("#1A0514", "#7A1F5A", "#FF2E88", "#FFD23F", "#FF6BF0"), // candy
        P("#040A1E", "#23479E", "#3B82F6", "#FF4D4D", "#7CF9FF"), // deep
        P("#120A00", "#7A4700", "#FF6D00", "#00E5FF", "#FFB300"), // solar
        P("#0C0C0F", "#4A4A55", "#B0B0C0", "#FF1F3D", "#FFFFFF"), // mono
    };
    Pal cur, tgt;
    int palIndex;

    // ---------- skins ----------
    struct Skin { public string name; public Color col; public int cost; public bool prism; }
    static readonly Skin[] Skins =
    {
        new Skin { name = "NOVA",   col = Gfx.Hex("#F4FBFF"), cost = 0 },
        new Skin { name = "EMBER",  col = Gfx.Hex("#FF8A3D"), cost = 25 },
        new Skin { name = "TOXIC",  col = Gfx.Hex("#A6FF00"), cost = 60 },
        new Skin { name = "PLASMA", col = Gfx.Hex("#FF3DF2"), cost = 120 },
        new Skin { name = "GLACIER",col = Gfx.Hex("#5CE1FF"), cost = 200 },
        new Skin { name = "GOLD",   col = Gfx.Hex("#FFD447"), cost = 350 },
        new Skin { name = "PRISM",  col = Color.white,        cost = 600, prism = true },
    };
    int equipped, viewing;

    // ---------- runtime ----------
    State state = State.Menu;
    Mode mode;
    System.Random rng = new System.Random();
    Camera cam;
    Material matAdd, matAlpha;
    Sprite sCircle, sGlow, sRing, sSquare, sRound;
    Font font;

    Transform player; SpriteRenderer pCore, pGlow; TrailRenderer trail;
    float theta, radius, progress, dir = 1f, w, nextPos, lastAspect = -1;
    int lane = 1;

    class Ob
    {
        public Transform t; public SpriteRenderer body, glow;
        public int lane; public float pos, born, spin;
        public bool gem, passed, perfectArmed, dead;
    }
    readonly List<Ob> obs = new List<Ob>();
    readonly Stack<Ob> obPool = new Stack<Ob>();

    int score, best, level, nextFlip, combo, maxCombo, perfects, gemsRun, shards;
    int lastRank, lastTotal;
    Text dRank;

    // ---- duel state (duel.js owns the socket; see OnDuel)
    int duelSeed, oppScore, oppLane = 1, oppFinal;
    string oppName = "";
    float oppProgress, oppShown, oppRadius = R_OUT, duelSendT, oppFade;
    bool oppAlive, duelGhost, duelBot, duelOver, passedSent;
    string duelResult;
    Transform rival; SpriteRenderer rivalCore, rivalGlow; TrailRenderer rivalTrail;
    Text retryLabel;
    RectTransform howUI;
    static readonly Color RivalColor = new Color(1f, 0.31f, 0.85f);
    float comboTimer, deadTimer, runTime, attractSwapCooldown;
    bool newBest, tutorialDone;
    bool bot; float botReach = 0.8f;

    // world deco
    LineRenderer[] rings = new LineRenderer[2];
    LineRenderer[] ringGlows = new LineRenderer[2];
    LineRenderer flipArc;
    SpriteRenderer core, coreGlow, coreRim, bgGlow;
    Transform stars;
    readonly List<SpriteRenderer> starList = new List<SpriteRenderer>();

    // UI
    Canvas canvas; CanvasScaler scaler;
    RectTransform menuUI, hudUI, deadUI;
    Text scoreText, comboText, hudBest, flipInText, tutText;
    Text titleMain, titleA, titleB, menuBest, shardText, dailyLabel, skinName, skinAction, muteLabel;
    Text dScore, dBest, dNewBest, dGems, dHead, dStats;
    Image flash, skinSwatch;
    Button skinActionBtn;
    readonly List<Text> popups = new List<Text>();
    readonly List<float> popupLife = new List<float>();
    readonly List<Vector3> popupWorld = new List<Vector3>();
    float scorePunch;

    // pause (phone calls, home button, back button) + Play build extras
    RectTransform pauseUI; Text hapticLabel;
    Button continueBtn, removeAdsBtn, restoreBtn, policyBtn, privacyBtn; Text continueLabel, removeAdsLabel;
    bool continued;   // one rewarded continue per run (Play build)
    bool paused; float resumeIn; int lastCount;
    int streakGain;

    // ======================================================================
    void Awake()
    {
        Application.targetFrameRate = -1;
#if UNITY_WEBGL && !UNITY_EDITOR
        WebGLInput.captureAllKeyboardInput = false;   // keys only when the canvas has focus, so the name box works
#endif
        Input.multiTouchEnabled = true;
        Mobile.Init();
        MelloSplash.Then(Ads.Init);   // after the studio sign: the consent and tracking prompts would cover it
        Ads.Changed += RefreshAds;
        cam = Camera.main;
        cam.orthographic = true;
        cam.clearFlags = CameraClearFlags.SolidColor;

        matAdd = Resources.Load<Material>("OrbytAlpha"); // alpha glow reads better than additive on WebGL
        matAlpha = Resources.Load<Material>("OrbytAlpha");
        sCircle = Gfx.Circle(); sGlow = Gfx.Glow(); sRing = Gfx.Ring(); sSquare = Gfx.Square(); sRound = Gfx.RoundedUI();
        font = Resources.Load<Font>("Fonts/LilitaOne") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");   // Lilita One, SIL OFL 1.1

        gameObject.AddComponent<Sfx>();
        var fx = new GameObject("Fx").AddComponent<Fx>();
        fx.Init(cam, sCircle, sRing, matAdd);

        best = PlayerPrefs.GetInt("best", 0);
        echoEnabled = PlayerPrefs.GetInt("echo_on", 0) == 1;   // off unless the player asks for it
        shards = PlayerPrefs.GetInt("shards", 0);
        equipped = viewing = PlayerPrefs.GetInt("skin", 0);
        tutorialDone = PlayerPrefs.GetInt("tut", 0) == 1;
        bot = Application.absoluteURL.Contains("bot=1");

        cur = tgt = Palettes[0];
        BuildWorld();
        BuildUI();
        ApplySkin(equipped);
        CreateRival();
        CreateEcho();
        EnterMenu();
        if (PlayerPrefs.GetInt("howto", 0) == 0) ShowHowTo(true);
        WebBridge.Ready();
    }

    // ======================================================================
    // World construction
    SpriteRenderer Spr(string name, Sprite s, float scale, int order, bool additive, Transform parent = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent ? parent : transform, false);
        go.transform.localScale = Vector3.one * scale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = s; sr.sortingOrder = order;
        if (additive && matAdd) sr.sharedMaterial = matAdd;
        return sr;
    }

    LineRenderer Circle(string name, float r, float width, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = matAlpha;
        lr.useWorldSpace = false; lr.loop = true;
        lr.widthMultiplier = width;
        lr.sortingOrder = order;
        lr.numCapVertices = 0;
        const int N = 128;
        lr.positionCount = N;
        for (int i = 0; i < N; i++)
        {
            float a = i / (float)N * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0));
        }
        return lr;
    }

    void BuildWorld()
    {
        bgGlow = Spr("bgGlow", sGlow, 16f, -20, true);

        stars = new GameObject("Stars").transform;
        stars.SetParent(transform, false);
        var srng = new System.Random(3);
        for (int i = 0; i < 90; i++)
        {
            float a = (float)srng.NextDouble() * Mathf.PI * 2f;
            float r = 1.2f + (float)Math.Sqrt(srng.NextDouble()) * 13f;
            var s = Spr("star", sCircle, 0.03f + (float)srng.NextDouble() * 0.06f, -15, true, stars);
            s.transform.localPosition = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0);
            s.color = new Color(1, 1, 1, 0.15f + (float)srng.NextDouble() * 0.5f);
            starList.Add(s);
        }

        for (int i = 0; i < 2; i++)
        {
            ringGlows[i] = Circle("ringGlow" + i, Lanes[i], 0.32f, -6);
            rings[i] = Circle("ring" + i, Lanes[i], 0.045f, -5);
        }

        coreGlow = Spr("coreGlow", sGlow, 6f, -4, true);
        core = Spr("core", sCircle, 2.2f, -3, false);
        coreRim = Spr("coreRim", sRing, 2.5f, -2, true);

        flipArc = new GameObject("flipArc").AddComponent<LineRenderer>();
        flipArc.transform.SetParent(transform, false);
        flipArc.sharedMaterial = matAlpha; flipArc.useWorldSpace = false;
        flipArc.widthMultiplier = 0.07f; flipArc.sortingOrder = -1; flipArc.numCapVertices = 4;

        player = new GameObject("Player").transform;
        player.SetParent(transform, false);
        pGlow = Spr("glow", sGlow, 1.5f, 21, true, player);
        pCore = Spr("core", sCircle, 0.36f, 22, false, player);
        trail = player.gameObject.AddComponent<TrailRenderer>();
        trail.sharedMaterial = matAdd ? matAdd : matAlpha;
        trail.time = 0.35f; trail.minVertexDistance = 0.04f;
        trail.widthCurve = new AnimationCurve(new Keyframe(0, 0.3f), new Keyframe(1, 0f));
        trail.sortingOrder = 20; trail.numCapVertices = 4;
    }

    // ======================================================================
    // UI construction
    RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos; rt.sizeDelta = size;
        return rt;
    }

    RectTransform Fill(string name, Transform parent)
    {
        var rt = Rect(name, parent, Vector2.zero, Vector2.zero, Vector2.zero);
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        return rt;
    }

    Text Label(Transform parent, string s, int size, Vector2 anchor, Vector2 pos, Color c, FontStyle st = FontStyle.Normal)
    {
        var rt = Rect("txt", parent, anchor, pos, new Vector2(1000, size * 1.5f));
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font; t.fontSize = size; t.fontStyle = st; t.alignment = TextAnchor.MiddleCenter;
        t.color = c; t.text = s; t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        return t;
    }

    Button Btn(Transform parent, string s, int fs, Vector2 anchor, Vector2 pos, Vector2 size, Color bg, Color fg, Action onClick, out Text label, float corner = 1f)
    {
        var rt = Rect("btn", parent, anchor, pos, size);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sRound; img.type = Image.Type.Sliced; img.color = bg;
        img.pixelsPerUnitMultiplier = corner;
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        var cb = b.colors; cb.pressedColor = new Color(0.85f, 0.85f, 0.85f); cb.highlightedColor = Color.white; cb.fadeDuration = 0.05f; b.colors = cb;
        b.onClick.AddListener(() => { Sfx.I.Click(); onClick(); });
        rt.gameObject.AddComponent<PressJuice>();
        label = Label(rt, s, fs, new Vector2(0.5f, 0.5f), Vector2.zero, fg);
        label.rectTransform.sizeDelta = size;
        return b;
    }

    Image Diamond(Transform parent, Vector2 anchor, Vector2 pos, float size, Color c)
    {
        var rt = Rect("gem", parent, anchor, pos, new Vector2(size, size));
        rt.localRotation = Quaternion.Euler(0, 0, 45);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sSquare; img.color = c; img.raycastTarget = false;
        return img;
    }

    void BuildUI()
    {
        var es = new GameObject("EventSystem");
        es.AddComponent<EventSystem>();
        es.AddComponent<StandaloneInputModule>();

        var cgo = new GameObject("Canvas");
        canvas = cgo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        scaler = cgo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080, 1920);
        cgo.AddComponent<GraphicRaycaster>();
        var root = canvas.transform;

        Vector2 TOP = new Vector2(0.5f, 1), BOT = new Vector2(0.5f, 0), MID = new Vector2(0.5f, 0.5f);
        Vector2 TL = new Vector2(0, 1), TR = new Vector2(1, 1);
        Color white = Color.white, dim = new Color(1, 1, 1, 0.55f);

        // ---- HUD ----
        hudUI = Fill("HUD", root);
        hudUI.gameObject.AddComponent<SafeArea>();
        scoreText = Label(hudUI, "0", 130, MID, new Vector2(0, 4), white);
        comboText = Label(hudUI, "", 40, MID, new Vector2(0, -78), white);
        hudBest = Label(hudUI, "", 40, TOP, new Vector2(0, -110), dim);
        flipInText = Label(hudUI, "", 34, TOP, new Vector2(0, -165), dim, FontStyle.Normal);
        tutText = Label(hudUI, "TAP ANYWHERE TO SWITCH ORBIT", 44, BOT, new Vector2(0, 260), white);
        Btn(hudUI, "II", 46, TL, new Vector2(90, -90), new Vector2(120, 120), new Color(1, 1, 1, 0.1f), white, () => Pause(), out _, 0.7f);

        // ---- Menu ----
        menuUI = Fill("Menu", root);
        menuUI.gameObject.AddComponent<SafeArea>();
        titleA = Label(menuUI, "ORBYT", 190, TOP, new Vector2(-7, -330), Gfx.Hex("#25F4EE"));
        titleB = Label(menuUI, "ORBYT", 190, TOP, new Vector2(7, -330), Gfx.Hex("#FF2E63"));
        titleMain = Label(menuUI, "ORBYT", 190, TOP, new Vector2(0, -330), white);
        Label(menuUI, "ONE TAP.  TWO ORBITS.  NO MERCY.", 36, TOP, new Vector2(0, -470), dim);
        menuBest = Label(menuUI, "", 46, TOP, new Vector2(0, -545), white);

        var shardRow = Rect("shards", menuUI, TR, new Vector2(-150, -90), new Vector2(260, 80));
        Diamond(shardRow, new Vector2(0, 0.5f), new Vector2(40, 0), 34, Gfx.Hex("#25F4EE"));
        shardText = Label(shardRow, "0", 48, new Vector2(0, 0.5f), new Vector2(0, 0), white);
        shardText.alignment = TextAnchor.MiddleLeft;
        shardText.rectTransform.pivot = new Vector2(0, 0.5f);
        shardText.rectTransform.anchoredPosition = new Vector2(80, 0);
        shardText.rectTransform.sizeDelta = new Vector2(200, 70);

        Btn(menuUI, "", 38, TL, new Vector2(130, -90), new Vector2(200, 90), new Color(1, 1, 1, 0.12f), white, () =>
        {
            Sfx.I.ToggleMute(); RefreshMenu();
        }, out muteLabel);

        Btn(menuUI, "PLAY", 80, BOT, new Vector2(0, 560), new Vector2(600, 180), white, Gfx.Hex("#0B0620"), () => StartRun(Mode.Endless), out _, 0.5f);
        // ECHO is opt-in: harder runs, bonus points
        echoBtn = Btn(menuUI, "", 34, BOT, new Vector2(0, 730), new Vector2(600, 96), new Color(1, 1, 1, 0.1f), white, () =>
        {
            echoEnabled = !echoEnabled;
            PlayerPrefs.SetInt("echo_on", echoEnabled ? 1 : 0); PlayerPrefs.Save();
            WebBridge.Event(echoEnabled ? "echo_enable" : "echo_disable");
            RefreshMenu();
        }, out echoLabel, 0.6f);
        if (Mobile.Native)
        {
            // the leaderboard and duels live on the website's servers; the Play build is fully offline
            Btn(menuUI, "", 26, TR, new Vector2(-170, -190), new Vector2(300, 80), new Color(1, 1, 1, 0.12f), white, () =>
            {
                PlayerPrefs.SetInt("haptics_off", PlayerPrefs.GetInt("haptics_off", 0) == 1 ? 0 : 1); PlayerPrefs.Save();
                Mobile.Vibrate(30); RefreshMenu();
            }, out hapticLabel, 0.8f);
            Btn(menuUI, "DAILY", 36, BOT, new Vector2(0, 385), new Vector2(600, 120), new Color(1, 1, 1, 0.14f), white, () => StartRun(Mode.Daily), out dailyLabel, 0.7f);
            removeAdsBtn = Btn(menuUI, "", 24, BOT, new Vector2(0, 85), new Vector2(280, 64), new Color(1, 1, 1, 0.1f), Gfx.Hex("#FFD447"), Ads.BuyRemoveAds, out removeAdsLabel, 0.8f);
            restoreBtn = Btn(menuUI, "RESTORE", 24, BOT, new Vector2(0, 85), new Vector2(220, 64), new Color(1, 1, 1, 0.1f), dim, Ads.RestorePurchases, out _, 0.8f);
            policyBtn = Btn(menuUI, "PRIVACY POLICY", 24, BOT, new Vector2(0, 85), new Vector2(260, 64), new Color(1, 1, 1, 0.1f), dim, Ads.OpenPrivacyPolicy, out _, 0.8f);
            privacyBtn = Btn(menuUI, "AD CHOICES", 24, BOT, new Vector2(0, 85), new Vector2(220, 64), new Color(1, 1, 1, 0.1f), dim, Ads.ShowPrivacyOptions, out _, 0.8f);
        }
        else
        {
            Btn(menuUI, "LEADERBOARD", 30, TR, new Vector2(-170, -190), new Vector2(300, 80), new Color(1, 1, 1, 0.12f), Gfx.Hex("#FFD447"), () => WebBridge.LBShow("daily"), out _, 0.8f);
            Btn(menuUI, "DAILY", 36, BOT, new Vector2(-155, 385), new Vector2(290, 120), new Color(1, 1, 1, 0.14f), white, () => StartRun(Mode.Daily), out dailyLabel, 0.7f);
            Btn(menuUI, "DUEL", 44, BOT, new Vector2(155, 385), new Vector2(290, 120), RivalColor, Gfx.Hex("#0B0620"), () => WebBridge.DuelOpen(), out _, 0.7f);
        }
        Btn(menuUI, "HOW TO PLAY", 26, TL, new Vector2(130, -190), new Vector2(200, 80), new Color(1, 1, 1, 0.12f), white, () => ShowHowTo(true), out _, 0.8f);

        Btn(menuUI, "<", 60, BOT, new Vector2(-240, 230), new Vector2(120, 120), new Color(1, 1, 1, 0.1f), white, () => CycleSkin(-1), out _, 0.7f);
        Btn(menuUI, ">", 60, BOT, new Vector2(240, 230), new Vector2(120, 120), new Color(1, 1, 1, 0.1f), white, () => CycleSkin(1), out _, 0.7f);
        skinSwatch = Diamond(menuUI, BOT, new Vector2(-110, 250), 34, white);
        skinName = Label(menuUI, "", 40, BOT, new Vector2(20, 255), white);
        skinName.alignment = TextAnchor.MiddleCenter;
        skinActionBtn = Btn(menuUI, "", 30, BOT, new Vector2(0, 170), new Vector2(460, 56), new Color(1, 1, 1, 0.0f), dim, TrySkinAction, out skinAction, 0.9f);

        // ---- Dead ----
        deadUI = Fill("Dead", root);
        var shade = deadUI.gameObject.AddComponent<Image>();
        shade.color = new Color(0, 0, 0, 0.55f);
        shade.raycastTarget = true;
        var dSafe = Fill("Safe", deadUI); dSafe.gameObject.AddComponent<SafeArea>();
        dHead = Label(dSafe, "CRASHED", 64, TOP, new Vector2(0, -300), white);
        Label(dSafe, "SCORE", 40, TOP, new Vector2(0, -420), dim);
        dScore = Label(dSafe, "0", 230, TOP, new Vector2(0, -580), white);
        dNewBest = Label(dSafe, "NEW BEST!", 60, TOP, new Vector2(0, -760), Gfx.Hex("#FFD447"));
        dBest = Label(dSafe, "", 44, TOP, new Vector2(0, -850), dim);
        dStats = Label(dSafe, "", 36, TOP, new Vector2(0, -920), dim, FontStyle.Normal);
        dGems = Label(dSafe, "", 40, TOP, new Vector2(0, -990), Gfx.Hex("#25F4EE"));
        dRank = Label(dSafe, "", 46, TOP, new Vector2(0, -1070), Gfx.Hex("#FFD447"));

        Btn(dSafe, "RETRY", 80, BOT, new Vector2(0, 560), new Vector2(600, 180), white, Gfx.Hex("#0B0620"), () =>
        {
            if (mode != Mode.Duel) { StartRun(mode); return; }
            if (!duelOver) return;
            WebBridge.DuelRematch();
            retryLabel.text = duelGhost ? "SEARCHING..." : "WAITING...";
        }, out retryLabel, 0.5f);
        if (Mobile.Native)
        {
            Btn(dSafe, "SHARE SCORE", 46, BOT, new Vector2(0, 385), new Vector2(600, 120), Gfx.Hex("#25F4EE"), Gfx.Hex("#0B0620"), () => Mobile.Share(ShareText(), "Share your ORBYT score"), out _, 0.7f);
            Btn(dSafe, "HOME", 40, BOT, new Vector2(0, 235), new Vector2(600, 100), new Color(1, 1, 1, 0.12f), white, EnterMenu, out _, 0.8f);
            continueBtn = Btn(dSafe, "", 40, BOT, new Vector2(0, 735), new Vector2(600, 110), Gfx.Hex("#FFD447"), Gfx.Hex("#0B0620"), ContinueRun, out continueLabel, 0.7f);
        }
        else
        {
            var share = Btn(dSafe, "SHARE SCORE", 46, BOT, new Vector2(0, 385), new Vector2(600, 120), Gfx.Hex("#25F4EE"), Gfx.Hex("#0B0620"), () => { }, out _, 0.7f);
            share.gameObject.AddComponent<ShareOnPress>().Text = ShareText;
            Btn(dSafe, "HOME", 40, BOT, new Vector2(-160, 235), new Vector2(290, 100), new Color(1, 1, 1, 0.12f), white, () => { if (mode == Mode.Duel) WebBridge.DuelLeave(); EnterMenu(); }, out _, 0.8f);
            Btn(dSafe, "RANKS", 40, BOT, new Vector2(160, 235), new Vector2(290, 100), new Color(1, 1, 1, 0.12f), Gfx.Hex("#FFD447"), () => WebBridge.LBShow(mode == Mode.Daily ? "daily" : "endless"), out _, 0.8f);
        }

        // ---- overlay ----
        for (int i = 0; i < 8; i++)
        {
            var p = Label(root, "", 56, new Vector2(0, 0), Vector2.zero, white);
            p.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            p.gameObject.SetActive(false);
            var sh = p.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.5f); sh.effectDistance = new Vector2(3, -3);
            popups.Add(p); popupLife.Add(0); popupWorld.Add(Vector3.zero);
        }
        BuildHowTo(root);
        BuildPause(root);
        flash = Fill("flash", root).gameObject.AddComponent<Image>();
        flash.color = new Color(1, 1, 1, 0); flash.raycastTarget = false;
    }

    // ======================================================================
    // Flow
    void EnterMenu()
    {
        state = State.Menu;
        ClearObstacles(false);
        menuUI.gameObject.SetActive(true);
        hudUI.gameObject.SetActive(false);
        deadUI.gameObject.SetActive(false);
        player.gameObject.SetActive(true);
        Time.timeScale = 1f;
        dir = 1f; w = 1.6f; progress = 0; nextPos = 1.2f; lane = 1;
        rng = new System.Random();
        viewing = equipped; ApplySkin(equipped);
        Sfx.I.Music.volume = 0.35f; Sfx.I.Music.pitch = 1f;
        RefreshMenu();
    }

    void StartRun(Mode m)
    {
        mode = m;
        if (!IsOwned(viewing)) viewing = equipped;
        ApplySkin(equipped = viewing);
        PlayerPrefs.SetInt("skin", equipped);

        rng = m == Mode.Daily ? new System.Random(DailySeed()) : m == Mode.Duel ? new System.Random(duelSeed) : new System.Random(Environment.TickCount);
        ClearObstacles(false);
        Fx.I.ClearAll();
        state = State.Playing;
        continued = false;
        score = 0; level = 0; combo = 0; maxCombo = 0; perfects = 0; gemsRun = 0; runTime = 0; comboTimer = 0;
        nextFlip = FLIP_EVERY; newBest = false;
        dir = 1f; progress = 0; theta = Mathf.PI * 0.5f; lane = 1; radius = R_OUT; w = SpeedTarget();
        nextPos = tutorialDone ? 1.5f : 2.4f; // extra runway for first-timers
        palIndex = m == Mode.Daily ? DailySeed() % Palettes.Length : m == Mode.Duel ? duelSeed % Palettes.Length : 0;
        tgt = Palettes[palIndex];
        player.gameObject.SetActive(true);
        player.localPosition = Polar(theta, radius);
        trail.Clear();
        Time.timeScale = 1f;

        menuUI.gameObject.SetActive(false);
        deadUI.gameObject.SetActive(false);
        hudUI.gameObject.SetActive(true);
        tutText.gameObject.SetActive(!tutorialDone);
        hudBest.text = m == Mode.Duel ? "VS " + oppName : "BEST " + CurrentBest();
        rival.gameObject.SetActive(m == Mode.Duel);
        if (m == Mode.Duel) { oppProgress = oppShown = 0; oppScore = 0; oppAlive = true; oppFade = 1; oppLane = 1; oppRadius = R_OUT; rivalTrail.Clear(); duelOver = false; passedSent = false; duelResult = null; duelSendT = 0; dRank.text = ""; }
        scoreText.text = "0";
        comboText.text = "";

        Sfx.I.EnsureMusic();
        Sfx.I.Music.volume = 0.55f; Sfx.I.Music.pitch = 1f;
        Fx.I.Punch(0.6f);
        Fx.I.Shockwave(Vector3.zero, Gfx.A(Color.white, 0.6f), 9f, 0.6f);
        WebBridge.Event(m == Mode.Daily ? "start_daily" : "start", 0);
        if (m != Mode.Duel) WebBridge.LBStart(m == Mode.Daily ? "daily" : "endless");
        else Popup(Vector3.up * 1.6f, "GO!", RivalColor, 110);
        lastRank = lastTotal = 0;
        EchoBegin();
    }

    void Die(Vector3 at)
    {
        state = State.Dead;
        deadTimer = 0;
        SaveEcho();
        if (echo) echo.gameObject.SetActive(false);
        Sfx.I.Die();
        WebBridge.Vibrate(160);
        var pc = SkinColor();
        Fx.I.Burst(player.position, pc, 40, 9f, 0.22f, 0.9f, 2.2f);
        Fx.I.Burst(at, cur.danger, 20, 6f, 0.18f, 0.7f);
        Fx.I.Shockwave(player.position, pc, 6f, 0.5f);
        Fx.I.Shake(0.9f);
        Fx.I.Punch(1f);
        Flash(cur.danger, 0.45f);
        player.gameObject.SetActive(false);
        Time.timeScale = 0.25f;

        int prev = CurrentBest();
        if (mode != Mode.Duel && score > prev)
        {
            newBest = prev > 0;
            if (mode == Mode.Daily) PlayerPrefs.SetInt(DailyKey(), score);
            else { best = score; PlayerPrefs.SetInt("best", best); }
        }
        streakGain = mode == Mode.Daily && !bot ? DailyStreak() : 0;
        PlayerPrefs.SetInt("shards", shards);
        PlayerPrefs.SetInt("runs", PlayerPrefs.GetInt("runs", 0) + 1);
        PlayerPrefs.Save();
        WebBridge.Event(mode == Mode.Daily ? "death_daily" : "death", score);
        if (mode == Mode.Duel) WebBridge.DuelDead(score);
        else if (score > 0 && !bot && !Mobile.Native) WebBridge.LBSubmit(mode == Mode.Daily ? "daily" : "endless", score, perfects, level);
    }

    void ShowResults()
    {
        deadUI.gameObject.SetActive(true);
        hudUI.gameObject.SetActive(false);
        dHead.text = mode == Mode.Daily ? "DAILY #" + DailyNum() : Taunt();
        retryLabel.text = mode == Mode.Duel ? "REMATCH" : "RETRY";
        dHead.color = cur.accent;
        dScore.text = score.ToString();
        dNewBest.gameObject.SetActive(newBest);
        dBest.text = "BEST " + CurrentBest();
        dStats.text = echoKilled ? "TOO TOUGH? TURN ECHO MODE OFF ON THE MENU" : perfects == 0 && level == 0 ? "TIP: SWITCH AT THE LAST SECOND FOR PERFECTS"
            : echoEnabled && mode != Mode.Duel ? perfects + " PERFECT   ·   x" + maxCombo + " COMBO   ·   " + echoDodges + " ECHO DODGE" + (echoDodges == 1 ? "" : "S")
            : perfects + " PERFECT   ·   x" + maxCombo + " COMBO   ·   " + level + " FLIP" + (level == 1 ? "" : "S");
        dGems.text = gemsRun > 0 ? "+" + gemsRun + (gemsRun == 1 ? " SHARD" : " SHARDS") : "";
        if (mode == Mode.Duel) { dNewBest.gameObject.SetActive(false); dBest.text = ""; ShowDuelResult(); }
        else if (streakGain > 0)
        {
            int st = PlayerPrefs.GetInt("streak", 1);
            dRank.text = "DAY " + st + " STREAK  ·  +" + streakGain + " SHARDS";
            dRank.color = Gfx.Hex("#FFD447");
            StartCoroutine(PopRank());
        }
        else if (Mobile.Native) dRank.text = "";
        else if (lastRank <= 0) dRank.text = "RANKING...";
        if (newBest) { Sfx.I.NewBest(); Flash(Gfx.Hex("#FFD447"), 0.3f); }
        RefreshAds();
    }

    // Rewarded continue: clears the orbit and resumes the same run after a 3-2-1, once per run.
    void ContinueRun()
    {
        if (state != State.Dead || continued) return;
        Ads.ShowRewarded(ok =>
        {
            if (!ok || state != State.Dead || continued) { RefreshAds(); return; }
            continued = true;
            ClearObstacles(false);
            nextPos = progress + 1.5f;
            combo = 0; comboText.text = "";
            state = State.Playing;
            player.gameObject.SetActive(true);
            deadUI.gameObject.SetActive(false);
            hudUI.gameObject.SetActive(true);
            Sfx.I.Music.volume = 0.55f; Sfx.I.Music.pitch = 1f; Sfx.I.Music.Pause();
            paused = true; resumeIn = 3f; lastCount = 0;
            Time.timeScale = 0f;
            WebBridge.Event("continue_ad", score);
        });
    }

    void RefreshAds()
    {
        if (continueBtn)
        {
            bool can = mode == Mode.Endless && !continued && score > 0 && (Ads.Available || Ads.AdFree);
            continueBtn.gameObject.SetActive(can);
            continueLabel.text = Ads.AdFree ? "CONTINUE" : "CONTINUE  ·  WATCH AD";
        }
        if (removeAdsBtn)
        {
            removeAdsBtn.gameObject.SetActive(!Ads.AdFree && Ads.CanBuyRemoveAds);
            removeAdsLabel.text = "NO ADS  ·  " + Ads.RemoveAdsPrice;
            restoreBtn.gameObject.SetActive(Ads.ShowRestoreButton);
            privacyBtn.gameObject.SetActive(Ads.PrivacyOptionsRequired);
            // spread whichever of NO ADS / RESTORE / PRIVACY POLICY / AD CHOICES are showing across the bottom row
            var row = new[] { removeAdsBtn, restoreBtn, policyBtn, privacyBtn }.Where(b => b.gameObject.activeSelf).ToArray();
            float total = row.Sum(b => ((RectTransform)b.transform).sizeDelta.x) + 20 * (row.Length - 1), x = -total / 2;
            foreach (var b in row)
            {
                var rt = (RectTransform)b.transform;
                rt.anchoredPosition = new Vector2(x + rt.sizeDelta.x / 2, 85);
                x += rt.sizeDelta.x + 20;
            }
        }
    }

    [System.Serializable] class RankMsg { public int rank, total, best; public bool newBest; public string error, mode; }

    // Called from lb.js via SendMessage once the leaderboard service has ranked this run.
    public void OnRank(string json)
    {
        var r = JsonUtility.FromJson<RankMsg>(json);
        if (r == null || r.rank <= 0) { if (dRank) dRank.text = r != null && r.error == "offline" ? "LEADERBOARD OFFLINE" : ""; return; }
        lastRank = r.rank; lastTotal = r.total;
        string scope = mode == Mode.Daily ? "TODAY" : "ALL-TIME";
        dRank.text = "#" + r.rank + " " + scope + "  ·  OF " + r.total;
        dRank.color = r.rank <= 3 ? Gfx.Hex("#FFD447") : r.rank <= 10 ? Gfx.Hex("#25F4EE") : new Color(1, 1, 1, 0.8f);
        if (r.rank <= 10) { Sfx.I.NewBest(); Flash(Gfx.Hex("#FFD447"), 0.25f); }
        StartCoroutine(PopRank());
    }

    System.Collections.IEnumerator PopRank()
    {
        float k = 0;
        while (k < 1f) { k += Time.unscaledDeltaTime / 0.35f; dRank.rectTransform.localScale = Vector3.one * Mathf.LerpUnclamped(0.4f, 1f, 1f + 2.7f * Mathf.Pow(k - 1f, 3) + 1.7f * Mathf.Pow(k - 1f, 2)); yield return null; }
        dRank.rectTransform.localScale = Vector3.one;
    }

    string Taunt()
    {
        if (score >= 100) return "LEGENDARY";
        if (score >= 60) return "UNREAL";
        if (score >= 40) return "SO CLOSE";
        if (score >= 20) return "NOT BAD";
        if (score >= 8) return "CRASHED";
        return "OOF";
    }

    // ======================================================================
    void Update()
    {
        FitCamera();
        float dt = Mathf.Min(Time.deltaTime, 0.05f);

        // Input
        bool tapped = false;
        var evs = EventSystem.current;
        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                var tc = Input.GetTouch(i);
                if (tc.phase == TouchPhase.Began && !(evs && evs.IsPointerOverGameObject(tc.fingerId))) tapped = true;
            }
        }
        else if (Input.GetMouseButtonDown(0) && !(evs && evs.IsPointerOverGameObject())) tapped = true;

        if (Input.GetKeyDown(KeyCode.Escape)) { Back(); tapped = false; }
        if (paused) { tapped = false; TickPause(); }
        if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.DownArrow)) tapped = true;

        if (state == State.Playing && paused)
        {
            UpdateObstacleVisuals(0);
        }
        else if (state == State.Playing)
        {
            if (tapped) Swap();
            runTime += dt;
            if (mode == Mode.Duel) DuelTick(dt);
            int steps = Mathf.CeilToInt(dt / 0.0125f);
            for (int s = 0; s < steps && state == State.Playing; s++) Step(dt / steps, false);
            comboTimer -= dt;
            if (comboTimer <= 0 && combo > 0) { combo = 0; comboText.text = ""; }
        }
        else if (state == State.Menu)
        {
            Step(dt, true);
            if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return)) StartRun(Mode.Endless);
        }
        else if (state == State.Dead)
        {
            deadTimer += Time.unscaledDeltaTime;
            Time.timeScale = Mathf.MoveTowards(Time.timeScale, 1f, Time.unscaledDeltaTime * 1.2f);
            Sfx.I.Music.pitch = Mathf.MoveTowards(Sfx.I.Music.pitch, 0.6f, Time.unscaledDeltaTime * 1.5f);
            Sfx.I.Music.volume = Mathf.MoveTowards(Sfx.I.Music.volume, 0.3f, Time.unscaledDeltaTime);
            if (deadTimer > 0.75f && !deadUI.gameObject.activeSelf) { Time.timeScale = 1; ShowResults(); Sfx.I.Music.pitch = 1f; }
            if (mode != Mode.Duel && deadUI.gameObject.activeSelf && deadTimer > 1.1f && (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return))) StartRun(mode);
            UpdateObstacleVisuals(dt);
        }

        UpdateVisuals(dt);
        UpdateRival(dt);
        EchoVisual();
        UpdatePopups();
    }

    void FitCamera()
    {
        float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
        // Gameplay: rings fill the screen. Menu/results: pull back so buttons clear the rings.
        float playSize = Mathf.Max(4.6f, (R_OUT + 0.95f) / aspect);
        float menuSize = Mathf.Max(playSize, R_OUT / 0.34f);
        float target = state == State.Menu ? menuSize : playSize;
        if (!Mathf.Approximately(aspect, lastAspect)) { lastAspect = aspect; Fx.I.BaseSize = target; }
        Fx.I.BaseSize = Mathf.Lerp(Fx.I.BaseSize, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 5f));
        scaler.matchWidthOrHeight = aspect > 0.75f ? 1f : 0f;
    }

    float SpeedTarget()
    {
        int inLevel = score - level * FLIP_EVERY;
        return Mathf.Min(1.55f + level * 0.28f + Mathf.Max(0, inLevel) * 0.012f, 3.9f);
    }

    static Vector3 Polar(float a, float r) => new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0);

    void Swap()
    {
        int from = lane;
        lane = 1 - lane;
        if (state == State.Playing) echoRec.Add(new Vector2(runTime, lane));
        Sfx.I.Tap(lane);
        if (state == State.Playing && !bot) Mobile.Vibrate(8, 60);
        Fx.I.Burst(player.position, SkinColor(), 6, 3f, 0.12f, 0.3f);

        // Arm PERFECT on the nearest spike we just dodged.
        Ob nearest = null; float nd = 999;
        foreach (var o in obs)
        {
            if (o.gem || o.passed || o.dead || o.lane != from) continue;
            float d = o.pos - progress;
            if (d > 0 && d < nd) { nd = d; nearest = o; }
        }
        if (nearest != null && nd * Lanes[from] < PERFECT_ARC) nearest.perfectArmed = true;
    }

    // Simulation step. auto = attract-mode autopilot on the menu.
    void Step(float dt, bool auto)
    {
        if (!auto) w = Mathf.MoveTowards(w, SpeedTarget(), dt * 0.6f);
        else w = 1.6f;
        progress += w * dt;
        theta += dir * w * dt;
        radius = Mathf.Lerp(radius, Lanes[lane], 1f - Mathf.Exp(-dt * 30f));
        player.localPosition = Polar(theta, radius);

        while (nextPos < progress + VIEW) SpawnPattern(auto);

        if (auto || bot)
        {
            // Autopilot: menu attract mode, and ?bot=1 for testing / trailer capture.
            attractSwapCooldown -= dt;
            foreach (var o in obs)
            {
                if (o.gem || o.passed || o.dead || o.lane != lane) continue;
                float d = (o.pos - progress) * Lanes[lane];
                if (d > 0 && d < (bot ? botReach : 0.75f) && attractSwapCooldown <= 0)
                {
                    if (bot) { if (!EchoNear(1 - lane, 1.8f)) { Swap(); botReach = UnityEngine.Random.Range(0.45f, 1.3f); } } else lane = 1 - lane;
                    attractSwapCooldown = 0.12f;
                    break;
                }
            }
        }

        for (int i = obs.Count - 1; i >= 0; i--)
        {
            if (i >= obs.Count) continue; // a FLIP can clear the list mid-loop
            var o = obs[i];
            if (o.dead) continue;
            float d = o.pos - progress;
            float r = Lanes[o.lane];
            if (!o.passed)
            {
                float arc = Mathf.Abs(d) * r;
                float rad = Mathf.Abs(radius - r);
                if (o.gem)
                {
                    if (arc < 0.4f && rad < 0.5f) CollectGem(o, auto);
                }
                else if (!auto && arc < HIT_ARC && rad < HIT_RAD)
                {
                    Die(o.t.position);
                    return;
                }
                if (!o.dead && d < -0.1f)
                {
                    o.passed = true;
                    if (!o.gem && !auto) OnPass(o);
                }
            }
            if (!o.dead && d < -0.9f) Recycle(o);
        }
        if (!auto) { EchoStep(dt); if (state != State.Playing) return; }
        if (!auto) UpdateObstacleVisuals(0);
    }

    void OnPass(Ob o)
    {
        int gain = 1;
        if (o.perfectArmed)
        {
            combo++; perfects++;
            maxCombo = Mathf.Max(maxCombo, combo);
            comboTimer = 3.5f;
            int bonus = combo >= 5 ? 2 : 1;
            gain += bonus;
            Sfx.I.Perfect(combo);
            var pos = o.t.position;
            Fx.I.Burst(pos, cur.accent, 14 + combo * 2, 5f, 0.14f, 0.5f);
            Fx.I.Shockwave(pos, cur.accent, 1.8f, 0.35f);
            Fx.I.Punch(0.25f + Mathf.Min(combo, 5) * 0.05f);
            string word = combo >= 8 ? "GODLIKE" : combo >= 5 ? "INSANE" : combo >= 3 ? "CLUTCH" : "PERFECT";
            Popup(player.position * 1.25f, word + "  +" + bonus, cur.accent, 58 + Mathf.Min(combo, 6) * 4);
            comboText.text = "x" + combo;
            comboText.color = cur.accent;
            WebBridge.Vibrate(12);
        }
        score += gain;
        scoreText.text = score.ToString();
        scorePunch = 1f;

        if (!tutorialDone && score >= 5)
        {
            tutorialDone = true; tutText.gameObject.SetActive(false);
            PlayerPrefs.SetInt("tut", 1);
        }
        if (score >= nextFlip) Flip();
        if (!newBest && CurrentBest() >= 5 && score > CurrentBest())
        {
            newBest = true;
            Popup(Vector3.up * 1.6f, "NEW BEST!", Gfx.Hex("#FFD447"), 64);
            Sfx.I.NewBest();
        }
    }

    void CollectGem(Ob o, bool auto)
    {
        o.passed = true;
        if (auto) { Recycle(o); return; }
        gemsRun++; shards++;
        Sfx.I.Gem();
        Fx.I.Burst(o.t.position, cur.accent, 8, 3.5f, 0.1f, 0.4f);
        Popup(o.t.position, "+1", cur.accent, 40);
        Recycle(o);
    }

    void Flip()
    {
        level++;
        nextFlip += FLIP_EVERY;
        dir = -dir;
        foreach (var o in obs)
        {
            if (o.dead) continue;
            Fx.I.Burst(o.t.position, o.gem ? cur.accent : cur.danger, 6, 4f, 0.12f, 0.5f);
        }
        ClearObstacles(true);
        nextPos = progress + 1.3f;
        palIndex = (palIndex + 1) % Palettes.Length;
        tgt = Palettes[palIndex];
        Sfx.I.Flip();
        Sfx.I.Music.pitch = 1f + Mathf.Min(level, 6) * 0.025f;
        Fx.I.Shockwave(Vector3.zero, Color.white, 14f, 0.8f);
        Fx.I.Punch(1f);
        Fx.I.Shake(0.35f);
        Flash(Color.white, 0.35f);
        Popup(Vector3.zero + Vector3.up * 1.5f, "FLIP!", Color.white, 110);
        WebBridge.Vibrate(40);
    }

    // ======================================================================
    // Obstacles
    void SpawnPattern(bool auto)
    {
        float diff = auto ? 0.2f : Mathf.Clamp01(score / 140f);
        float gapT = Mathf.Lerp(0.56f, 0.3f, diff);
        float sp = Mathf.Max(gapT * (auto ? 1.6f : SpeedTarget()), 0.36f);
        int roll = rng.Next(100);

        if (roll < 34 - diff * 14)
        {
            int ln = rng.Next(2);
            Place(ln, nextPos, false);
            if (rng.Next(100) < 40) Place(1 - ln, nextPos, true);
            nextPos += sp * Mathf.Lerp(2.1f, 1.45f, diff);
        }
        else if (roll < 64)
        {
            int n = 3 + rng.Next(2 + (int)(diff * 3));
            int ln = rng.Next(2);
            for (int i = 0; i < n; i++)
            {
                Place(ln, nextPos, false);
                if (i == n - 1 && rng.Next(2) == 0) Place(1 - ln, nextPos, true);
                ln = 1 - ln;
                nextPos += sp;
            }
            nextPos += sp * 1.1f;
        }
        else if (roll < 82)
        {
            int ln = rng.Next(2);
            int n = 3 + rng.Next(3);
            for (int i = 0; i < n; i++)
            {
                Place(ln, nextPos, false);
                if ((i & 1) == 0) Place(1 - ln, nextPos, true);
                nextPos += sp * 0.7f;
            }
            nextPos += sp * 1.2f;
        }
        else
        {
            int ln = rng.Next(2);
            Place(ln, nextPos, false); nextPos += sp * 0.75f;
            Place(ln, nextPos, false); nextPos += sp;
            Place(1 - ln, nextPos, false); nextPos += sp * 1.5f;
        }
    }

    void Place(int ln, float pos, bool gem)
    {
        Ob o = obPool.Count > 0 ? obPool.Pop() : NewOb();
        o.lane = ln; o.pos = pos; o.gem = gem; o.passed = false; o.perfectArmed = false; o.dead = false;
        o.born = Time.time; o.spin = (float)rng.NextDouble() * 360f;
        float a = theta + dir * (pos - progress);
        o.t.localPosition = Polar(a, Lanes[ln]);
        o.t.localScale = Vector3.zero;
        o.body.transform.localScale = Vector3.one * (gem ? 0.3f : 0.56f);
        o.glow.transform.localScale = Vector3.one * (gem ? 1.2f : 1.9f);
        o.t.gameObject.SetActive(true);
        obs.Add(o);
    }

    Ob NewOb()
    {
        var o = new Ob();
        o.t = new GameObject("ob").transform;
        o.t.SetParent(transform, false);
        o.glow = Spr("glow", sGlow, 1.5f, 10, true, o.t);
        o.body = Spr("body", sSquare, 0.46f, 11, false, o.t);
        return o;
    }

    void Recycle(Ob o)
    {
        o.dead = true;
        o.t.gameObject.SetActive(false);
        obs.Remove(o);
        obPool.Push(o);
    }

    void ClearObstacles(bool _)
    {
        for (int i = obs.Count - 1; i >= 0; i--) Recycle(obs[i]);
    }

    void UpdateObstacleVisuals(float _)
    {
        float now = Time.time;
        foreach (var o in obs)
        {
            float age = now - o.born;
            float s = age < 0.35f ? Back(age / 0.35f) : 1f;
            if (o.gem) s *= 1f + Mathf.Sin(now * 8f + o.spin) * 0.12f;
            float d = o.pos - progress;
            float fade = d < 0 ? Mathf.Clamp01(1f + d / 0.9f) : 1f;
            o.t.localScale = Vector3.one * s;
            o.body.transform.localRotation = Quaternion.Euler(0, 0, 45f + o.spin + now * (o.gem ? 160f : 70f));
            Color c = o.gem ? cur.accent : cur.danger;
            o.body.color = Gfx.A(Color.Lerp(c, Color.white, o.gem ? 0.3f : 0.15f), fade);
            o.glow.color = Gfx.A(c, (o.gem ? 0.5f : 0.6f) * fade);
        }
    }

    static float Back(float t)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(t - 1f, 3) + c1 * Mathf.Pow(t - 1f, 2);
    }

    // ======================================================================
    // Visual polish
    void UpdateVisuals(float dt)
    {
        float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 4f);
        cur.bg = Color.Lerp(cur.bg, tgt.bg, k);
        cur.ring = Color.Lerp(cur.ring, tgt.ring, k);
        cur.core = Color.Lerp(cur.core, tgt.core, k);
        cur.danger = Color.Lerp(cur.danger, tgt.danger, k);
        cur.accent = Color.Lerp(cur.accent, tgt.accent, k);

        cam.backgroundColor = cur.bg;
        bgGlow.color = Gfx.A(cur.core, 0.16f);

        float beatPhase = Sfx.I.Music.isPlaying ? (Sfx.I.Music.time % Sfx.Beat) / Sfx.Beat : (Time.time % Sfx.Beat) / Sfx.Beat;
        float pulse = Mathf.Exp(-beatPhase * 6f);

        for (int i = 0; i < 2; i++)
        {
            bool active = state != State.Dead && lane == i;
            var rc = Color.Lerp(cur.ring, Color.white, active ? 0.25f : 0f);
            rings[i].startColor = rings[i].endColor = Gfx.A(rc, active ? 0.95f : 0.6f);
            ringGlows[i].startColor = ringGlows[i].endColor = Gfx.A(cur.ring, 0.12f + pulse * 0.1f);
        }

        core.color = Color.Lerp(cur.bg, cur.core, 0.35f);
        core.transform.localScale = Vector3.one * (2.2f + pulse * 0.08f);
        coreRim.color = Gfx.A(cur.core, 0.8f);
        coreRim.transform.localScale = Vector3.one * (2.5f + pulse * 0.12f);
        coreGlow.color = Gfx.A(cur.core, 0.35f + pulse * 0.25f);
        coreGlow.transform.localScale = Vector3.one * (5.5f + pulse * 0.8f);

        stars.localRotation = Quaternion.Euler(0, 0, stars.localEulerAngles.z - dir * dt * 3f);

        // flip progress arc around the core
        if (state == State.Playing)
        {
            float f = Mathf.Clamp01((score - (nextFlip - FLIP_EVERY)) / (float)FLIP_EVERY);
            int n = Mathf.Max(2, (int)(f * 64));
            flipArc.positionCount = n;
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.PI * 0.5f - (i / 63f) * Mathf.PI * 2f * dir;
                flipArc.SetPosition(i, Polar(a, 1.42f));
            }
            flipArc.startColor = flipArc.endColor = Gfx.A(cur.accent, f > 0 ? 0.9f : 0f);
            if (mode != Mode.Duel) flipIn(nextFlip - score);
        }
        else flipArc.positionCount = 0;

        // player
        var pc = SkinColor();
        pCore.color = Color.Lerp(pc, Color.white, 0.35f);
        pGlow.color = Gfx.A(pc, 0.8f);
        float sq = 1f + Mathf.Abs(radius - Lanes[lane]) * 0.6f;
        pCore.transform.localScale = new Vector3(0.36f / sq, 0.36f * sq, 1);
        trail.startColor = Gfx.A(pc, 0.9f);
        trail.endColor = Gfx.A(pc, 0f);

        if (state == State.Menu) UpdateObstacleVisuals(dt);

        // HUD
        scorePunch = Mathf.MoveTowards(scorePunch, 0, Time.unscaledDeltaTime * 5f);
        scoreText.rectTransform.localScale = Vector3.one * (1f + scorePunch * 0.25f);
        // the rings sit at the middle of the screen; the HUD's middle is lower under a notch or Dynamic Island
        float notch = (Screen.height * 0.5f - Screen.safeArea.center.y) / canvas.scaleFactor;
        scoreText.rectTransform.anchoredPosition = new Vector2(0, 4 + notch);
        comboText.rectTransform.anchoredPosition = new Vector2(0, -78 + notch);
        if (tutText.gameObject.activeSelf) tutText.color = Gfx.A(Color.white, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f));

        if (flash.color.a > 0) flash.color = Gfx.A(flash.color, Mathf.MoveTowards(flash.color.a, 0, Time.unscaledDeltaTime * 2.5f));

        if (menuUI.gameObject.activeSelf)
        {
            float gl = Mathf.PerlinNoise(Time.unscaledTime * 3f, 0) > 0.8f ? 18f : 7f;
            titleA.rectTransform.anchoredPosition = new Vector2(-gl, -330);
            titleB.rectTransform.anchoredPosition = new Vector2(gl, -330);
            titleA.color = Gfx.A(cur.accent, 0.9f);
            titleB.color = Gfx.A(cur.danger, 0.9f);
            float ts = 1f + pulse * 0.03f;
            titleMain.rectTransform.localScale = titleA.rectTransform.localScale = titleB.rectTransform.localScale = new Vector3(ts, ts, 1);
            if (Skins[viewing].prism) skinSwatch.color = SkinColor();
        }
    }

    void flipIn(int n) { flipInText.text = "FLIP IN " + Mathf.Max(0, n); }

    void Flash(Color c, float a) => flash.color = Gfx.A(c, a);

    void Popup(Vector3 world, string s, Color c, int size)
    {
        int idx = 0; float least = 99;
        for (int i = 0; i < popups.Count; i++) if (popupLife[i] < least) { least = popupLife[i]; idx = i; }
        var p = popups[idx];
        p.text = s; p.color = c; p.fontSize = size;
        p.gameObject.SetActive(true);
        popupLife[idx] = 1f; popupWorld[idx] = world;
    }

    void UpdatePopups()
    {
        for (int i = 0; i < popups.Count; i++)
        {
            if (popupLife[i] <= 0) continue;
            popupLife[i] -= Time.unscaledDeltaTime * 1.3f;
            var p = popups[i];
            if (popupLife[i] <= 0) { p.gameObject.SetActive(false); continue; }
            float t = 1f - popupLife[i];
            var sp = cam.WorldToScreenPoint(popupWorld[i]);
            float half = p.preferredWidth * 0.5f * canvas.scaleFactor + 24f;
            sp.x = Mathf.Clamp(sp.x, half, Screen.width - half); // keep popups on screen
            p.rectTransform.position = sp + new Vector3(0, t * 120f * canvas.scaleFactor, 0);
            float sc = t < 0.12f ? Mathf.Lerp(0.4f, 1.15f, t / 0.12f) : Mathf.Lerp(1.15f, 1f, (t - 0.12f) * 4f);
            p.rectTransform.localScale = Vector3.one * sc;
            p.color = Gfx.A(p.color, Mathf.Clamp01(popupLife[i] * 3f));
        }
    }

    // ======================================================================
    // Skins & meta
    Color SkinColor()
    {
        var s = Skins[state == State.Menu ? viewing : equipped];
        return s.prism ? Color.HSVToRGB(Time.unscaledTime * 0.35f % 1f, 0.75f, 1f) : s.col;
    }

    bool IsOwned(int i) => Skins[i].cost == 0 || PlayerPrefs.GetInt("own_" + i, 0) == 1;

    void ApplySkin(int i) { viewing = i; }

    void CycleSkin(int d)
    {
        viewing = (viewing + d + Skins.Length) % Skins.Length;
        if (IsOwned(viewing)) { equipped = viewing; PlayerPrefs.SetInt("skin", equipped); }
        Fx.I.Burst(player.position, SkinColor(), 12, 4f, 0.12f, 0.4f);
        RefreshMenu();
    }

    void TrySkinAction()
    {
        var s = Skins[viewing];
        if (IsOwned(viewing)) return;
        if (shards < s.cost) { Fx.I.Shake(0.2f); return; }
        shards -= s.cost;
        PlayerPrefs.SetInt("own_" + viewing, 1);
        PlayerPrefs.SetInt("shards", shards);
        equipped = viewing; PlayerPrefs.SetInt("skin", equipped);
        PlayerPrefs.Save();
        Sfx.I.Unlock();
        Fx.I.Burst(player.position, SkinColor(), 50, 8f, 0.2f, 0.9f);
        Fx.I.Shockwave(player.position, SkinColor(), 5f, 0.5f);
        Flash(SkinColor(), 0.3f);
        WebBridge.Event("unlock_" + s.name.ToLowerInvariant(), s.cost);
        RefreshMenu();
    }

    void RefreshMenu()
    {
        menuBest.text = best > 0 ? "BEST  " + best : "";
        shardText.text = shards.ToString();
        int db = PlayerPrefs.GetInt(DailyKey(), 0);
        int streak = StreakAlive() ? PlayerPrefs.GetInt("streak", 0) : 0;
        dailyLabel.text = "DAILY #" + DailyNum() + (db > 0 ? "\nBEST " + db : streak > 0 ? "\nKEEP YOUR " + streak + "-DAY STREAK" : "");
        if (hapticLabel) hapticLabel.text = PlayerPrefs.GetInt("haptics_off", 0) == 1 ? "VIBRATION OFF" : "VIBRATION ON";
        RefreshAds();
        muteLabel.text = Sfx.I.Muted ? "SOUND OFF" : "SOUND ON";
        echoLabel.text = echoEnabled ? "ECHO MODE: ON   ·   BONUS POINTS" : "ECHO MODE: OFF   ·   TAP FOR A CHALLENGE";
        echoLabel.color = echoEnabled ? Gfx.Hex("#0B0620") : new Color(1, 1, 1, 0.7f);
        echoLabel.fontSize = 30;
        ((Image)echoBtn.targetGraphic).color = echoEnabled ? EchoColor : new Color(1, 1, 1, 0.1f);
        muteLabel.fontSize = 26;

        var s = Skins[viewing];
        skinName.text = s.name;
        skinSwatch.color = s.prism ? SkinColor() : s.col;
        bool owned = IsOwned(viewing);
        skinAction.text = owned ? (viewing == equipped ? "EQUIPPED" : "") : (shards >= s.cost ? "TAP TO UNLOCK · " + s.cost : "LOCKED · " + s.cost + " SHARDS");
        skinAction.color = owned ? new Color(1, 1, 1, 0.5f) : (shards >= s.cost ? Gfx.Hex("#FFD447") : new Color(1, 1, 1, 0.45f));
        var img = skinActionBtn.targetGraphic as Image;
        img.color = !owned && shards >= s.cost ? new Color(1, 0.83f, 0.28f, 0.18f) : new Color(1, 1, 1, 0);
    }

    // ======================================================================
    // Daily challenge + share
    static readonly DateTime Epoch = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc);
    static int DailyNum() => (int)(DateTime.UtcNow.Date - Epoch).TotalDays + 1;
    static int DailySeed() { var d = DateTime.UtcNow; return d.Year * 10000 + d.Month * 100 + d.Day; }
    static string DailyKey() => "daily_" + DailySeed();
    int CurrentBest() => mode == Mode.Daily ? PlayerPrefs.GetInt(DailyKey(), 0) : best;

    string ShareText()
    {
        if (mode == Mode.Duel && duelResult != null)
            return (duelResult == "win" ? "\u2694\uFE0F I beat " : duelResult == "draw" ? "\u2694\uFE0F I tied " : "\u2694\uFE0F I lost to ") + oppName + " in an ORBYT duel " + score + "-" + oppFinal + "\nThink you can take me?";
        var sb = new System.Text.StringBuilder();
        sb.Append(mode == Mode.Daily ? "\U0001F300 ORBYT Daily #" + DailyNum() : "\U0001F300 ORBYT");
        sb.Append("\n");
        // Wordle-style bar: one block per 10 points, colored by tier.
        int blocks = Mathf.Clamp(Mathf.CeilToInt(score / 10f), 1, 10);
        string fill = score >= 80 ? "\U0001F7E8" : score >= 40 ? "\U0001F7EA" : "\U0001F7E6";
        for (int i = 0; i < 10; i++) sb.Append(i < blocks ? fill : "⬛");
        sb.Append("\n");
        sb.Append("\U0001F3AF " + score + " pts");
        if (perfects > 0) sb.Append("  ⚡ " + perfects + " perfect");
        if (maxCombo >= 3) sb.Append("  \U0001F525 x" + maxCombo);
        if (level > 0) sb.Append("  \U0001F504 " + level + " flip" + (level == 1 ? "" : "s"));
        sb.Append("\n");
        if (lastRank > 0) sb.Append("\U0001F3C6 #" + lastRank + (mode == Mode.Daily ? " today" : " all-time") + " of " + lastTotal + "\n");
        sb.Append(score >= 40 ? "Bet you can't beat it." : "One tap. Harder than it looks.");
        return sb.ToString();
    }

    // ======================================================================
    // Duels
    [Serializable] class DuelMsg { public string t, opp, result; public int seed, score, you, lane, oppScore; public float progress; public bool ghost, bot; }

    // Messages from duel.js (a live opponent or a ghost replay: Unity can't tell the difference).
    public void OnDuel(string json)
    {
        var m = JsonUtility.FromJson<DuelMsg>(json);
        if (m == null) return;
        switch (m.t)
        {
            case "start":
                duelSeed = m.seed; oppName = string.IsNullOrEmpty(m.opp) ? "RIVAL" : m.opp; duelGhost = m.ghost; duelBot = m.bot;
                ShowHowTo(false);
                StartRun(Mode.Duel);
                if (duelGhost) Popup(Vector3.down * 1.4f, duelBot ? "PRACTICE BOT" : "GHOST RUN", new Color(1, 1, 1, 0.7f), 44);
                break;
            case "opp":
                if (mode != Mode.Duel) break;
                oppScore = m.score; oppProgress = m.progress; oppLane = m.lane;
                break;
            case "oppDead":
                if (mode != Mode.Duel) break;
                oppAlive = false; oppFinal = m.score; oppScore = m.score;
                if (state == State.Playing)
                {
                    Fx.I.Burst(rival.position, RivalColor, 24, 6f, 0.18f, 0.7f);
                    Popup(Vector3.up * 1.6f, oppName + " CRASHED!", RivalColor, 64);
                    Sfx.I.Perfect(3);
                }
                break;
            case "end":
                if (mode != Mode.Duel) break;
                duelOver = true; duelResult = m.result; oppFinal = m.oppScore;
                if (state == State.Playing)
                {
                    // won while still flying: end the run in style, no crash
                    state = State.Dead; deadTimer = 0.3f;
                    Flash(Gfx.Hex("#FFD447"), 0.35f);
                    Fx.I.Shockwave(player.position, Gfx.Hex("#FFD447"), 8f, 0.6f);
                    Sfx.I.NewBest();
                }
                if (deadUI.gameObject.activeSelf) ShowDuelResult();
                break;
            case "left":
                if (mode != Mode.Duel) break;
                if (!duelOver) { duelOver = true; duelResult = "win"; oppFinal = oppScore; }
                oppAlive = false;
                Popup(Vector3.up * 1.6f, oppName + " LEFT", new Color(1, 1, 1, 0.8f), 52);
                if (deadUI.gameObject.activeSelf) { ShowDuelResult(); dRank.text = oppName + " LEFT THE MATCH"; }
                break;
            case "rematchAsk":
                if (deadUI.gameObject.activeSelf) { dRank.text = oppName + " WANTS A REMATCH!"; dRank.color = RivalColor; }
                break;
        }
    }

    void DuelTick(float dt)
    {
        duelSendT -= Time.unscaledDeltaTime;
        if (duelSendT <= 0)
        {
            duelSendT = 0.1f;
            WebBridge.DuelState(score, progress, lane);
        }
        if (!oppAlive && !passedSent && score > oppFinal)
        {
            passedSent = true;
            WebBridge.DuelPassed(score);
            Popup(Vector3.up * 1.6f, "YOU PASSED " + oppName + "!", Gfx.Hex("#FFD447"), 60);
        }
        hudBest.text = "VS " + oppName + "   " + oppScore;
        int diff = score - oppScore;
        flipInText.text = !oppAlive ? (score > oppFinal ? "YOU WIN!" : "BEAT " + (oppFinal + 1) + " TO WIN") : diff > 0 ? "+" + diff + " AHEAD" : diff < 0 ? (-diff) + " BEHIND" : "TIED";
        flipInText.color = !oppAlive || diff > 0 ? Gfx.Hex("#7CFF6B") : diff < 0 ? RivalColor : new Color(1, 1, 1, 0.7f);
    }

    void ShowDuelResult()
    {
        dStats.text = "YOU " + score + "   ·   " + (duelOver ? oppFinal : oppScore) + " " + oppName;
        dGems.text = "";
        if (!duelOver)
        {
            dHead.text = "WAITING FOR " + oppName + "...";
            dHead.color = new Color(1, 1, 1, 0.8f);
            dRank.text = oppAlive ? oppName + " IS STILL FLYING (" + oppScore + ")" : "";
            dRank.color = RivalColor;
            return;
        }
        dHead.text = duelResult == "win" ? "YOU WIN!" : duelResult == "draw" ? "DRAW!" : "DEFEATED";
        dHead.color = duelResult == "win" ? Gfx.Hex("#FFD447") : duelResult == "draw" ? Gfx.Hex("#25F4EE") : RivalColor;
        if (dRank.text.IndexOf("REMATCH", StringComparison.Ordinal) < 0 && dRank.text.IndexOf("LEFT", StringComparison.Ordinal) < 0)
            dRank.text = duelGhost ? (duelBot ? "vs PRACTICE BOT" : "vs " + oppName + "'s GHOST RUN") : "LIVE DUEL";
        dRank.color = new Color(1, 1, 1, 0.6f);
        retryLabel.text = duelGhost ? "FIND RIVAL" : "REMATCH";
        if (duelResult == "win") { Flash(Gfx.Hex("#FFD447"), 0.3f); Sfx.I.NewBest(); }
    }

    void CreateRival()
    {
        rival = new GameObject("Rival").transform;
        rival.SetParent(transform, false);
        rivalGlow = Spr("glow", sGlow, 1.4f, 18, true, rival);
        rivalCore = Spr("core", sCircle, 0.3f, 19, false, rival);
        rivalTrail = rival.gameObject.AddComponent<TrailRenderer>();
        rivalTrail.sharedMaterial = matAdd ? matAdd : matAlpha;
        rivalTrail.time = 0.3f; rivalTrail.minVertexDistance = 0.05f;
        rivalTrail.widthCurve = new AnimationCurve(new Keyframe(0, 0.22f), new Keyframe(1, 0f));
        rivalTrail.sortingOrder = 17;
        rival.gameObject.SetActive(false);
    }

    void UpdateRival(float dt)
    {
        if (!rival.gameObject.activeSelf) return;
        if (mode != Mode.Duel || state == State.Menu) { rival.gameObject.SetActive(false); return; }
        // ease toward the latest network sample, drifting forward between packets
        oppShown = Mathf.Lerp(oppShown + (oppAlive && state == State.Playing ? w * dt : 0), oppProgress, 1f - Mathf.Exp(-dt * 6f));
        oppRadius = Mathf.Lerp(oppRadius, Lanes[Mathf.Clamp(oppLane, 0, 1)], 1f - Mathf.Exp(-dt * 20f));
        float ang = theta + dir * (oppShown - progress);
        rival.localPosition = Polar(ang, oppRadius);
        oppFade = Mathf.MoveTowards(oppFade, oppAlive ? 1f : 0.15f, dt * 2f);
        rivalCore.color = Gfx.A(Color.Lerp(RivalColor, Color.white, 0.3f), oppFade);
        rivalGlow.color = Gfx.A(RivalColor, 0.6f * oppFade);
        rivalTrail.startColor = Gfx.A(RivalColor, 0.7f * oppFade);
        rivalTrail.endColor = Gfx.A(RivalColor, 0f);
    }


    // ======================================================================
    // ECHO: your previous run rides the rings the other way, replaying your lane switches.
    // Touch it and you're done; slip past it for +2; outlive it (it dies where you died) for +5.
    static readonly Color EchoColor = Gfx.Hex("#C9A8FF");
    const float ECHO_START = 3f;
    readonly List<Vector2> echoRec = new List<Vector2>();   // (run time, lane) at every switch this run
    List<Vector2> echoPlay;                                  // the last run's switches
    float echoDeath, echoAng, echoRad = R_OUT, echoPrevRel;
    int echoIdx, echoDodges;
    bool echoOn, echoGone, echoDemo, echoEnabled, echoKilled;
    Button echoBtn; Text echoLabel;
    Transform echo; SpriteRenderer echoCore, echoGlow, echoHalo; TrailRenderer echoTrail;

    void CreateEcho()
    {
        echo = new GameObject("Echo").transform;
        echo.SetParent(transform, false);
        echoHalo = Spr("halo", sRing, 0.75f, 16, true, echo);
        echoGlow = Spr("glow", sGlow, 1.5f, 17, true, echo);
        echoCore = Spr("core", sCircle, 0.3f, 18, false, echo);
        echoTrail = echo.gameObject.AddComponent<TrailRenderer>();
        echoTrail.sharedMaterial = matAdd ? matAdd : matAlpha;
        echoTrail.time = 0.45f; echoTrail.minVertexDistance = 0.05f;
        echoTrail.widthCurve = new AnimationCurve(new Keyframe(0, 0.24f), new Keyframe(1, 0f));
        echoTrail.sortingOrder = 15;
        echoTrail.startColor = Gfx.A(EchoColor, 0.6f); echoTrail.endColor = Gfx.A(EchoColor, 0f);
        echo.gameObject.SetActive(false);
    }

    string EchoKey() => mode == Mode.Daily ? "echo_daily" : "echo";

    void EchoBegin()
    {
        echoRec.Clear(); echoRec.Add(new Vector2(0, lane));
        echoOn = echoGone = false; echoIdx = 0; echoDodges = 0; echoDemo = false; echoKilled = false;
        echo.gameObject.SetActive(false);
        echoPlay = null;
        if (mode == Mode.Duel || !echoEnabled) return;
        echoPlay = LoadEcho(PlayerPrefs.GetString(EchoKey(), ""), out echoDeath);
        if (echoPlay == null || echoDeath < ECHO_START + 2f)
        {
            // no previous run yet: a demo echo that switches every second or so, so the hook shows up right away
            echoDemo = true;
            echoPlay = new List<Vector2> { new Vector2(0, 1) };
            float t = 0; int l = 1;
            var r = new System.Random(7);
            while (t < 40f) { t += 0.9f + (float)r.NextDouble() * 0.9f; l = 1 - l; echoPlay.Add(new Vector2(t, l)); }
            echoDeath = 40f;
        }
    }

    static List<Vector2> LoadEcho(string s, out float death)
    {
        death = 0;
        if (string.IsNullOrEmpty(s)) return null;
        var parts = s.Split('|');
        if (parts.Length != 2 || !float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out death)) return null;
        var list = new List<Vector2>();
        foreach (var e in parts[0].Split(';'))
        {
            var kv = e.Split(':');
            if (kv.Length == 2 && float.TryParse(kv[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t)) list.Add(new Vector2(t, kv[1] == "0" ? 0 : 1));
        }
        return list.Count > 0 ? list : null;
    }

    void SaveEcho()
    {
        if (mode == Mode.Duel || bot) return;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < echoRec.Count && i < 600; i++)
        {
            if (i > 0) sb.Append(';');
            sb.Append(echoRec[i].x.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)).Append(':').Append((int)echoRec[i].y);
        }
        sb.Append('|').Append(runTime.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        PlayerPrefs.SetString(EchoKey(), sb.ToString());
    }

    void EchoStep(float dt)
    {
        if (echoPlay == null || echoGone) return;
        if (!echoOn)
        {
            if (runTime < ECHO_START) return;
            echoOn = true;
            echoAng = theta + Mathf.PI;   // enters on the far side of the rings
            echoRad = Lanes[(int)echoPlay[0].y];
            echoPrevRel = 180f;
            echo.gameObject.SetActive(true);
            echoTrail.Clear();
            echo.localPosition = Polar(echoAng, echoRad);
            Fx.I.Shockwave(echo.position, EchoColor, 2.5f, 0.45f);
            Popup(Vector3.up * 1.4f, echoDemo ? "DODGE THE ECHO!" : "YOUR LAST RUN IS BACK", EchoColor, 60);
            Sfx.I.Flip();
            WebBridge.Event("echo_spawn", Mathf.RoundToInt(echoDeath));
        }
        while (echoIdx + 1 < echoPlay.Count && echoPlay[echoIdx + 1].x <= runTime) echoIdx++;
        int el = (int)echoPlay[echoIdx].y;
        echoRad = Mathf.Lerp(echoRad, Lanes[el], 1f - Mathf.Exp(-dt * 30f));
        echoAng -= dir * w * dt;   // same speed, opposite way round
        echo.localPosition = Polar(echoAng, echoRad);

        float rel = Mathf.DeltaAngle(echoAng * Mathf.Rad2Deg, theta * Mathf.Rad2Deg);
        bool crossed = Mathf.Sign(rel) != Mathf.Sign(echoPrevRel) && Mathf.Abs(rel) < 90f;
        bool touching = Mathf.Abs(rel) * Mathf.Deg2Rad * radius < HIT_ARC;
        echoPrevRel = rel;
        // ?bot=1 autopilot dodges its echo too
        if (bot && !crossed && EchoNear(lane, 1.6f) && attractSwapCooldown <= 0) { Swap(); attractSwapCooldown = 0.12f; }
        if (crossed || touching)
        {
            if (Mathf.Abs(radius - echoRad) < HIT_RAD)
            {
                Popup(Vector3.up * 1.6f, "YOUR ECHO GOT YOU", EchoColor, 64);
                WebBridge.Event("echo_death", echoDodges);
                echoKilled = true;
                Die(echo.position);
                return;
            }
            if (crossed)
            {
                echoDodges++;
                score += 2; scoreText.text = score.ToString(); scorePunch = 1f;
                Sfx.I.Perfect(Mathf.Min(echoDodges, 6));
                Fx.I.Burst(echo.position, EchoColor, 12, 4f, 0.12f, 0.45f);
                Popup(echo.position * 1.2f, "ECHO DODGE  +2", EchoColor, 52);
                WebBridge.Vibrate(15);
                if (score >= nextFlip) Flip();
            }
        }
        // it dies where your last run died: outlive it
        if (runTime >= echoDeath)
        {
            echoGone = true;
            Fx.I.Burst(echo.position, EchoColor, 30, 7f, 0.2f, 0.8f, 1.6f);
            Fx.I.Shockwave(echo.position, EchoColor, 4f, 0.5f);
            echo.gameObject.SetActive(false);
            score += 5; scoreText.text = score.ToString(); scorePunch = 1f;
            Popup(Vector3.up * 1.4f, echoDemo ? "ECHO GONE  +5" : "YOU OUTLIVED YOUR ECHO  +5", EchoColor, 60);
            Sfx.I.NewBest();
            WebBridge.Event("echo_outlived", Mathf.RoundToInt(echoDeath));
            if (score >= nextFlip) Flip();
        }
    }

    // Is the echo about to cross us in this lane? (autopilot only)
    bool EchoNear(int ln, float reach)
    {
        if (!echoOn || echoGone || echoPlay == null) return false;
        float rel = Mathf.DeltaAngle(echoAng * Mathf.Rad2Deg, theta * Mathf.Rad2Deg);
        int el = (int)echoPlay[echoIdx].y;
        return el == ln && Mathf.Abs(rel) * Mathf.Deg2Rad * Lanes[ln] < reach;
    }

    void EchoVisual()
    {
        if (!echo.gameObject.activeSelf) return;
        if (state != State.Playing) { if (state == State.Menu) echo.gameObject.SetActive(false); return; }
        float p = 0.5f + 0.5f * Mathf.Sin(Time.time * 7f);
        echoCore.color = Gfx.A(Color.Lerp(EchoColor, Color.white, 0.35f), 0.85f);
        echoGlow.color = Gfx.A(EchoColor, 0.45f + 0.15f * p);
        echoHalo.color = Gfx.A(EchoColor, 0.35f + 0.25f * p);
        echoHalo.transform.localScale = Vector3.one * (0.7f + 0.12f * p);
    }

    // ======================================================================
    // Pause: the HUD button, Android back, and leaving the app (calls, notifications, home)
    void BuildPause(Transform root)
    {
        pauseUI = Fill("Pause", root);
        var shade = pauseUI.gameObject.AddComponent<Image>();
        shade.color = new Color(0.02f, 0.01f, 0.08f, 0.82f);
        var safe = Fill("Safe", pauseUI); safe.gameObject.AddComponent<SafeArea>();
        Vector2 TOP = new Vector2(0.5f, 1), BOT = new Vector2(0.5f, 0);
        Label(safe, "PAUSED", 120, TOP, new Vector2(0, -420), Color.white);
        Btn(safe, "RESUME", 80, BOT, new Vector2(0, 560), new Vector2(600, 180), Color.white, Gfx.Hex("#0B0620"), () => Resume(), out _, 0.5f);
        Btn(safe, "HOME", 40, BOT, new Vector2(0, 385), new Vector2(600, 110), new Color(1, 1, 1, 0.12f), Color.white, () =>
        {
            paused = false; pauseUI.gameObject.SetActive(false);
            Sfx.I.Music.UnPause();
            if (mode == Mode.Duel) WebBridge.DuelLeave();
            EnterMenu();
        }, out _, 0.8f);
        pauseUI.gameObject.SetActive(false);
    }

    void Pause()
    {
        if (state != State.Playing || paused || mode == Mode.Duel) return;   // a live duel can't be paused
        paused = true; resumeIn = 0;
        Time.timeScale = 0f;
        Sfx.I.Music.Pause();
        pauseUI.gameObject.SetActive(true);
        PlayerPrefs.Save();
    }

    void Resume()
    {
        if (!paused || resumeIn > 0) return;
        resumeIn = 3f; lastCount = 0;   // 3-2-1 so nobody crashes the instant they come back
        pauseUI.gameObject.SetActive(false);
    }

    void TickPause()
    {
        if (resumeIn <= 0) return;
        resumeIn -= Time.unscaledDeltaTime;
        int n = Mathf.CeilToInt(resumeIn);
        if (n > 0 && n != lastCount) { lastCount = n; Popup(Vector3.up * 1.6f, n.ToString(), Color.white, 150); Sfx.I.Click(); }
        if (resumeIn <= 0)
        {
            paused = false; resumeIn = 0;
            Time.timeScale = 1f;
            Sfx.I.Music.UnPause();
        }
    }

    void OnApplicationPause(bool p) { if (p) Pause(); }
    void OnApplicationFocus(bool f) { if (!f && Mobile.Native) Pause(); }

    void Back()
    {
        if (howUI && howUI.parent.gameObject.activeSelf) { ShowHowTo(false); return; }
        if (paused) { if (resumeIn <= 0) Resume(); return; }
        switch (state)
        {
            case State.Playing: Pause(); break;
            case State.Dead: if (deadUI.gameObject.activeSelf) { if (mode == Mode.Duel) WebBridge.DuelLeave(); EnterMenu(); } break;
            case State.Menu: Mobile.MoveToBack(); break;
        }
    }

    // Daily streak: play the daily on consecutive days for growing shard bonuses (5 per day, max 50).
    bool StreakAlive()
    {
        int last = PlayerPrefs.GetInt("streak_day", 0);
        return last == DailyNum() || last == DailyNum() - 1;
    }

    int DailyStreak()
    {
        int today = DailyNum(), last = PlayerPrefs.GetInt("streak_day", 0);
        if (last == today) return 0;   // already counted today
        int streak = last == today - 1 ? PlayerPrefs.GetInt("streak", 0) + 1 : 1;
        PlayerPrefs.SetInt("streak", streak);
        PlayerPrefs.SetInt("streak_day", today);
        int gain = Mathf.Min(streak * 5, 50);
        shards += gain;
        return gain;
    }

    // ======================================================================
    // How to play
    void BuildHowTo(Transform root)
    {
        var howShade = Fill("HowTo", root);
        var shade = howShade.gameObject.AddComponent<Image>();
        shade.color = new Color(0.02f, 0.01f, 0.08f, 0.94f);
        var hs = Fill("Safe", howShade); hs.gameObject.AddComponent<SafeArea>();
        howUI = hs;
        Vector2 TOP = new Vector2(0.5f, 1), BOT = new Vector2(0.5f, 0);
        Label(howUI, "HOW TO PLAY", 84, TOP, new Vector2(0, -230), Color.white);
        var rows = new (string title, string body, Color c, int icon)[]
        {
            ("TAP", "Tap anywhere to jump between the inner and outer orbit.", Color.white, 0),
            ("DODGE", "Spikes ride the rings. Touch one and your run is over.", Gfx.Hex("#FF2E63"), 1),
            ("PERFECT", "Switch at the last second for a PERFECT. Chain them for combo points.", Gfx.Hex("#25F4EE"), 1),
            ("FLIP", "Every 25 points the orbit reverses direction and the colors change.", Gfx.Hex("#FFD447"), 2),
            ("ECHO", "Optional (menu): your last run comes back the other way. Dodge +2, outlive +5.", EchoColor, 2),
            Mobile.Native
                ? ("DAILY", "A new course every day. Play it on back-to-back days for a growing shard bonus.", RivalColor, 2)
                : ("MODES", "DAILY: one course for everyone, ranked. DUEL: race a rival live.", RivalColor, 2),
        };
        for (int i = 0; i < rows.Length; i++)
        {
            float y = -380 - i * 170;
            var r = rows[i];
            var iconRt = Rect("icon", howUI, TOP, new Vector2(-400, y - 20), new Vector2(64, 64));
            var img = iconRt.gameObject.AddComponent<Image>();
            img.sprite = r.icon == 1 ? sSquare : r.icon == 2 ? sRing : sCircle;
            img.color = r.c; img.raycastTarget = false;
            if (r.icon == 1) iconRt.localRotation = Quaternion.Euler(0, 0, 45);
            if (r.icon == 2) iconRt.sizeDelta = new Vector2(84, 84);
            var t = Label(howUI, r.title, 44, TOP, new Vector2(40, y), r.c);
            t.alignment = TextAnchor.MiddleLeft; t.rectTransform.sizeDelta = new Vector2(720, 60);
            var b = Label(howUI, r.body, 32, TOP, new Vector2(40, y - 70), new Color(1, 1, 1, 0.75f), FontStyle.Normal);
            b.alignment = TextAnchor.UpperLeft; b.horizontalOverflow = HorizontalWrapMode.Wrap;
            b.rectTransform.sizeDelta = new Vector2(720, 90);
        }
        Btn(howUI, "GOT IT", 64, BOT, new Vector2(0, 220), new Vector2(560, 160), Color.white, Gfx.Hex("#0B0620"), () => ShowHowTo(false), out _, 0.5f);
        howShade.gameObject.SetActive(false);
    }

    void ShowHowTo(bool on)
    {
        if (!howUI) return;
        howUI.parent.gameObject.SetActive(on);
        if (!on) { PlayerPrefs.SetInt("howto", 1); PlayerPrefs.Save(); }
    }
}
