using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

// Đọc phím: tự chạy được với cả Input Manager cũ lẫn Input System mới.
static class In
{
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
    static bool K(Key k) { var kb = Keyboard.current; return kb != null && kb[k].isPressed; }
    public static bool Left => K(Key.LeftArrow) || K(Key.A);
    public static bool Right => K(Key.RightArrow) || K(Key.D);
    public static bool Gas => K(Key.UpArrow) || K(Key.W);
    public static bool Brake => K(Key.DownArrow) || K(Key.S) || K(Key.Space);
    public static bool Pause { get { var kb = Keyboard.current; return kb != null && (kb[Key.Escape].wasPressedThisFrame || kb[Key.P].wasPressedThisFrame); } }
#else
    public static bool Left => Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A);
    public static bool Right => Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D);
    public static bool Gas => Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W);
    public static bool Brake => Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.Space);
    public static bool Pause => Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P);
#endif
}

// Tự tạo game khi bấm Play, trong bất kỳ scene nào.
public static class TurboRushBoot
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Go() { new GameObject("TurboRush").AddComponent<RaceGame>(); }
}

public class RaceGame : MonoBehaviour
{
    const int N = 1100; const float STEP = 4f, HW = 8f;      // số đoạn đường, độ dài mỗi đoạn (m), nửa bề rộng đường (m)
    enum St { Menu, Help, Count, Play, Pause, Finish, Done, Over, Bye }
    class Ent { public Transform t; public float s, x, hw, speed, yaw; public bool solid, hard, oil, traffic, flat, orient, done; }

    St st = St.Menu;
    readonly Vector3[] P = new Vector3[N + 1]; readonly float[] Th = new float[N + 1], Cv = new float[N + 1];
    readonly List<Ent> ents = new List<Ent>(); readonly float[] cpS = new float[3];
    float finishS, s = 12f, x, speed, timeLeft, elapsed, cd, shake, oil, msgT, demoT, finT, lean, uu = 1f;
    int cpNext; string msg = "";
    Camera cam; Transform playerT; Texture2D carTex; GUIStyle ls, bs;
    readonly Color sky = new Color(.62f, .8f, .96f);

    // ================= Khởi tạo =================
    void Awake()
    {
        BuildTrack(); BuildMesh();
        cam = Camera.main;
        if (cam == null) { var g = new GameObject("Main Camera"); g.tag = "MainCamera"; cam = g.AddComponent<Camera>(); g.AddComponent<AudioListener>(); }
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = sky; cam.farClipPlane = 500; cam.fieldOfView = 62;
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = sky;
        RenderSettings.fogStartDistance = 120; RenderSettings.fogEndDistance = 440;
        carTex = Resources.Load<Texture2D>("Images/Cars/player_red");
        playerT = Make("Images/Cars/player_red", 2.3f, 0, 0).t; ents.RemoveAt(ents.Count - 1);
        Spawn(); cam.transform.position = World(s - 9, 0) + Vector3.up * 3.6f;
    }

    // ================= Đường đua =================
    void BuildTrack()
    {
        for (int i = 0; i < N; i++)
        {
            float f = Mathf.Clamp01((i - 40) / 40f) * Mathf.Clamp01((N - 70 - i) / 30f);
            Cv[i] = f * (0.011f * Mathf.Sin(i * 0.021f) + 0.009f * Mathf.Sin(i * 0.057f + 1f));
        }
        for (int i = 0; i < N; i++)
        {
            P[i + 1] = P[i] + new Vector3(Mathf.Sin(Th[i]), 0, Mathf.Cos(Th[i])) * STEP;
            Th[i + 1] = Th[i] + Cv[i];
        }
        float h0 = 5f * Mathf.Sin(2f);
        for (int i = 0; i <= N; i++) P[i].y = (9f * Mathf.Sin(i * 0.025f) + 5f * Mathf.Sin(i * 0.009f + 2f) - h0) * Mathf.Clamp01(i / 50f);
        finishS = (N - 40) * STEP;
        for (int k = 0; k < 3; k++) cpS[k] = finishS * 0.25f * (k + 1);
    }
    void At(float sp, out Vector3 p, out Vector3 right, out Vector3 fwd)
    {
        float f = Mathf.Clamp(sp / STEP, 0, N - 1.001f); int i = (int)f; float t = f - i;
        p = Vector3.Lerp(P[i], P[i + 1], t);
        float th = Mathf.Lerp(Th[i], Th[i + 1], t);
        right = new Vector3(Mathf.Cos(th), 0, -Mathf.Sin(th));
        fwd = (P[i + 1] - P[i]).normalized;
    }
    Vector3 World(float sp, float xp) { At(sp, out var p, out var r, out var f); return p + r * xp; }
    float Yaw(float sp) { float f = Mathf.Clamp(sp / STEP, 0, N - 1.001f); int i = (int)f; return Mathf.Lerp(Th[i], Th[i + 1], f - i) * Mathf.Rad2Deg; }
    float Curv(float sp) { return Cv[Mathf.Clamp((int)(sp / STEP), 0, N - 1)] / STEP; }

