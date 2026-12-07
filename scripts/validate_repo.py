#!/usr/bin/env python3
"""Check the repository files that can be checked without UiPath Studio.

This parses JSON and XAML, checks the Studio project points at files that exist,
and refuses anything that looks like a committed secret. It does not compile workflows.
"""

from __future__ import annotations

import json
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PROJECT = ROOT / "ClaimsRobot"
SECRET = re.compile(
    r"(AKIA[0-9A-Z]{16}|aws_secret_access_key\s*[:=]\s*\S+|-----BEGIN (RSA |OPENSSH )?PRIVATE KEY-----)",
    re.IGNORECASE,
)


def main() -> int:
    problems: list[str] = []
    json_count = 0
    xaml_count = 0

    for path in ROOT.rglob("*"):
        if not path.is_file():
            continue
        if any(part in {".git", "bin", "obj", ".local"} for part in path.parts):
            continue
        text = path.read_text(encoding="utf-8", errors="replace")
        if SECRET.search(text):
            problems.append(f"possible secret in {path.relative_to(ROOT)}")
        if path.suffix == ".json":
            json_count += 1
            try:
                json.loads(text)
            except json.JSONDecodeError as error:
                problems.append(f"invalid JSON {path.relative_to(ROOT)}: {error}")
        if path.suffix == ".xaml":
            xaml_count += 1
            try:
                ET.parse(path)
            except ET.ParseError as error:
                problems.append(f"invalid XAML {path.relative_to(ROOT)}: {error}")

    project_path = PROJECT / "project.json"
    project = json.loads(project_path.read_text(encoding="utf-8"))
    expect = {
        "name": "ClaimsRobot",
        "main": "Main.xaml",
        "expressionLanguage": "CSharp",
        "targetFramework": "Windows",
    }
    for key, value in expect.items():
        if project.get(key) != value:
            problems.append(f"project.json {key} is {project.get(key)!r}, expected {value!r}")
    if project.get("designOptions", {}).get("modernBehavior") is not True:
        problems.append("project.json designOptions.modernBehavior must be true")
    if project.get("designOptions", {}).get("projectProfile") != "Developement":
        problems.append("project.json projectProfile must be the Studio value Developement")
    for package in (
        "UiPath.System.Activities",
        "UiPath.UIAutomation.Activities",
        "UiPath.Excel.Activities",
        "UiPath.Testing.Activities",
    ):
        if package not in project.get("dependencies", {}):
            problems.append(f"project.json is missing dependency {package}")

    workflow_names = re.compile(r'WorkflowFileName="([^"]+)"')
    for path in PROJECT.rglob("*.xaml"):
        text = path.read_text(encoding="utf-8")
        for match in workflow_names.finditer(text):
            target = PROJECT / match.group(1).replace("\\", "/")
            if not target.is_file():
                problems.append(f"{path.relative_to(ROOT)} invokes missing file {match.group(1)}")

    required = [
        PROJECT / "Main.xaml",
        PROJECT / "Framework" / "Process.xaml",
        PROJECT / "Framework" / "SubmitViaLegacyForm.xaml",
        PROJECT / "Coded" / "ValidateClaim.cs",
        PROJECT / "Coded" / "SubmitClaimToApi.cs",
        PROJECT / "Coded" / "ClaimRules.cs",
        PROJECT / "legacy-form" / "index.html",
        PROJECT / "Data" / "Config.xlsx",
        PROJECT / "Data" / "Input" / "Claims.xlsx",
        PROJECT / "Data" / "Evidence" / "statement.pdf",
    ]
    for path in required:
        if not path.is_file():
            problems.append(f"missing {path.relative_to(ROOT)}")

    print(f"Checked {json_count} JSON files and {xaml_count} XAML files.")
    if problems:
        print("Problems:")
        for problem in problems:
            print(f"- {problem}")
        return 1
    print("Repository files are well formed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
