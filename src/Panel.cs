using System.Numerics;
using System.Text.Json.Nodes;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace DebrisSweep;

/// <summary>
/// The debris panel, drawn in SpatialHud's hand: hairlines and small text straight onto the screen, a dark
/// ground behind the words, names only under the pointer, and no keys (Rhen on SpatialHud, 2026-11-27: "we
/// shouldn't use any shortkeys and have buttons"). Rhen, 2026-12-05: "build this tool in the spatial UI aesthetic".
///
/// <para>Open, it has the bar every panel of these mods has (Chrome.cs: icon, title, a collapse triangle, opacity,
/// scale, minimize, close) and under it three groups of rows: what a craft must lack, where it must be, and what
/// was found, with REMOVE at the bottom. Collapsed by the triangle it is the bar and one row: the count, where,
/// and REMOVE. Every craft that would go has a small red diamond on it in the world, in flight and in the map, so
/// the list can be checked against the sky before anything is taken. REMOVE asks once more and names the count;
/// nothing here can be undone.</para>
///
/// <para>Minimized, it is its icon where the bar began. Closed, it is nothing at all, and SpatialHud's panel menu
/// (top right of the view) brings it back. Only when that menu is not there (SpatialHud off or not installed) does
/// a closed panel leave the round button it had before 2026-12-06, or there would be no way back.</para>
///
/// <para>Rhen, 2026-12-06, on the design canvas: "for the debris and the stages markers lets make them expandable
/// menus with an up pointing triangle to collapse and a down triangle to expand. we can also remove 'lacks',
/// 'where' and 'found' from debris." The three row names went; the rows stand in the same order.</para>
///
/// <para>Clicks work as SpatialHud's do: the drawing takes no input, so the thing under the pointer gets a
/// small invisible ImGui window with one button in it. While a loop is being drawn that window covers the
/// whole view, which also stops the game from turning the camera with the same drag.</para>
/// </summary>
internal sealed class Panel
{
    private static readonly Rgb Ink = new(0xe6, 0xeb, 0xf2), Dim = new(0x8e, 0x9b, 0xb0), Black = new(0, 0, 0);
    private static readonly Rgb Warn = new(0xff, 0x5d, 0x4d), Amber = new(0xff, 0xc8, 0x57), Sky = new(0x5a, 0xa9, 0xff), Mint = new(0x5f, 0xe0, 0xc8);
    private const int Rows = 8;

    private readonly record struct Hit(string Id, Vector2 Min, Vector2 Max, Action Act, Action<Vector2>? Drag = null);

    private readonly Pen _p = new();
    private readonly List<Hit> _hits = new();
    private readonly Dictionary<string, Vector2> _at = new(StringComparer.Ordinal);
    private readonly List<Vector2> _loop = new();
    private Vector2 _mouse, _vpMin, _vpMax;
    private float _ts = 1f, _height = 150f;
    private double _clock, _confirmAt = -100;
    private int _confirmCount;
    private bool _armed, _drawing;
    private string? _dragId, _hoverId, _tip;

    /// <summary>For the bridge and its tests, which have no mouse: a button to press and a loop to draw, done on the next frame.</summary>
    public string? Press;
    public List<Vector2>? LoopRequest;
    /// <summary>
    /// A scripted pointer for the tests: one step a frame, each a place in the view and whether the button is down.
    /// It stands in for ImGui's invisible button in <see cref="Interact"/> and nothing else: what is under the
    /// pointer, what a press does and how a loop is gathered are the same code as for the real mouse. Events put
    /// into ImGui's own queue were tried first and cannot work from a mod: the game's backend reports every frame
    /// which of its windows the real cursor is over, and with the real cursor elsewhere ImGui hovers nothing.
    /// </summary>
    public readonly Queue<(Vector2 At, bool Down)> Mouse = new();
    private bool _scripted, _sDown, _sWas;
    private string? _sPressed;
    public bool Confirming => _clock - _confirmAt < 6.0;
    public bool Armed => _armed;

