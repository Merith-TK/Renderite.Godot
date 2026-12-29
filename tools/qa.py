"""Runs Resonite, opens the dash, and saves pictures and logs. Needs Python with Pillow and numpy, Windows only.

  python tools/qa.py godot                 Renderite.Godot, also writes the draw list and measures flicker
  python tools/qa.py unity                 the default renderer through Steam, for reference pictures
  python tools/qa.py godot --world <url>   opens a world first (resrec:///...)
  python tools/qa.py godot --world <url> --key Ctrl+Tab    switches to it, because the home opens later and is shown instead
  python tools/qa.py godot --look 0,300    looks down before opening the dash, can be repeated
  python tools/qa.py godot --click 900,840 clicks there in the open dash and takes more pictures, can be repeated

  python tools/qa.py godot --stereo        VR without a headset or OpenXR: both eyes in the window, with made up controllers

  python tools/qa.py unity --no-dash --plugin <file>    only the world, with test content from a FrooxEngine plugin
  python tools/qa.py unity --no-dash --later 5,10       and more pictures 5 and 10 s after the first one, for things that move

Results go to .qa/<time>-<renderer>/. The arguments for the game come from "Customize Run Instances" (main_run_args in
project.godot), so --resonitepath only has to be set there. See QaMode.cs for the renderer's side.
"""
import argparse, ctypes, glob, json, os, re, shlex, shutil, subprocess, sys, time
from ctypes import wintypes
import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
STEAM_APP = "2519830"
OVERRIDE = "; temporary, from tools/qa.py --stereo. can be deleted\n[xr]\n\nopenxr/enabled=false\nshaders/enabled=true\n"

kernel32 = ctypes.WinDLL("kernel32")
kernel32.OpenProcess.restype = wintypes.HANDLE
kernel32.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
kernel32.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
kernel32.TerminateProcess.argtypes = [wintypes.HANDLE, wintypes.UINT]
kernel32.CloseHandle.argtypes = [wintypes.HANDLE]


def say(text):
    print(f"[{time.strftime('%H:%M:%S')}] {text}", flush=True)


def output_folder(renderer):
    base = os.path.join(ROOT, ".qa")
    os.makedirs(base, exist_ok=True)
    with open(os.path.join(base, ".gitignore"), "w") as f:
        f.write("*\n")
    folder = os.path.join(base, time.strftime("%Y%m%d-%H%M%S-") + renderer)
    os.makedirs(folder)
    return folder


def run_arguments():
    text = open(os.path.join(ROOT, "project.godot"), encoding="utf-8").read()
    match = re.search(r'^run/main_run_args=("(?:[^"\\]|\\.)*")', text, re.M)
    return shlex.split(json.loads(match.group(1))) if match else []


def godot_path():
    if "GODOT" in os.environ:
        return os.environ["GODOT"]
    return subprocess.run(["gdvm", "show", "csharp:4.8.0-stable"], capture_output=True, text=True, check=True).stdout.strip()


