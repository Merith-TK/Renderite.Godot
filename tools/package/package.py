"""Makes the downloads of a release from a commit, never from the files you're working on.

  python tools/package/package.py build <version> [--ref HEAD] [--godot <path>] [--out <folder>]     zip for windows, tar.gz for linux
  python tools/package/package.py installer <version> [--iscc <path>] [--out <folder>]               windows only, needs Inno Setup 6 and the zip

Needs Godot (.NET version) with its export templates, git, and the .NET SDK that the mod is made with."""
import argparse, hashlib, io, os, re, shutil, subprocess, sys, tarfile, tempfile, urllib.request, zipfile
HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
MOD = "https://github.com/Frozenreflex/Renderite.Godot.Patches"
MOD_COMMIT = "637093c8dc21b5d3bae29e1d58c856778a6ec8ce"
# only used to compile the mod, not part of the downloads
MOD_REFERENCES = [
    ("https://api.nuget.org/v3-flatcontainer/resonite.gamelibs/2026.12.24.1224/resonite.gamelibs.2026.12.24.1224.nupkg",
     "b0d9c0f037d641159aaa6d1352ad99a37f97da276f7ee62060db6d4d55673c87"),
    ("https://github.com/resonite-modding-group/ResoniteModLoader/releases/download/5.0.6/ResoniteModLoader.zip",
     "013d10e4f89df3866b3d3dfbfdfe46403e79d950d3470dbbf67a512794140d57")]


def run(*command, **options):
    print(">", *command, flush=True)
    subprocess.run([str(i) for i in command], check=True, **options)


def download(url, sha256):
    data = urllib.request.urlopen(url, timeout=120).read()
    if hashlib.sha256(data).hexdigest() != sha256: sys.exit(f"{url} isn't the expected file")
    return zipfile.ZipFile(io.BytesIO(data))


def build_mod(work):
    source, game = os.path.join(work, "mod"), os.path.join(work, "game")
    run("git", "clone", "--quiet", MOD, source)
    run("git", "-C", source, "checkout", "--quiet", "--detach", MOD_COMMIT)
    os.makedirs(game)
    for url, sha256 in MOD_REFERENCES:
        with download(url, sha256) as package:
            for name in package.namelist():
                if name.endswith(".dll"): open(os.path.join(game, os.path.basename(name)), "wb").write(package.read(name))
    run("dotnet", "build", os.path.join(source, "Renderite.Godot.Patches.csproj"), "-c", "Release", "-v", "q", f"-p:ResonitePath={game}/")
    return os.path.join(source, "bin", "Release", "net11.0", "Renderite.Godot.Patches.dll"), os.path.join(source, "LICENSE")