    private static Vector2 V(float2 v) => new(v.X, v.Y);
    private static float2 F(Vector2 v) => new(v.X, v.Y);
    private bool In(Vector2 min, Vector2 max) => _mouse.X >= min.X && _mouse.X <= max.X && _mouse.Y >= min.Y && _mouse.Y <= max.Y;

    public void Draw(double dt)
    {
        _hits.Clear();
        _hoverId = null;
        _tip = null;
        if (Program.MainViewport is not { } vp || vp.GetCamera() is not { } cam) return;
        float w = vp.Size.X, h = vp.Size.Y;
        if (w < 480f || h < 320f) return;
        _vpMin = new Vector2(vp.Position.X, vp.Position.Y);
        _vpMax = _vpMin + new Vector2(w, h);
        // SpatialHud's scale for the screen's height, and a fifth more: at its plain size this panel's words came out
        // smaller than the flight panel's beside it (first look in the game, 2026-12-05)
        _ts = Math.Clamp(h / 1080f, 0.8f, 1.7f) * 1.2f;
        _mouse = V(ImGui.GetMousePos());
        _scripted = Mouse.Count > 0;
        if (_scripted)
        {
            (Vector2 at, bool down) = Mouse.Dequeue();
            _mouse = _vpMin + at;
            _sWas = _sDown;
            _sDown = down;
        }
        else _sDown = _sWas = false;
        _clock += Math.Clamp(dt, 0.0, 0.25);

        _p.Begin(ImGui.GetBackgroundDrawList(ImGui.GetMainViewport()));
        _p.Dl.PushClipRect(F(_vpMin), F(_vpMax), false);
        try
        {
            if (Settings.State == 0)
            {
                Project(cam);
                DrawPanel();
                DrawMarks();
                DrawLoop();
            }
            else if (Settings.State == 1) DrawMini();
            else if (!MenuLink.Active) DrawButton();       // closed, and no panel menu to bring it back
            if (_tip is { } tip) _p.Text(_mouse + new Vector2(14f, 20f) * _ts, tip, Ink, 1f, 10f * _ts);
        }
        finally { _p.Dl.PopClipRect(); }
        Requests();
        if (Settings.State == 0 || _hits.Count > 0) Interact();
    }

    // ---------- where each craft is on screen ----------
    private void Project(Camera cam)
    {
        _at.Clear();
        foreach (Craft c in Sweep.All)
        {
            if (c.V.IsDisposed) continue;
            try
            {
                Vector2 s = _vpMin + V(cam.EgoToScreen(cam.GetPositionEgo(c.V), true));
                if (float.IsFinite(s.X) && float.IsFinite(s.Y) && s.X >= _vpMin.X && s.X <= _vpMax.X && s.Y >= _vpMin.Y && s.Y <= _vpMax.Y) _at[c.Id] = s;
            }
            catch (Exception e) { Log.ErrorOnce("project", e); }
        }
    }

    public Vector2? ScreenOf(string id) => _at.TryGetValue(id, out Vector2 s) ? s - _vpMin : null;

    // ---------- minimized: the icon; closed with no panel menu: one button ----------
    private Vector2 Anchor => _vpMin + new Vector2(Settings.X * (_vpMax.X - _vpMin.X), Settings.Y * (_vpMax.Y - _vpMin.Y));

    private void SetState(int state)
    {
        Settings.State = state;
        if (state != 0) { _armed = false; _confirmAt = -100; }
        else Sweep.Refresh();
        Settings.Save();
    }

    /// <summary>Minimized: the panel's icon in a small black square where its bar began. A click opens the panel again.</summary>
    private void DrawMini()
    {
        float s = _ts * Settings.Scale, side = MathF.Round(Chrome.MiniSide * s);
        Vector2 min = Vector2.Clamp(Anchor, _vpMin + new Vector2(2f), _vpMax - new Vector2(side + 2f));
        Chrome.Spot spot = Chrome.Mini(_p, new Vector2(MathF.Round(min.X), MathF.Round(min.Y)), s, "debris", 0, Settings.Backing, _mouse);
        _hits.Add(new Hit("open", spot.Min, spot.Max, () => SetState(0)));
        if (spot.Has(_mouse)) _tip = "DEBRIS";
    }

