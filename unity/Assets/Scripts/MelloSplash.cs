using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The studio's sign when the app opens: every Mello Vibes game starts with it. Same picture, timing and sound as the UI
// Toolkit version in Off Duty, Tow Yard, Wide Awake, Go Code, Everybody Lifts and Nightsink. This one is for the games
// with a uGUI interface; the file is the same in all of them.
// It goes up by itself before the scene loads and lies over everything. The phone's own launch screen (IosBuild) shows the
// same mark at the same size, so the first frame doesn't jump. A tap skips it. Phones only: the web builds have their own opening.
public class MelloSplash : MonoBehaviour
{
    public static readonly Color Back = new Color(.125f, .149f, .18f);
    public const float MarkSize = .4f;        // of the screen's width, as in the launch screen
    const float Wide = 800f, Length = 2.7f;   // the layout's width in units; seconds before the curtain opens

    static MelloSplash I;
    static readonly List<Action> later = new List<Action>();
    public static bool Showing => I;

    // Runs this when the splash has gone, or now if there isn't one. For things that put a system prompt on the screen: a prompt
    // stops the game, so an earlier one would freeze the curtain half open.
    public static void Then(Action a) { if (I) later.Add(a); else a(); }

    Canvas canvas;
    CanvasGroup inkGroup;
    RectTransform mark, dot;
    Image glow;
    Shape curtain, rings;
    readonly List<Text> letters = new List<Text>();
    AudioSource sound;
    float clock, leave = -1f, spin, spun, stood;
    int calm;
    bool still = true, rung;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Clear() { I = null; later.Clear(); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Open()
    {
#if UNITY_EDITOR
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MV_SPLASH"))) return;   // the editor's tests and bots go straight in
#elif !(UNITY_IOS || UNITY_ANDROID)
        return;
#endif
        var go = new GameObject("MelloSplash");
        DontDestroyOnLoad(go);
        I = go.AddComponent<MelloSplash>();
    }

    void Awake()
    {
        AudioListener.pause = true;   // the game's music waits for the curtain
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        gameObject.AddComponent<GraphicRaycaster>();   // with the curtain: taps don't reach the game

        curtain = Make<Shape>("Curtain", transform);
        curtain.raycastTarget = true;
        curtain.draw = DrawCurtain;
        var cr = curtain.rectTransform; cr.anchorMin = Vector2.zero; cr.anchorMax = Vector2.one; cr.sizeDelta = Vector2.zero;

        var ink = new GameObject("Ink", typeof(RectTransform)).GetComponent<RectTransform>();
        ink.SetParent(transform, false);
        inkGroup = ink.gameObject.AddComponent<CanvasGroup>(); inkGroup.blocksRaycasts = false;

        glow = Make<Image>("Glow", ink);
        glow.sprite = Disc(128, d => { float k = Mathf.Clamp01(1 - d); return k * k * (3 - 2 * k) * .42f; });
        glow.rectTransform.sizeDelta = Vector2.one * 1300;

        rings = Make<Shape>("Rings", ink);
        rings.draw = DrawRings;
        rings.rectTransform.sizeDelta = Vector2.one * 10;

        const float M = Wide * MarkSize;
        var m = Make<RawImage>("Mark", ink);
        m.texture = Resources.Load<Texture2D>("Mello/mark");
        mark = m.rectTransform; mark.sizeDelta = Vector2.one * M;

        var d2 = Make<Image>("Dot", mark);
        d2.sprite = Disc(64, d => Mathf.Clamp01((1 - d) * 32));
        d2.color = Hex(0x3EE8FF);
        dot = d2.rectTransform; dot.sizeDelta = Vector2.one * (M * 54 / 512);

        var font = Resources.Load<Font>("Fonts/LilitaOne");
        float width = 0;
        foreach (char c in "mellovibes")
        {
            var t = Make<Text>(c.ToString(), ink);
            t.font = font; t.fontSize = 112; t.text = c.ToString(); t.color = Hex(0xF6F0DF);
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.rectTransform.sizeDelta = new Vector2(t.preferredWidth, 140);
            width += t.preferredWidth;
            letters.Add(t);
        }
        float x = -width / 2;
        foreach (var t in letters) { float w = t.rectTransform.sizeDelta.x; t.rectTransform.anchoredPosition = new Vector2(x + w / 2, 0); x += w; }

        sound = gameObject.AddComponent<AudioSource>();
        sound.playOnAwake = false; sound.ignoreListenerPause = true; sound.volume = .8f;   // the game's mute still counts: it's the listener's volume
        sound.clip = Resources.Load<AudioClip>("Mello/ident");
        Fit(); Pose();
    }

    void Update()
    {
        Fit();
        float real = Time.unscaledDeltaTime, dt = Mathf.Min(real, .034f);
        if (still)
        {
            // the game is still being built behind the launch picture, where a pause can't be seen
            stood += real; calm = real < .05f ? calm + 1 : 0;
            if (calm < 3 && stood < 1.6f) return;
            still = false;
        }
        clock += dt;
        if (!rung && clock > .32f) { rung = true; if (sound.clip) sound.Play(); }
        if (leave < 0 && (clock > Length || clock > .5f && Pressed())) Leave();
        if (leave >= 0) leave += dt / .62f;
        Pose();
        if (leave >= 1) { Destroy(gameObject); Done(); }
    }

    void Leave()
    {
        leave = 0;
        AudioListener.pause = false;
    }

    static void Done()
    {
        I = null;
        var run = later.ToArray(); later.Clear();
        foreach (var a in run) try { a(); } catch (Exception e) { Debug.LogException(e); }
    }

    void OnDestroy() { if (I == this) { if (leave < 0) AudioListener.pause = false; I = null; } }

    static bool Pressed()
    {
        for (int i = 0; i < Input.touchCount; i++) if (Input.GetTouch(i).phase == TouchPhase.Began) return true;
        return Input.anyKeyDown;
    }

    // ---- the picture (y goes up here) ----
    static float Out(float a, float b, float t) { t = Mathf.Clamp01((t - a) / (b - a)); return 1 - Mathf.Pow(1 - t, 3); }
    static float Pop(float t) => t <= 0 ? 0 : 1 - Mathf.Exp(-t * 7) * Mathf.Cos(t * 11);

    float first = 1f;   // the launch screen's mark is 40% of the width: in landscape that's bigger than the layout's
    void Fit()
    {
        float u = Mathf.Min(Screen.width, Screen.height * .6f) / Wide;
        canvas.scaleFactor = u;
        first = Screen.width / Wide / u;
    }

    void Pose()
    {
        float t = clock, up = Out(.18f, .75f, t), bye = Mathf.Clamp01(leave * 1.7f); bye *= bye;
        float beat = 1 + (t > .34f ? .07f * Mathf.Exp(-(t - .34f) * 6) : 0) + .012f * Mathf.Sin(t * 4.2f) * up;
        inkGroup.alpha = 1 - bye;
        mark.anchoredPosition = new Vector2(0, 78 * up);
        mark.localScale = Vector3.one * (Mathf.Lerp(first, .82f, up) * beat * (1 + bye * 1.6f));
        glow.color = new Color(.42f, .24f, .86f, up);
        glow.rectTransform.anchoredPosition = new Vector2(0, 60);
        glow.rectTransform.localScale = Vector3.one * (1 + .04f * Mathf.Sin(t * 2.1f));

        // the dot waits where the launch screen drew it, then goes round
        spun = Mathf.MoveTowards(spun, t < .2f ? 0 : 1, Time.unscaledDeltaTime * 3);
        spin += spun * Mathf.Min(Time.unscaledDeltaTime, .034f) * 250;
        float a = (spin - 42) * Mathf.Deg2Rad, r = Wide * MarkSize * 214 / 512;
        dot.anchoredPosition = new Vector2(Mathf.Cos(a) * r, -Mathf.Sin(a) * r);

        for (int i = 0; i < letters.Count; i++)
        {
            float s = t - .42f - i * .045f, k = Pop(s);
            float wave = Mathf.Sin(t * 5 - i * .62f) * 7 * Mathf.Exp(-Mathf.Max(0, s - .3f) * .9f) * Mathf.Clamp01(s * 3);
            var l = letters[i]; var c = l.color; c.a = Mathf.Clamp01(s * 9); l.color = c;
            var rt = l.rectTransform;
            rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -168 - (1 - k) * 60 - wave - bye * 40);
            rt.localScale = Vector3.one * Mathf.Lerp(.6f, 1, k);
        }
        rings.SetVerticesDirty();
        if (leave >= 0) curtain.SetVerticesDirty();
    }

