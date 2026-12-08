# 2. Variables, arguments, and C# expressions

This project uses C# for expressions. A VB project would say `Nothing`, `AndAlso`, and `&`. Those will not compile here. If you paste a sample from the UiPath forum, translate it before you run it.

## Where state lives

`Main.xaml` holds the state machine locals: the configuration dictionary, the current reference, the last exception, the retry counters. They are variables of the outer sequence, so every state can see them. That is the same as fields of a class, except they live only for one run.

A workflow that is invoked has arguments. `Framework/Process.xaml` takes `in_Config` and `in_Reference` and returns `out_ClaimId`, `out_ClaimStatus`, `out_LegacyReference`, and `out_Message`. Direction maps cleanly:

| UiPath | C# |
| --- | --- |
| In | A normal parameter. The callee does not write back. |
| Out | An `out` parameter, or the return value. |
| In/Out | A `ref` parameter, or a reference type you mutate. |

`Dictionary<string, string>` is a reference type. `RememberSetting` receives it as an In argument and writes `settings[name] = value`. The caller sees the new entry because both sides hold the same object. A string does not work that way. Assigning to an In string does not change the caller's variable. Use Out or In/Out for that.

## Coded workflows

`Coded/ValidateClaim.cs` is a class with one `[Workflow]` method:

```csharp
public (string Errors, bool EnvironmentFailure, string PayloadJson, string IdempotencyKey, bool ResidencyConfirmed) Execute(...)
```

Studio turns that into arguments. A single return value is always named `Output`. A tuple uses the element names, so the Invoke Workflow activity in `Process.xaml` binds `Errors`, `EnvironmentFailure`, `PayloadJson`, `IdempotencyKey`, and `ResidencyConfirmed`. The parameter names on `Execute` are the In arguments. Rename one side and the invoke breaks, the same as renaming a method parameter and forgetting the caller.

Plain classes in the same folder (`ClaimRules`, `IntakeQueue`, `ClaimsApiClient`, `RobotConfig`, `ResultsTable`) are not workflows. They have no `[Workflow]` attribute. The xUnit project compiles those files on Linux. The workflow classes are not in that project, because they reference `UiPath.CodedWorkflows`, which is not installed here.

## Expressions you will actually type

A few that appear in this project:

```csharp
config["SubmissionMode"]
string.Equals(in_Config["SubmissionMode"], "Api", StringComparison.OrdinalIgnoreCase)
int.Parse(in_Config["MaxRetryNumber"], CultureInfo.InvariantCulture)
new BusinessRuleException(errors)
new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
transactionFound && retryCount == 0
```

Inside an XML attribute the quotes are written `&quot;` and `&&` is written `&amp;&amp;`. That is the XAML file, not a second language. In the Studio expression editor you type normal C#.

`BusinessRuleException` lives in the namespace `UiPath.Core`. It is the type the framework catch is looking for. `new Exception(...)` is everything else, and the framework treats that as a system exception. Lesson 6 is why that split exists. The throw itself is in `Process.xaml`, not inside the C# method, so the exception type is the one the state machine catches.

## Config as a dictionary

REFramework keeps configuration in `Dictionary<string, string>` (the original template uses `Dictionary<string, object>`). This project uses strings and parses numbers at the point of use. `RobotConfig.Apply` checks the required keys, turns relative paths into absolute paths, and rejects `Api` mode while the base URL is still `https://example.invalid`.

The working directory when you press Run in Studio is the project folder. `Main.xaml` stores `Environment.CurrentDirectory` and passes it into `CheckConfig`. If you start the process from a shortcut whose working directory is somewhere else, the workbook path will be wrong and initialisation fails with a message that names the missing file.

## Check yourself

1. In a C# UiPath project, what do you write instead of VB's `Nothing` and `AndAlso`?
2. Why can `RememberSetting` change the configuration dictionary through an In argument?
3. What is the Invoke Workflow argument name when a coded workflow returns a single `string`?
4. What is the argument name when it returns `(string Errors, bool EnvironmentFailure)`?
5. Why are `ClaimRules.cs` and `ValidateClaim.cs` treated differently by the test project?
6. Where is `BusinessRuleException` thrown in this repository, and why is it thrown there rather than inside `ClaimRules`?
7. What working directory does Studio use when you press Run?

<details>
<summary>Answers</summary>

1. `null` and `&&`.
2. `Dictionary<string, string>` is a reference type. The In argument and the caller point at the same object, so writing an entry is visible to the caller. Replacing the caller's variable would need In/Out.
3. `Output`. That name is fixed.
4. `Errors` and `EnvironmentFailure`, the tuple element names.
5. `ClaimRules` has no UiPath reference, so `dotnet test` can compile it on Linux. `ValidateClaim` extends `CodedWorkflow` and only compiles in Studio.
6. `Process.xaml` throws it after `ValidateClaim` returns a problem string. The state machine's catch is looking for that exact type, and keeping the throw in the workflow makes the type obvious.
7. The project folder, the directory that contains `project.json`.

</details>
