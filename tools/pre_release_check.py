#!/usr/bin/env python3
"""
Pre-release privacy & hygiene check for Starlit Neko Pet.
Run from repo root:
    python tools/pre_release_check.py
    python tools/pre_release_check.py --zip path/to/StarlitNeko-Portable-win-x64.zip
"""

import argparse
import json
import os
import re
import shutil
import struct
import subprocess
import sys
import zipfile

REPO_ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))

SECRET_PATTERN = re.compile(
    r"("
    r"ghp_[A-Za-z0-9]{20,}"
    r"|github_pat_[A-Za-z0-9_]+"
    r"|AIza[0-9A-Za-z\-_]{20,}"
    r"|sk-[A-Za-z0-9]{20,}"
    r"|BEGIN\s+[A-Z ]*PRIVATE\s+KEY"
    r"|password\s*[:=]\s*['\"][^'\"]+['\"]"
    r"|api[_-]?key\s*[:=]\s*['\"][^'\"]+['\"]"
    r"|secret\s*[:=]\s*['\"][^'\"]+['\"]"
    r"|bearer\s+[A-Za-z0-9\-\._]{12,}"
    r"|[A-Za-z0-9._%+-]+@(?:qq|gmail|163|126|outlook|hotmail)\.com"
    r"|[A-Za-z]:\\Users\\[^\\\s\"'`]+"
    r")",
    re.IGNORECASE,
)

FORBIDDEN_FILE_PATTERN = re.compile(
    r"(?i)(\.pdb|\.log|\.dmp|\.dump|\.env(\.|$)|\.tmp|\.bak|\.old|\.local\.json"
    r"|(^|/)settings\.json$|(^|/)secrets\.json$|(^|/)credentials\.json$"
    r"|(^|/)(\.vs|\.vscode|\.idea|\.codex|\.claude|\.cursor)/)"
)

TEXT_EXTS = {".cs", ".xaml", ".csproj", ".py", ".json", ".md", ".yml", ".yaml", ".bat", ".txt", ".svg", ""}
MEDIA_EXTS = {".png", ".webp", ".wav", ".jpg", ".jpeg"}


def git_output(*args: str) -> str:
    return subprocess.check_output(
        ["git", "-C", REPO_ROOT, *args],
        text=True,
        encoding="utf-8",
        errors="replace",
    ).strip()


def check_tracked_files() -> list[str]:
    issues: list[str] = []
    files = [f for f in git_output("ls-files").splitlines() if f]
    for rel in files:
        norm = rel.replace("\\", "/")
        if FORBIDDEN_FILE_PATTERN.search(norm):
            issues.append(f"[FORBIDDEN_TRACKED] {norm}")
            continue
        # Skip self when scanning regex definitions
        if norm == "tools/pre_release_check.py":
            continue
        full = os.path.join(REPO_ROOT, rel)
        ext = os.path.splitext(full)[1].lower()
        if ext in TEXT_EXTS and os.path.isfile(full):
            with open(full, "r", encoding="utf-8", errors="ignore") as f:
                txt = f.read()
            for m in SECRET_PATTERN.finditer(txt):
                issues.append(f"[TEXT_LEAK] {norm}: matched '{m.group(0)}'")
    print(f"[1/5] Checked {len(files)} tracked files for secrets, paths & forbidden filenames.")
    return issues


