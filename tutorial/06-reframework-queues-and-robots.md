# 6. REFramework, queues, assets, and how the robots run

The Robotic Enterprise Framework is UiPath's standard shape for a process that handles many transactions and must say, clearly, which ones failed and whether it is worth trying again. The full template from UiPath is longer than this project. `Main.xaml` is the part you need for an interview: four states, two exception types, a retry counter, and a queue.

```mermaid
stateDiagram-v2
  [*] --> Initialisation
  Initialisation --> GetTransaction: config loaded
  Initialisation --> EndProcess: config failed
  GetTransaction --> ProcessTransaction: a New item
  GetTransaction --> EndProcess: no New item
  ProcessTransaction --> GetTransaction: success or business exception
  ProcessTransaction --> Initialisation: system exception, retries left
  ProcessTransaction --> EndProcess: too many system exceptions in a row
  EndProcess --> [*]
```

## Dispatcher and performer

A **dispatcher** reads the source system and adds queue items. A **performer** takes one item, does the work, and sets the item's status.

In a real estate the queue is Orchestrator. `Add Queue Item` is the dispatcher. `Get Transaction Item` is the performer, and it locks the item so a second robot does not take it. Statuses you should be able to say out loud:

| Status | Meaning |
| --- | --- |
| New | Waiting. |
| In Progress | A robot has it. |
| Successful | Done. |
| Failed | Stopped. Business exceptions fail immediately. Application exceptions fail after the retries. |
| Abandoned | In Progress for too long. The robot probably died. Orchestrator can put it back. |
| Retried | A failed item that was copied back to New. |

This project has no Orchestrator, so `IntakeQueue` is a JSON file with the same words: `New`, `In Progress`, `Successful`, `Failed`. `Framework/Dispatch.xaml` is the dispatcher. `GetTransactionData.xaml` plus `Process.xaml` is the performer. The reference (`ROW-001`) is what Orchestrator calls the **unique reference**. A duplicate reference is rejected at dispatch, which is what a unique reference constraint does on a real queue.

`SetTransactionStatus.xaml` is where the retry decision sits, via `IntakeQueue.Complete`:

- **Success.** Status `Successful`. The consecutive system-exception counter goes back to zero.
- **Business exception.** Status `Failed`, type `Business`. The next transaction runs. `MaxRetryNumber` is not used. Bad data will not become good data because you clicked again.
- **System exception.** `RetryCount` increases. While it is less than or equal to `MaxRetryNumber` (default 2, so three attempts), the item returns to `New` and the state machine goes back to **Initialisation**, which is where a full framework closes and reopens applications. After the last attempt the item is `Failed` with type `System`.
- **Three system exceptions in a row** (`MaxConsecutiveSystemExceptions`) stop the run. A dead browser should not walk the whole sheet.

The original REFramework calls system exceptions **application exceptions**. You will hear both. They mean the environment failed, as opposed to the data.

## Assets

An Orchestrator **asset** is a named value the robot reads at runtime: text, integer, boolean, or a credential. `Get Asset` and `Get Credential` are the activities. Credentials stay in Orchestrator. The workflow receives a `SecureString` and should not write it into a log. `project.json` already excludes values whose names look like passwords, and this project has no credential.

The Assets sheet names `ClaimsApiBaseUrl`. A connected robot would call Get Asset and override `ApiBaseUrl` from the workbook. Per-environment assets are how the same package runs in test and in production without a rebuild. This learning run logs the name and keeps the workbook value, because there is no Orchestrator to call.

## Attended and unattended

**Attended.** A person starts the robot from Assistant on their own Windows session. They are at the machine. This fits a caseworker who wants the robot to fill the screen in front of them, then look at the result. The robot must not steal the mouse for ten minutes while they are trying to use the same desktop. Picture-in-picture is the feature that runs the robot on a second desktop of the same machine.

**Unattended.** Orchestrator starts the robot on a machine the person is not using. The usual host is a virtual machine with a desktop session, because UI automation needs a desktop even when nobody is sitting there. The job can run overnight, on a schedule, or because a queue has items. Several robots can share one queue. The machine is often in the same cloud as the rest of the estate. For the Garage advert, that cloud is AWS: the serverless pipeline is one kind of automation, and a Windows robot host on EC2 (or a similar virtual desktop) is another. The robot still needs a Windows session. Linux containers do not run UI automation against Edge.

`project.json` sets `isAttended` to false and `requiresUserInteraction` to true. That is an unattended process which still needs a desktop, because the default mode drives Edge. If you switch the workbook to `Api` and you no longer open a browser, you can set `requiresUserInteraction` to false so Orchestrator is willing to run it in a session with no interactive desktop. Do that only after the form path is switched off.

## What you would say about audit

A robot run leaves a trail: the job log, the queue item history (who processed `ROW-001`, how many retries, the exception message), and, in a full framework, a screenshot taken when a system exception is thrown. Given the same workbook, the same page, and the same API, the robot does the same clicks and the same HTTP call. That is the sense in which it is deterministic. It is not intelligent. The decision to approve or to wait sits in the pipeline, where it has tests and a rule you can read.

The screenshot step from the full REFramework is not in this project. The log message and the output workbook are. Say that plainly if you are asked what you built.

## Check yourself

1. Name the four states and what each one is for.
2. Why does a business exception skip the retry counter?
3. What does `MaxRetryNumber` of 2 mean in number of attempts?
4. What is a unique reference, and where does this project enforce it?
5. What is an asset, and why is a credential a poor fit for `Config.xlsx`?
6. What is the practical difference between an attended robot and an unattended robot that drives a browser?
7. Why can the serverless pipeline run without a desktop, while this form-filling robot cannot?
8. What does this project deliberately leave out of the full REFramework?

<details>
<summary>Answers</summary>

1. Initialisation loads config and, on a retry, comes back to a clean start. Get transaction data takes the next New item, or dispatches the workbook if the queue file does not exist yet. Process transaction validates, types, and optionally calls the API. End process writes the results workbook.
2. The row is wrong. Running it again would fail the same validation. The framework records it and moves on.
3. Three attempts: the first try plus two retries.
4. The id that must not be enqueued twice. `IntakeQueue.AppendCells` fails a second row with the same reference and keeps the first.
5. A named value in Orchestrator, read at runtime so the package can move between environments. A credential in a workbook would be a secret in git, and it would show up in logs unless you were careful. Orchestrator holds it and hands the robot a `SecureString`.
6. Attended means a person is at the machine and usually started the job. Unattended means Orchestrator started it on a desktop session nobody is using. Both can drive Edge. Only the unattended one is a batch that runs when the office is empty.
7. The pipeline is HTTP, queues, and functions. UI automation needs a Windows desktop session so Edge and the extension exist. `requiresUserInteraction` records that need.
8. Orchestrator queue activities, Get Asset, and the screenshot taken on a system exception. The local queue, the asset sheet, and the logs are the stand-ins, and the README says so.

</details>