    private void DrawButton()
    {
        float r = 13f * _ts;
        Vector2 c = Anchor + new Vector2(r, r);
        bool hover = Vector2.Distance(_mouse, c) <= r + 3f;
        Icon(c, r, hover ? 1f : 0.7f);
        if (hover) _p.Text(c + new Vector2(r + 8f * _ts, 0f), "DEBRIS", Ink, 1f, 11f * _ts);
        _hits.Add(new Hit("open", c - new Vector2(r + 3f), c + new Vector2(r + 3f), () => SetState(0)));
    }

    /// <summary>The round button's mark: three fragments in a ring, struck through. Only the button of a closed panel with no panel menu wears it now; the bar has the icon set's own (Icons.cs, "debris").</summary>
    private void Icon(Vector2 c, float r, float alpha)
    {
        _p.Circle(c, r, Warn, alpha, 0f, 40);
        float s = r * 0.2f;
        Span<Vector2> q = stackalloc Vector2[4];
        foreach ((float x, float y, float turn) in new[] { (-0.34f, -0.26f, 0.5f), (0.30f, -0.10f, 1.1f), (-0.08f, 0.40f, 0.2f) })
        {
            Vector2 m = c + new Vector2(x, y) * r;
            for (int i = 0; i < 4; i++)
            {
                float a = turn + i * MathF.PI * 0.5f;
                q[i] = m + new Vector2(MathF.Cos(a), MathF.Sin(a)) * s;
            }
            _p.Poly(q, Ink, alpha);
        }
        float d = r * 0.7071f;
        _p.Line(c + new Vector2(-d, d), c + new Vector2(d, -d), Warn, alpha);
    }