class Godot:
    def __init__(self, folder, world, plugin=None, resolution="1600x900", stereo=None, headset=False):
        self.folder = folder
        self.headset = headset
        say("building")
        build = subprocess.run(["dotnet", "build", os.path.join(ROOT, "Renderite.Godot.csproj"), "-v", "q", "-clp:ErrorsOnly"], capture_output=True, text=True)
        if build.returncode:
            sys.exit(build.stdout)
        self.arguments = run_arguments()
        self.started = time.time()
        # "off" also removes the shaders for two eyes, so for those OpenXR is switched off by a temporary settings file instead
        self.override = os.path.join(ROOT, "override.cfg") if stereo else None
        self.host = None
        environment = dict(os.environ)
        if stereo:
            if os.path.exists(self.override) and OVERRIDE not in open(self.override, encoding="utf-8").read():
                sys.exit("there's already an override.cfg, not replacing it")
            with open(self.override, "w", encoding="utf-8") as f:
                f.write(OVERRIDE)
            environment["XR_RUNTIME_JSON"] = os.path.join(folder, "no-runtime.json")  # in case the file is ignored, must not exist
        arguments = [godot_path(), "--path", ROOT, "--xr-mode", "default" if stereo or headset else "off", "--windowed", "--resolution", resolution,
                     "res://Scenes/Main.tscn", "--qa", folder] + (["--qa-stereo", stereo] if stereo else []) + self.arguments
        if world:
            arguments += ["-Open", world]
        if plugin:
            arguments += ["-LoadAssembly", os.path.abspath(plugin)]
        self.log = open(os.path.join(folder, "renderer.log"), "w", encoding="utf-8")
        self.process = subprocess.Popen(arguments, stdout=self.log, stderr=subprocess.STDOUT, env=environment)
        say(f"started, process {self.process.pid}")

    def send(self, command, timeout=60):
        answer = os.path.join(self.folder, "out.txt")
        if os.path.exists(answer):
            os.remove(answer)
        with open(os.path.join(self.folder, "in.tmp"), "w") as f:
            f.write(command)
        os.replace(os.path.join(self.folder, "in.tmp"), os.path.join(self.folder, "in.txt"))
        end = time.time() + timeout
        while time.time() < end:
            if os.path.exists(answer):
                try:
                    text = open(answer, encoding="utf-8").read()
                except PermissionError:  # still being moved into place
                    continue
                self.remove_override()  # it's running, so the settings have been read
                self.find_host()
                if not text.startswith("ok"):
                    raise RuntimeError(f"{command}: {text}")
                return text[2:].strip()
            if self.process.poll() is not None:
                raise RuntimeError(f"the renderer exited with code {self.process.returncode} during '{command}', see renderer.log")
            time.sleep(0.05)
        raise TimeoutError(f"no answer to '{command}' in {timeout} s")

    def settle(self, quiet, timeout, minimum=0):
        """Waits until no shader or texture was uploaded for some seconds. There are pauses while a world starts, hence the minimum."""
        start = changed = time.time()
        last = None
        while time.time() - start < timeout:
            frame, uploads = map(int, self.send("status").split())
            if uploads != last or frame < 0 or uploads == 0:
                last, changed = uploads, time.time()
            elif time.time() - changed >= quiet and time.time() - start >= minimum:
                say(f"settled after {time.time() - start:.0f} s, {uploads} uploads")
                return
            time.sleep(0.5)
        say(f"still loading after {timeout} s, continuing anyway ({last} uploads)")

    def speed(self):
        average, longest, draws = self.send("speed").split()
        return {"averageMs": float(average), "longestMs": float(longest), "drawCalls": int(draws)}

    def remove_override(self):
        if self.override and os.path.exists(self.override):
            os.remove(self.override)
        self.override = None

    def find_host(self):
        """Keeps a handle of our own Resonite process, so it can't be mixed up with another one later."""
        if self.host:
            return
        with open(os.path.join(self.folder, "renderer.log"), encoding="utf-8", errors="replace") as f:
            found = re.search(r"^Main process PID: (\d+)", f.read(), re.M)
        if found:
            self.host = kernel32.OpenProcess(0x100001, False, int(found[1]))  # SYNCHRONIZE | PROCESS_TERMINATE

    def wait_for_host(self, timeout=10):
        """It exits after the renderer. Returns the seconds it took, or None if it was stuck and had to be ended."""
        start = time.time()
        if not self.host:
            return 0
        exited = kernel32.WaitForSingleObject(self.host, timeout * 1000) == 0
        if not exited:
            say(f"Resonite didn't exit in {timeout} s after the renderer, ending it")
            kernel32.TerminateProcess(self.host, 1)
            kernel32.WaitForSingleObject(self.host, 5000)
        kernel32.CloseHandle(self.host)
        self.host = None
        return round(time.time() - start, 1) if exited else None

    def close(self):
        """Returns whether it closed by itself."""
        self.remove_override()
        clean = False
        if self.process.poll() is None:
            try:
                self.send("quit", 10)
                self.process.wait(10)  # Resonite can hang here if it's logged in and the account's storage is full
                clean = True
            except (TimeoutError, RuntimeError, subprocess.TimeoutExpired):
                # only our own process and its children
                subprocess.run(["taskkill", "/T", "/F", "/PID", str(self.process.pid)], capture_output=True)
                self.process.wait(10)
        self.log.close()
        self.copy_host_log()
        say("closed normally" if clean else "had to be stopped, it didn't close by itself")
        return clean


    def copy_host_log(self):
        if "--resonitepath" not in self.arguments:
            return
        logs = os.path.join(self.arguments[self.arguments.index("--resonitepath") + 1], "Logs", "*.log")
        logs = [l for l in glob.glob(logs) if os.path.getctime(l) >= self.started - 1]
        if logs:
            shutil.copy(max(logs, key=os.path.getctime), os.path.join(self.folder, "resonite.log"))

    def host_failures(self):
        """Exceptions that made Resonite shut itself down."""
        path = os.path.join(self.folder, "resonite.log")
        if not os.path.exists(path):
            return []
        text = open(path, encoding="utf-8", errors="replace").read()
        found = re.findall(r"Failure in message processing:\n(.+?)\n(?: ---> (.+?)\n)?", text)
        return [" / ".join(filter(None, i)) for i in found if "publisher is gone" not in i[0] and "Canceled" not in i[0]]


