#!/usr/bin/env python3
"""Write the sample Config.xlsx and Claims.xlsx used by the robot.

The workbooks are ordinary Office Open XML. Excel and UiPath Read Range both open them.
Amounts and flags are stored as text so a decimal such as 12.345 is not rounded by a binary float.
"""

from __future__ import annotations

import zipfile
from pathlib import Path
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[1]
DATA = ROOT / "ClaimsRobot" / "Data"

NS = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"


def cell(reference: str, value: str) -> str:
    return (
        f'<c r="{reference}" t="inlineStr"><is><t xml:space="preserve">{escape(value)}</t></is></c>'
    )


def sheet(rows: list[list[str]]) -> str:
    body = []
    for row_index, values in enumerate(rows, start=1):
        cells = []
        for column_index, value in enumerate(values):
            column = ""
            number = column_index + 1
            while number:
                number, remainder = divmod(number - 1, 26)
                column = chr(65 + remainder) + column
            cells.append(cell(f"{column}{row_index}", value))
        body.append(f'<row r="{row_index}">{"".join(cells)}</row>')
    return (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        f'<worksheet xmlns="{NS}"><sheetData>{"".join(body)}</sheetData></worksheet>'
    )


def workbook(sheet_names: list[str]) -> str:
    sheets = []
    for index, name in enumerate(sheet_names, start=1):
        sheets.append(
            f'<sheet name="{escape(name)}" sheetId="{index}" r:id="rId{index}"/>'
        )
    return (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" '
        'xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">'
        f'<sheets>{"".join(sheets)}</sheets></workbook>'
    )


def relationships(count: int) -> str:
    items = []
    for index in range(1, count + 1):
        items.append(
            f'<Relationship Id="rId{index}" '
            'Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" '
            f'Target="worksheets/sheet{index}.xml"/>'
        )
    return (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
        f'{"".join(items)}</Relationships>'
    )


def content_types(count: int) -> str:
    overrides = [
        '<Override PartName="/xl/workbook.xml" '
        'ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>'
    ]
    for index in range(1, count + 1):
        overrides.append(
            f'<Override PartName="/xl/worksheets/sheet{index}.xml" '
            'ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>'
        )
    return (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">'
        '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
        '<Default Extension="xml" ContentType="application/xml"/>'
        f'{"".join(overrides)}</Types>'
    )


def root_relationships() -> str:
    return (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
        '<Relationship Id="rId1" '
        'Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" '
        'Target="xl/workbook.xml"/>'
        "</Relationships>"
    )


def write_xlsx(path: Path, sheets: dict[str, list[list[str]]]) -> None:
    names = list(sheets)
    path.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(path, "w", compression=zipfile.ZIP_DEFLATED) as archive:
        archive.writestr("[Content_Types].xml", content_types(len(names)))
        archive.writestr("_rels/.rels", root_relationships())
        archive.writestr("xl/workbook.xml", workbook(names))
        archive.writestr("xl/_rels/workbook.xml.rels", relationships(len(names)))
        for index, name in enumerate(names, start=1):
            archive.writestr(f"xl/worksheets/sheet{index}.xml", sheet(sheets[name]))


