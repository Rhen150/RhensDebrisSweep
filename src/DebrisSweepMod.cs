using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using StarMap.API;

namespace DebrisSweep;

/// <summary>
/// DebrisSweep for Kitten Space Agency (KSA 2026.11.16): removes craft that are only in the way, chosen by what
/// they lack and by where they are. <see cref="Sweep"/> does the choosing and removing, <see cref="Panel"/> is
/// what is seen. The panel starts closed, and SpatialHud's panel menu opens it; README.md has the rest.
///
/// <para>Settings (where the panel is, whether it is open, minimized or closed, its size and its black) are in My Games/Kitten Space Agency/DebrisSweep/
/// settings.txt, the log in My Games/Kitten Space Agency/logs/DebrisSweep.log. The filters are not saved: a
/// tool that deletes things starts each session from its mildest setting.</para>
/// </summary>
[StarMapMod]
public sealed class DebrisSweepMod
{
    private readonly Panel _panel = new();
    private bool _suppressed;
    private int _bridgeLooks;

    [StarMapAllModsLoaded]
    public void OnAllModsLoaded()
    {
        Log.Info($"DebrisSweep {typeof(DebrisSweepMod).Assembly.GetName().Version} loaded");
        Settings.Load();
        LookForOtherTests();
        MenuLink.Try();
    }

    /// <summary>
    /// The other mods here are tested by scripts that leave "&lt;mod&gt;_scenario.txt" in the logs folder; a launch
    /// with one of those is somebody's test, and its pictures should not have this mod's button in them
    /// (SpatialHud does the same, and makes the same exception for a request that only spawns a craft to fly).
    /// </summary>
    private void LookForOtherTests()
    {
        try
        {
            string logs = Path.Combine(Log.UserDir, "logs");
            if (!Directory.Exists(logs)) return;
            foreach (string file in Directory.GetFiles(logs, "*_scenario.txt"))
            {
                string[] lines = File.ReadAllLines(file).Where(l => l.Trim().Length > 0).ToArray();
                if (lines.Length > 0 && lines.All(l => l.Trim().EndsWith(" spawn", StringComparison.OrdinalIgnoreCase))) continue;
                if (!_suppressed) Log.Info($"another mod's test is starting ({Path.GetFileName(file)}); DebrisSweep stays hidden for this launch");
                _suppressed = true;
            }
        }
        catch (Exception e) { Log.Error($"looking for other tests: {e.Message}"); }
    }

    [StarMapAfterGui]
    public void OnAfterGui(double dt)
    {
        try
        {
            if (_bridgeLooks < 3 && Bridge.TryRegister(_panel)) _bridgeLooks = 3;
            else if (_bridgeLooks < 3) _bridgeLooks++;
            MenuLink.Try();
            MenuLink.Sync();
            if (_suppressed || Universe.CurrentSystem is null || Program.Editor is not null) return;
            Auto.Tick(dt);          // whatever the panel's state: a closed panel still sweeps on its timer
            if (Settings.Open) Sweep.Tick(dt);
            _panel.Draw(dt);
        }
        catch (Exception e) { Log.ErrorOnce("frame", e); }
    }
}

/// <summary>
/// The panel's entry in SpatialHud's panel menu (SpatialHud/src/HudChrome.cs, PanelMenu), made by reflection so this
/// mod needs SpatialHud neither to build nor to run. With the entry there, the menu's debris icon opens and closes
/// the panel, and a closed panel leaves nothing on the screen.
/// </summary>
internal static class MenuLink
{
    private static Func<bool>? _active;
    /// <summary>SpatialHud's switch for the bars' white outline (PanelMenu.BarOutline), if this SpatialHud has one.</summary>
    private static Func<bool>? _outline;

    /// <summary>This mod's bars follow SpatialHud's BARS setting, outline or plain. Without SpatialHud they keep the outline.</summary>
    public static void Sync()
    {
        if (_outline is null) return;
        try { Chrome.Outline = _outline(); }
        catch { _outline = null; }
    }
    private static int _tries;

    /// <summary>SpatialHud's panel menu is on the screen now, so a closed panel can be brought back from it.</summary>
    public static bool Active
    {
        get
        {
            try { return _active?.Invoke() ?? false; }
            catch { return false; }
        }
    }

