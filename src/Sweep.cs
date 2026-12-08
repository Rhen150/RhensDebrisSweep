using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;

namespace DebrisSweep;

/// <summary>Where a craft must be to be swept.</summary>
internal enum Area { Body, Site, Lasso }

/// <summary>One craft in the world and what the filters make of it.</summary>
internal sealed class Craft
{
    public required Vehicle V;
    public required string Id;
    public string Body = "";
    /// <summary>What it has: a command module (anything the game counts as a control module), an engine, a docking port, a crew.</summary>
    public bool Command, Engine, Docking, Crew;
    /// <summary>Why it can never be swept, or null: the craft being flown, a kitten on a spacewalk, a crew aboard.</summary>
    public string? Kept;
    public bool TypeOk, AreaOk;
    public bool Match => Kept is null && TypeOk && AreaOk;
    /// <summary>Metres from the chosen launch site, when one is chosen and the craft is at its body.</summary>
    public double SiteDistance = double.NaN;
}

/// <summary>
/// Which craft to remove, and removing them.
///
/// <para>Rhen, 2026-12-05: "can you make a mod that i can use to remove debris? a few ways im thinking of is by
/// type and by area. first the types would just be whether it's anything, only parts that don't have a command
/// module, or parts that have no engine and/or no command module, and/or no docking part. then by area, one
/// should be for per body, another should be lasso select and the last should be by selected launch platform."</para>
///
/// <para>The three types are one rule here. Three switches name what a craft must LACK (command module,
/// engine, docking port) and a fourth says whether it must lack ALL of the ones switched on or ANY of them.
/// None switched on is "anything"; the first alone is "no command module"; the rest are the and/or cases.</para>
///
/// <para>Three kinds of craft are never taken, whatever the filters say: the one being flown, a kitten on a
/// spacewalk (the game makes it a vehicle), and a craft with a kitten aboard unless <see cref="Crewed"/> is on.
/// Removal goes through the game's own queue for destroyed craft (see <see cref="Remove"/>), after the crew's
/// mission is ended, which does not kill them. It cannot be undone.</para>
/// </summary>
internal static class Sweep
{
    public static bool NoCommand = true, NoEngine, NoDocking;
    /// <summary>True: lacking any one of the switched-on things is enough. False: it must lack all of them.</summary>
    public static bool AnyOf;
    /// <summary>Also take craft with a crew aboard.</summary>
    public static bool Crewed;
    public static Area Where = Area.Body;
    public static string? BodyId, SiteKey;
    public static readonly double[] Radii = { 100, 250, 500, 1000, 2500, 5000, 10000, 25000, 100000 };
    public static int RadiusIx = 3;
    /// <summary>The craft inside the last loop drawn (their ids). The loop itself is gone once drawn: the camera moves.</summary>
    public static readonly HashSet<string> Lassoed = new(StringComparer.Ordinal);

    public static readonly List<Craft> All = new();
    /// <summary>Bodies that have a craft, most craft first, and the launch sites (landmarks) of the chosen body.</summary>
    public static readonly List<(string Id, int Count)> Bodies = new();
    public static readonly List<string> Sites = new();
    public static int Matches { get; private set; }
    public static string LastRemoval = "";
    public static double LastRemovalClock = -100;

    private static double _since = 1;

    public static void Tick(double dt)
    {
        _since += dt;
        if (_since < 0.2) return;
        Refresh();
    }