def flicker(folder, name, count):
    """Compares consecutive frames, the camera and dash don't move in them."""
    frames = np.stack([np.asarray(Image.open(os.path.join(folder, f"{name}_{i:02}.png")).convert("RGB")) for i in range(count)])
    change = (frames.max(0).astype(int) - frames.min(0)).max(2)
    Image.fromarray(np.clip(change * 4, 0, 255).astype(np.uint8)).save(os.path.join(folder, name + "_flicker.png"))
    return {"frames": count, "changedPixels": round(float((change > 8).mean()), 5), "stronglyChangedPixels": round(float((change > 40).mean()), 5)}


def crashed(folder):
    """The process still exits after a crash, so waiting for it doesn't show one."""
    with open(os.path.join(folder, "renderer.log"), encoding="utf-8", errors="replace") as f:
        found = any(line.startswith("Fatal error") for line in f)
    if found:
        say("crashed while closing, see the end of renderer.log")
    return found


def summarize_log(folder):
    lines = [l.strip() for l in open(os.path.join(folder, "renderer.log"), encoding="utf-8", errors="replace")]
    counts = {}
    for line in lines:
        if re.match(r"(ERROR|WARNING|SHADER ERROR|Unimplemented)", line) and not re.search(r"leak|exist at exit", line, re.I):
            counts[line[:200]] = counts.get(line[:200], 0) + 1
    return dict(sorted(counts.items(), key=lambda i: -i[1]))


def run_stereo(game, folder, report):
    """The renderer only has one eye to save, so these pictures are from the window."""
    def shot(name):
        window_picture(window_of(game.process.pid)).save(os.path.join(folder, name + "_stereo.png"))

    def press(action, hand="left_hand", wait=10):
        game.send(f"input {hand} {action} true")
        time.sleep(0.2)
        game.send(f"input {hand} {action} false")
        time.sleep(2)
        if wait:
            game.settle(4, 40, minimum=wait)

    shot("world")
    report["speed"] = game.speed()
    press("by_button", "right_hand", 0)  # context menu. not after the dash, whose laser prevents it
    shot("menu")
    press("by_button", "right_hand", 0)
    press("ax_button")  # opens the dash
    shot("dash")
    report["speedDash"] = game.speed()
    game.send("draws dash")