    /// <summary>Looks for SpatialHud once the mods are loaded, and for a few frames after, as the order mods load in is not this mod's to say.</summary>
    public static void Try()
    {
        if (_active is not null || _tries > 120) return;
        _tries++;
        try
        {
            Type? menu = null;
            foreach (System.Reflection.Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if ((menu = a.GetType("SpatialHud.PanelMenu", false)) is not null) break;
            if (menu?.GetMethod("Register") is not { } register || menu.GetProperty("Active")?.GetGetMethod() is not { } active) return;
            register.Invoke(null, new object[]
            {
                "debris", "DEBRIS", "debris",
                (Func<int>)(() => Settings.State),
                (Action<int>)(state => { Settings.State = Math.Clamp(state, 0, 2); if (state == 0) Sweep.Refresh(); Settings.Save(); }),
                (Func<int>)(() => 0),
            });
            _active = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), active);
            if (menu.GetProperty("BarOutline")?.GetGetMethod() is { } outline) _outline = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), outline);
            Log.Info("in SpatialHud's panel menu");
        }
        catch (Exception e) { Log.ErrorOnce("panel menu", e); _tries = 1000; }
    }
}

/// <summary>Where the panel is (a share of the view, its top left), whether it is open, minimized or closed, and how it is drawn.</summary>
internal static class Settings
{
    private static readonly string FilePath = Path.Combine(Log.UserDir, "DebrisSweep", "settings.txt");
    /// <summary>0 open, 1 minimized (only its icon, where the panel's bar began), 2 closed (nothing; the panel menu brings it back). It starts closed.</summary>
    public static int State = 2;
    /// <summary>The panel is open. Setting it false closes the panel (the bridge's "open" flag and older tests).</summary>
    public static bool Open { get => State == 0; set => State = value ? 0 : 2; }
    /// <summary>The open panel shows every row (true) or only its one-line summary (false). The triangle after its title flips it.</summary>
    public static bool Expanded = true;
    /// <summary>The panel's own size, as a multiple of its usual one, 0.6 to 2.2; and how dark its black is, 0 to 1. Both are set from its bar.</summary>
    public static float Scale = 1f, Backing = 0.62f;
    /// <summary>The default is the right of the view, a third of the way down: the one stretch SpatialHud's own panels leave free.</summary>
    public static float X = 0.74f, Y = 0.32f;
    /// <summary>The tab the expanded panel shows: 0 MANUAL, 1 AUTO.</summary>
    public static int Tab;

    public static void Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            foreach (string line in File.ReadAllLines(FilePath))
            {
                string[] kv = line.Split('=', 2);
                if (kv.Length != 2) continue;
                string v = kv[1].Trim();
                switch (kv[0].Trim())
                {
                    case "open": Open = v == "true"; break;                // a file from before 2026-12-06
                    case "panel": State = v == "open" ? 0 : v == "minimized" ? 1 : 2; break;
                    case "expanded": Expanded = v == "true"; break;
                    case "scale": if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float sc)) Scale = Math.Clamp(sc, 0.6f, 2.2f); break;
                    case "backing": if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float bk)) Backing = Math.Clamp(bk, 0f, 1f); break;
                    case "x": if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float x)) X = Math.Clamp(x, 0f, 0.98f); break;
                    case "y": if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float y)) Y = Math.Clamp(y, 0f, 0.98f); break;
                    case "tab": Tab = v == "auto" ? 1 : 0; break;
                    case "auto": Auto.On = v == "true"; break;
                    case "auto_every_s":
                        if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double every)) Auto.StepIx = NearestStep(every);
                        break;
                    case "auto_bodies":
                        Auto.Bodies.Clear();
                        foreach (string b in v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) Auto.Bodies.Add(b);
                        break;
                    case "auto_no_command": Auto.NoCommand = v == "true"; break;
                    case "auto_no_engine": Auto.NoEngine = v == "true"; break;
                    case "auto_no_docking": Auto.NoDocking = v == "true"; break;
                    case "auto_any": Auto.AnyOf = v == "true"; break;
                    case "auto_all": Auto.AllBodies = v == "true"; break;
                }
            }
        }
        catch (Exception e) { Log.Error($"settings: {e.Message}"); }
    }

    public static int NearestStep(double seconds)
    {
        int best = 0;
        for (int i = 1; i < Auto.Steps.Length; i++) if (Math.Abs(Auto.Steps[i] - seconds) < Math.Abs(Auto.Steps[best] - seconds)) best = i;
        return best;
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(FilePath, new[]
            {
                "# DebrisSweep: where its panel is (a share of the view), whether it is open, minimized or closed, whether it shows",
                "# every row or one line, its size (0.6 to 2.2) and how dark its black is (0 to 1). Delete this file to start again.",
                $"panel = {(State switch { 0 => "open", 1 => "minimized", _ => "closed" })}",
                $"expanded = {(Expanded ? "true" : "false")}",
                string.Create(CultureInfo.InvariantCulture, $"scale = {Scale:0.##}"),
                string.Create(CultureInfo.InvariantCulture, $"backing = {Backing:0.##}"),
                string.Create(CultureInfo.InvariantCulture, $"x = {X:0.####}"),
                string.Create(CultureInfo.InvariantCulture, $"y = {Y:0.####}"),
                $"tab = {(Tab == 1 ? "auto" : "manual")}",
                "# auto: the AUTO tab. Every auto_every_s real seconds it removes the craft on auto_bodies (ids, comma separated; every body with auto_all) that",
                "# lack what the auto_no_* switches say (all of them, or any one with auto_any). Never the craft flown or one with a crew.",
                $"auto = {(Auto.On ? "true" : "false")}",
                string.Create(CultureInfo.InvariantCulture, $"auto_every_s = {Auto.Interval:0}"),
                $"auto_all = {(Auto.AllBodies ? "true" : "false")}",
                $"auto_bodies = {string.Join(", ", Auto.Bodies.OrderBy(b => b, StringComparer.Ordinal))}",
                $"auto_no_command = {(Auto.NoCommand ? "true" : "false")}",
                $"auto_no_engine = {(Auto.NoEngine ? "true" : "false")}",
                $"auto_no_docking = {(Auto.NoDocking ? "true" : "false")}",
                $"auto_any = {(Auto.AnyOf ? "true" : "false")}",
            });
        }
        catch (Exception e) { Log.Error($"settings: {e.Message}"); }
    }
}

