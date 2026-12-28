"""Bundle a clean Windows CPython 3.11 runtime and the locked local text recognizer."""
import argparse
import hashlib
import importlib.metadata
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile


def runtime(out, dependencies):
    py = Path(sys.base_prefix)
    out.mkdir(parents=True)
    for name in ("python.exe", "python3.dll", "python311.dll", "vcruntime140.dll",
                 "vcruntime140_1.dll", "LICENSE.txt"):
        shutil.copy2(py / name, out / name)
    for p in (py / "DLLs").iterdir():
        if p.suffix in (".dll", ".pyd") and not p.name.startswith(("_test", "_tk", "tk", "tcl")):
            shutil.copy2(p, out / p.name)
    lib = py / "Lib"
    with zipfile.ZipFile(out / "python311.zip", "w", zipfile.ZIP_DEFLATED) as std:
        for item in lib.iterdir():
            if item.stem not in sys.stdlib_module_names or item.stem in {"tkinter", "ensurepip", "venv"}:
                continue
            for source in item.rglob("*.py") if item.is_dir() else [item]:
                if source.suffix == ".py":
                    std.write(source, source.relative_to(lib))
    (out / "python311._pth").write_text("python311.zip\n.\npackages\n", encoding="ascii")
    target = out / "packages"
    lock = Path("tools/ocr-requirements.txt")
    if dependencies:
        actual = {d.name + "==" + d.version for d in importlib.metadata.distributions(path=[dependencies])}
        if actual != set(lock.read_text().splitlines()):
            raise ValueError("Local package versions do not match the OCR lock")
        shutil.copytree(dependencies, target, ignore=shutil.ignore_patterns("__pycache__", "*.pyc", "*.exe"))
    else:
        subprocess.run([sys.executable, "-m", "pip", "install", "--only-binary=:all:", "--no-compile",
                        "--target", target, "-r", lock], check=True)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--dependencies", help="Clean wheel installation created by pip --target")
    parser.add_argument("--release", help="Use the versioned executable from a verified portable release")
    args = parser.parse_args()
    if sys.platform != "win32" or sys.version_info[:2] != (3, 11) or sys.maxsize <= 2**32:
        parser.error("Use 64-bit CPython 3.11 on Windows")
    os.chdir(Path(__file__).resolve().parents[1])
    Path("release").mkdir(exist_ok=True)
    Path("_local_").mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir="_local_") as stage:
        root = Path(stage).resolve() / "QuickShot-OCR"
        out = root / "tools/ocr/runtime/Scripts"
        runtime(out, args.dependencies)
        for name in ("QuickShot.exe", "README.md", "LICENSE", "COPYING", "DEPENDENCIES.md",
                     "install-recording.ps1", "install-formula.ps1", "tools/formula.py",
                     "tools/formula-requirements.txt", "CHANGELOG.md", "KNOWN-LIMITATIONS.md",
                     "tools/text-ocr.py", "tools/ocr-requirements.txt"):
            if name != "QuickShot.exe" or not args.release:
                shutil.copy2(name, root / name)
        if args.release:
            if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", args.release):
                parser.error("Expected a three-part release version")
            folder = Path("release") / args.release
            portable = folder / f"QuickShot-{args.release}-portable-x64.zip"
            with portable.open("rb") as stream:
                digest = hashlib.file_digest(stream, "sha256").hexdigest().upper()
            if f"{digest}  {portable.name}" not in (folder / "SHA256SUMS.txt").read_text("utf-8-sig").splitlines():
                raise ValueError("Portable release hash mismatch")
            with zipfile.ZipFile(portable) as package:
                for item in ("QuickShot.exe", "QuickShot.exe.config"):
                    (root / item).write_bytes(package.read(item))
                for item in ("tools/text-ocr.py", "tools/ocr-requirements.txt"):
                    if package.read(item) != Path(item).read_bytes():
                        raise ValueError("Release and OCR worker revision differ")
        shutil.copytree("third-party", root / "third-party")
        (root / "QuickShot.portable").touch()
        subprocess.run([out / "python.exe", "-I", "-B", root / "tools/text-ocr.py", "--check"],
                       cwd=root, check=True, timeout=60)
        temp = root.parent / "QuickShot-OCR.zip"
        with zipfile.ZipFile(temp, "w", zipfile.ZIP_DEFLATED, compresslevel=3) as archive:
            for p in root.rglob("*"):
                if p.is_file() and "__pycache__" not in p.parts:
                    archive.write(p, p.relative_to(root.parent))
        with zipfile.ZipFile(temp) as archive:
            if archive.testzip() is not None:
                raise ValueError("Archive integrity check failed")
        result = Path("release") / temp.name
        temp.replace(result)
        with result.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256").hexdigest()
        result.with_suffix(".zip.sha256").write_text(digest + "  " + result.name + "\n")
        print(result, result.stat().st_size, digest)


if __name__ == "__main__":
    main()