    // sound waves from the sign
    void DrawRings(VertexHelper v, Rect r)
    {
        for (int i = 0; i < 4; i++)
        {
            float s = clock - .34f - i * .75f, k = s / 2.2f;
            if (s < 0 || k > 1) continue;
            var c = Hex(i % 2 == 0 ? 0x8B5CFF : 0xFF3D7F); c.a = (1 - k) * (1 - k) * .5f;
            Ring(v, new Vector2(0, 78), 150 + 236 * (1 - (1 - k) * (1 - k)), 7 * (1 - k) + 1, c);
        }
    }

    // the dark background; at the end a hole opens in the middle and the game shows through it
    void DrawCurtain(VertexHelper v, Rect r)
    {
        if (leave <= 0)
        {
            v.AddVert(new Vector3(r.xMin, r.yMin), Back, Vector2.zero); v.AddVert(new Vector3(r.xMin, r.yMax), Back, Vector2.zero);
            v.AddVert(new Vector3(r.xMax, r.yMax), Back, Vector2.zero); v.AddVert(new Vector3(r.xMax, r.yMin), Back, Vector2.zero);
            v.AddTriangle(0, 1, 2); v.AddTriangle(2, 3, 0);
            return;
        }
        float k = Mathf.Clamp01(leave), far = r.size.magnitude * .62f, hole = far * k * k * (3 - 2 * k) + 2;
        var at = r.center + Vector2.up * 78;
        Ring(v, at, hole + far, far * 2, Back);
        Ring(v, at, hole, 14 * (1 - k) + 2, Hex(0xFFD23F));
    }