def build(options):
    out = os.path.abspath(options.out); os.makedirs(out, exist_ok=True)
    commit = subprocess.run(["git", "-C", ROOT, "rev-parse", options.ref + "^{commit}"], check=True, capture_output=True, text=True).stdout.strip()
    with tempfile.TemporaryDirectory(prefix="renderite-", ignore_cleanup_errors=True) as work:
        mod, mod_license = build_mod(work)
        project = os.path.join(work, "project"); os.makedirs(project)
        archive = subprocess.run(["git", "-C", ROOT, "archive", commit], check=True, capture_output=True).stdout
        with tarfile.open(fileobj=io.BytesIO(archive)) as files: files.extractall(project, filter="data")
        with open(os.path.join(project, "tools", "package", "export_presets.cfg"), encoding="utf-8") as f: presets = f.read()
        number = re.match(r"\d+\.\d+\.\d+", options.version)[0] + ".0"
        with open(os.path.join(project, "export_presets.cfg"), "w", encoding="utf-8", newline="\n") as f: f.write(presets.replace("@NUMBER@", number))
        environment = {**os.environ, "RenderiteFromNuGet": "true"}
        run("dotnet", "build", os.path.join(project, "Renderite.Godot.csproj"), "-v", "q", "-clp:ErrorsOnly", env=environment)
        run(options.godot, "--headless", "--path", project, "--import", env=environment)
        for preset, system, program in ("Windows Desktop", "windows", "Renderite.Godot.exe"), ("Linux", "linux", "Renderite.Godot.x86_64"):
            name = f"Renderite.Godot-{options.version}-{system}-x86_64"
            folder = os.path.join(work, name); os.makedirs(os.path.join(folder, "mod"))
            run(options.godot, "--headless", "--path", project, "--export-release", preset, os.path.join(folder, program), env=environment)
            # godot can fail without saying so
            data = os.path.join(folder, f"data_Renderite.Godot_{'windows' if system == 'windows' else 'linuxbsd'}_x86_64")
            for file in os.path.join(folder, program), os.path.join(folder, "Renderite.Godot.pck"), os.path.join(data, "Renderite.Godot.dll"), os.path.join(data, "Renderite.Shared.dll"):
                if not os.path.exists(file): sys.exit(f"The export is incomplete: {file} is missing")
            shutil.copy(mod, os.path.join(folder, "mod")); shutil.copytree(os.path.join(project, "tools", "package", "licenses"), os.path.join(folder, "licenses"))
            shutil.copy(mod_license, os.path.join(folder, "licenses", "Renderite.Godot.Patches-LICENSE.txt"))
            shutil.copy(os.path.join(project, "LICENSE"), os.path.join(folder, "licenses", "Renderite.Godot-LICENSE.txt"))
            with open(os.path.join(project, "tools", "package", f"README-{system}.txt"), encoding="utf-8") as f: readme = f.read()
            readme = readme.replace("@VERSION@", options.version).replace("@COMMIT@", commit).replace("@MOD@", f"{MOD}/tree/{MOD_COMMIT}")
            with open(os.path.join(folder, "README.txt"), "w", encoding="utf-8", newline="\r\n" if system == "windows" else "\n") as f: f.write(readme)
            if system == "windows": shutil.make_archive(os.path.join(out, name), "zip", work, name)
            else:
                def mode(entry):  # windows has no executable files
                    entry.uid = entry.gid = 0; entry.uname = entry.gname = ""
                    entry.mode = 0o755 if entry.isdir() or entry.name.endswith((".x86_64", ".so", "createdump")) else 0o644
                    return entry
                with tarfile.open(os.path.join(out, name + ".tar.gz"), "w:gz") as files: files.add(folder, name, filter=mode)
    print("\n".join(f"{i} {os.path.getsize(os.path.join(out, i)) >> 20} MB" for i in sorted(os.listdir(out))))


def installer(options):
    out = os.path.abspath(options.out); name = f"Renderite.Godot-{options.version}-windows-x86_64"
    with tempfile.TemporaryDirectory(prefix="renderite-") as work:
        with zipfile.ZipFile(os.path.join(out, name + ".zip")) as files: files.extractall(work)
        run(options.iscc, "/Qp", f"/DVersion={options.version}", f"/DNumber={re.match(r'[0-9]+[.][0-9]+[.][0-9]+', options.version)[0]}.0",
            f"/DFiles={os.path.join(work, name)}", f"/O{out}", f"/F{name}-setup", os.path.join(HERE, "windows.iss"))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("what", choices=["build", "installer"]); parser.add_argument("version")
    parser.add_argument("--ref", default="HEAD"); parser.add_argument("--godot", default="godot")
    parser.add_argument("--iscc", default=r"C:\Program Files (x86)\Inno Setup 6\ISCC.exe"); parser.add_argument("--out", default=os.path.join(ROOT, ".export"))
    options = parser.parse_args(); options.version = options.version.removeprefix("v")
    if not re.fullmatch(r"\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?", options.version): sys.exit("The version has to look like 0.1.0 or 0.1.0-alpha.1")
    {"build": build, "installer": installer}[options.what](options)


if __name__ == "__main__": main()