    // ---------- open ----------
    private void DrawPanel()
    {
        float ts = _ts * Settings.Scale, lh = 20f * ts, pad = 10f * ts, width = 372f * ts, bar = MathF.Round(Chrome.BarHeight * ts);
        bool full = Settings.Expanded;
        Vector2 o = Anchor;
        // keep the whole panel on the screen wherever it was left
        o.X = Math.Clamp(o.X, _vpMin.X + 2f, MathF.Max(_vpMin.X + 2f, _vpMax.X - width - 2f));
        o.Y = Math.Clamp(o.Y, _vpMin.Y + 2f, MathF.Max(_vpMin.Y + 2f, _vpMax.Y - _height - 2f));
        o = new Vector2(MathF.Round(o.X), MathF.Round(o.Y));
        _p.RectFilled(o + new Vector2(0f, bar), o + new Vector2(width, _height), Black, Settings.Backing);

        // The bar: the whole of it moves the panel, and its controls, added after it, win the click where they are.
        string? held = _dragId == "fade" ? "fade" : _dragId == "scale" ? "scale" : null;
        Chrome.BarSpots b = Chrome.Bar(_p, o, width, ts, "debris", "DEBRIS", full, Settings.Backing, _mouse, held);
        _hits.Add(new Hit("move", b.Bar.Min, b.Bar.Max, () => { }, delta =>
        {
            Settings.X = Math.Clamp(Settings.X + delta.X / (_vpMax.X - _vpMin.X), 0f, 0.98f);
            Settings.Y = Math.Clamp(Settings.Y + delta.Y / (_vpMax.Y - _vpMin.Y), 0f, 0.98f);
        }));
        _hits.Add(new Hit("toggle", b.Toggle.Min, b.Toggle.Max, () => { Settings.Expanded = !Settings.Expanded; Settings.Save(); }));
        _hits.Add(new Hit("fade", b.Fade.Min, b.Fade.Max, () => { }, d => Settings.Backing = Math.Clamp(Settings.Backing + (d.X - d.Y) * 0.006f, 0f, 1f)));
        _hits.Add(new Hit("scale", b.Scale.Min, b.Scale.Max, () => { }, d => Settings.Scale = Math.Clamp(Settings.Scale + (d.X + d.Y) * 0.004f, 0.6f, 2.2f)));
        _hits.Add(new Hit("minimize", b.Minimize.Min, b.Minimize.Max, () => SetState(1)));
        _hits.Add(new Hit("close", b.Close.Min, b.Close.Max, () => SetState(2)));
        if (_dragId is null && Chrome.Tip(b, _mouse, Settings.Backing, full) is { } tip) _tip = tip;

        float y = o.Y + bar + pad + 8f * ts;
        float x0 = o.X + pad, x1 = x0, x;
        int n = Sweep.Matches;
        if (!full)
        {
            // Collapsed: one row. The count, where it was looked for, and REMOVE at the right; or the second ask.
            if (Confirming && (n == 0 || n != _confirmCount)) _confirmAt = -100;
            if (Confirming)
            {
                x = x0;
                x += _p.Text(new Vector2(x, y), n == 1 ? "REMOVE 1 CRAFT FOR GOOD?" : $"REMOVE {n} CRAFT FOR GOOD?", Warn, 1f, 11f * ts) + 16f * ts;
                x += Chip("yes", new Vector2(x, y), "YES", true, Warn, () => { _confirmAt = -100; Sweep.Remove(_clock); }) + 16f * ts;
                Chip("no", new Vector2(x, y), "NO", false, Dim, () => _confirmAt = -100);
            }
            else
            {
                x = x0 + _p.Text(new Vector2(x0, y), n == 0 ? "nothing" : n == 1 ? "1 craft" : $"{n} craft", n == 0 ? Dim : Ink, 0.95f, 12f * ts) + 14f * ts;
                string where = Sweep.Where switch
                {
                    Area.Body => Sweep.BodyId ?? "no craft anywhere",
                    Area.Site => (Sweep.SiteKey ?? "no launch site here") + "  " + Sweep.RadiusText,
                    _ => Sweep.Lassoed.Count > 0 ? $"lasso, {Sweep.Lassoed.Count} inside" : "lasso",
                };
                string remove = n == 1 ? "REMOVE 1" : $"REMOVE {n}";
                float xr = o.X + width - pad - (n > 0 ? _p.TextWidth(remove, 11f * ts) : 0f);
                while (where.Length > 4 && x + _p.TextWidth(where, 10f * ts) > xr - 14f * ts) where = where[..^2];
                _p.Text(new Vector2(x, y), where, Dim, 0.8f, 10f * ts);
                if (n > 0) Chip("remove", new Vector2(xr, y), remove, true, Warn, () => { _confirmAt = _clock; _confirmCount = Sweep.Matches; });
            }
            _height = y + lh * 0.5f + pad - o.Y;
            return;
        }

        // what a craft must lack
        x = x1;
        x += Chip("t:cmd", new Vector2(x, y), "COMMAND", Sweep.NoCommand, Warn, () => { Sweep.NoCommand = !Sweep.NoCommand; Changed(); }) + 14f * ts;
        x += Chip("t:eng", new Vector2(x, y), "ENGINE", Sweep.NoEngine, Warn, () => { Sweep.NoEngine = !Sweep.NoEngine; Changed(); }) + 14f * ts;
        x += Chip("t:dock", new Vector2(x, y), "DOCKING", Sweep.NoDocking, Warn, () => { Sweep.NoDocking = !Sweep.NoDocking; Changed(); }) + 14f * ts;
        int on = (Sweep.NoCommand ? 1 : 0) + (Sweep.NoEngine ? 1 : 0) + (Sweep.NoDocking ? 1 : 0);
        if (on >= 2) Chip("t:mode", new Vector2(o.X + width - pad - _p.TextWidth("ALL OF", 10f * ts), y), Sweep.AnyOf ? "ANY OF" : "ALL OF", true, Amber, () => { Sweep.AnyOf = !Sweep.AnyOf; Changed(); }, 10f);
        y += lh;
        _p.Text(new Vector2(x1, y), on == 0 ? "anything at all" : on == 1 ? "craft without it" : Sweep.AnyOf ? "craft without any one of them" : "craft without all of them", Dim, 0.75f, 10f * ts);
        Chip("t:crew", new Vector2(o.X + width - pad - _p.TextWidth("CREWED TOO", 10f * ts), y), "CREWED TOO", Sweep.Crewed, Warn, () => { Sweep.Crewed = !Sweep.Crewed; Changed(); }, 10f);
        y += lh + 4f * ts;

        // where it must be
        x = x1;
        x += Chip("a:body", new Vector2(x, y), "BODY", Sweep.Where == Area.Body, Sky, () => { Sweep.Where = Area.Body; _armed = false; Changed(); }) + 14f * ts;
        x += Chip("a:site", new Vector2(x, y), "LAUNCH SITE", Sweep.Where == Area.Site, Sky, () => { Sweep.Where = Area.Site; _armed = false; Changed(); }) + 14f * ts;
        Chip("a:lasso", new Vector2(x, y), "LASSO", Sweep.Where == Area.Lasso, Sky, () => { Sweep.Where = Area.Lasso; Changed(); });
        y += lh;
        if (Sweep.Where != Area.Lasso)
        {
            Stepper("body", new Vector2(x1, y), Sweep.BodyId ?? "no craft anywhere", 130f * ts, Sweep.StepBody);
            if (Sweep.Where == Area.Body) _p.Text(new Vector2(x1 + 150f * ts, y), "everything round it", Dim, 0.75f, 10f * ts);
            y += lh;
        }
        if (Sweep.Where == Area.Site)
        {
            Stepper("site", new Vector2(x1, y), Sweep.SiteKey ?? "no launch site here", 190f * ts, Sweep.StepSite);
            Stepper("rad", new Vector2(x1 + 204f * ts, y), Sweep.RadiusText, 86f * ts, Sweep.StepRadius);
            y += lh;
        }
        if (Sweep.Where == Area.Lasso)
        {
            x = x1;
            x += Chip("lasso:draw", new Vector2(x, y), _armed ? "DRAWING: PULL A LOOP ROUND THEM" : "DRAW A LOOP", _armed, Mint, () => { _armed = !_armed; _loop.Clear(); }) + 14f * ts;
            if (Sweep.Lassoed.Count > 0 && !_armed)
            {
                x += _p.Text(new Vector2(x, y), $"{Sweep.Lassoed.Count} inside", Dim, 0.8f, 10f * ts) + 14f * ts;
                Chip("lasso:clear", new Vector2(x, y), "CLEAR", false, Mint, () => { Sweep.Lassoed.Clear(); Changed(); });
            }
            y += lh;
        }
        y += 4f * ts;

        // what was found
        _p.Text(new Vector2(x1, y), n == 0 ? "nothing" : n == 1 ? "1 craft" : $"{n} craft", n == 0 ? Dim : Ink, 0.95f, 12f * ts);
        int kept = 0;
        foreach (Craft c in Sweep.All) if (c.Kept == "crew" && c.TypeOk && c.AreaOk) kept++;
        if (kept > 0) _p.Text(new Vector2(o.X + width - pad, y), $"{kept} with a crew kept", Amber, 0.8f, 10f * ts, 1f);
        y += lh;
        int shown = 0;
        foreach (Craft c in Sweep.All)
        {
            if (!c.Match) continue;
            if (shown == Rows) { _p.Text(new Vector2(x1, y), $"and {n - Rows} more", Dim, 0.7f, 10f * ts); y += lh * 0.85f; break; }
            Vector2 min = new(x1 - 3f * ts, y - 8f * ts), max = new(o.X + width - pad, y + 8f * ts);
            bool hover = In(min, max);
            if (hover) _hoverId = c.Id;
            _p.Text(new Vector2(x1, y), c.Id, hover ? Ink : Dim, hover ? 1f : 0.85f, 10.5f * ts);
            string what = (c.Command ? "" : "no command  ") + (c.Engine ? "" : "no engine  ") + (c.Docking ? "" : "no docking");
            _p.Text(new Vector2(o.X + width - pad, y), (c.Crew ? "CREW  " : "") + what.TrimEnd(), c.Crew ? Amber : Dim, hover ? 0.95f : 0.7f, 9f * ts, 1f);
            y += lh * 0.85f;
            shown++;
        }
        y += 6f * ts;

        // REMOVE, and the second ask
        if (Confirming && (n == 0 || n != _confirmCount)) _confirmAt = -100;       // the list changed under the question: ask again
        if (Confirming)
        {
            x = x1;
            x += _p.Text(new Vector2(x, y), n == 1 ? "REMOVE 1 CRAFT FOR GOOD?" : $"REMOVE {n} CRAFT FOR GOOD?", Warn, 1f, 11f * ts) + 16f * ts;
            x += Chip("yes", new Vector2(x, y), "YES", true, Warn, () => { _confirmAt = -100; Sweep.Remove(_clock); }) + 16f * ts;
            Chip("no", new Vector2(x, y), "NO", false, Dim, () => _confirmAt = -100);
        }
        else if (n > 0)
            Chip("remove", new Vector2(x1, y), n == 1 ? "REMOVE 1" : $"REMOVE {n}", true, Warn, () => { _confirmAt = _clock; _confirmCount = Sweep.Matches; });
        else if (_clock - Sweep.LastRemovalClock < 5.0)
            _p.Text(new Vector2(x1, y), Sweep.LastRemoval, Mint, 0.9f, 11f * ts);
        else
            _p.Text(new Vector2(x1, y), "active craft excluded", Dim, 0.55f, 10f * ts);
        y += lh * 0.5f + pad;
        _height = y - o.Y;
    }

