"""Writes Source/Assets/ShaderKeywordTable.cs, the list of keywords each of Resonite's shaders has, in Resonite's order.

  py -3.12 tools/shader_keywords.py <checkout of https://github.com/Yellow-Dog-Man/Resonite.UnityShaders>

Run it again after Resonite's shaders changed. Without the mod the renderer only knows the number of a shader variant, where each
bit is one keyword (see ShaderIdentity.cs). The rules here are the same as in Resonite: every "multi_compile" group and
"shader_feature" of the .shader file itself (not of its includes) counts, and the keywords are sorted the way .NET sorts text.
The number of the shader's version is the SHA-1 of its source, so a version that's not in the table can be noticed.
"""
import base64, hashlib, os, re, subprocess, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TARGET = os.path.join(ROOT, "Source", "Assets", "ShaderKeywordTable.cs")
# Resonite uses another version than the public one. its keywords were compared with what the mod sends, and are the same
OTHER_VERSIONS = {"UVRect": "tqn6i8lirokff_1eq2-rflmzkmi"}
# unity's own includes, Resonite leaves their names alone
UNITY_INCLUDE = re.compile(r"(Unity\w*|AutoLight|GLSLSupport|HLSLSupport|Lighting|SpeedTree\w*|Terrain\w*|Tessellation)\.(cginc|glslinc)$")


def without_comments(lines):
    inside = False
    for line in lines:
        text, i = "", 0
        while i < len(line):
            pair = line[i:i + 2]
            if inside:
                if pair == "*/":
                    inside = False
                    i += 1
                text += " "
            elif pair == "//":
                break
            elif pair == "/*":
                inside = True
                i += 1
                text += " "
            else:
                text += line[i]
            i += 1
        yield text


def sort_key(keyword):
    """.NET compares text like a dictionary: "_" comes before digits and letters, and case only matters if all else is equal"""
    return keyword.replace("_", " ").lower(), keyword.swapcase()


def keywords_of(lines):
    found = set()
    for line in without_comments(lines):
        if not line.strip().startswith("#pragma "):
            continue
        if "multi_compile " in line:
            found.update(line[line.index("multi_compile") + len("multi_compile"):].split())
        elif "shader_feature " in line:
            found.add(line[line.index("shader_feature") + len("shader_feature"):].strip())
    return sorted((k for k in found if k.strip("_")), key=sort_key)


def version_of(lines):
    result = []
    for line, code in zip(lines, without_comments(lines)):
        include = re.match(r'\s*#include\s+"(.*)"', code)
        if include and not UNITY_INCLUDE.fullmatch(include[1].strip()):
            line = f'#include "{os.path.basename(include[1].strip())}"'
        result.append(line + "\r\n")
    return base64.urlsafe_b64encode(hashlib.sha1("".join(result).encode()).digest()).decode().rstrip("=").lower()


def main():
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    git = lambda *a: subprocess.run(["git", "-C", sys.argv[1], *a], capture_output=True, check=True, text=True, encoding="utf-8").stdout.strip()
    if git("status", "--porcelain"):
        sys.exit("the checkout has local changes")
    files = sorted((os.path.join(folder, f) for folder, _, names in os.walk(os.path.join(sys.argv[1], "Assets")) for f in names if f.endswith(".shader")),
                   key=lambda f: os.path.basename(f).lower())
    rows, names = [], set()
    for file in files:
        name = os.path.basename(file)[:-len(".shader")]
        if name.lower() in names:
            sys.exit(f"two shaders are called {name}")
        names.add(name.lower())
        with open(file, encoding="utf-8-sig") as f:
            lines = f.read().splitlines()
        keywords = keywords_of(lines)
        if len(keywords) > 32 or any(" " in k for k in keywords):
            sys.exit(f"{name}: unexpected keywords {keywords}")
        rows.append(f'        new("{name}", "{OTHER_VERSIONS.get(name) or version_of(lines)}", "{" ".join(keywords)}"),')
    text = f"""namespace Renderite.Godot.Source;

//written by tools/shader_keywords.py, don't edit
//from https://github.com/Yellow-Dog-Man/Resonite.UnityShaders, commit {git("rev-parse", "HEAD")}
//MIT License, Copyright (c) 2026 Yellow Dog Man Studios
public static partial class ShaderIdentity
{{
    //a method, because fields of a class in several files are set in no particular order
    private static Entry[] GetTable() =>
    [
{chr(10).join(rows)}
    ];
}}
"""
    with open(TARGET, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print(f"{len(rows)} shaders written to {TARGET}")


if __name__ == "__main__":
    main()
