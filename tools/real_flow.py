"""
A player's flow through the debris panel with the REAL pointer only: the bridge sets the world up and reads the
state, every click and drag is the Windows pointer (real_mouse.ps1). It takes the mouse for about a minute.
Run it in a game started for tests, at the Cape, with nobody at the keyboard:  python tools/real_flow.py
"""
import json, math, os, subprocess, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bridge_try as dbg
S = lambda a=None: dbg.send("debris", a or {}, 60)
PS1 = os.path.join(os.path.dirname(os.path.abspath(__file__)), "real_mouse.ps1")
PID = dbg.send("status", {}, 20)["pid"]
def real(steps, ms=60):
    arg = ";".join(f"{x:.0f},{y:.0f},{d}" for x, y, d in steps)
    subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", PS1, "-ProcId", str(PID), "-Steps", arg, "-StepMs", str(ms)], capture_output=True, text=True)
def click(name, wait=0.6):
    s = S(); l, t, r, b = s["rects"][name]; ox, oy = s["origin"]; x, y = ox + (l + r) / 2, oy + (t + b) / 2
    real([(x, y, 0), (x, y, 0), (x, y, 1), (x, y, 1), (x, y, 0), (x, y, 0)]); time.sleep(wait); return S()
def drag_ring(centre, r):
    s = S(); ox, oy = s["origin"]; cx, cy = centre[0] + ox, centre[1] + oy
    loop = [(cx + r * math.cos(2 * math.pi * i / 30), cy + r * math.sin(2 * math.pi * i / 30), 1) for i in range(29)]
    real([(loop[0][0], loop[0][1], 0)] * 2 + loop + [(loop[-1][0], loop[-1][1], 0)] * 2, 35); time.sleep(0.6); return S()
ids = lambda s: [c["id"] for c in s["craft"]]
row = lambda s, names: [(c["id"], c["kept"], c["match"]) for c in s["craft"] if c["id"] in names]
sp = lambda craft, id, at, pilot=False: dbg.send("spawn", dict(craft=craft, id=id, at=at, height=4, replace=True, pilot=pilot), 120)
# ---- the world: set up through the bridge
sp("CabinFlyer_1m_Kestrel", "dbg_crew", "28.5890,-80.5400", True); sp("WingTest1", "dbg_wing", "28.5893,-80.5396"); sp("GearPodTest1", "dbg_gear", "28.5886,-80.5405")
S({"panel": "minimized", "expanded": True, "no_command": True, "no_engine": False, "no_docking": False, "crewed": False, "area": "body", "body": "Earth", "view": "flight", "test_orbit": {"craft": "WingTest1", "body": "Luna", "id": "dbg_luna"}}); print("spacewalk:", S({"test_eva": "Gemini7"}).get("set_up")); time.sleep(4)
sp("CabinFlyer_1m_Kestrel", "fly", "28.5886,-80.5405", True); time.sleep(2)
dbg.send("camera", dict(azimuth=-0.9, elevation=-0.45, distance=70, hold=True), 30); time.sleep(1.5)
s = S({"crews": True}); crews = s["crews"]; kit = [k for k, v in crews.items() if v == "dbg_crew"]; walker = [c["id"] for c in s["craft"] if c["kept"] == "spacewalk"]
print("world:", ids(s), "| spacewalker:", walker, "| open", s["open"])
# ---- from here on only the real pointer
s = click("open"); print("1 click the minimized icon -> open", s["open"], "| LACKS command", s["no_command"], "| WHERE", s["area"], s["body"], "| found", s["matches"])
s = click("t:cmd"); print("2 click COMMAND off (anything) -> found", s["matches"], "| crew kept:", [c["id"] for c in s["craft"] if c["kept"] == "crew"])
s = click("body:>"); print("3 click body > ->", s["body"], "| found", [c["id"] for c in s["craft"] if c["match"]])
s = click("remove"); c1 = s["confirming"]; s = click("yes", 1.2); print("4 click REMOVE", c1, "then YES ->", s.get("last_removal"), "| dbg_luna left:", "dbg_luna" in ids(s), "| body now", s["body"])
if s["body"] != "Earth": s = click("body:>")
s = click("t:crew"); print("5 click CREWED TOO ->", s["crewed"], "| spacewalker:", row(s, walker), "| found", [c["id"] for c in s["craft"] if c["match"]])
s = click("a:lasso"); s = click("lasso:draw"); at = s["screen"]; c, w = at["dbg_crew"], at["dbg_wing"]
s = drag_ring([(c[0] + w[0]) / 2, (c[1] + w[1]) / 2], abs(c[0] - w[0]) / 2 + 18); print("6 LASSO, DRAW A LOOP, drag ->", s["lassoed"], "| found", [k["id"] for k in s["craft"] if k["match"]])
s = click("remove"); c1 = s["confirming"]; s = click("yes", 1.2); s = S({"roster": kit})
print("7 click REMOVE", c1, "then YES ->", s.get("last_removal"), "| left:", ids(s), "| the crew:", s.get("roster"))
s = click("t:crew"); print("8 click CREWED TOO off ->", s["crewed"])
S({"view": "map"}); dbg.send("camera", dict(release=True), 30); time.sleep(2.5)       # the player's M key
s = click("lasso:draw"); at = s["screen"]; print("9 map view; on screen:", {k: at.get(k) for k in ("dbg_gear", "fly", "Gemini7", "Rocket")})
s = drag_ring(at["dbg_gear"], 14); print("10 drag a loop round the Cape ->", s["lassoed"], "| found", [k["id"] for k in s["craft"] if k["match"]])
s = click("remove"); c1 = s["confirming"]; s = click("yes", 1.2); print("11 click REMOVE", c1, "then YES ->", s.get("last_removal"), "| left:", ids(s))
S({"view": "flight"}); time.sleep(1.5); s = click("close"); print("12 click the cross -> open", s["open"])