    private void Changed() { _confirmAt = -100; Sweep.Refresh(); }

    /// <summary>A word that is a switch: dim when off, bright with a hairline under it when on. Returns its width.</summary>
    private float Chip(string id, Vector2 at, string label, bool on, Rgb accent, Action act, float size = 11f)
    {
        float ts = _ts * Settings.Scale, s = size * ts, w = _p.TextWidth(label, s);
        Vector2 min = at + new Vector2(-4f * ts, -9f * ts), max = at + new Vector2(w + 4f * ts, 9f * ts);
        bool hover = In(min, max);
        _p.Text(at, label, on ? Ink : Dim, hover ? 1f : on ? 0.95f : 0.7f, s);
        if (on) _p.Line(at + new Vector2(0f, 8.5f * ts), at + new Vector2(w, 8.5f * ts), accent, 0.95f);
        else if (hover) _p.Line(at + new Vector2(0f, 8.5f * ts), at + new Vector2(w, 8.5f * ts), accent, 0.4f);
        _hits.Add(new Hit(id, min, max, act));
        return w;
    }

    /// <summary>A choice from a list: an arrow each side of the current one.</summary>
    private void Stepper(string id, Vector2 at, string value, float room, Action<int> step)
    {
        float ts = _ts * Settings.Scale;
        Arrow(id + ":<", at + new Vector2(4f * ts, 0f), -1, () => step(-1));
        string s = value;
        while (s.Length > 4 && _p.TextWidth(s, 11f * ts) > room - 26f * ts) s = s[..^2];
        if (s.Length < value.Length) s += "..";
        _p.Text(at + new Vector2(room * 0.5f, 0f), s, Ink, 0.95f, 11f * ts, 0.5f);
        Arrow(id + ":>", at + new Vector2(room - 4f * ts, 0f), 1, () => step(1));
    }

