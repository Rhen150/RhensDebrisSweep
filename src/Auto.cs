using System.Text.Json.Nodes;
using KSA;

namespace DebrisSweep;

/// <summary>
/// The AUTO tab: removes debris by itself, every so often, on the bodies chosen.
///
/// <para>Owner, 2026-12-09, after debris from aircraft parts was found to cost frames: "can we make an auto mode for
/// debris cleanup? basically a checkbox with a slider for how frequently to clean objects and on what bodies. i think
/// it should be its own tab."</para>
///
/// <para>Its own rule, apart from the MANUAL tab's: the same three things a craft must lack (COMMAND, ENGINE, DOCKING,
/// with ANY OF or ALL OF), starting at COMMAND alone, the mildest. Whatever is switched on, it never takes the craft
/// being flown, a kitten on a spacewalk, or a craft with a kitten aboard (there is no CREWED TOO here: nothing removes
/// a crew without the pilot asking that moment). With nothing switched on it takes nothing: "anything at all" is a
/// choice for the pilot's own hand on the MANUAL tab, never for a timer.</para>
///
/// <para>The interval is counted in real seconds, not game seconds: under time warp a game-time interval would sweep
/// many times a second. Unlike the MANUAL tab's filters these settings are saved (Settings), because a standing
/// rule that forgot itself at every start would not be one; the tab shows it plainly while it is on.</para>
/// </summary>
internal static class Auto
{
    public static bool On;
    /// <summary>The intervals the slider steps through, seconds.</summary>
    public static readonly double[] Steps = { 10, 30, 60, 120, 300, 600, 900, 1800, 3600 };
    public static int StepIx = 4;
    public static double Interval => Steps[Math.Clamp(StepIx, 0, Steps.Length - 1)];
    /// <summary>The bodies it sweeps, by id.</summary>
    public static readonly HashSet<string> Bodies = new(StringComparer.Ordinal);
    /// <summary>Every body, whatever <see cref="Bodies"/> holds (owner, 2026-12-09: "also an 'all bodies' option?").</summary>
    public static bool AllBodies;
    /// <summary>Something to sweep: ALL BODIES, or at least one body chosen.</summary>
    public static bool HasBody => AllBodies || Bodies.Count > 0;
    public static bool NoCommand = true, NoEngine, NoDocking, AnyOf;

    private static double _since;
    /// <summary>How many went at the last run, and how long ago that was (real seconds; NaN before the first).</summary>
    public static int LastCount;
    public static double LastAgo = double.NaN;

    public static double NextIn => Math.Max(0.0, Interval - _since);

    public static string IntervalText(double s) => s < 60 ? $"{s:0} s" : $"{s / 60:0} min";

    /// <summary>Once a frame, whatever the panel's state, while a game is loaded and the editor is not open.</summary>
    public static void Tick(double dt)
    {
        dt = Math.Clamp(dt, 0.0, 0.25);
        if (double.IsFinite(LastAgo)) LastAgo += dt;
        if (!On) { _since = 0; return; }
        _since += dt;
        if (_since < Interval) return;
        _since = 0;
        Run();
    }

    /// <summary>Switched on, or the interval changed: the count starts again from nothing.</summary>
    public static void Restart() => _since = 0;

    /// <summary>One sweep now. Returns how many craft were handed to the game's removal queue.</summary>
    public static int Run()
    {
        if (Universe.CurrentSystem is not { } system || !HasBody) return Done(0);
        int on = (NoCommand ? 1 : 0) + (NoEngine ? 1 : 0) + (NoDocking ? 1 : 0);
        if (on == 0) return Done(0);
        Sweep.Prune();
        Vehicle? flown = Program.ControlledVehicle;
        var gone = new List<string>();
        ReadOnlySpan<Astronomical> span = system.All.AsSpan();
        // the list is read whole first: removing hands craft to a queue, but this keeps the loop off a changing list
        var pick = new List<Vehicle>();
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i] is not Vehicle v || v.IsDisposed || v is KittenEva || ReferenceEquals(v, flown)) continue;
            if ((v.Parent as Astronomical)?.Id is not { } body || !(AllBodies || Bodies.Contains(body))) continue;
            try
            {
                bool crew = false;
                foreach (IVASeat seat in v.Crew) if (seat.AssignedKittenHash != KeyHash.Zero) { crew = true; break; }
                if (crew) continue;
                bool command = v.Parts.Controls.NumModules > 0;
                bool engine = v.Parts.Modules.Get<EngineController>().Length > 0;
                bool docking = v.Parts.Modules.Get<DockingPort>().Length > 0;
                int lacks = (NoCommand && !command ? 1 : 0) + (NoEngine && !engine ? 1 : 0) + (NoDocking && !docking ? 1 : 0);
                if (AnyOf ? lacks > 0 : lacks == on) pick.Add(v);
            }
            catch (Exception e) { Log.ErrorOnce("auto read " + v.Id, e); }     // unreadable: kept
        }
        foreach (Vehicle v in pick)
            if (Sweep.Destroy(v)) gone.Add(v.Id);
        if (gone.Count > 0)
        {
            Log.Info($"auto: removed {gone.Count} craft on {(AllBodies ? "all bodies" : string.Join(", ", Bodies.OrderBy(b => b, StringComparer.Ordinal)))}: {string.Join(", ", gone)} " +
                     $"(lacking {(NoCommand ? "command " : "")}{(NoEngine ? "engine " : "")}{(NoDocking ? "docking " : "")}{(AnyOf ? "any" : "all")})");
            Sweep.Refresh();
        }
        return Done(gone.Count);
    }

    private static int Done(int n)
    {
        LastCount = n;
        LastAgo = 0.0;
        return n;
    }

    public static JsonObject State() => new()
    {
        ["on"] = On, ["every_s"] = Interval, ["all_bodies"] = AllBodies, ["bodies"] = new JsonArray(Bodies.OrderBy(b => b, StringComparer.Ordinal).Select(b => (JsonNode)b).ToArray()),
        ["no_command"] = NoCommand, ["no_engine"] = NoEngine, ["no_docking"] = NoDocking, ["any"] = AnyOf,
        ["next_s"] = On ? Math.Round(NextIn, 1) : null, ["last_count"] = LastCount, ["last_ago_s"] = double.IsFinite(LastAgo) ? Math.Round(LastAgo, 1) : null,
    };
}
