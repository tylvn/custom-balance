#!/usr/bin/env python3
"""Detect and apply balance/localization updates from the 8 upstream revert repos.

The unified mod is a hand-integrated rewrite of the upstream patches, so a blind file
copy would destroy the toggle-aware architecture. Instead, tools/upstream.json declares
the exact upstream constants, switch bodies and localization sources that are the source
of truth. This script:

  1. Resolves the latest upstream commit SHA for every repository (git ls-remote).
  2. Shallow-clones changed repositories into .upstream-cache/ (or uses --repos-dir).
  3. Extracts mapped numeric constants and the Synchronize FocusPerOrb switch body.
  4. Compares them against this repository's src/ files and .upstream-state.json.
  5. Regenerates src/Descriptions.g.cs from upstream localization files.
  6. In --apply mode, safely updates numeric literals / switch body, writes the
     description table and records the new commit SHAs and values.
  7. Writes a Markdown report to .upstream-sync-report.md for GitHub Actions PR bodies.

Usage:
    python tools/sync_upstream.py --check
    python tools/sync_upstream.py --apply
    python tools/sync_upstream.py --apply --repos-dir ../work/repos   # offline / local
"""

from __future__ import annotations

import argparse
import hashlib
import json
import re
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
TOOLS = ROOT / "tools"
MANIFEST = TOOLS / "upstream.json"
STATE = ROOT / ".upstream-state.json"
REPORT = ROOT / ".upstream-sync-report.md"
CACHE = ROOT / ".upstream-cache"
DESCRIPTIONS = ROOT / "src" / "Descriptions.g.cs"

CONST_RE = re.compile(
    r"(?P<decl>(?:(?:public|internal|private|protected)\s+)?const\s+"
    r"(?:int|decimal)\s+(?P<name>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*)"
    r"(?P<value>-?[0-9_]+(?:\.[0-9_]+)?[mM]?)"
)
METHOD_RE = re.compile(
    r"(?:public|internal|private|protected)\s+static\s+decimal\s+"
    r"(?P<name>[A-Za-z_][A-Za-z0-9_]*)\s*\([^)]*\)\s*\{"
)
RETURN_SWITCH_RE = re.compile(r"return\s+(?P<body>.*?switch\s*\{.*?\});", re.DOTALL)


def run(cmd: list[str], *, check: bool = True) -> subprocess.CompletedProcess[str]:
    return subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace", check=check)


def canonical_number(literal: str) -> str:
    s = literal.strip().rstrip("mM").replace("_", "")
    if "." in s:
        s = s.rstrip("0").rstrip(".")
    return s


def suffix_m(literal: str) -> str:
    return "m" if literal.strip().endswith(("m", "M")) else ""


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8-sig")


def extract_const(text: str, name: str) -> str | None:
    for match in CONST_RE.finditer(text):
        if match.group("name") == name:
            return match.group("value")
    return None


def replace_const(text: str, name: str, new_literal: str) -> str:
    pattern = re.compile(
        r"(?P<decl>(?:(?:public|internal|private|protected)\s+)?const\s+"
        r"(?:int|decimal)\s+" + re.escape(name) + r"\s*=\s*)"
        r"(?P<value>-?[0-9_]+(?:\.[0-9_]+)?[mM]?)"
    )
    matches = list(pattern.finditer(text))
    if len(matches) != 1:
        raise ValueError(f"Expected exactly one const '{name}', found {len(matches)}")
    m = matches[0]
    local_suffix = suffix_m(m.group("value"))
    value = canonical_number(new_literal) + local_suffix
    return text[:m.start("value")] + value + text[m.end("value"):]


def method_span(text: str, name: str) -> tuple[int, int]:
    m = METHOD_RE.search(text)
    while m is not None:
        if m.group("name") == name:
            start = m.end() - 1  # index of the opening '{'
            depth = 0
            for i in range(start, len(text)):
                if text[i] == "{":
                    depth += 1
                elif text[i] == "}":
                    depth -= 1
                    if depth == 0:
                        return start, i + 1
            raise ValueError(f"Unbalanced braces in method '{name}'")
        m = METHOD_RE.search(text, m.end())
    raise ValueError(f"Method '{name}' not found")


def normalize_switch(body: str, prefix: str) -> str:
    text = body.replace(prefix, "ENUM::")
    text = re.sub(r"\s+", " ", text).strip()
    return text.replace("ENUM::", prefix)


def extract_switch(text: str, method_name: str) -> str | None:
    try:
        start, end = method_span(text, method_name)
    except ValueError:
        return None
    m = RETURN_SWITCH_RE.search(text[start:end])
    return m.group("body") if m else None


def replace_switch(text: str, method_name: str, new_body: str) -> str:
    start, end = method_span(text, method_name)
    method = text[start:end]
    m = RETURN_SWITCH_RE.search(method)
    if not m:
        raise ValueError(f"No 'return ... switch' found in method '{method_name}'")
    method = method[:m.start("body")] + new_body + method[m.end("body"):]
    return text[:start] + method + text[end:]