    private void Arrow(string id, Vector2 c, int dir, Action act)
    {
        float ts = _ts * Settings.Scale;
        Vector2 min = c - new Vector2(8f * ts, 9f * ts), max = c + new Vector2(8f * ts, 9f * ts);
        bool hover = In(min, max);
        Vector2 tip = c + new Vector2(dir * 3.5f * ts, 0f);
        _p.Line(tip, c + new Vector2(-dir * 2.5f * ts, -4.5f * ts), Sky, hover ? 1f : 0.7f);
        _p.Line(tip, c + new Vector2(-dir * 2.5f * ts, 4.5f * ts), Sky, hover ? 1f : 0.7f);
        _hits.Add(new Hit(id, min, max, act));
    }

    // ---------- on the world ----------
    private void DrawMarks()
    {
        float ts = _ts;
        string? near = null;
        float nearD = 12f * ts;
        Span<Vector2> q = stackalloc Vector2[4];
        foreach (Craft c in Sweep.All)
        {
            if (!_at.TryGetValue(c.Id, out Vector2 s)) continue;
            bool lasso = Sweep.Where == Area.Lasso;
            if (c.Match)
            {
                // wider than the map's own square for a craft, so the diamond shows round it
                float d = (c.Id == _hoverId ? 13f : 9f) * ts;
                q[0] = s + new Vector2(0, -d); q[1] = s + new Vector2(d, 0); q[2] = s + new Vector2(0, d); q[3] = s + new Vector2(-d, 0);
                _p.Poly(q, Warn, 0.95f);
            }
            else if (c.Kept == "crew" && c.TypeOk && c.AreaOk)
                _p.Circle(s, 6f * ts, Amber, 0.8f, 0f, 20);                    // would go, but for its crew
            else if (lasso && c.Kept is null or "crew")
                _p.Circle(s, 3f * ts, Dim, _armed ? 0.9f : 0.5f, 0f, 12);       // could be looped
            else continue;
            float dm = Vector2.Distance(_mouse, s);
            if (dm < nearD) { nearD = dm; near = c.Id; }
        }
        string? name = _hoverId ?? near;
        if (name is not null && _at.TryGetValue(name, out Vector2 at))
        {
            _p.Circle(at, 18f * ts, Ink, 0.9f, 0f, 32);
            _p.Text(at + new Vector2(24f * ts, 0f), name, Ink, 1f, 11f * ts);
        }
    }

