"""Build a release zip for one of the packages, from the files the game actually runs (the deployed plugin and
icons), checked against the build output and the source icons so nothing stale ships.

Usage:  python package_release.py fixes      (Fixes, Performance, Sickness)
        python package_release.py rivals     (Rivals with the three above inside it, and the icons folder)
Writes mods/release/<package folder>/<zip name>-<version>.zip and lists what went in."""
import hashlib, io, os, re, sys, zipfile

MODS = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PLUGINS = r"C:\Program Files (x86)\Steam\steamapps\common\Fabledom\BepInEx\plugins"
PACKAGES = {
    # "luxuries" (FabledomTailor.dll) was a package until 2026-12-06: the Luxuries are a part of Rivals now and are no
    # longer offered alone (the icons it shipped: tailor_*.png, confectionery_*.png, nogarments.png, hungrysheep.png,
    # which a Rivals package will have to carry).
    "fixes": dict(
        folder="Fixes", zipname="Royal-Repairs",   # "Fabledom-Fixes" for 0.6.0; "Fixes and Letters" / "Fixes-and-Letters" until 0.5.1
        dll="RoyalRepairs.dll", project="FabledomFixes",   # the file is RoyalRepairs.dll since 0.6.1; the project's folder keeps its name
        # the other three DLLs in the download, each checked against its own build the same way
        more_dlls=[("FabledomPerformance.dll", "FabledomPerformance"), ("FabledomSickness.dll", "FabledomSickness")],   # Letters left the public zip on 2026-12-06 (a part of Rivals)
        icons=[], icon_sources={},
    ),
    # Rivals carries everything it needs (2026-12-08: "Carry them all inside."): its own DLL (the Luxuries and the
    # letters are in it), Fixes and Sickness, which it will not load without, and Performance. Its pictures are the whole
    # deployed icons folder, each file let in only if a picture with the same contents is under tools/icons (the game's own
    # art in tools/icons/game is never a source), so a stray or an uncommitted picture stops the packaging and is named.
    "rivals": dict(
        folder="Rivals", zipname="Fabledom-Rivals",
        dll="FabledomRivals.dll", project="FabledomRivals",
        more_dlls=[("RoyalRepairs.dll", "FabledomFixes"), ("FabledomPerformance.dll", "FabledomPerformance"), ("FabledomSickness.dll", "FabledomSickness")],
        icons=[], icon_sources={}, all_icons=True,
    ),
}


def md5(path):
    h = hashlib.md5()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""): h.update(chunk)
    return h.hexdigest()


def version_of(project):
    src = io.open(os.path.join(MODS, "src", project, "Plugin.cs"), encoding="utf-8").read()
    m = re.search(r'Version = "([^"]+)"', src) or re.search(r'\[BepInPlugin\("[^"]+",\s*"[^"]+",\s*"([^"]+)"\)\]', src)   # Performance writes its version in the attribute
    return m.group(1)


def as_tuple(v): return tuple(int(x) for x in v.split("."))


def needs_of_rivals():
    """The least versions of the plugins beside it that Rivals asks for at its start (Plugin.cs: NeedsFixes, NeedsSickness,
    KnowsPerformance), by the project each is built from."""
    src = io.open(os.path.join(MODS, "src", "FabledomRivals", "Plugin.cs"), encoding="utf-8").read()
    names = {"NeedsFixes": "FabledomFixes", "NeedsSickness": "FabledomSickness", "KnowsPerformance": "FabledomPerformance"}
    return {project: re.search(name + r' = "([^"]+)"', src).group(1) for name, project in names.items()}


def main(name):
    p = PACKAGES[name]
    version = version_of(p["project"])
    rel = os.path.join(MODS, "release", p["folder"])
    out = os.path.join(rel, f"{p['zipname']}-{version}.zip")
    dll_live = os.path.join(PLUGINS, p["dll"])
    dll_built = os.path.join(MODS, "src", p["project"], "bin", "Release", p["dll"])   # Directory.Build.props drops the framework folder
    problems = []
    if not os.path.exists(dll_live): problems.append("deployed dll missing: " + dll_live)
    elif os.path.exists(dll_built) and md5(dll_live) != md5(dll_built): problems.append("deployed dll differs from the last build (deploy first, or the build is newer than what was tested)")
    files = [(p["dll"], dll_live)]
    for dll, project in p.get("more_dlls", []):
        live = os.path.join(PLUGINS, dll)
        built = os.path.join(MODS, "src", project, "bin", "Release", dll)
        if not os.path.exists(live): problems.append("deployed dll missing: " + live); continue
        if os.path.exists(built) and md5(live) != md5(built): problems.append(f"{dll}: deployed differs from the last build")
        files.append((dll, live))
    for icon in p["icons"]:
        live = os.path.join(PLUGINS, "icons", icon)
        srcdir = next((d for pre, d in p["icon_sources"].items() if icon.startswith(pre)), os.path.join(MODS, "tools", "icons"))
        src = os.path.join(srcdir, icon)
        if not os.path.exists(live): problems.append("deployed icon missing: " + icon); continue
        if os.path.exists(src) and md5(src) != md5(live): problems.append(f"{icon}: the deployed copy differs from tools/icons (copy the right one in first)")
        files.append(("icons/" + icon, live))
    if name == "rivals":
        # the three it carries are at least what Rivals asks for at its start, or the zip would hold a Rivals that stands by
        for project, least in needs_of_rivals().items():
            has = version_of(project)
            if as_tuple(has) < as_tuple(least): problems.append(f"{project} is at {has} in the source and Rivals asks for {least} or later")
            else: print(f"  {project} {has} (Rivals asks for {least} or later)")
    if p.get("all_icons"):
        known = set()
        for root, dirs, names in os.walk(os.path.join(MODS, "tools", "icons")):
            dirs[:] = [d for d in dirs if d.lower() != "game"]
            for n in names:
                if n.lower().endswith(".png"): known.add(md5(os.path.join(root, n)))
        live_dir = os.path.join(PLUGINS, "icons")
        if not os.path.isdir(live_dir): problems.append("deployed icons folder missing: " + live_dir)
        for root, dirs, names in os.walk(live_dir):
            for n in sorted(names):
                live = os.path.join(root, n)
                arc = "icons/" + os.path.relpath(live, live_dir).replace(os.sep, "/")
                if not n.lower().endswith(".png"): problems.append(f"{arc}: not a picture (take it out of the plugins folder, or pack it by hand)"); continue
                if md5(live) not in known: problems.append(f"{arc}: no picture with these contents under tools/icons (commit its source there, or take the stray out of the plugins folder)"); continue
                files.append((arc, live))
    files.append(("README.md", os.path.join(rel, "README.md")))
    old = os.path.join(PLUGINS, "FabledomFixes.dll")
    if os.path.exists(old): problems.append("the old FabledomFixes.dll is still in the plugins folder beside RoyalRepairs.dll (the same plugin under its old file name): delete it, and test without it")
    if problems:
        print("NOT PACKAGED:"); [print("  -", q) for q in problems]; sys.exit(1)
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
        for arc, path in files: z.write(path, arc)
    print("wrote", out, f"({os.path.getsize(out) // 1024} KB)")
    for arc, path in files: print(f"  {arc:40s} {os.path.getsize(path) // 1024:6d} KB  {md5(path)[:12]}")


if __name__ == "__main__":
    for name in (sys.argv[1:] or ["fixes"]): main(name)