def check_media_metadata() -> list[str]:
    issues: list[str] = []
    has_ffprobe = shutil.which("ffprobe") is not None
    media_dirs = ["docs", os.path.join("src", "StarlitNekoPet", "Assets"), "antigravity-theme"]
    scanned = 0

    for sub in media_dirs:
        root = os.path.join(REPO_ROOT, sub)
        if not os.path.isdir(root):
            continue
        for dp, _, fns in os.walk(root):
            for fn in fns:
                ext = os.path.splitext(fn)[1].lower()
                if ext not in MEDIA_EXTS:
                    continue
                scanned += 1
                p = os.path.join(dp, fn)
                rel = os.path.relpath(p, REPO_ROOT).replace("\\", "/")

                if ext == ".png":
                    with open(p, "rb") as f:
                        f.read(8)
                        while True:
                            hdr = f.read(8)
                            if len(hdr) < 8:
                                break
                            length, ctype = struct.unpack(">I4s", hdr)
                            cname = ctype.decode("ascii", errors="replace")
                            if cname in ("tEXt", "iTXt", "zTXt", "eXIf"):
                                issues.append(f"[MEDIA_META] {rel}: PNG chunk {cname} ({length}B)")
                            f.seek(length + 4, 1)
                            if cname == "IEND":
                                break
                elif ext == ".webp":
                    with open(p, "rb") as f:
                        f.read(12)
                        while True:
                            hdr = f.read(8)
                            if len(hdr) < 8:
                                break
                            ctype = hdr[:4].decode("ascii", errors="replace")
                            length = struct.unpack("<I", hdr[4:])[0]
                            if ctype in ("EXIF", "XMP "):
                                issues.append(f"[MEDIA_META] {rel}: WebP chunk {ctype} ({length}B)")
                            f.seek(length + (length & 1), 1)

                if has_ffprobe:
                    out = subprocess.check_output(
                        ["ffprobe", "-v", "quiet", "-print_format", "json", "-show_format", p],
                        text=True,
                        encoding="utf-8",
                        errors="replace",
                    )
                    tags = json.loads(out).get("format", {}).get("tags", {})
                    if tags:
                        issues.append(f"[MEDIA_META] {rel}: tags={tags}")

    print(f"[2/5] Audited {scanned} media files (ffprobe={'yes' if has_ffprobe else 'no'}).")
    return issues


def check_git_identity() -> list[str]:
    issues: list[str] = []
    email = git_output("config", "user.email")
    if "users.noreply.github.com" not in email:
        issues.append(f"[GIT_EMAIL] Local repo user.email is not a GitHub noreply address: '{email}'")
    print(f"[3/5] Checked local git user.email: {email}")
    return issues


def check_release_hygiene() -> list[str]:
    issues: list[str] = []
    csproj = os.path.join(REPO_ROOT, "src", "StarlitNekoPet", "StarlitNekoPet.csproj")
    with open(csproj, "r", encoding="utf-8") as f:
        cs_txt = f.read()
    if "<DebugType>none</DebugType>" not in cs_txt or "<DebugSymbols>false</DebugSymbols>" not in cs_txt:
        issues.append("[CSPROJ] Missing Release DebugType=none / DebugSymbols=false")

    readme = os.path.join(REPO_ROOT, "README.md")
    with open(readme, "r", encoding="utf-8") as f:
        rd_txt = f.read()
    if "隐私说明" not in rd_txt:
        issues.append("[README] Missing Privacy notice section")

    print("[4/5] Checked .csproj Release settings and README privacy notice.")
    return issues


def check_zip_archive(zip_path: str | None) -> list[str]:
    issues: list[str] = []
    if not zip_path:
        print("[5/5] Skipped archive check (pass --zip <path> to audit a release zip).")
        return issues
    if not os.path.isfile(zip_path):
        return [f"[ZIP] File not found: {zip_path}"]
    with zipfile.ZipFile(zip_path, "r") as zf:
        names = zf.namelist()
        for n in names:
            norm = n.replace("\\", "/")
            if FORBIDDEN_FILE_PATTERN.search(norm):
                issues.append(f"[ZIP_FORBIDDEN] {norm}")
    print(f"[5/5] Audited {len(names)} entries in {zip_path}.")
    return issues


def main() -> int:
    parser = argparse.ArgumentParser(description="Pre-release privacy & hygiene audit.")
    parser.add_argument("--zip", dest="zip_path", help="Optional release zip to audit.")
    args = parser.parse_args()

    all_issues: list[str] = []
    all_issues.extend(check_tracked_files())
    all_issues.extend(check_media_metadata())
    all_issues.extend(check_git_identity())
    all_issues.extend(check_release_hygiene())
    all_issues.extend(check_zip_archive(args.zip_path))

    if all_issues:
        print("\nFAILED! Issues found:")
        for item in all_issues:
            print(f"  - {item}")
        return 1

    print("\nALL_PRE_RELEASE_CHECKS_PASSED")
    return 0


if __name__ == "__main__":
    sys.exit(main())
