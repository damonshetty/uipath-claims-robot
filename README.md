# Claims intake robot

A UiPath learning project for a C# developer who has not used UiPath. It reads invented claims from Excel, types the valid ones into a small legacy web form, and can post the same claim to the serverless pipeline in [damonshetty/aws-claims-pipeline](https://github.com/damonshetty/aws-claims-pipeline).

It is a project to learn the tool. It is not a DWP system, it does not encode DWP policy, and it has not been run in production. The £250 line and the flags in the pipeline are illustrative numbers from that other repository, not a benefit calculation.

The lessons start at [tutorial/README.md](tutorial/README.md).

## What it does

`ClaimsRobot/Main.xaml` is a short Robotic Enterprise Framework performer.

1. **Initialisation** reads `Data/Config.xlsx` and resolves paths. The first pass deletes any previous local queue.
2. **Dispatch** reads `Data/Input/Claims.xlsx` into `Data/Queue/transactions.json`. That file stands in for an Orchestrator queue. A blank reference and a duplicate reference are failed here and still appear in the output.
3. **Get transaction data** takes the next item whose status is `New`.
4. **Process** validates the row in C# (`Coded/ClaimRules.cs`). The rules match the pipeline's `POST /claims` checks. A bad row throws `BusinessRuleException` and is not retried. A valid row is typed into `legacy-form/index.html` and, when you switch the config on, posted to the API.
5. **Set transaction status** marks the item `Successful` or `Failed`. A system exception (the browser did not open, the API timed out, the evidence folder is missing) puts the item back to `New` until `MaxRetryNumber` is used up. The default of 2 means three attempts. Three system exceptions in a row stop the run.
6. **End process** writes `Data/Output/ClaimsResults.xlsx` and a CSV beside it.

The default `SubmissionMode` is `LegacyForm`. The API base URL is `https://example.invalid`, which is a placeholder. The robot will not call it until you change both settings. There are no secrets in the repository.

Valid sample rows are `ROW-001` to `ROW-006`. `ROW-007` to `ROW-012` are business exceptions (short claimant id, unknown type, zero amount, three decimal places, an unknown flag, a missing file). Names are `Test Claimant 1001` and claimant ids are `CLM-1001`. Nothing in the workbook is a real person.

## How the pieces sit together

```mermaid
flowchart TD
  excel[Claims.xlsx]
  dispatch[Dispatcher]
  queue[transactions.json local queue]
  init[Initialisation]
  getTx[Get transaction data]
  process[Process transaction]
  rules[ClaimRules in C#]
  form[Legacy claims form in Edge]
  apiClient[ClaimsApiClient]
  results[ClaimsResults.xlsx]
  gateway[API Gateway]
  post["POST /claims"]
  getClaim["GET /claims/id"]
  worker[SQS and Step Functions]
  table[(DynamoDB)]

  excel --> dispatch --> queue
  init --> getTx
  queue --> getTx
  getTx --> process
  process --> rules
  rules --> form
  rules --> apiClient
  form --> results
  apiClient --> results
  apiClient -->|Idempotency-Key and JSON| gateway
  gateway --> post --> worker --> table
  gateway --> getClaim --> table
```

The right-hand side is the other repository. A 202 from `POST /claims` means the claim is on the queue, not that it has been approved. The robot reads `GET /claims/{id}` a couple of times and records the status it finds. A claim over £250, or one with a flag such as `vulnerable`, stays `pending_review` until a person calls the pipeline. This robot does not decide the claim.

## Open it and run it

UiPath Studio Community on Windows. The project type is **Windows** (modern .NET 6 or 8, depending on your Studio version) and the language is **C#**.

1. Install Studio Community and the Edge extension. Turn on **Allow access to file URLs** for that extension. Lesson 1 has the clicks.
2. Open the `ClaimsRobot` folder. That folder contains `project.json`. Opening the git root will not open the process.
3. Let Studio restore packages. The checked-in versions are UiPath.System.Activities 24.10.10, UI Automation 24.10.19, Excel 2.24.6, and Testing 24.10.4. If a newer Studio asks to upgrade them, accept it.
4. Run `Main.xaml`. Edge opens the form once per valid row. Results land in `Data/Output/`.
5. In Test Explorer, run the coded tests under `Coded/`. They cover the same rules as the xUnit project.

To call the pipeline, set `ApiBaseUrl` in `Data/Config.xlsx` to the base URL from the other repository (no `/claims` suffix) and set `SubmissionMode` to `Api` or `Both`. `Both` fills the form and then calls the API. The other repository's README has the LocalStack URL shape. Do not put real claimant data on that API. It has no authoriser.

`requiresUserInteraction` is true because the form needs a desktop. An API-only job can set it to false after you have stopped opening Edge.

## When a robot is the integration, and when the API is

A robot is the integration you write when the system in front of you is a screen. A lot of government work still sits in desktop applications and old web desks that have no supported API, and a change to that system is its own programme. The robot opens the screen, types the known fields, and reads back what the screen shows. Given the same input and the same page, it does the same clicks. The job log and the queue history say which reference was processed, whether it failed, and whether the failure was bad data or a broken screen. That record is the audit trail. The robot is not making a judgement. In this project the awkward cases stay with a person, either because the legacy form only records the claim, or because the pipeline holds them as `pending_review`.

An HTTP API is the integration you write when the system already has a contract. You get idempotency, retries, and tests that run without a desktop, which is what `ClaimsApiClient` has in this repository. The decision rules live in one service, next to their unit tests, which is where the pipeline keeps the illustrative £250 line. Calling that API from a robot is reasonable when the robot is already the thing reading the spreadsheet or the legacy desk. Calling it from a robot when you could call it from the service that owns the data is extra moving parts.

This repository contains both paths so you can run the screen with no network, and later point the same process at the pipeline and compare the two.

## Layout

```text
ClaimsRobot/project.json                 Windows, C#, modern design
ClaimsRobot/Main.xaml                    Init, get, process, end
ClaimsRobot/Framework/                   Dispatch, process, legacy form, results
ClaimsRobot/Coded/                       Validation, queue, HTTP, and Studio test cases
ClaimsRobot/legacy-form/                 The static page the robot types into
ClaimsRobot/Data/                        Config, sample claims, fake PDF, output
tutorial/                                Six lessons
tests/ClaimsRobot.Core.Tests/            xUnit, run on Linux in CI
scripts/validate_repo.py                 JSON and XAML well-formedness
```

## What was run when this repository was prepared

Prepared on 7 December 2026 in an environment that does not have UiPath Studio, a Windows desktop, or Edge.

| Check | Result |
| --- | --- |
| `python3 scripts/validate_repo.py` | Passed. JSON and XAML parse, `project.json` has the Windows C# settings, invoked workflows exist |
| `dotnet test` on .NET 8 | Passed. 24 tests: validation against the pipeline rules, queue retry behaviour, HTTP classification with a fake handler, config checks, and the sample workbook |
| UiPath Studio open, package restore, debug, Test Explorer, and Run | Not run. There is no Studio here, and the CI workflow does not pretend to pack or execute the robot |

GitHub Actions repeats the two checks above on Ubuntu. It does not install UiPath.