    public static void Refresh()
    {
        _since = 0;
        All.Clear();
        Bodies.Clear();
        Sites.Clear();
        Matches = 0;
        if (Universe.CurrentSystem is not { } system) return;
        Vehicle? flown = Program.ControlledVehicle;
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        ReadOnlySpan<Astronomical> span = system.All.AsSpan();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i] is not Vehicle v || v.IsDisposed || Going.Contains(v)) continue;
            var c = new Craft { V = v, Id = v.Id, Body = (v.Parent as Astronomical)?.Id ?? "" };
            try
            {
                c.Command = v.Parts.Controls.NumModules > 0;
                c.Engine = v.Parts.Modules.Get<EngineController>().Length > 0;
                c.Docking = v.Parts.Modules.Get<DockingPort>().Length > 0;
                foreach (IVASeat seat in v.Crew) if (seat.AssignedKittenHash != KeyHash.Zero) { c.Crew = true; break; }
            }
            catch (Exception e)
            {
                // A craft that cannot be read is kept: better one piece of debris left than one ship lost.
                c.Kept = "unreadable";
                Log.ErrorOnce("read " + v.Id, e);
            }
            c.Kept ??= ReferenceEquals(v, flown) ? "flown" : v is KittenEva ? "spacewalk" : c.Crew && !Crewed ? "crew" : null;
            All.Add(c);
            counts[c.Body] = counts.GetValueOrDefault(c.Body) + 1;
        }
        foreach (var kv in counts.OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.Ordinal)) Bodies.Add((kv.Key, kv.Value));
        string? flownBody = (flown?.Parent as Astronomical)?.Id;
        if (BodyId is null || (!counts.ContainsKey(BodyId) && BodyId != flownBody)) BodyId = flownBody ?? (Bodies.Count > 0 ? Bodies[0].Id : null);
        if (BodyId is not null && !counts.ContainsKey(BodyId)) Bodies.Add((BodyId, 0));

        Celestial? body = BodyId is not null && system.All.TryGet(BodyId, out Astronomical? a) ? a as Celestial : null;
        LocationReference? site = null;
        if (body is not null)
        {
            try { ListSites(body, flown); }
            catch (Exception e) { Log.ErrorOnce("sites", e); }
            if (SiteKey is null || !Sites.Contains(SiteKey)) SiteKey = Sites.Count > 0 ? Sites[0] : null;
            if (SiteKey is not null) site = body.GetLocation(SiteKey);
        }
        else SiteKey = null;
        double3 siteEcl = default;
        bool haveSite = false;
        if (Where == Area.Site && body is not null && site is not null)
        {
            try { siteEcl = body.GetSurfacePositionEclFromCce(site.ForwardCcf.Transform(body.GetCcf2Cce()), false); haveSite = true; }
            catch (Exception e) { Log.ErrorOnce("site " + site.Key, e); }
        }

        int on = (NoCommand ? 1 : 0) + (NoEngine ? 1 : 0) + (NoDocking ? 1 : 0);
        foreach (Craft c in All)
        {
            int lacks = (NoCommand && !c.Command ? 1 : 0) + (NoEngine && !c.Engine ? 1 : 0) + (NoDocking && !c.Docking ? 1 : 0);
            c.TypeOk = on == 0 || (AnyOf ? lacks > 0 : lacks == on);
            switch (Where)
            {
                case Area.Body:
                    c.AreaOk = c.Body == BodyId;
                    break;
                case Area.Site:
                    if (haveSite && c.Body == BodyId)
                    {
                        c.SiteDistance = (c.V.GetPositionEcl() - siteEcl).Length();
                        c.AreaOk = c.SiteDistance <= Radii[RadiusIx];
                    }
                    break;
                default:
                    c.AreaOk = Lassoed.Contains(c.Id);
                    break;
            }
            if (c.Match) Matches++;
        }
    }

    /// <summary>
    /// LaunchCatapult (beside this mod) registers every piece of its two airfields as a landmark, because the game
    /// only collides a craft with the landmark nearest to it: "LC_Cape_03_02" and seventy more. Those are ground,
    /// not places anybody launches from, and they are left out of the list. Its real launch sites have plain
    /// names ("Cape Runway 09L", "Kilimanjaro Runway") and stay.
    /// </summary>
    private static bool IsGroundPiece(string key) => key.StartsWith("LC_", StringComparison.Ordinal);

    /// <summary>A launch site is offered if a craft is within this of it over the ground, m (the widest radius there is).</summary>
    private const double SiteReach = 100000.0;

    /// <summary>
    /// The chosen body's launch sites worth offering. The game's launch menu lists every landmark of a body
    /// (163 on Earth with this workspace's mods), far too many to step through with two arrows, and debris is
    /// only ever where craft are. So: the sites with a craft within <see cref="SiteReach"/>, nearest to the craft
    /// being flown first; the chosen one stays listed whatever happens round it; and if no site has a craft
    /// near it, the twelve nearest. Distances here are over the ground on a sphere, which is cheap and close
    /// enough to sort by; the chosen site's own radius is measured properly in <see cref="Refresh"/>.
    /// </summary>
    private static void ListSites(Celestial body, Vehicle? flown)
    {
        doubleQuat toFixed = body.GetCce2Ccf();
        double radius = body.MeanRadius;
        var dirs = new List<double3>();
        double3? flownDir = null;
        foreach (Craft c in All)
        {
            if (c.Body != body.Id) continue;
            double3 p = c.V.GetPositionCce().Transform(toFixed);
            double len = p.Length();
            if (!(len > 1.0)) continue;
            if (ReferenceEquals(c.V, flown)) flownDir = p / len;
            else if (c.V is not KittenEva) dirs.Add(p / len);
        }
        var rows = new List<(string Key, int Near, double Flown)>();
        foreach (LocationReference loc in body.BodyTemplate.Locations)
        {
            if (loc is not LandmarkReference || IsGroundPiece(loc.Key)) continue;
            int near = 0;
            foreach (double3 d in dirs)
                if (Math.Acos(Math.Clamp(double3.Dot(d, loc.ForwardCcf), -1.0, 1.0)) * radius <= SiteReach) near++;
            double far = flownDir is { } f ? Math.Acos(Math.Clamp(double3.Dot(f, loc.ForwardCcf), -1.0, 1.0)) * radius : 0.0;
            rows.Add((loc.Key, near, far));
        }
        IEnumerable<(string Key, int Near, double Flown)> pick = rows.Any(r => r.Near > 0) ? rows.Where(r => r.Near > 0 || r.Key == SiteKey) : rows;
        pick = flownDir is not null ? pick.OrderBy(r => r.Flown) : pick.OrderByDescending(r => r.Near).ThenBy(r => r.Key, StringComparer.Ordinal);
        foreach (var r in rows.Any(r => r.Near > 0) ? pick : pick.Take(12)) Sites.Add(r.Key);
        if (SiteKey is not null && !Sites.Contains(SiteKey) && rows.Any(r => r.Key == SiteKey)) Sites.Add(SiteKey);
    }

    /// <summary>Moves a choice along its list and wraps. For the &lt; and &gt; beside the body and the launch site.</summary>
    public static void StepBody(int by)
    {
        if (Bodies.Count == 0) return;
        int i = Bodies.FindIndex(b => b.Id == BodyId);
        BodyId = Bodies[((i < 0 ? 0 : i + by) % Bodies.Count + Bodies.Count) % Bodies.Count].Id;
        SiteKey = null;
        Refresh();
    }

    public static void StepSite(int by)
    {
        if (Sites.Count == 0) return;
        int i = Sites.IndexOf(SiteKey ?? "");
        SiteKey = Sites[((i < 0 ? 0 : i + by) % Sites.Count + Sites.Count) % Sites.Count];
        Refresh();
    }

    public static void StepRadius(int by)
    {
        RadiusIx = Math.Clamp(RadiusIx + by, 0, Radii.Length - 1);
        Refresh();
    }

    /// <summary>Craft handed to the game's removal queue and not gone yet (a frame or so). They are no longer listed.</summary>
    private static readonly HashSet<Vehicle> Going = new();

    /// <summary>Removes every match, as the list stands this instant (it is read again first). Returns how many went.</summary>
    public static int Remove(double clock)
    {
        Going.RemoveWhere(v => v.IsDisposed);
        Refresh();
        var gone = new List<string>();
        foreach (Craft c in All)
        {
            if (!c.Match || c.V.IsDisposed || ReferenceEquals(c.V, Program.ControlledVehicle)) continue;
            try
            {
                // Not Universe.DestroyVehicle from here: this runs while the game draws, and the craft's physics may
                // be stepping on another thread at that moment. With two craft touching it threw "the shapes
                // registry cannot be mutated while the vehicle update is stepping" every time, removed nothing and
                // broke that physics step (2026-12-06). The game's own queue is emptied at its safe point, the way
                // its Abandon button does it. That queue's record either "recovers" (which also sweeps other debris
                // near the craft, more than was chosen) or kills the crew, so the crew is sent home first, here,
                // with the same call DestroyVehicle makes for a mission that ends. Then nobody is aboard to kill.
                c.V.EndAllCrewMissions();
                InputEvents.VehicleDestroyBuffer.Add(new InputEvents.VehicleDestroyData { Vehicle = c.V, Recovered = false });
                Going.Add(c.V);
                gone.Add(c.Id);
            }
            catch (Exception e) { Log.Error($"removing {c.Id}: {e.Message}"); }
        }
        foreach (string id in gone) Lassoed.Remove(id);
        LastRemoval = gone.Count == 1 ? "removed 1 craft" : $"removed {gone.Count} craft";
        LastRemovalClock = clock;
        Log.Info($"{LastRemoval}: {string.Join(", ", gone)} (lacking {(NoCommand ? "command " : "")}{(NoEngine ? "engine " : "")}{(NoDocking ? "docking " : "")}{(AnyOf ? "any" : "all")}, " +
                 $"{Where} {BodyId} {(Where == Area.Site ? $"{SiteKey} {Radii[RadiusIx]} m" : "")}, crewed {Crewed})");
        Refresh();
        return gone.Count;
    }

    public static string RadiusText => Radii[RadiusIx] >= 1000 ? $"{Radii[RadiusIx] / 1000:0.#} km" : $"{Radii[RadiusIx]:0} m";

    public static JsonObject State()
    {
        var crafts = new JsonArray();
        foreach (Craft c in All)
            crafts.Add(new JsonObject
            {
                ["id"] = c.Id, ["body"] = c.Body, ["command"] = c.Command, ["engine"] = c.Engine, ["docking"] = c.Docking, ["crew"] = c.Crew,
                ["kept"] = c.Kept, ["type_ok"] = c.TypeOk, ["area_ok"] = c.AreaOk, ["match"] = c.Match,
                ["site_m"] = double.IsFinite(c.SiteDistance) ? Math.Round(c.SiteDistance, 1) : null,
            });
        return new JsonObject
        {
            ["no_command"] = NoCommand, ["no_engine"] = NoEngine, ["no_docking"] = NoDocking, ["any"] = AnyOf, ["crewed"] = Crewed,
            ["area"] = Where.ToString().ToLowerInvariant(), ["body"] = BodyId, ["site"] = SiteKey, ["radius_m"] = Radii[RadiusIx],
            ["bodies"] = new JsonArray(Bodies.Select(b => (JsonNode)$"{b.Id}:{b.Count}").ToArray()),
            ["sites"] = new JsonArray(Sites.Select(s => (JsonNode)s).ToArray()),
            ["lassoed"] = new JsonArray(Lassoed.Select(s => (JsonNode)s).ToArray()),
            ["matches"] = Matches, ["last_removal"] = LastRemoval, ["craft"] = crafts,
        };
    }
}
