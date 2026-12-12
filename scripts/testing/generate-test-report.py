#!/usr/bin/env python3
"""Summarize actual TRX, TAP and stage outcomes without copying raw test output."""
import json
from pathlib import Path
import re
import subprocess
import sys
import xml.etree.ElementTree as ET

root, report = map(Path, sys.argv[1:3])
mode = sys.argv[3]
stages = {}
for line in (report / "stages.tsv").read_text().splitlines():
    name, result, seconds = line.split("\t")
    stages[name] = {"exitCode": int(result), "durationSeconds": int(seconds), "log": f"{name}.log"}

def test_counts(outcomes):
    return {
        "total": len(outcomes),
        "passed": outcomes.count("Passed"),
        "skipped": outcomes.count("NotExecuted"),
        "failed": sum(value not in {"Passed", "NotExecuted"} for value in outcomes),
    }

suites = {}
integration = []
for path in sorted(report.glob("*.trx")):
    results = ET.parse(path).findall(".//{*}UnitTestResult")
    suites[path.stem] = test_counts([node.get("outcome") for node in results])
    integration.extend(node.get("outcome") for node in results if
                       "PremiumTests." in node.get("testName", "") or "ValuationUsageTests." in node.get("testName", ""))

if "mobile" in stages:
    log = (report / "mobile.log").read_text()
    suites["mobile"] = {
        label: sum(map(int, re.findall(rf"^# {tap} (\d+)\s*$", log, re.M)))
        for label, tap in {"total": "tests", "passed": "pass", "failed": "fail", "skipped": "skipped"}.items()
    }

required_suites = {"--all": {"backend", "mobile"}, "--backend": {"backend"}, "--mobile": {"mobile"},
                   "--subscription": {"subscription"}}.get(mode, set())
counts = {key: sum(suite[key] for suite in suites.values()) for key in ("total", "passed", "failed", "skipped")}
integration_counts = test_counts(integration)
incomplete = any(not suites.get(name, {}).get("total") for name in required_suites)
failed = incomplete or bool(counts["failed"]) or any(stage["exitCode"] for stage in stages.values())
if mode in {"--all", "--backend", "--subscription"}:
    failed |= not integration_counts["passed"] or bool(integration_counts["skipped"])

def git(*args):
    return subprocess.check_output(["git", "-C", root, *args], text=True).strip()

version = json.loads((root / "package.json").read_text())["version"]
commit = git("rev-parse", "HEAD")
modified = git("status", "--short", "--untracked-files=all")
def stage_status(name):
    if name not in stages:
        return "not_run"
    return "failed" if stages[name]["exitCode"] else "passed"

integration_status = ("not_run" if not integration else "failed" if integration_counts["failed"] else
                      "incomplete" if integration_counts["skipped"] else "passed")
result = {
    "version": version, "commit": commit, "mode": mode, "status": "failed" if failed else "passed",
    "tests": counts, "suites": suites, "subscriptionTests": integration_counts,
    "integrationStatus": integration_status, "migrationStatus": stage_status("migrations"),
    "builds": {"mobileTypeScript": stage_status("mobile-types"), "adminProduction": stage_status("admin-build")},
    "stages": stages,
    "notes": (report / "verification-notes.txt").read_text().splitlines()
        if (report / "verification-notes.txt").is_file() else [],
    "durationSeconds": sum(stage["durationSeconds"] for stage in stages.values()),
}
(report / "PROJECT_TEST_RESULTS.json").write_text(json.dumps(result, indent=2) + "\n")
lines = [
    "# GreenArt project verification", "", f"Version {version} · base commit `{commit}` · scope `{mode}`", "",
    f"**Overall verification {'failed' if failed else 'passed'}.**", "",
    f"Automated tests reported {counts['total']} total, {counts['passed']} passed, "
    f"{counts['failed']} failed and {counts['skipped']} skipped in {result['durationSeconds']} seconds of execution.", "",
    "| Stage | Result | Duration | Log |", "| --- | --- | --- | --- |",
]
for name, stage in stages.items():
    lines.append(f"| {name} | {'Failed' if stage['exitCode'] else 'Passed'} | {stage['durationSeconds']} s | [{name}]({stage['log']}) |")
lines.extend(["", "Store and AI integration tests use fixtures. Native store/device testing and production verification remain pending."])
screenshots = [name for name in ("premium-membership.png", "broker-card-public.png", "broker-card-edit.png") if (report / name).is_file()]
if screenshots:
    lines.extend(["", "### Browser fixture screenshots", "",
                  "These screenshots show a synthetic account with mocked API responses.", ""])
    lines.extend(f"- [{name.removesuffix('.png').replace('-', ' ').title()}]({name})" for name in screenshots)
if result["notes"]:
    lines.extend(["", "### Execution notes", "", *[f"- {note}" for note in result["notes"]]])
if (report / "browser-premium.log").is_file():
    lines.extend(["", "[Browser fixture log](browser-premium.log)"])
(report / "PROJECT_TEST_REPORT.md").write_text("\n".join(lines) + "\n")

implementation = (root / "scripts/testing/subscription-report-template.md").read_text()
backend_status = "Completed and Verified" if integration_status == "passed" else "Failed" if integration_status == "failed" else "Implemented but Not Verified"
migration_status = stage_status("migrations")
migration_class = "Completed and Verified" if migration_status == "passed" else "Failed" if migration_status == "failed" else "Implemented but Not Verified"
stage_evidence = '\n'.join(lines[4:])
(report / "SUBSCRIPTION_IMPLEMENTATION_REPORT.md").write_text(
    implementation.replace("{{VERSION}}", version).replace("{{COMMIT}}", commit)
    .replace("{{BACKEND_CLASS}}", backend_status).replace("{{MIGRATION_CLASS}}", migration_class)
    .replace("{{TEST_EVIDENCE}}", stage_evidence).replace("{{MODIFIED_FILES}}", modified or "(clean working tree)")
)
sys.exit(int(failed))