    // a circle's outline with soft edges
    static void Ring(VertexHelper v, Vector2 at, float radius, float width, Color c)
    {
        const int N = 96;
        int b = v.currentVertCount;
        float i1 = Mathf.Max(0, radius - width / 2), o1 = radius + width / 2, soft = 1f;
        var clear = c; clear.a = 0;
        for (int i = 0; i <= N; i++)
        {
            float a = i * Mathf.PI * 2 / N; var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            v.AddVert(at + d * Mathf.Max(0, i1 - soft), clear, Vector2.zero); v.AddVert(at + d * i1, c, Vector2.zero);
            v.AddVert(at + d * o1, c, Vector2.zero); v.AddVert(at + d * (o1 + soft), clear, Vector2.zero);
            if (i == 0) continue;
            int p = b + (i - 1) * 4, q = p + 4;
            for (int j = 0; j < 3; j++) { v.AddTriangle(p + j, p + j + 1, q + j + 1); v.AddTriangle(p + j, q + j + 1, q + j); }
        }
    }

    class Shape : MaskableGraphic
    {
        public Action<VertexHelper, Rect> draw;
        protected override void OnPopulateMesh(VertexHelper v) { v.Clear(); draw?.Invoke(v, rectTransform.rect); }
    }

    static T Make<T>(string name, Transform parent) where T : Graphic
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var g = go.AddComponent<T>(); g.raycastTarget = false;
        return g;
    }

    static Color Hex(int rgb) => new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);

    static Sprite Disc(int n, Func<float, float> alpha)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[n * n]; float c = (n - 1) / 2f;
        for (int i = 0; i < px.Length; i++) { float x = (i % n - c) / c, y = (i / n - c) / c; px[i] = new Color(1, 1, 1, alpha(Mathf.Sqrt(x * x + y * y))); }
        t.SetPixels(px); t.Apply();
        return Sprite.Create(t, new Rect(0, 0, n, n), Vector2.one / 2);
    }
}