def run_switches(game, folder, report, count):
    """F8 changes between VR and desktop. The window shows one eye in VR, both with --stereo"""
    def errors():
        with open(os.path.join(folder, "renderer.log"), encoding="utf-8", errors="replace") as f:
            return [re.sub(r" \(.*", "", l.strip())[:120] for l in f if l.startswith(("ERROR", "VR: showing"))]

    def look(name):
        before = len(errors())
        report["speed_" + name] = game.speed()
        window_picture(window_of(game.process.pid)).save(os.path.join(folder, name + "_window.png"))
        found = errors()
        view = [l for l in found if l.startswith("VR:")][-1:]
        report["switch_" + name] = {"view": view[0][12:] if view else "desktop from the start", "errorsInAbout3Seconds": len([l for l in found[before:] if l.startswith("ERROR")])}
        say(f"{name}: {report['switch_' + name]}")

    look("0")
    for i in range(count):
        game.send("key F8")
        time.sleep(4)
        look(str(i + 1))


def run_godot(options):
    folder = output_folder("godot")
    game = Godot(folder, options.world, options.plugin, options.resolution, options.stereo, options.headset)
    report = {}
    try:
        game.settle(4, options.timeout, minimum=20)
        for keys in options.key:
            game.send("key " + keys)
            time.sleep(1)
            game.settle(3, 30)
        game.send("shot world 1")
        if options.headset:  # its picture goes straight to SteamVR, only the window shows it
            window_picture(window_of(game.process.pid)).save(os.path.join(folder, "world_window.png"))
        if options.switch:
            run_switches(game, folder, report, options.switch)
            return
        if options.stereo:
            run_stereo(game, folder, report)
            return
        for i, wait in enumerate(options.later):
            time.sleep(wait)
            game.send(f"shot later{i + 1} 1")
        for i, movement in enumerate(options.look):
            game.send("look " + movement.replace(",", " "))
            time.sleep(1)
            game.send(f"shot look{i + 1} 1")
        if options.wait:
            time.sleep(options.wait)
            game.send("shot later 1")
        if options.no_dash:
            report["speed"] = game.speed()
            return
        game.send("key Escape")
        time.sleep(2)
        game.settle(4, 40, minimum=15)
        game.send(f"shot dash {options.frames}")
        say(f"{game.send('draws dash')} surfaces in the draw list")
        report["flicker"] = flicker(folder, "dash", options.frames)
        report["speed"] = game.speed()
        for i, position in enumerate(options.click):
            game.send("mouse " + position.replace(",", " "))
            time.sleep(0.5)  # the host has to notice what's under the cursor first
            game.send("click")
            time.sleep(2)
            game.settle(3, 30, minimum=8)
            game.send(f"shot click{i + 1} {options.frames}")
            game.send(f"draws click{i + 1}")
            report[f"flickerAfterClick{i + 1}"] = flicker(folder, f"click{i + 1}", options.frames)
            report[f"speedAfterClick{i + 1}"] = game.speed()
        for i in range(options.reopen):
            game.send("key Escape")
            time.sleep(2)
            game.send(f"shot closed{i + 1} 2")
            game.send("key Escape")
            time.sleep(3)
            game.send(f"shot reopened{i + 1} 1")
    finally:
        report["closedNormally"] = game.close()
        report["exitCode"] = f"{game.process.returncode & 0xFFFFFFFF:#x}"  # 0xc0000005 is a crash, also if it was at the very end
        report["hostExitedAfterSeconds"] = game.wait_for_host()
        report["crashedWhileClosing"] = crashed(folder)
        report["resoniteFailures"] = game.host_failures()
        report["messages"] = summarize_log(folder)
        with open(os.path.join(folder, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=2)
        print(json.dumps(report, indent=2))
        say(folder)


# Unity's window can't be driven from inside, so this one goes through Windows

user32, gdi32 = ctypes.windll.user32, ctypes.windll.gdi32
for function, result, arguments in [
    (user32.GetForegroundWindow, wintypes.HWND, []),
    (user32.SetForegroundWindow, wintypes.BOOL, [wintypes.HWND]),
    (user32.keybd_event, None, [wintypes.BYTE, wintypes.BYTE, wintypes.DWORD, ctypes.c_size_t]),
    (user32.PostMessageW, wintypes.BOOL, [wintypes.HWND, wintypes.UINT, wintypes.WPARAM, wintypes.LPARAM]),
    (user32.GetClientRect, wintypes.BOOL, [wintypes.HWND, ctypes.POINTER(wintypes.RECT)]),
    (user32.GetWindowThreadProcessId, wintypes.DWORD, [wintypes.HWND, ctypes.POINTER(wintypes.DWORD)]),
    (user32.IsWindowVisible, wintypes.BOOL, [wintypes.HWND]),
    (user32.GetDC, wintypes.HDC, [wintypes.HWND]),
    (user32.ReleaseDC, ctypes.c_int, [wintypes.HWND, wintypes.HDC]),
    (user32.PrintWindow, wintypes.BOOL, [wintypes.HWND, wintypes.HDC, wintypes.UINT]),
    (gdi32.CreateCompatibleDC, wintypes.HDC, [wintypes.HDC]),
    (gdi32.CreateCompatibleBitmap, wintypes.HBITMAP, [wintypes.HDC, ctypes.c_int, ctypes.c_int]),
    (gdi32.SelectObject, wintypes.HGDIOBJ, [wintypes.HDC, wintypes.HGDIOBJ]),
    (gdi32.GetDIBits, ctypes.c_int, [wintypes.HDC, wintypes.HBITMAP, wintypes.UINT, wintypes.UINT, ctypes.c_void_p, ctypes.c_void_p, wintypes.UINT]),
    (gdi32.DeleteObject, wintypes.BOOL, [wintypes.HGDIOBJ]),
    (gdi32.DeleteDC, wintypes.BOOL, [wintypes.HDC]),
]:
    function.restype, function.argtypes = result, arguments


def process_ids(name):
    lines = subprocess.run(["tasklist", "/FI", f"IMAGENAME eq {name}", "/FO", "CSV", "/NH"], capture_output=True, text=True).stdout.splitlines()
    return [int(l.split('","')[1]) for l in lines if l.startswith('"')]


def window_of(process):
    found = []

    @ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    def visit(window, _):
        owner = wintypes.DWORD()
        user32.GetWindowThreadProcessId(window, ctypes.byref(owner))
        if owner.value == process and user32.IsWindowVisible(window):
            found.append(window)
        return True

    user32.EnumWindows(visit, 0)
    return found[0] if found else None


def window_picture(window):
    rect = wintypes.RECT()
    user32.GetClientRect(window, ctypes.byref(rect))
    width, height = rect.right, rect.bottom
    screen = user32.GetDC(window)
    memory = gdi32.CreateCompatibleDC(screen)
    bitmap = gdi32.CreateCompatibleBitmap(screen, width, height)
    gdi32.SelectObject(memory, bitmap)
    user32.PrintWindow(window, memory, 3)  # client area, including what the graphics card drew
    header = (ctypes.c_uint32 * 10)(40, width, (-height) & 0xFFFFFFFF, 1 | 32 << 16)
    data = ctypes.create_string_buffer(width * height * 4)
    gdi32.GetDIBits(memory, bitmap, 0, height, data, header, 0)
    gdi32.DeleteDC(memory)
    gdi32.DeleteObject(bitmap)
    user32.ReleaseDC(window, screen)
    return Image.frombuffer("RGB", (width, height), data, "raw", "BGRX", 0, 1)


def run_unity(options):
    name = "Renderite.Renderer.exe"
    if process_ids(name):
        sys.exit("Resonite is already running, close it first")
    user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))
    folder = output_folder("unity")
    import winreg
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Valve\Steam") as key:
        steam = winreg.QueryValueEx(key, "SteamExe")[0]
    subprocess.Popen([steam, "-applaunch", STEAM_APP] + (["-Open", options.world] if options.world else [])
                     + (["-LoadAssembly", os.path.abspath(options.plugin)] if options.plugin else []))
    say("asked Steam to start Resonite")
    end = time.time() + options.timeout
    window = None
    while not window and time.time() < end:
        time.sleep(1)
        window = next(filter(None, map(window_of, process_ids(name))), None)
    if not window:
        sys.exit("Resonite's window didn't appear. Is Steam waiting for an answer?")
    say("window is open")
    # its uploads can't be counted, so wait for the picture to stop changing much
    # the loading screen is calm too, hence the minimum
    last, calm, opened = None, 0, time.time()
    while (calm < 5 or time.time() - opened < 25) and time.time() < end:
        time.sleep(1)
        picture = np.asarray(window_picture(window).resize((160, 90))).astype(int)
        calm = calm + 1 if last is not None and picture.mean() > 1 and abs(picture - last).mean() < 2 else 0
        last = picture
    window_picture(window).save(os.path.join(folder, "world_00.png"))
    for i, wait in enumerate(options.later):
        time.sleep(wait)
        window_picture(window).save(os.path.join(folder, f"later{i + 1}_00.png"))
    if options.wait:
        time.sleep(options.wait)
        window_picture(window).save(os.path.join(folder, "later_00.png"))
    # Unity ignores key messages, so this has to be a real key press. never sent unless the game is in front
    if not options.no_dash and user32.GetForegroundWindow() != window:
        user32.SetForegroundWindow(window)
        time.sleep(0.5)
    if options.no_dash:
        pass
    elif user32.GetForegroundWindow() == window:
        user32.keybd_event(0x1B, 1, 0, 0)
        time.sleep(0.15)
        user32.keybd_event(0x1B, 1, 2, 0)
        time.sleep(8)
        window_picture(window).save(os.path.join(folder, "dash_00.png"))
    else:
        say("another window is in front, so Escape wasn't pressed and there's no picture of the dash")
    user32.PostMessageW(window, 0x10, 0, 0)  # WM_CLOSE
    end = time.time() + 25
    while process_ids(name) and time.time() < end:
        time.sleep(1)
    say("still running, close it by hand" if process_ids(name) else "closed normally")
    say(folder)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("renderer", choices=["godot", "unity"])
    parser.add_argument("--world", help="address of a world to open")
    parser.add_argument("--click", action="append", default=[], metavar="X,Y", help="position in the 1600x900 window, godot only")
    parser.add_argument("--key", action="append", default=[], metavar="KEYS", help="keys to press after loading, such as Ctrl+Tab to switch to the next loaded world, godot only")
    parser.add_argument("--look", action="append", default=[], metavar="X,Y", help="mouse movement to look around in the world before opening the dash, takes a picture after each, godot only")
    parser.add_argument("--reopen", type=int, default=0, metavar="N", help="closes and opens the dash again so often at the end, with a picture after each, godot only")
    parser.add_argument("--no-dash", action="store_true", help="don't open the dash, only take pictures of the world")
    parser.add_argument("--later", type=lambda t: [float(i) for i in t.split(",")], default=[], metavar="S,S", help="takes more pictures of the world, with these pauses in seconds in between")
    parser.add_argument("--plugin", help="FrooxEngine plugin to load, for test content")
    parser.add_argument("--resolution", default="1600x900", help="size of the window, godot only. unity uses the one it had last time")
    parser.add_argument("--headset", action="store_true", help="uses the real headset, SteamVR has to run. godot only")
    parser.add_argument("--stereo", nargs="?", const="index_controller", metavar="CONTROLLER", help="tests VR without a headset: both eyes in the window, with made up controllers, godot only")
    parser.add_argument("--switch", type=int, default=0, metavar="N", help="presses F8 so often to change between VR and desktop, counts the errors after each. needs --headset or --stereo")
    parser.add_argument("--wait", type=float, default=0, help="seconds to wait after the first picture of the world, then takes another one")
    parser.add_argument("--frames", type=int, default=12, help="consecutive pictures for the flicker check")
    parser.add_argument("--timeout", type=int, default=90, help="seconds to wait for loading")
    options = parser.parse_args()
    run_godot(options) if options.renderer == "godot" else run_unity(options)