/// <summary>
/// One command, "debris", for KsaBridge (..\KsaBridge), so the mod can be worked and checked from outside a
/// running game. Registered by name through reflection, as KsaBridge's README asks: this mod needs the bridge
/// neither to build nor to run.
///
/// <para>Every argument is optional and the answer is always the whole state. Switches: no_command, no_engine,
/// no_docking, any, crewed, open (true/false). area: body, site or lasso. body, site: by name. radius_m: the
/// nearest step. loop: [x0, y0, x1, y1, ..] in pixels of the view, a lasso drawn on the next frame. press: a
/// button by its id, pressed on the next frame as a click would (the answer's "buttons" lists what is on
/// screen). remove: true removes the matches at once, without the panel's second ask. For tests: mouse
/// [x, y, down, ..] plays a pointer one step a frame (Panel.Mouse; the answer's "rects" says where each button
/// is), view: map or flight, and two set-ups, test_orbit {craft, body, id, radius_m}
/// and test_eva "craft id" (TestOrbit, TestEva); crews: true and roster: [names] say who is aboard what and how
/// the game's roster has each kitten.</para>
/// </summary>
internal static class Bridge
{
    public static bool TryRegister(Panel panel)
    {
        try
        {
            Type? bridge = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "KsaBridge")?.GetType("KsaBridge.Bridge");
            var register = bridge?.GetMethod("Register", new[] { typeof(string), typeof(Func<JsonObject, JsonObject>), typeof(string) });
            if (register is null) return false;
            register.Invoke(null, new object[]
            {
                "debris", (Func<JsonObject, JsonObject>)(a => Run(panel, a)),
                "DebrisSweep: set the filters (no_command, no_engine, no_docking, any, crewed, area, body, site, radius_m, bodies [ids], all_bodies), open, loop [x,y,..], press <button>, remove; the AUTO tab: tab (manual/auto), auto, auto_every_s, auto_bodies [ids], auto_all, auto_no_command/engine/docking, auto_any, auto_run; answers the state",
            });
            Log.Info("KsaBridge found: debris registered");
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"KsaBridge registration failed: {(e.InnerException ?? e).Message}");
            return true;        // do not try again every frame
        }
    }

    /// <summary>
    /// For tests only: a craft from the vehicle library put in a circular orbit round another body, so BODY has two
    /// bodies to step through. Args: craft (library id), body (its id), id, radius_m (from the body's centre).
    /// The way KsaBridge's spawn makes a craft, with the orbit made by hand.
    /// </summary>
    private static string TestOrbit(JsonObject a)
    {
        string craft = a["craft"]?.GetValue<string>() ?? throw new ArgumentException("test_orbit needs craft");
        string bodyId = a["body"]?.GetValue<string>() ?? throw new ArgumentException("test_orbit needs body");
        string id = a["id"]?.GetValue<string>() ?? craft + "_" + bodyId;
        double radius = a["radius_m"] is JsonValue rv && rv.TryGetValue(out double r) ? r : 2.0e6;
        Celestial? body = null; var names = new List<string>();
        foreach (Astronomical x in Universe.CurrentSystem!.All.AsSpan())
            if (x is Celestial c) { names.Add(c.Id); if (c.Id == bodyId) body = c; }
        if (body is null) throw new ArgumentException($"no body '{bodyId}'; there are: {string.Join(", ", names)}");
        VehicleSaves.Refresh();
        VehicleSave? save = null;
        foreach (VehicleSave v in VehicleSaves.AsSpan()) if (v.Id == craft) save = v;
        if (save is null) throw new ArgumentException($"no craft '{craft}' in the vehicle library");
        PartTree tree = save.Load(Program.MainViewport) ?? throw new InvalidOperationException("the craft failed to load");
        double speed = Math.Sqrt(6.6743e-11 * body.Mass / radius);
        Orbit orbit = Orbit.CreateFromStateCci(body, Universe.GetNextSimStep().NextTime, new double3(radius, 0, 0), new double3(0, speed, 0), new byte4(255, 200, 0, 255));
        InputEvents.CreateVehicleBuffer.Add(new InputEvents.CreateVehicleData
        {
            System = Universe.CurrentSystem!, Parent = body, Id = id, Body2Cce = doubleQuat.Identity, BodyRates = double3.Zero, Orbit = orbit, Root = tree.Root,
        });
        return $"'{id}' asked for round {bodyId} at {radius / 1000:F0} km from its centre, {speed:F0} m/s";
    }

    /// <summary>For tests only: the first kitten aboard a craft goes out of its first door, as the game's crew panel does it.</summary>
    private static string TestEva(string craftId)
    {
        foreach (Astronomical x in Universe.CurrentSystem!.All.AsSpan())
        {
            if (x is not Vehicle v || v.Id != craftId) continue;
            Span<EVADoor> doors = v.Parts.Modules.Get<EVADoor>();
            if (doors.Length == 0) return $"'{craftId}' has no door";
            foreach (IVASeat seat in v.Crew)
            {
                if (seat.AssignedKittenHash == KeyHash.Zero) continue;
                KittenRosterEntryData? kitten = Universe.KittenRoster.Find(seat.AssignedKittenHash);
                if (kitten is null) continue;
                EvaCheck check = v.CheckEva(kitten, seat);
                if (check != EvaCheck.Ready) return $"{kitten.Name} cannot go out: {check}";
                InputEvents.EvaSpawnBuffer.Add(new InputEvents.EvaSpawnData { Door = doors[0], Vehicle = v, Seat = seat, RosterEntry = kitten, Camera = Program.MainViewport.GetCamera() });
                return $"{kitten.Name} asked to go out of '{craftId}'";
            }
            return $"nobody aboard '{craftId}'";
        }
        return $"no craft '{craftId}'";
    }

    private static bool? Flag(JsonObject a, string key) => a[key] is JsonValue v && v.TryGetValue(out bool b) ? b : null;

    private static JsonObject Run(Panel panel, JsonObject a)
    {
        if (Flag(a, "open") is { } open) { Settings.Open = open; }
        if (a["panel"]?.GetValue<string>() is { } shown) Settings.State = shown switch { "open" => 0, "minimized" => 1, "closed" => 2, _ => throw new ArgumentException("panel is open, minimized or closed") };
        if (Flag(a, "expanded") is { } expanded) Settings.Expanded = expanded;
        if (Flag(a, "no_command") is { } nc) Sweep.NoCommand = nc;
        if (Flag(a, "no_engine") is { } ne) Sweep.NoEngine = ne;
        if (Flag(a, "no_docking") is { } nd) Sweep.NoDocking = nd;
        if (Flag(a, "any") is { } any) Sweep.AnyOf = any;
        if (Flag(a, "crewed") is { } crewed) Sweep.Crewed = crewed;
        if (a["area"]?.GetValue<string>() is { } area)
            Sweep.Where = area switch { "body" => Area.Body, "site" => Area.Site, "lasso" => Area.Lasso, _ => throw new ArgumentException("area is body, site or lasso") };
        if (a["body"]?.GetValue<string>() is { } body) { Sweep.BodyId = body; Sweep.SiteKey = null; Sweep.BodyIds.Clear(); Sweep.BodyIds.Add(body); }
        if (a["bodies"] is JsonArray bodies) { Sweep.BodyIds.Clear(); foreach (JsonNode? b in bodies) if (b?.GetValue<string>() is { } id) Sweep.BodyIds.Add(id); }
        if (Flag(a, "all_bodies") is { } allBodies) Sweep.AllBodies = allBodies;
        if (a["site"]?.GetValue<string>() is { } site) Sweep.SiteKey = site;
        if (a["radius_m"] is JsonValue rv && rv.TryGetValue(out double radius))
        {
            int best = 0;
            for (int i = 1; i < Sweep.Radii.Length; i++) if (Math.Abs(Sweep.Radii[i] - radius) < Math.Abs(Sweep.Radii[best] - radius)) best = i;
            Sweep.RadiusIx = best;
        }
        if (a["loop"] is JsonArray loop)
        {
            var pts = new List<Vector2>();
            for (int i = 0; i + 1 < loop.Count; i += 2) pts.Add(new Vector2(loop[i]!.GetValue<float>(), loop[i + 1]!.GetValue<float>()));
            panel.LoopRequest = pts;
        }
        if (a["tab"]?.GetValue<string>() is { } tab) Settings.Tab = tab == "auto" ? 1 : 0;
        bool autoChanged = false;
        if (Flag(a, "auto") is { } autoOn) { Auto.On = autoOn; Auto.Restart(); autoChanged = true; }
        if (a["auto_every_s"] is JsonValue ev && ev.TryGetValue(out double everyS)) { Auto.StepIx = Settings.NearestStep(everyS); Auto.Restart(); autoChanged = true; }
        if (a["auto_bodies"] is JsonArray ab) { Auto.Bodies.Clear(); foreach (JsonNode? b in ab) if (b?.GetValue<string>() is { } id) Auto.Bodies.Add(id); autoChanged = true; }
        if (Flag(a, "auto_no_command") is { } anc) { Auto.NoCommand = anc; autoChanged = true; }
        if (Flag(a, "auto_no_engine") is { } ane) { Auto.NoEngine = ane; autoChanged = true; }
        if (Flag(a, "auto_no_docking") is { } and) { Auto.NoDocking = and; autoChanged = true; }
        if (Flag(a, "auto_any") is { } aany) { Auto.AnyOf = aany; autoChanged = true; }
        if (Flag(a, "auto_all") is { } aall) { Auto.AllBodies = aall; autoChanged = true; }
        if (autoChanged) Settings.Save();
        if (Flag(a, "auto_run") == true) Auto.Run();
        if (a["press"]?.GetValue<string>() is { } press) panel.Press = press;
        if (a["mouse"] is JsonArray mouse)
            for (int i = 0; i + 2 < mouse.Count; i += 3)
                panel.Mouse.Enqueue((new Vector2(mouse[i]!.GetValue<float>(), mouse[i + 1]!.GetValue<float>()), mouse[i + 2]!.GetValue<float>() > 0.5f));
        if (a["view"]?.GetValue<string>() is { } view)
            Program.MainViewport?.SetCameraMode(view == "map" ? CameraMode.Map : CameraMode.Orbit);
        string? setUp = null;
        if (a["test_orbit"] is JsonObject orbit) setUp = TestOrbit(orbit);
        if (a["test_eva"]?.GetValue<string>() is { } evaFrom) setUp = TestEva(evaFrom);
        Sweep.Refresh();
        int removed = -1;
        if (Flag(a, "remove") == true) removed = Sweep.Remove(0);
        JsonObject state = Sweep.State();
        if (removed >= 0) state["removed"] = removed;
        if (setUp is not null) state["set_up"] = setUp;
        state["auto"] = Auto.State();
        state["tab"] = Settings.Tab == 1 ? "auto" : "manual";
        if (Flag(a, "crews") == true)       // for tests: who is aboard what, and how the roster has each of them
        {
            var crews = new JsonObject();
            foreach (Astronomical x in Universe.CurrentSystem!.All.AsSpan())
                if (x is Vehicle v)
                    foreach (IVASeat seat in v.Crew)
                        if (seat.AssignedKittenHash != KeyHash.Zero && Universe.KittenRoster.Find(seat.AssignedKittenHash) is { } k)
                            crews[k.Name] = v.Id;
            state["crews"] = crews;
        }
        if (a["roster"] is JsonArray names)
        {
            var roster = new JsonObject();
            foreach (JsonNode? n in names)
                if (n is not null && Universe.KittenRoster.Find(n.GetValue<string>()) is { } k)
                    roster[k.Name] = new JsonObject { ["vehicle"] = k.AssignedVehicleId, ["kia"] = k.Kia, ["retired"] = k.Retired, ["missions"] = k.MissionCount };
            state["roster"] = roster;
        }
        foreach (var kv in panel.State()) state[kv.Key] = kv.Value?.DeepClone();
        return state;
    }
}
