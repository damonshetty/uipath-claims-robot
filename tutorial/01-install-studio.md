# 1. Install Studio and open the project

UiPath Studio is the designer. The robot that runs a published process is UiPath Robot, usually started by Orchestrator or by Assistant. You are about to install the free Community edition on your own Windows PC. Nothing in this repository was opened in Studio while it was written. The checks that did run are listed in the root README.

## Install

1. Create a UiPath account at [uipath.com](https://www.uipath.com) and download **Studio Community**. Community is free for individuals and small organisations. Read the current licence on the download page before you rely on it for paid client work.
2. Run the installer. The default profile is Studio, which is the one you want. StudioX is a simpler profile and will hide parts of this project.
3. Sign in when Studio asks. Community licensing is tied to that account.
4. Install the **UiPath extension for Microsoft Edge**. The legacy form in this project is a web page, and the extension is what lets the robot see the page. In Edge, open `edge://extensions`, find the UiPath extension, and turn on **Allow access to file URLs**. The form is opened from disk (`file:///...`), and the extension ignores those pages until that switch is on.

Chrome works too, but the selectors in `ClaimsRobot/Framework/SubmitViaLegacyForm.xaml` name `msedge.exe`. Stay on Edge for the first run.

## Open this project

Studio opens the folder that contains `project.json`, not the git root.

1. Clone the repository.
2. In Studio choose **Open a Local Project** and select the `ClaimsRobot` folder.
3. Let Studio restore packages from the **Official** feed. The checked-in versions are the 2024.10 set: System activities 24.10.10, UI Automation 24.10.19, Excel 2.24.6, Testing 24.10.4. If your Studio is 2025.10 or 2026.10 and it offers to upgrade those packages, accept the upgrade. The activities used here are the ordinary ones (Read Range, Use Browser, Type Into, Invoke Workflow).
4. Confirm **Project settings** show compatibility **Windows** and language **C#**. Windows means the process compiles for the robot's .NET runtime (.NET 6 on Studio 2023.10, .NET 8 from Studio 2024.10). It is not Windows - Legacy, which is .NET Framework 4.6.1.

`project.json` contains `"projectProfile": "Developement"`. That spelling is Studio's own, and correcting it can make Studio treat the profile as unknown.

## What the first run does

Press **Run** on `Main.xaml`. With the default configuration the robot does not call AWS.

1. It reads `Data/Config.xlsx`.
2. It reads `Data/Input/Claims.xlsx` and writes a local queue file, which stands in for an Orchestrator queue.
3. For each new queue item it validates the row in C#.
4. Valid rows are typed into `legacy-form/index.html` in Edge. The page shows a local reference such as `LEG-ROW-001`.
5. Invalid rows are business exceptions and are not retried.
6. `Data/Output/ClaimsResults.xlsx` and a CSV beside it list every row.

`SubmissionMode` is `LegacyForm` and `ApiBaseUrl` is `https://example.invalid`. That host is a reserved placeholder. The robot refuses to call it. Lesson 5 is where you point the same project at the claims pipeline.

## The Studio window, in C# terms

| Studio | Closest thing you already know |
| --- | --- |
| Project panel | Solution explorer. `Main.xaml` is the entry point, like `Program.Main`. |
| Designer | The body of a method, drawn as activities. |
| Properties | The arguments of the selected activity. |
| Variables | Locals of the current workflow. |
| Arguments | The method signature of that workflow. |
| Output / Logs | Console plus a structured log. |
| Manage Packages | NuGet. Activity packages are NuGet packages from UiPath's feed. |
| Debug / Step into | Same idea as Visual Studio, including breakpoints on activities. |
| Test Explorer | Runs the coded test cases under `Coded/`. |

A workflow file (`.xaml`) is a Windows Workflow Foundation document. A coded workflow (`.cs`) is a class that extends `CodedWorkflow` and has one method marked `[Workflow]` or `[TestCase]`. Both are invoked the same way: **Invoke Workflow File**.

Run the coded tests from Test Explorer after the project has compiled once. They call the same `ClaimRules` and `IntakeQueue` types as the xUnit project in `tests/`. GitHub Actions runs the xUnit project only, because the coded tests need Studio.

## Check yourself

1. Which folder do you open in Studio, and why is it not the git root?
2. What does the Windows project compatibility compile against, and what does Windows - Legacy compile against?
3. Why does the Edge extension need access to file URLs for this repository?
4. What does the default `SubmissionMode` do on the first run?
5. Where do activity packages come from, and what should you do if Studio offers to upgrade them?
6. What is the difference between a variable and an argument, in one sentence you would use with another C# developer?
7. Why is the word `Developement` left misspelled in `project.json`?

<details>
<summary>Answers</summary>

1. Open the `ClaimsRobot` folder, because that is the folder which contains `project.json`. The git root is the learning repository around it.
2. Windows compiles for the robot's modern .NET (6 or 8, depending on the Studio version). Windows - Legacy compiles for .NET Framework 4.6.1.
3. The legacy form is a file on disk. The extension does not inject into `file:///` pages until that permission is on.
4. It types valid claims into the local HTML form and writes an Excel result. It does not call the AWS API.
5. They come from the UiPath Official NuGet feed. Accept an upgrade when a newer Studio asks for one; the workflows use ordinary activities.
6. A variable is a local. An argument is a parameter of the workflow.
7. That spelling is what Studio writes for the Studio profile. Changing it can stop Studio recognising the project.

</details>
