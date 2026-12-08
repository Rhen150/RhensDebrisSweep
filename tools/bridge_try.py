"""
Sends bridge commands to a running KSA (KsaBridge, beside this mod) and prints the debris state briefly.

    python tools/bridge_try.py '[["debris", {"open": true}], ["debris", {"area": "site", "radius_m": 2500}]]'

Each step is [command, arguments]. The "debris" command and its arguments are described in src/DebrisSweepMod.cs.
"""
import json
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "KsaBridge", "mcp"))
import server
def send(cmd, args=None, timeout=60):
    a = server.send(cmd, args or {}, timeout=timeout)
    return a.get("result", a)
def brief(s):
    keep = {k: s.get(k) for k in ("no_command", "no_engine", "no_docking", "any", "crewed", "area", "body", "site", "radius_m", "bodies", "lassoed", "matches", "last_removal", "removed", "open", "confirming", "armed", "view", "buttons", "error")}
    keep["sites"] = len(s.get("sites") or [])
    keep["craft"] = [f"{c['id']}[{'C' if c['command'] else '-'}{'E' if c['engine'] else '-'}{'D' if c['docking'] else '-'}{'K' if c['crew'] else '-'}] {c['body']} kept={c['kept']} t={int(c['type_ok'])} a={int(c['area_ok'])} m={int(c['match'])} site_m={c['site_m']} at={s.get('screen', {}).get(c['id'])}" for c in s.get("craft") or []]
    return keep
if __name__ == "__main__":
    for step in json.loads(sys.argv[1]):
        cmd, args = step[0], (step[1] if len(step) > 1 else {})
        r = send(cmd, args, 120)
        if cmd == "debris": r = brief(r)
        elif cmd == "spawn": r = {k: r.get(k) for k in ("craft", "id", "height_m", "over", "parts", "error", "pilot")} if isinstance(r, dict) else r
        print(cmd, json.dumps(args)[:90], "->", json.dumps(r, indent=None)[:1800] if cmd != "debris" else "")
        if cmd == "debris":
            for k, v in r.items():
                if k == "craft":
                    for c in v: print("     ", c)
                else: print("   ", k, "=", json.dumps(v)[:300])