def git_with_retry(cmd: list[str], attempts: int = 3) -> subprocess.CompletedProcess[str]:
    last: subprocess.CompletedProcess[str] | None = None
    for i in range(attempts):
        try:
            return run(cmd)
        except subprocess.CalledProcessError as exc:
            last = exc
            if i + 1 < attempts:
                time.sleep(1 + i)
    assert last is not None
    raise last


def remote_sha(repo_slug: str, branch: str) -> str:
    url = f"https://github.com/{repo_slug}.git"
    result = git_with_retry(["git", "ls-remote", url, f"refs/heads/{branch}"])
    out = result.stdout.strip()
    if not out:
        raise RuntimeError(f"Could not resolve refs/heads/{branch} for {url}: {result.stderr.strip()}")
    return out.split()[0]


def local_sha(path: Path) -> str:
    try:
        return run(["git", "-C", str(path), "rev-parse", "HEAD"]).stdout.strip() or "local"
    except Exception:
        return "local"


def ensure_cache(name: str, repo_slug: str, branch: str, sha: str, state_sha: str | None) -> Path:
    target = CACHE / name
    if target.is_dir() and state_sha == sha:
        return target
    tmp = CACHE / f".{name}.tmp"
    if tmp.exists():
        shutil.rmtree(tmp)
    git_with_retry(["git", "clone", "--depth", "1", "--branch", branch,
                    f"https://github.com/{repo_slug}.git", str(tmp)])
    if target.exists():
        shutil.rmtree(target)
    tmp.rename(target)
    return target


def description_drift(repos_dir: Path) -> tuple[str, str]:
    """Generate the description table into a temp file and compare with committed file."""
    with tempfile.TemporaryDirectory() as td:
        out = Path(td) / "Descriptions.g.cs"
        run([sys.executable, str(TOOLS / "generate_descriptions.py"),
             "--repos-dir", str(repos_dir), "--out", str(out)])
        generated = out.read_text(encoding="utf-8")
    current = DESCRIPTIONS.read_text(encoding="utf-8") if DESCRIPTIONS.exists() else ""
    return generated, hashlib.sha256(generated.encode("utf-8")).hexdigest()[:16]


