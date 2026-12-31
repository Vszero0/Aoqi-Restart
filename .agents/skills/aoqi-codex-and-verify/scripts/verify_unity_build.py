#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Cross-platform (Windows / macOS / Linux) non-invasive Unity Roslyn + MonoRunner
build & EditMode test verifier for Aoqi-Restart.

Compiles all 5 project assemblies with Unity's bundled Roslyn (-langversion:9.0) into
gitignored LocalAssets/work/verify_build/ and executes all NUnit EditMode tests via
Unity's bundled Mono runtime — without locking, touching, or killing Unity Editor.

Usage:
  python verify_unity_build.py
  python3 verify_unity_build.py --unity-editor-root "/Applications/Unity/Hub/Editor/2022.3.62f2/Unity.app/Contents"
"""
from __future__ import annotations

import argparse
import os
import platform
import re
import shutil
import subprocess
import sys
from pathlib import Path
from typing import List, Optional


def read_unity_version(proj: Path) -> str:
    pv = proj / "ProjectSettings" / "ProjectVersion.txt"
    first = pv.read_text(encoding="utf-8", errors="ignore").splitlines()[0]
    return re.sub(r"^m_EditorVersion:\s*", "", first).strip()


def resolve_unity_editor_root(proj: Path, explicit: Optional[str]) -> Path:
    if explicit:
        p = Path(explicit).expanduser().resolve()
        if p.is_dir():
            return p
        raise RuntimeError(f"Explicit Unity Editor data root not found: {p}")

    env_root = os.environ.get("UNITY_EDITOR_ROOT", "").strip()
    if env_root:
        p = Path(env_root).expanduser().resolve()
        if p.is_dir():
            return p
        raise RuntimeError(f"UNITY_EDITOR_ROOT does not exist: {p}")

    version = read_unity_version(proj)
    sys_name = platform.system()
    candidates: List[Path] = []

    if sys_name == "Windows":
        pf = os.environ.get("ProgramFiles", r"C:\Program Files")
        drive_root = Path(proj.anchor) if proj.anchor else Path("C:/")
        candidates.extend([
            Path(pf) / "Unity" / "Hub" / "Editor" / version / "Editor" / "Data",
            drive_root / "Program Files" / version / "Editor" / "Data",
            drive_root / "Program Files" / "Unity" / "Hub" / "Editor" / version / "Editor" / "Data",
        ])
    elif sys_name == "Darwin":
        home = Path.home()
        candidates.extend([
            Path("/Applications/Unity/Hub/Editor") / version / "Unity.app" / "Contents",
            home / "Applications/Unity/Hub/Editor" / version / "Unity.app" / "Contents",
            Path("/Applications/Unity/Unity.app/Contents"),
        ])
    else:
        home = Path.home()
        candidates.extend([
            home / "Unity" / "Hub" / "Editor" / version / "Editor" / "Data",
            Path("/opt/Unity/Hub/Editor") / version / "Editor" / "Data",
        ])

    for cand in candidates:
        if cand.is_dir():
            return cand

    hint = (
        f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents"
        if sys_name == "Darwin"
        else f"<Unity {version}>/Editor/Data"
    )
    raise RuntimeError(
        f"Unity {version} Editor data root not found. Set UNITY_EDITOR_ROOT or pass "
        f"--unity-editor-root pointing to {hint}."
    )


def resolve_library_root(proj: Path) -> Path:
    lib_root = proj / "Library"
    if (lib_root / "PackageCache").is_dir():
        return lib_root
    try:
        res = subprocess.run(
            ["git", "-C", str(proj), "rev-parse", "--git-common-dir"],
            capture_output=True,
            text=True,
            timeout=5,
        )
        if res.returncode == 0 and res.stdout.strip():
            common = Path(res.stdout.strip())
            if not common.is_absolute():
                common = (proj / common).resolve()
            cand = common.parent / "Library"
            if (cand / "PackageCache").is_dir():
                print(f"[verify_unity_build] Using primary worktree Library: {cand}")
                return cand
    except Exception:
        pass
    return lib_root


def resolve_mscorlib_dir(unity_root: Path) -> Path:
    mono_lib = unity_root / "MonoBleedingEdge" / "lib" / "mono"
    sys_name = platform.system()
    preferred = {
        "Windows": ["unityjit-win32", "unityjit-macos", "unityjit-linux"],
        "Darwin": ["unityjit-macos", "unityjit-linux", "unityjit-win32"],
    }.get(sys_name, ["unityjit-linux", "unityjit-macos", "unityjit-win32"])
    for name in preferred:
        cand = mono_lib / name
        if (cand / "mscorlib.dll").is_file():
            return cand
    for cand in sorted(mono_lib.glob("unityjit-*")):
        if (cand / "mscorlib.dll").is_file():
            return cand
    raise RuntimeError(f"Failed to locate unityjit-* mscorlib.dll under {mono_lib}")


def find_package_dll(pkg_cache: Path, filename: str, exclude_substr: Optional[str] = None) -> Path:
    for p in sorted(pkg_cache.rglob(filename)):
        if exclude_substr and exclude_substr in str(p):
            continue
        if p.is_file():
            return p
    raise RuntimeError(f"Failed to locate {filename} under {pkg_cache}")


def collect_cs(directory: Path) -> List[str]:
    return [str(p) for p in sorted(directory.rglob("*.cs")) if p.is_file()]


def invoke_csc(
    dotnet: Path,
    csc: Path,
    target_type: str,
    out_file: Path,
    refs: List[Path],
    files: List[str],
    defines: Optional[List[str]] = None,
) -> None:
    cmd = [
        str(dotnet),
        str(csc),
        "-nologo",
        "-nostdlib+",
        "-noconfig",
        f"-target:{target_type}",
        "-langversion:9.0",
        f"-out:{out_file}",
    ]
    for d in (defines or []):
        cmd.append(f"-define:{d}")
    for r in refs:
        cmd.append(f"-r:{r}")
    cmd.extend(files)
    res = subprocess.run(cmd)
    if res.returncode != 0:
        raise RuntimeError(f"Roslyn compile failed for {out_file} (exit {res.returncode})")


def main() -> int:
    parser = argparse.ArgumentParser(description="Cross-platform Unity Roslyn + MonoRunner build verifier.")
    parser.add_argument("--unity-editor-root", help="Path to Unity Editor Data (Win) or Unity.app/Contents (macOS).")
    args = parser.parse_args()

    script_dir = Path(__file__).resolve().parent
    proj = script_dir.parents[3]
    unity_root = resolve_unity_editor_root(proj, args.unity_editor_root)
    lib_root = resolve_library_root(proj)

    out_dir = proj / "LocalAssets" / "work" / "verify_build"
    out_dir.mkdir(parents=True, exist_ok=True)

    exe_suffix = ".exe" if platform.system() == "Windows" else ""
    dotnet = unity_root / "NetCoreRuntime" / f"dotnet{exe_suffix}"
    mono = unity_root / "MonoBleedingEdge" / "bin" / f"mono{exe_suffix}"
    csc = unity_root / "DotNetSdkRoslyn" / "csc.dll"
    managed = unity_root / "Managed"
    engine_dir = managed / "UnityEngine"
    ui_dir = lib_root / "ScriptAssemblies"
    mscorlib_dir = resolve_mscorlib_dir(unity_root)

    for req_tool in (dotnet, mono, csc):
        if not req_tool.is_file():
            raise RuntimeError(f"Required Unity toolchain binary missing: {req_tool}")

    pkg_cache = lib_root / "PackageCache"
    newtonsoft = find_package_dll(pkg_cache, "Newtonsoft.Json.dll", exclude_substr="AOT")
    nunit = find_package_dll(pkg_cache, "nunit.framework.dll")

    out_newtonsoft = out_dir / "Newtonsoft.Json.dll"
    out_nunit = out_dir / "nunit.framework.dll"
    shutil.copy2(newtonsoft, out_newtonsoft)
    shutil.copy2(nunit, out_nunit)

    refs_common_candidates = [
        mscorlib_dir / "mscorlib.dll",
        mscorlib_dir / "System.dll",
        mscorlib_dir / "System.Core.dll",
        mscorlib_dir / "Facades" / "netstandard.dll",
        out_newtonsoft,
        engine_dir / "UnityEngine.dll",
        engine_dir / "UnityEngine.CoreModule.dll",
        engine_dir / "UnityEngine.ImageConversionModule.dll",
        engine_dir / "UnityEngine.TextRenderingModule.dll",
        engine_dir / "UnityEngine.TextCoreFontEngineModule.dll",
        engine_dir / "UnityEngine.TextCoreTextEngineModule.dll",
        engine_dir / "UnityEngine.AudioModule.dll",
        engine_dir / "UnityEngine.VideoModule.dll",
        engine_dir / "UnityEngine.AnimationModule.dll",
        engine_dir / "UnityEngine.UIModule.dll",
        engine_dir / "UnityEngine.InputLegacyModule.dll",
        engine_dir / "UnityEngine.AssetBundleModule.dll",
        engine_dir / "UnityEngine.UnityWebRequestModule.dll",
        engine_dir / "UnityEngine.UnityWebRequestAudioModule.dll",
        engine_dir / "UnityEngine.UnityWebRequestTextureModule.dll",
        engine_dir / "UnityEngine.JSONSerializeModule.dll",
        ui_dir / "UnityEngine.UI.dll",
        ui_dir / "Unity.TextMeshPro.dll",
    ]
    refs_common = [p for p in refs_common_candidates if p.is_file()]

    scripts_root = proj / "Assets" / "_Project" / "Scripts"
    core_files = collect_cs(scripts_root / "Core")
    data_files = collect_cs(scripts_root / "Data")
    runtime_files = collect_cs(scripts_root / "Runtime")
    editor_files = collect_cs(scripts_root / "Editor")
    test_files = collect_cs(proj / "Assets" / "_Project" / "Tests" / "EditMode")

    core_dll = out_dir / "Aoqi.Core.dll"
    data_dll = out_dir / "Aoqi.Data.dll"
    runtime_dll = out_dir / "Aoqi.Runtime.dll"
    editor_dll = out_dir / "Aoqi.Editor.dll"
    test_dll = out_dir / "Aoqi.Tests.EditMode.dll"

    invoke_csc(dotnet, csc, "library", core_dll, refs_common, core_files)
    invoke_csc(dotnet, csc, "library", data_dll, refs_common + [core_dll], data_files)
    invoke_csc(dotnet, csc, "library", runtime_dll, refs_common + [core_dll, data_dll], runtime_files, ["UNITY_EDITOR"])

    editor_extra = [
        core_dll,
        data_dll,
        runtime_dll,
        managed / "UnityEditor.dll",
        managed / "UnityEditor.CoreModule.dll",
        managed / "UnityEditor.GraphViewModule.dll",
        managed / "UnityEditor.SceneManagementModule.dll",
        ui_dir / "UnityEditor.UI.dll",
        engine_dir / "UnityEngine.UIElementsModule.dll",
        engine_dir / "UnityEngine.SceneManagementModule.dll",
        engine_dir / "UnityEngine.IMGUIModule.dll",
    ]
    editor_refs = refs_common + [p for p in editor_extra if p.is_file()]
    invoke_csc(dotnet, csc, "library", editor_dll, editor_refs, editor_files, ["UNITY_EDITOR"])

    test_refs = refs_common + [core_dll, data_dll, runtime_dll, editor_dll, out_nunit]
    invoke_csc(dotnet, csc, "library", test_dll, test_refs, test_files)

    runner_src = script_dir / "MonoRunner.cs"
    runner_exe = out_dir / "MonoRunner.exe"
    if not runner_exe.is_file() or runner_src.stat().st_mtime > runner_exe.stat().st_mtime:
        runner_refs = [
            mscorlib_dir / "mscorlib.dll",
            mscorlib_dir / "System.dll",
            mscorlib_dir / "System.Core.dll",
            out_nunit,
        ]
        invoke_csc(dotnet, csc, "exe", runner_exe, runner_refs, [str(runner_src)])

    print("ALL 5 ASSEMBLIES COMPILED CLEAN (0 errors)")
    res = subprocess.run([str(mono), str(runner_exe), str(out_dir)], cwd=str(proj))
    return res.returncode


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception as exc:
        print(f"ERROR: {exc}", file=sys.stderr)
        sys.exit(1)
