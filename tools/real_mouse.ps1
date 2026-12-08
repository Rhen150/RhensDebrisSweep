# Moves the real pointer and presses the real left button over a running KSA window, for the one path a mod
# cannot script from inside the game: ImGui taking a real click. Puts the pointer and the front window back after.
#   powershell -File tools\real_mouse.ps1 -ProcId 1234 -Steps "x,y,down;x,y,down;..." [-StepMs 60]
# x, y are screen pixels (the debris state's origin + a rect's middle); down is 1 while the button is held.
#
# The game has more than one top-level window (in the map view ImGui puts a panel in a window of its own), and
# the process's "main window" as Windows names it is then sometimes that small one. Bringing it forward put it
# over the view and lost the click (2026-12-06). So the game's window here is its LARGEST visible one.
param([int]$ProcId, [string]$Steps, [int]$StepMs = 60)
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class RM {
  [StructLayout(LayoutKind.Sequential)] public struct P { public int X; public int Y; }
  [StructLayout(LayoutKind.Sequential)] public struct R { public int L; public int T; public int Rt; public int B; }
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out P p);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref P p);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out R r);
  public static IntPtr Largest(uint pid) {
    IntPtr best = IntPtr.Zero; long area = 0;
    EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); R r;
      if (p == pid && IsWindowVisible(h) && GetClientRect(h, out r) && (long)r.Rt * r.B > area) { area = (long)r.Rt * r.B; best = h; }
      return true; }, IntPtr.Zero);
    return best;
  }
}
"@
[void][RM]::SetProcessDPIAware()
$h = [RM]::Largest([uint32]$ProcId)
$was = New-Object RM+P; [void][RM]::GetCursorPos([ref]$was); $front = [RM]::GetForegroundWindow()
$o = New-Object RM+P; [void][RM]::ClientToScreen($h, [ref]$o)
if ($front -ne $h) {
  # Alt tap: Windows lets a background process bring a window forward only after its own input
  (New-Object -ComObject WScript.Shell).SendKeys('%'); [void][RM]::SetForegroundWindow($h); Start-Sleep -Milliseconds 400
}
$held = $false
foreach ($s in $Steps.Split(';')) {
  $v = $s.Split(','); [void][RM]::SetCursorPos([int][double]$v[0], [int][double]$v[1])
  $d = $v[2] -eq '1'
  if ($d -and -not $held) { [RM]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero) }
  if (-not $d -and $held) { [RM]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero) }
  $held = $d; Start-Sleep -Milliseconds $StepMs
}
if ($held) { [RM]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero) }
Start-Sleep -Milliseconds 150
[void][RM]::SetCursorPos($was.X, $was.Y)
if ($front -ne $h) { [void][RM]::SetForegroundWindow($front) }
"client origin $($o.X),$($o.Y); front was $front; game window $h; front now $([RM]::GetForegroundWindow())"