def main() -> None:
    write_xlsx(
        DATA / "Config.xlsx",
        {
            "Settings": [
                ["Name", "Value", "Description"],
                ["SubmissionMode", "LegacyForm", "LegacyForm, Api, or Both. LegacyForm runs with no network."],
                ["ApiBaseUrl", "https://example.invalid", "Pipeline base URL, with no /claims suffix. Replace this before Api or Both mode."],
                ["MaxRetryNumber", "2", "Extra attempts after the first system exception. Two means three attempts."],
                ["MaxConsecutiveSystemExceptions", "3", "Stop the run after this many system exceptions in a row."],
                ["InputFile", "Data/Input/Claims.xlsx", "Relative to the Studio project folder."],
                ["InputSheet", "Claims", "Sheet of fake claims."],
                ["OutputFile", "Data/Output/ClaimsResults.xlsx", "Written at the end of the run."],
                ["OutputSheet", "Results", "Sheet created in the output workbook."],
                ["QueueFile", "Data/Queue/transactions.json", "Local stand-in for an Orchestrator queue."],
                ["EvidenceDirectory", "Data/Evidence", "Folder of fake evidence files."],
                ["LegacyFormRelativePath", "legacy-form/index.html", "Static page the UI automation types into."],
                ["StatusPollAttempts", "2", "GET /claims/{id} attempts after a 202."],
                ["StatusPollIntervalSeconds", "2", "Pause between those reads. The pipeline may still be deciding."],
                ["Browser", "Edge", "The checked-in selectors target Microsoft Edge."],
            ],
            "Constants": [
                ["Name", "Value", "Description"],
                ["logF_BusinessProcessName", "Claims intake", "Logged with each transaction. Same idea as the REFramework constant."],
            ],
            "Assets": [
                ["Name", "Asset", "Notes"],
                ["ApiBaseUrl", "ClaimsApiBaseUrl", "Text asset. A connected robot would call Get Asset and override the Settings value. This project does not."],
            ],
        },
    )

    claim_header = [
        "Reference",
        "ClaimantId",
        "ClaimType",
        "Amount",
        "ResidencyConfirmed",
        "Flags",
        "EvidenceFileName",
        "EvidenceContentType",
        "DisplayName",
    ]

    def claim(reference, claimant, claim_type, amount, residency, flags, evidence, display):
        return [reference, claimant, claim_type, amount, residency, flags, evidence, "application/pdf", display]

    write_xlsx(
        DATA / "Input" / "Claims.xlsx",
        {
            "Claims": [
                claim_header,
                claim("ROW-001", "CLM-1001", "standard", "80.00", "true", "", "statement.pdf", "Test Claimant 1001"),
                claim("ROW-002", "CLM-1002", "standard", "900.00", "true", "", "statement.pdf", "Test Claimant 1002"),
                claim("ROW-003", "CLM-1003", "standard", "40.00", "true", "vulnerable", "statement.pdf", "Test Claimant 1003"),
                claim("ROW-004", "CLM-1004", "complex", "25.00", "true", "", "statement.pdf", "Test Claimant 1004"),
                claim("ROW-005", "CLM-1005", "standard", "15.50", "false", "", "statement.pdf", "Test Claimant 1005"),
                claim("ROW-006", "CLM-1006", "appeal", "60.00", "true", "safeguarding,high_value", "statement.pdf", "Test Claimant 1006"),
                claim("ROW-007", "AB", "standard", "10.00", "true", "", "statement.pdf", "Test Claimant 1007"),
                claim("ROW-008", "CLM-1008", "urgent", "10.00", "true", "", "statement.pdf", "Test Claimant 1008"),
                claim("ROW-009", "CLM-1009", "standard", "0", "true", "", "statement.pdf", "Test Claimant 1009"),
                claim("ROW-010", "CLM-1010", "standard", "12.345", "true", "", "statement.pdf", "Test Claimant 1010"),
                claim("ROW-011", "CLM-1011", "standard", "30.00", "true", "not_a_flag", "statement.pdf", "Test Claimant 1011"),
                claim("ROW-012", "CLM-1012", "standard", "22.00", "true", "", "missing.pdf", "Test Claimant 1012"),
                claim("", "CLM-1013", "standard", "22.00", "true", "", "statement.pdf", "Test Claimant 1013"),
                claim("ROW-001", "CLM-1099", "standard", "80.00", "true", "", "statement.pdf", "Test Claimant duplicate"),
            ]
        },
    )
    print(f"Wrote {DATA / 'Config.xlsx'}")
    print(f"Wrote {DATA / 'Input' / 'Claims.xlsx'}")


if __name__ == "__main__":
    main()