def validate_local(manifest: dict) -> int:
    """Offline integrity check for CI: manifest, local constants, config keys, JSON files."""
    errors: list[str] = []
    if len(manifest.get("repos", [])) != 8:
        errors.append("tools/upstream.json must list exactly 8 upstream repositories")

    for entry in manifest.get("repos", []):
        name = entry.get("name", "?")
        for item in entry.get("constants", []):
            local = ROOT / item["localFile"]
            if not local.is_file():
                errors.append(f"{name}: missing local file {item['localFile']}")
                continue
            if extract_const(read(local), item["localName"]) is None:
                errors.append(f"{name}: const '{item['localName']}' missing in {item['localFile']}")
        for item in entry.get("switchBodies", []):
            local = ROOT / item["localFile"]
            if not local.is_file():
                errors.append(f"{name}: missing local file {item['localFile']}")
                continue
            if extract_switch(read(local), item["name"]) is None:
                errors.append(f"{name}: switch method '{item['name']}' missing in {item['localFile']}")

    config = read(ROOT / "src" / "Config.cs")
    ids = read(ROOT / "src" / "RevertIds.cs")
    for line in ids.splitlines():
        m = re.match(r"\s*public const string (\w+) = ", line)
        if m and m.group(1) != "SynchronizeVersionKey":
            key = m.group(1)
            if f"RevertIds.{key}" not in config:
                errors.append(f"RevertIds.{key} is not wired into Config.cs")

    for rel in ("CustomBalance.json", "workshop/workshop.json", "tools/upstream.json", ".upstream-state.json"):
        path = ROOT / rel
        if not path.is_file():
            errors.append(f"missing JSON file {rel}")
        else:
            try:
                json.loads(read(path))
            except json.JSONDecodeError as exc:
                errors.append(f"invalid JSON in {rel}: {exc}")

    if DESCRIPTIONS.is_file():
        langs = re.findall(r'\["(ara|deu|eng|esp|fra|ind|ita|jpn|kor|pol|ptb|rus|spa|tha|tur|zhs|zht)"\]', read(DESCRIPTIONS))
        if len(set(langs)) != 17:
            errors.append(f"Descriptions.g.cs should contain 17 languages, found {len(set(langs))}")
    else:
        errors.append("missing src/Descriptions.g.cs")

    if errors:
        print("Validation FAILED:")
        for e in errors:
            print("  - " + e)
        return 1
    print("Validation passed: manifest, 8 revert modules, 10 config keys, JSON files, 17 languages.")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true", help="Report drift; exit 1 if anything changed upstream")
    parser.add_argument("--apply", action="store_true", help="Apply safe updates and refresh .upstream-state.json")
    parser.add_argument("--validate-local", action="store_true", help="Offline integrity check (no network)")
    parser.add_argument("--repos-dir", type=Path, help="Use local clones instead of fetching from GitHub")
    args = parser.parse_args()
    if not args.check and not args.apply and not args.validate_local:
        args.check = True

    manifest = json.loads(MANIFEST.read_text(encoding="utf-8"))
    if args.validate_local:
        return validate_local(manifest)
    state = json.loads(STATE.read_text(encoding="utf-8")) if STATE.exists() else {"version": 1, "repos": {}}

    resolved: dict[str, Path] = {}
    shas: dict[str, str] = {}
    changes: list[str] = []
    pending_writes: dict[Path, str] = {}
    new_state_repos: dict[str, dict] = {}

    for entry in manifest["repos"]:
        name = entry["name"]
        slug = entry["repo"]
        branch = entry.get("branch", "main")
        if args.repos_dir:
            src = args.repos_dir / name
            if not src.is_dir():
                raise FileNotFoundError(f"Missing upstream clone: {src}")
            resolved[name] = src
            shas[name] = local_sha(src)
        else:
            sha = remote_sha(slug, branch)
            shas[name] = sha
            resolved[name] = ensure_cache(name, slug, branch, sha, state.get("repos", {}).get(name, {}).get("sha"))

        previous = state.get("repos", {}).get(name, {})
        recorded: dict = {"sha": shas[name], "constants": {}, "switchBodies": {}}

        if previous.get("sha") and previous["sha"] != shas[name]:
            changes.append(f"- `{name}`: upstream commit `{previous['sha'][:8]}` → `{shas[name][:8]}`")

        for item in entry.get("constants", []):
            up_text = read(resolved[name] / item["upstreamFile"])
            up_val = extract_const(up_text, item["name"])
            if up_val is None:
                raise ValueError(f"{name}: constant '{item['name']}' not found in {item['upstreamFile']}")
            local_path = ROOT / item["localFile"]
            loc_text = pending_writes.get(local_path, read(local_path))
            loc_val = extract_const(loc_text, item["localName"])
            if loc_val is None:
                raise ValueError(f"local: constant '{item['localName']}' not found in {item['localFile']}")
            recorded["constants"][item["localName"]] = canonical_number(up_val)
            if canonical_number(up_val) != canonical_number(loc_val):
                changes.append(
                    f"- `{item['localName']}` ({name} → `{item['localFile']}`): "
                    f"`{loc_val}` → `{up_val}`"
                )
                if args.apply:
                    pending_writes[local_path] = replace_const(loc_text, item["localName"], up_val)

        for item in entry.get("switchBodies", []):
            up_text = read(resolved[name] / item["upstreamFile"])
            up_body = extract_switch(up_text, item["name"])
            if up_body is None:
                raise ValueError(f"{name}: switch method '{item['name']}' not found in {item['upstreamFile']}")
            normalized = normalize_switch(up_body, item["upstreamPrefix"]).replace(
                item["upstreamPrefix"], item["localPrefix"])
            local_path = ROOT / item["localFile"]
            loc_text = pending_writes.get(local_path, read(local_path))
            loc_body = extract_switch(loc_text, item["name"])
            if loc_body is None:
                raise ValueError(f"local: switch method '{item['name']}' not found in {item['localFile']}")
            recorded["switchBodies"][item["name"]] = normalize_switch(
                normalized, item["localPrefix"])
            if normalize_switch(loc_body, item["localPrefix"]) != normalize_switch(normalized, item["localPrefix"]):
                changes.append(f"- `{item['name']}` switch body ({name} → `{item['localFile']}`) differs")
                if args.apply:
                    pending_writes[local_path] = replace_switch(loc_text, item["name"], normalized)

        new_state_repos[name] = recorded

    generated_desc, desc_hash = description_drift(resolved[manifest["repos"][0]["name"]].parent)
    # resolved[name].parent is the parent of the first repo clone, which works for both
    # --repos-dir and .upstream-cache layouts.
    if generated_desc != (DESCRIPTIONS.read_text(encoding="utf-8") if DESCRIPTIONS.exists() else ""):
        changes.append("- `src/Descriptions.g.cs`: reverted localization table differs from upstream")
        if args.apply:
            pending_writes[DESCRIPTIONS] = generated_desc

    if args.apply:
        for path, content in pending_writes.items():
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(content, encoding="utf-8")
            print(f"+ updated {path.relative_to(ROOT)}", flush=True)
        STATE.write_text(json.dumps(
            {"version": 1, "repos": new_state_repos, "descriptionsHash": desc_hash},
            indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
        print(f"+ updated {STATE.name}", flush=True)

    if changes:
        lines = [
            "## Upstream sync report",
            "",
            "Changes detected between the 8 upstream `tylvn/*-revert` repositories and Custom Balance:",
            "",
            *changes,
            "",
        ]
        if args.apply:
            lines.append("Applied automatically by `tools/sync_upstream.py --apply`. Review the diff and run `python build.py --no-install` before merging.")
        else:
            lines.append("Run `python tools/sync_upstream.py --apply` to synchronize.")
        REPORT.write_text("\n".join(lines) + "\n", encoding="utf-8")
        print("\n".join(lines), flush=True)
        return 1 if args.check else 0

    print("Upstream sync: all 8 repositories, mapped constants and 17-language descriptions are in sync.", flush=True)
    if REPORT.exists():
        REPORT.unlink()
    return 0


if __name__ == "__main__":
    sys.exit(main())
