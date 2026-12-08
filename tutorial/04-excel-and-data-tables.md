# 4. Excel and data tables

The robot's batch starts in a workbook and ends in a workbook. `Data/Config.xlsx` is configuration. `Data/Input/Claims.xlsx` is the work. `Data/Output/ClaimsResults.xlsx` is the result, written at the end of the run.

The activities are **Read Range Workbook** and **Write Range Workbook**. They use the Excel activities package and the Open XML file. They do not need Microsoft Excel to be installed. Excel Application Scope is the other family, and it drives the Excel desktop app. You use that when the workbook contains macros or a password-protected sheet that Open XML will not open. This project does not need it.

## Config.xlsx

Three sheets, which is the REFramework layout:

| Sheet | What this project does with it |
| --- | --- |
| Settings | Name and value. `ReadConfig.xaml` loads every row into the dictionary. |
| Constants | Same shape. `logF_BusinessProcessName` is the process name you would also add as a log field. |
| Assets | Name and Orchestrator asset name. The workflow logs each row and does not call Get Asset. Lesson 6 explains the real activity. |

`Framework/ReadConfig.xaml` is worth stepping through.

1. Read Range on Settings, with **Add headers** on, into a `DataTable`.
2. For Each Row. `CurrentRow["Name"]` and `CurrentRow["Value"]` are the cells. `Convert.ToString(..., CultureInfo.InvariantCulture)` keeps a number from being formatted with a comma on a British Windows locale.
3. Invoke `RememberSetting`, which writes the pair into the dictionary.
4. The same again for Constants.
5. For Each Row on Assets, and a log line instead of a dictionary write, so an asset name cannot overwrite `ApiBaseUrl`.

`RobotConfig.Apply` then checks the dictionary. Missing keys, a mode other than `LegacyForm`, `Api`, or `Both`, a missing workbook, or an API run that still points at `https://example.invalid` all fail initialisation. That failure is a system exception and the run stops. There is no point retrying a missing file.

## The claims sheet

`Data/Input/Claims.xlsx`, sheet `Claims`. Every person on it is invented (`Test Claimant 1001`, claimant id `CLM-1001`). There are no National Insurance numbers.

| Rows | What they are for |
| --- | --- |
| ROW-001 to ROW-006 | Valid submissions. ROW-002 is £900, which the pipeline will hold for a person. The robot still sends it. ROW-003 carries the flag `vulnerable`. ROW-006 carries `safeguarding` and `high_value`. |
| ROW-007 to ROW-012 | Business exceptions: short claimant id, unknown claim type, zero amount, three decimal places, an unknown flag, a missing evidence file. |
| A blank reference | Failed at dispatch. The queue row is kept so it shows up in the output. |
| A second ROW-001 | Duplicate reference. The first row is the one that runs. |

Amounts are stored as text (`80.00`, `12.345`) so Excel does not turn them into binary floats before the robot reads them. The rule is the pipeline's rule: greater than 0, at most 100000, at most two decimal places, dot as the decimal separator.

`Framework/Dispatch.xaml` reads the sheet and calls `AppendClaimRow` once per row. That builds `Data/Queue/transactions.json`. The performer never reads the workbook again. Re-running from Studio deletes that file at the first initialisation (`resetQueue` starts true) and dispatches again.

## The output

`EndProcess.xaml` asks `BuildResultsTable` for a `DataTable` and passes it to Write Range. The same method writes a CSV next to the workbook, which is the file the unit tests can read without Excel. Columns:

`Reference`, `ClaimantId`, `ClaimType`, `Amount`, `QueueStatus`, `ExceptionType`, `ClaimId`, `ClaimStatus`, `LegacyReference`, `IdempotencyKey`, `RetryCount`, `Message`.

`QueueStatus` is the local queue word: `Successful` or `Failed`. `ExceptionType` is `Business` or `System` when the row failed. `ClaimId` is empty in the default `LegacyForm` mode, because the HTML page does not mint a pipeline id. `LegacyReference` is `LEG-ROW-001` and the rest.

## DataTable, in C#

A `DataTable` is an in-memory table: columns, rows, and an untyped cell you cast. `CurrentRow["Amount"]` can be a string, a double, or `DBNull`, depending on how Excel stored the cell and which activity read it. Treating the cell as text with an invariant conversion is defensive. The validation code then parses that text itself, so there is one place that decides whether `15.50` is legal.

For Each Row is a `foreach` over `DataRow`. The row variable is only in scope inside the body, like the iteration variable of a `foreach`.

## Check yourself

1. Why does this project use Read Range Workbook rather than Excel Application Scope?
2. What happens to a row on the Assets sheet?
3. Which sample rows are business exceptions, and which valid row will the pipeline hold for a person?
4. Why are amounts stored as text in the sample workbook?
5. What is the difference between `QueueStatus` and `ClaimStatus` in the output?
6. When is the local queue file deleted and built again?
7. Why does initialisation stop, instead of retrying, when `Claims.xlsx` is missing?

<details>
<summary>Answers</summary>

1. Workbook activities read the xlsx file directly, so the machine does not need the Excel desktop application. Excel Application Scope is for macros and files that Open XML cannot open.
2. It is logged as an Orchestrator asset that this learning run does not load. It is not copied over the Settings value.
3. ROW-007 to ROW-012 fail validation. ROW-002 is valid and, once it reaches the pipeline, waits for a person because £900 is above the illustrative £250 auto-approve line. The robot does not apply that line itself.
4. So the value `12.345` reaches the validator unchanged, rather than as a binary floating-point approximation.
5. `QueueStatus` is the robot's queue outcome (`Successful` or `Failed`). `ClaimStatus` is the pipeline status (`accepted`, `pending_review`, `approved`, and the others) when the API was called.
6. At the start of a run, because `resetQueue` is true on the first initialisation. A system-exception retry comes back through initialisation with `resetQueue` false, so the queue is kept.
7. A missing file will still be missing on the next attempt. Failing initialisation stops the job and leaves a clear log.

</details>
