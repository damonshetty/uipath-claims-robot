# 3. Selectors and the legacy form

A selector is a query that finds a control. On the web it looks like a short CSS selector. `webctrl` is UiPath's name for an HTML element.

```xml
<webctrl id='claimantId' tag='INPUT' />
```

That line is in `Framework/SubmitViaLegacyForm.xaml`. It means: an `input` whose id is `claimantId`. The page in `legacy-form/index.html` was written so every field has an id. A real legacy page often has neither ids nor stable names, which is why selector work takes the time it does.

## The modern activities

The project has **modern design** turned on (`modernBehavior: true` in `project.json`). The activities you see are the current ones, not the old Open Browser / Type Into pair.

| Activity | What it does here |
| --- | --- |
| Use Application/Browser | Opens Edge at the form URL and holds a scope. `CloseMode` is Always, so each claim gets a fresh page. |
| Type Into | Writes one field. `EmptyFieldMode` is SingleLine, so a retry replaces the previous text. |
| Select Item | Chooses `standard`, `complex`, or `appeal` on the `select`. |
| Click | Ticks residency when the row says true, and presses **Record claim**. |
| Get Text | Reads `#resultReference` and `#resultStatus`. |
| Delay | One second, so the page script has written the result before Get Text runs. |

`InteractionMode` on the browser card is **Simulate**. Simulate sets the value through the browser rather than moving the mouse. It is the right default for a form. Hardware events (real keystrokes) are what you use when a page ignores simulated input.

The scope id on the card and on each inner activity is the same GUID. Inner activities only search inside that browser. That is the equivalent of a `using` around a browser session.

## Strict selector, fuzzy selector, anchor

Studio stores up to three ways to find an element:

- **Strict selector.** The `id` and `tag` above. Deterministic. This project uses only this, via `SearchSteps="Selector"`.
- **Fuzzy selector.** A looser match that tolerates small changes. Studio adds it when you indicate an element on screen. Useful when a page is generated and the id changes, and dangerous when two labels are similar.
- **Anchor.** "The input to the right of the label Claimant reference." You use it when the control itself has no identity and the label next to it does.

Indicate on screen once, after the packages have restored, if you want to see Studio's full target editor. The selectors already in the file are enough to run.

## What the page does

The form is static HTML and a few lines of script. It does not upload a file and it does not decide a claim. On submit it writes:

- local reference `LEG-` plus the source reference, for example `LEG-ROW-001`
- status `recorded`

`Process.xaml` throws a system exception if the text it reads does not start with `LEG-`. That failure is retried. A wrong selector, a missing extension, or a browser that never opened all look the same from the queue's point of view: a system exception.

The window selector is:

```xml
<html app='msedge.exe' title='*Legacy claims desk*' />
```

The stars are wildcards. Edge sometimes appends the file name to the tab title. The wildcard still matches. If attach fails, look at the real tab title and adjust this one selector.

The display name is typed onto the form and is not sent to the API. The pipeline body has `claimantId`, not a person's name. The mapping is the interesting part: the screen and the API are different shapes, and the robot is the translation.

## When a selector rots

Selectors rot when the page changes, the browser changes its accessibility tree, or the robot runs at a different DPI from the machine where the selector was recorded. An id survives those better than a screenshot or an index (`idx='3'`). If you can influence the legacy system, adding ids is the highest-leverage change you can ask for. If you cannot, you record anchors against labels and you version the selector with the page.

Government teams keep robots because many of the systems they still operate have no supported API, and a supported change to that system is a separate programme of work. The robot is the integration that can be written this quarter. It is also a liability: every page change is a potential incident. That is why the logs, the queue history, and the business-exception path matter. Lesson 6 covers those.

## Check yourself

1. What does `<webctrl id='amount' tag='INPUT' />` match?
2. Why is Simulate a better default than hardware keystrokes for this form?
3. What does the robot treat as success on the form, and what exception does it raise when that text is missing?
4. Why does the display name never appear in the JSON sent to the pipeline?
5. When would you add an anchor instead of relying on an id?
6. What Edge setting, besides installing the extension, does this form need?
7. Why does each claim open the browser with `CloseMode` Always?

<details>
<summary>Answers</summary>

1. An HTML input element whose id is `amount`.
2. Simulate writes the control directly and does not depend on the mouse being over the field. Hardware events are for pages that ignore simulated input.
3. A local reference that starts with `LEG-`. Otherwise `Process.xaml` throws a normal `Exception`, which the framework treats as a system exception and retries.
4. The pipeline's submit body has no name field. The display name exists only on the legacy screen, and the robot maps a subset of the screen into the API.
5. When the control has no stable id or name, and a nearby label does. The anchor says "the input next to this label".
6. Allow access to file URLs, because the page is opened from disk.
7. So the next claim starts from a blank form. A reused page would keep the previous checkbox and the previous result.

</details>