    private void DrawLoop()
    {
        if (_loop.Count < 2) return;
        for (int i = 1; i < _loop.Count; i++) _p.Line(_loop[i - 1], _loop[i], Mint, 0.95f);
        _p.Dash(_loop[^1], _loop[0], Mint, 0.6f, 4f, 4f);
    }

    /// <summary>The loop is done: every craft inside it that the type filter would take is kept as the lasso's choice.</summary>
    private void CloseLoop(List<Vector2> loop)
    {
        Sweep.Lassoed.Clear();
        if (loop.Count >= 3)
            foreach (Craft c in Sweep.All)
                // Everything inside but what is never taken. What a craft lacks and CREWED TOO are asked afterwards,
                // so a switch thrown after the loop is drawn still widens the choice as well as narrowing it.
                if (c.Kept is null or "crew" && _at.TryGetValue(c.Id, out Vector2 s) && Inside(loop, s)) Sweep.Lassoed.Add(c.Id);
        Log.Info($"loop of {loop.Count} points took {Sweep.Lassoed.Count} craft");
        Changed();
    }

    private static bool Inside(List<Vector2> poly, Vector2 p)
    {
        bool inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
        {
            Vector2 a = poly[i], b = poly[j];
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        return inside;
    }

    // ---------- input ----------
    private void Requests()
    {
        if (LoopRequest is { } pts)
        {
            LoopRequest = null;
            var loop = pts.Select(p => p + _vpMin).ToList();
            Sweep.Where = Area.Lasso;
            CloseLoop(loop);
        }
        if (Press is { } id)
        {
            Press = null;
            foreach (Hit h in _hits)
                if (h.Id == id) { h.Act(); return; }
            Log.Info($"press '{id}': no such button on screen ({string.Join(" ", _hits.Select(h => h.Id))})");
        }
    }

    public IEnumerable<string> Buttons => _hits.Select(h => h.Id);

    private void Interact()
    {
        bool down = _scripted ? _sDown : ImGui.IsMouseDown(ImGuiMouseButton.Left);
        Hit? over = null;
        if (_dragId is not null)
        {
            if (!down) { _dragId = null; Settings.Save(); }
            else foreach (Hit h in _hits) if (h.Id == _dragId) over = h;
        }
        if (over is null && !_drawing)
            foreach (Hit h in _hits)
                if (In(h.Min, h.Max)) over = h;
        bool lasso = over is null && Settings.State == 0 && Sweep.Where == Area.Lasso && (_armed || _drawing);
        if (_scripted)
        {
            // the test's pointer: pressed and let go over the same thing is a click, held on a grip is a pull
            if (lasso) LoopStep(_sDown);
            else if (over is { } hit)
            {
                if (_sDown && !_sWas) _sPressed = hit.Id;
                if (hit.Drag is not null && _sDown && _sPressed == hit.Id) { if (_dragId == hit.Id) hit.Drag(_mouse - _sLast); _dragId = hit.Id; }
                if (!_sDown && _sWas && _sPressed == hit.Id && hit.Drag is null) hit.Act();
            }
            if (!_sDown) _sPressed = null;
            _sLast = _mouse;
            return;
        }
        if (over is null && !lasso) return;

        bool pulling = _dragId is not null;
        Vector2 min, size;
        if (lasso) { min = _vpMin; size = _vpMax - _vpMin; }
        else if (pulling) { min = _mouse - new Vector2(28f, 28f); size = new Vector2(56f, 56f); }
        else { min = over!.Value.Min; size = Vector2.Max(over.Value.Max - over.Value.Min, new Vector2(4f, 4f)); }
        ImGui.SetNextWindowPos(F(min), ImGuiCond.Always);
        ImGui.SetNextWindowSize(F(size), ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(0f, 0f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, new float2(1f, 1f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoDocking;
        if (ImGui.Begin(lasso ? "##DebrisSweepLoop" : "##DebrisSweepHit", flags))
        {
            bool clicked = ImGui.InvisibleButton("##hit", F(size));
            if (lasso)
            {
                LoopStep(ImGui.IsItemActive());
                if (ImGui.IsItemHovered()) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            }
            else
            {
                Hit hit = over!.Value;
                if (hit.Drag is null) { if (clicked) hit.Act(); }
                else if (ImGui.IsItemActive())
                {
                    _dragId = hit.Id;
                    Vector2 d = V(ImGui.GetIO().MouseDelta);
                    if (d != Vector2.Zero) hit.Drag(d);
                }
                if (ImGui.IsItemHovered() || pulling) ImGui.SetMouseCursor(hit.Drag is null ? ImGuiMouseCursor.Hand : ImGuiMouseCursor.ResizeAll);
            }
        }
        ImGui.End();
        ImGui.PopStyleVar(3);
    }

    private Vector2 _sLast;

    /// <summary>One frame of drawing a loop: while the button is held the pointer's path is gathered, and letting go closes it.</summary>
    private void LoopStep(bool held)
    {
        if (held)
        {
            _drawing = true;
            if (_loop.Count == 0 || Vector2.Distance(_loop[^1], _mouse) > 3f) _loop.Add(_mouse);
        }
        else if (_drawing)
        {
            _drawing = false;
            _armed = false;
            CloseLoop(_loop);
            _loop.Clear();
        }
    }

    /// <summary>Where each button is, in pixels of the view: [left, top, right, bottom]. For the scripted pointer.</summary>
    private JsonObject Rects()
    {
        var o = new JsonObject();
        foreach (Hit h in _hits)
            o[h.Id] = new JsonArray(MathF.Round(h.Min.X - _vpMin.X), MathF.Round(h.Min.Y - _vpMin.Y), MathF.Round(h.Max.X - _vpMin.X), MathF.Round(h.Max.Y - _vpMin.Y));
        return o;
    }

    public JsonObject State()
    {
        var at = new JsonObject();
        foreach (var kv in _at) at[kv.Key] = new JsonArray(MathF.Round(kv.Value.X - _vpMin.X), MathF.Round(kv.Value.Y - _vpMin.Y));
        return new JsonObject
        {
            ["open"] = Settings.Open, ["panel"] = Settings.State switch { 1 => "minimized", 2 => "closed", _ => "open" }, ["expanded"] = Settings.Expanded,
            ["confirming"] = Confirming, ["armed"] = _armed,
            ["view"] = new JsonArray(MathF.Round(_vpMax.X - _vpMin.X), MathF.Round(_vpMax.Y - _vpMin.Y)),
            ["origin"] = new JsonArray(MathF.Round(_vpMin.X), MathF.Round(_vpMin.Y)),
            ["buttons"] = new JsonArray(_hits.Select(h => (JsonNode)h.Id).ToArray()), ["screen"] = at, ["rects"] = Rects(),
        };
    }
}