    Texture2D Tex(int w, int h, System.Func<int, int, Color> f, FilterMode fm)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, true);
        for (int y = 0; y < h; y++) for (int x2 = 0; x2 < w; x2++) t.SetPixel(x2, y, f(x2, y));
        t.wrapMode = TextureWrapMode.Repeat; t.filterMode = fm; t.anisoLevel = 8; t.Apply(); return t;
    }
    Material Mat(Texture2D t)
    {
        var sh = Shader.Find("Unlit/Texture"); if (sh == null) sh = Shader.Find("Sprites/Default");
        return new Material(sh) { mainTexture = t };
    }
    void BuildMesh()
    {
        var grass = Mat(Tex(1, 2, (a, y) => y == 0 ? new Color(.30f, .68f, .35f) : new Color(.26f, .61f, .31f), FilterMode.Bilinear));
        var curb = Mat(Tex(1, 2, (a, y) => y == 0 ? new Color(.86f, .15f, .15f) : Color.white, FilterMode.Point));
        var road = Mat(Tex(64, 64, (a, y) =>
        {
            bool edge = a < 2 || a > 61, dash = y < 32 && ((a >= 20 && a <= 22) || (a >= 41 && a <= 43));
            if (edge || dash) return Color.white;
            return y < 32 ? new Color(.34f, .34f, .37f) : new Color(.31f, .31f, .34f);
        }, FilterMode.Bilinear));
        float[][] rb = { new[] { -120f, -HW - 1.5f }, new[] { -HW - 1.5f, -HW }, new[] { -HW, HW }, new[] { HW, HW + 1.5f }, new[] { HW + 1.5f, 120f } };
        int[] sub = { 0, 1, 2, 1, 0 }; float[] tile = { 20, 3, 12, 3, 20 };
        var vs = new List<Vector3>(); var uv = new List<Vector2>();
        var tr = new List<int>[] { new List<int>(), new List<int>(), new List<int>() };
        for (int i = 0; i <= N; i++)
        {
            At(i * STEP, out var p, out var r, out var f);
            for (int k = 0; k < 5; k++)
            {
                float v = i * STEP / tile[k];
                vs.Add(p + r * rb[k][0]); uv.Add(new Vector2(0, v));
                vs.Add(p + r * rb[k][1]); uv.Add(new Vector2(1, v));
            }
        }
        for (int i = 0; i < N; i++) for (int k = 0; k < 5; k++)
        {
            int a = (i * 5 + k) * 2, b = a + 1, c = ((i + 1) * 5 + k) * 2, d = c + 1;
            tr[sub[k]].AddRange(new[] { a, c, b, b, c, d, a, b, c, b, d, c }); // 2 mặt để chắc chắn nhìn thấy đường
        }
        var m = new Mesh { name = "Track" }; m.SetVertices(vs); m.SetUVs(0, uv); m.subMeshCount = 3;
        for (int k = 0; k < 3; k++) m.SetTriangles(tr[k], k);
        m.RecalculateBounds();
        var go = new GameObject("Track"); go.AddComponent<MeshFilter>().sharedMesh = m;
        go.AddComponent<MeshRenderer>().sharedMaterials = new[] { grass, curb, road };
    }

    // ================= Vật thể (ảnh trong Resources/Images) =================
    Sprite Spr(string path)
    {
        var sp = Resources.Load<Sprite>(path);
        if (sp == null) { var t = Resources.Load<Texture2D>(path); if (t != null) sp = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(.5f, 0), 100); }
        return sp;
    }
    Ent Make(string path, float worldW, float sp, float xp)
    {
        var go = new GameObject(path.Substring(path.LastIndexOf('/') + 1));
        var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = Spr(path);
        if (sr.sprite != null) go.transform.localScale = Vector3.one * (worldW / sr.sprite.bounds.size.x);
        var e = new Ent { t = go.transform, s = sp, x = xp, yaw = Yaw(sp) };
        e.t.position = World(sp, xp); ents.Add(e); return e;
    }
    void Spawn()
    {
        foreach (var e in ents) if (e.t) Destroy(e.t.gameObject);
        ents.Clear();
        var r = new System.Random(7);
        System.Func<float, float, float> F = (a, b) => a + (float)r.NextDouble() * (b - a);
        for (float sp = 20; sp < finishS + 80; sp += F(10, 18))
            foreach (int sd in new[] { -1, 1 })
                if (r.NextDouble() < .75) { var e = Make("Images/Scenery/tree", F(5, 8), sp, sd * F(HW + 4, HW + 30)); e.solid = e.hard = true; e.hw = .8f; }
        for (float sp = 60; sp < finishS; sp += F(90, 140))
            Make("Images/Scenery/building", F(18, 26), sp, (r.Next(2) * 2 - 1) * F(HW + 30, HW + 55));
        string[] nm = { "cone", "barrel", "rock", "roadblock", "oil" };
        float[] ww = { 1.1f, 1.3f, 2.4f, 4.5f, 5f }, hw = { .5f, .6f, 1f, 2f, 2.2f };
        for (float sp = 140; sp < finishS - 120; sp += F(22, 45))
        {
            bool near = Mathf.Abs(sp - finishS) < 40; foreach (var c in cpS) if (Mathf.Abs(sp - c) < 25) near = true;
            if (near) continue;
            int k = r.Next(5); float xp = F(-HW + 2.5f, HW - 2.5f); int cnt = k == 0 ? 3 : 1;
            for (int j = 0; j < cnt; j++)
            {
                var e = Make("Images/Obstacles/" + nm[k], ww[k], sp + (cnt > 1 ? (j - 1) * 3 : 0), xp + (cnt > 1 ? (j - 1) * 1.3f : 0));
                e.hw = hw[k]; if (k == 4) { e.oil = true; e.flat = true; } else e.solid = true;
            }
        }
        string[] cars = { "blue", "yellow", "green", "white" };
        for (int i = 0; i < 36; i++)
        {
            var e = Make("Images/Cars/traffic_" + cars[r.Next(4)], 2.3f, F(250, finishS - 200), new[] { -5.3f, 0f, 5.3f }[r.Next(3)]);
            e.traffic = true; e.hw = 1.1f; e.speed = F(14, 26);
        }
        foreach (var c in cpS) { var e = Make("Images/Scenery/checkpoint", 26f, c, 0); e.orient = true; }
        var fin = Make("Images/Scenery/finish", 26f, finishS, 0); fin.orient = true;
    }

    // ================= Luật chơi =================
    void StartGame() { Spawn(); s = 12; x = 0; speed = 0; timeLeft = 40; elapsed = 0; cpNext = 0; oil = shake = 0; cd = 3.6f; st = St.Count; }
    void ToMenu() { Spawn(); s = 12; x = 0; speed = 0; demoT = 0; st = St.Menu; }
    void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
        st = St.Bye;
    }
    void Msg(string m) { msg = m; msgT = 2f; }
    void MoveTraffic(float dt)
    {
        foreach (var e in ents) if (e.traffic)
        {
            e.s += e.speed * dt;
            if (e.s > finishS - 30) e.t.gameObject.SetActive(false); else e.t.position = World(e.s, e.x);
        }
    }
    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, .05f);
        msgT = Mathf.Max(0, msgT - dt); shake = Mathf.Max(0, shake - dt);
        if (In.Pause) { if (st == St.Play) st = St.Pause; else if (st == St.Pause) st = St.Play; }
        switch (st)
        {
            case St.Menu: case St.Help: case St.Bye:
                demoT += dt; s += 22 * dt; if (s > (N - 120) * STEP) s = 12; x = Mathf.Sin(demoT * .7f) * 3; speed = 22; MoveTraffic(dt); break;
            case St.Count:
                cd -= dt; MoveTraffic(dt); if (cd <= 0) { st = St.Play; Msg("XUẤT PHÁT!"); } break;
            case St.Play: case St.Finish: MoveTraffic(dt); Drive(dt); break;
        }
    }
    void Drive(float dt)
    {
        bool play = st == St.Play; float maxV = 55f, steer = 0;
        if (play)
        {
            steer = (In.Right ? 1 : 0) - (In.Left ? 1 : 0);
            x += steer * dt * (2f + speed * .15f) * Mathf.Clamp01(speed / 4f);
            if (In.Gas) speed += 18 * dt; else if (In.Brake) speed -= 45 * dt; else speed -= 7 * dt;
            elapsed += dt; timeLeft -= dt;
            if (timeLeft <= 0) { timeLeft = 0; st = St.Over; return; }
        }
        else { speed -= 25 * dt; finT += dt; }
        lean = Mathf.Lerp(lean, -steer * 4f * speed / 55f, dt * 8);
        if (Mathf.Abs(x) > HW) { maxV = 16f; if (speed > maxV) speed -= 35 * dt; }
        if (oil > 0) { oil -= dt; x += Mathf.Sin(elapsed * 16f) * dt * 5f; }
        x -= Curv(s) * speed * speed * .08f * dt;
        speed = Mathf.Clamp(speed, 0, maxV); x = Mathf.Clamp(x, -HW - 22, HW + 22);
        float ns = Mathf.Min(s + speed * dt, finishS + 60);
        foreach (var e in ents)
        {
            if (e.done || !(e.solid || e.oil || e.traffic)) continue;
            if (e.s < s - 1.5f || e.s > ns + 1.5f || Mathf.Abs(e.x - x) > e.hw + 1f) continue;
            if (e.oil) { e.done = true; oil = 1.2f; speed *= .8f; }
            else if (e.traffic) { if (speed > e.speed) { speed = e.speed * .6f; ns = Mathf.Min(ns, e.s - 2.2f); shake = .35f; } }
            else { e.done = true; speed = Mathf.Min(speed, e.hard ? 10f : 28f); shake = .35f; }
        }
        s = Mathf.Max(s, ns);
        if (play && cpNext < 3 && s >= cpS[cpNext]) { cpNext++; timeLeft += 20; Msg("CHECKPOINT " + cpNext + "/3   +20s"); }
        if (play && s >= finishS)
        {
            st = St.Finish; finT = 0; Msg("VỀ ĐÍCH!");
            float b = PlayerPrefs.GetFloat("tr_best", 0); if (b <= 0 || elapsed < b) PlayerPrefs.SetFloat("tr_best", elapsed);
        }
        else if (st == St.Finish && ((finT > 2.2f && speed < 8f) || finT > 6f)) st = St.Done;
    }

    void LateUpdate()
    {
        if (cam == null) return;
        float yaw = cam.transform.eulerAngles.y;
        playerT.position = World(s, x); playerT.rotation = Quaternion.Euler(0, yaw, lean);
        var tpos = World(s - 9, x * .65f) + Vector3.up * 3.6f;
        if (shake > 0) tpos += Random.insideUnitSphere * shake * .5f;
        var look = World(s + 14, x * .4f) + Vector3.up * 1.2f;
        cam.transform.position = tpos;
        cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, Quaternion.LookRotation(look - tpos), Mathf.Clamp01(Time.deltaTime * 10f));
        cam.fieldOfView = 62f + speed / 55f * 10f;
        foreach (var e in ents)
        {
            if (e.t == null) continue;
            if (e.flat) { e.t.position = World(e.s, e.x) + Vector3.up * .06f; e.t.rotation = Quaternion.Euler(90, e.yaw, 0); }
            else e.t.rotation = Quaternion.Euler(0, e.orient ? e.yaw : yaw, 0);
        }
    }

    // ================= Giao diện (menu, HUD) =================
    void Txt(Rect r, string t, int size, Color c)
    {
        ls.fontSize = (int)(size * uu); ls.alignment = TextAnchor.MiddleCenter;
        ls.normal.textColor = Color.black; GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), t, ls);
        ls.normal.textColor = c; GUI.Label(r, t, ls);
    }
    bool Btn(int i, string label, float y0)
    {
        bs.fontSize = (int)(22 * uu);
        return GUI.Button(new Rect(Screen.width / 2f - 150 * uu, y0 + i * 62 * uu, 300 * uu, 50 * uu), label, bs);
    }
    void Dim() { GUI.color = new Color(0, 0, 0, .5f); GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = Color.white; }
    string Fmt(float t) { return Mathf.FloorToInt(t / 60) + ":" + (t % 60).ToString("00.00"); }
    void OnGUI()
    {
        if (ls == null) { ls = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold }; bs = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold }; }
        uu = Screen.height / 540f; float W = Screen.width, H = Screen.height;
        bool hud = st == St.Play || st == St.Count || st == St.Pause || st == St.Finish;
        if (hud)
        {
            Txt(new Rect(10 * uu, 8 * uu, 220 * uu, 50 * uu), timeLeft.ToString("0") + " s", 34, timeLeft < 10 ? Color.red : Color.white);
            Txt(new Rect(W - 230 * uu, 8 * uu, 220 * uu, 50 * uu), Mathf.RoundToInt(speed * 3.6f) + " km/h", 34, Color.white);
            float bw = 340 * uu, bx = W / 2 - bw / 2, by = 18 * uu, pr = Mathf.Clamp01(s / finishS);
            GUI.color = new Color(0, 0, 0, .5f); GUI.DrawTexture(new Rect(bx, by, bw, 10 * uu), Texture2D.whiteTexture);
            GUI.color = new Color(.3f, .85f, .4f); GUI.DrawTexture(new Rect(bx, by, bw * pr, 10 * uu), Texture2D.whiteTexture);
            GUI.color = Color.white; foreach (var c in cpS) GUI.DrawTexture(new Rect(bx + bw * c / finishS - 2, by - 4 * uu, 4, 18 * uu), Texture2D.whiteTexture);
            Txt(new Rect(0, 34 * uu, W, 26 * uu), "CHECKPOINT " + cpNext + "/3", 18, new Color(.8f, 1f, .9f));
            if (st == St.Count) Txt(new Rect(0, H * .3f, W, 140 * uu), cd > .6f ? Mathf.CeilToInt(cd - .6f).ToString() : "GO!", 120, new Color(1f, .85f, .2f));
            else if (msgT > 0) Txt(new Rect(0, H * .25f, W, 70 * uu), msg, 46, new Color(1f, .85f, .2f));
        }
        if (st == St.Menu)
        {
            Dim(); Txt(new Rect(0, H * .06f, W, 90 * uu), "TURBO RUSH", 72, Color.white);
            if (carTex) GUI.DrawTexture(new Rect(W / 2 - 80 * uu, H * .25f, 160 * uu, 100 * uu), carTex, ScaleMode.ScaleToFit);
            if (Btn(0, "CHƠI (PLAY)", H * .5f)) StartGame();
            if (Btn(1, "HƯỚNG DẪN", H * .5f)) st = St.Help;
            if (Btn(2, "THOÁT (OUT GAME)", H * .5f)) Quit();
        }
        else if (st == St.Help)
        {
            Dim(); Txt(new Rect(0, H * .08f, W, 70 * uu), "HƯỚNG DẪN", 52, Color.white);
            Txt(new Rect(0, H * .25f, W, 230 * uu), "↑ / W = ga     ↓ / S / Space = phanh     ← → / A D = lái     P / Esc = tạm dừng\n\nTránh nón, thùng phuy, đá, rào chắn, cây và xe khác.\nVệt dầu làm xe bị trượt. Ra cỏ xe sẽ chậm lại.\n\nQua cổng xanh (checkpoint) được +20 giây.\nVề tới cổng carô trước khi hết giờ là thắng!", 22, Color.white);
            if (Btn(0, "QUAY LẠI", H * .8f)) st = St.Menu;
        }
        else if (st == St.Bye)
        {
            Dim(); Txt(new Rect(0, H * .3f, W, 80 * uu), "Hẹn gặp lại!", 60, Color.white);
            Txt(new Rect(0, H * .45f, W, 60 * uu), "(Trong Unity Editor, bản build mới tự đóng được cửa sổ game)", 20, Color.white);
            if (Btn(0, "QUAY LẠI MENU", H * .65f)) st = St.Menu;
        }
        else if (st == St.Pause)
        {
            Dim(); Txt(new Rect(0, H * .2f, W, 80 * uu), "TẠM DỪNG", 60, Color.white);
            if (Btn(0, "TIẾP TỤC", H * .45f)) st = St.Play;
            if (Btn(1, "MENU", H * .45f)) ToMenu();
        }
        else if (st == St.Done || st == St.Over)
        {
            Dim(); Txt(new Rect(0, H * .15f, W, 90 * uu), st == St.Done ? "VỀ ĐÍCH!" : "HẾT GIỜ!", 66, Color.white);
            float b = PlayerPrefs.GetFloat("tr_best", 0);
            Txt(new Rect(0, H * .32f, W, 80 * uu), st == St.Done ? "Thời gian: " + Fmt(elapsed) + "\nKỷ lục: " + Fmt(b) : "Bạn chưa kịp tới đích. Thử lại nhé!", 26, Color.white);
            if (Btn(0, "CHƠI LẠI", H * .52f)) StartGame();
            if (Btn(1, "MENU", H * .52f)) ToMenu();
        }
    }
}
