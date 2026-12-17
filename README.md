# Dialogue System

Linear dialogue playback and world-anchored speech bubbles share a rich text renderer.
Targets **Unity 6000.5.6f1** and the existing UI Toolkit implementation. No older Unity compatibility is claimed.

## Package

- UPM name: `com.ra1ngo.dialogue-system`, version `0.3.0`.
- One runtime assembly: `DialogueSystem.Runtime`.
- Dialogue API namespace: `DialogueSystem`.
- Shared text API namespace: `DialogueSystem.Text`.
- Required built-in module: `com.unity.modules.uielements` (`1.0.0`).
- No required Input System, VContainer, Unity Localization, Addressables or external orchestration framework.

Install through Unity Package Manager using this repository's Git URL (pin a reviewed tag/commit or branch), or select its `package.json` as a local package. For development, clone [DialogueSystemSandbox](https://github.com/ra1ngo/DialogueSystemSandbox) beside this repository. Keep the package folder named `DialogueSystem`. Open the Sandbox project in Unity and run `Assets/DialogueSystemSandbox/Scenes/DialogueBasic.unity`.

## Compose in the consuming application

1. Instantiate or place `Runtime/Dialogue/UI/DialogueUI.prefab`. It contains only a Transform, PanelRenderer and DialogueView, with package-local UXML, panel/text settings and typewriter timing references. It does not create a controller or persist across scenes automatically.
2. Provide an `IDialogueLocalization` implementation. Its `string Get(string key)` resolves both speaker and text keys. Table selection, locale readiness, missing-key behavior and locale changes belong to the application. No localization data is included.
3. Assign `Runtime/Dialogue/Settings/DialoguePresentations.asset` to the application's composition component and construct the controller:

```csharp
using DialogueSystem;

// view, localization and presentations are supplied by the application.
var resolver = new DialoguePresentationResolver(presentations);
var controller = new DialogueController(view, localization, resolver);
IDialogueSystem dialogue = controller;
```

4. Make localization available before starting playback. The controller waits for the view to initialize and receive a positive text viewport. You can call StartLine or StartDialogue before that first layout.

5. Pass the existing key-based data and forward physical input externally:

```csharp
dialogue.StartDialogue(new DialogueSystem.Dialogue
{
    lines = new[]
    {
        new DialogueLine
        {
            speakerKey = "speaker.name",
            textKey = "greeting",
            presentation = DialoguePresentationIds.Standard
        }
    }
});

// Call these from the application's own input callbacks, not all at once:
// dialogue.Submit();      // Continue wait, reveal, next page, or next line.
// dialogue.Cancel();      // Close only when active.
// dialogue.EndDialogue(); // Explicitly hide and stop playback.
```

6. Dispose the controller when its owner ends. Disposal interrupts an active run, hides a live view and releases subscriptions. Start a new controller for a new owner.

## Completion API (0.2.0)

Use one controller per view. All calls run on the Unity main thread. `StartLine(DialogueLine)` plays one localized line including every page. `StartDialogue(Dialogue)` plays a sequence with one handle for the whole run. Each independent speech bubble returns its own handle from `Show`.

```csharp
IEnumerator Play(IDialogueSystem dialogue, DialogueLine line, SpeechBubbleController bubble)
{
    var run = dialogue.StartLine(line);
    yield return run;
    if (run.Result != DialogueResult.Completed) yield break;

    var reply = bubble.Show("Thanks!", 2f);
    yield return reply;
}
```

Import `System.Collections`, `DialogueSystem` and `DialogueSystem.SpeechBubble`. Forward Submit/Cancel from the application while the coroutine waits. `Result` is nullable and remains null until the run ends. `IsCompleted` means the run ended for **any** reason. Check the result before granting rewards. Calling `handle.Cancel()` after termination has no effect.

| Result | Trigger |
| --- | --- |
| Completed | Submit after the final revealed page, advancing beyond the last line via Next, an empty sequence, or bubble timer expiry |
| Cancelled | Handle cancellation, controller Cancel or EndDialogue, or bubble Hide |
| Replaced | Another run starts on the same controller |
| Interrupted | Controller disposal, loss of the dialogue view or panel, a dialogue UI reload, bubble disable, reconfiguration or loss of its camera or anchor |

Finishing typing, crossing a page, continuing a wait and receiving a text event do not complete a run. The concrete `Next()` bypasses remaining waits and pages of a line. Offscreen bubbles keep their timers. A bubble can rebuild its visual tree on UI reload. A missing line or destroyed view returns an interrupted handle. Starting after controller disposal throws `ObjectDisposedException`.

**Migration from 0.1.0.** Existing calls can ignore return values. Update custom implementations of `IDialogueSystem` to implement StartLine and return DialogueHandle from StartDialogue. Recompile consumers. Replace method groups bound to void delegates with lambdas that discard the result. The application still owns input, movement, scene lifetime and orchestration.

## Lifecycle (0.3.0)

- A valid start returns a pending handle immediately. Until UI readiness, Submit and Next are ignored. Cancel, replacement and disposal work as usual. There is no timeout. Dispose the owner if a view will never activate.
- Each view has one controller and one active or pending run. Separate views can play independently. The application decides which owners and views survive scene transitions. Unloading the view interrupts its run. A surviving view and controller keep playing.
- Disabling a running view, losing its panel or rebuilding its visual tree interrupts the run. Re-enabling the view permits a fresh start. UI reload does not restore the old session.
- Changes to the text viewport reflow the current line without repeating acknowledged pages, text events or elapsed pauses. An active wait still requires Submit. Explicit page breaks stay separate. If a fully revealed page shrinks into several fragments, Submit steps through them without typing them again. Future lines use the layout available when they start.

## Included behavior

Linear key-based lines; speaker visibility; standard/system presentations; automatic and explicit page breaks; whitespace normalization; rich formatting and named styles; wave, shake, rainbow and bounce effects; typewriter speed scopes, instant scopes, pauses, waits and text events.

The default `standard` presentation types text at the bottom of the screen and shows the speaker. `system` renders immediately at the top and hides the speaker. Unknown presentation IDs fall back to standard. UXML/USS and the default timing/presentation values retain the source configuration.

The view relies on the exact UXML element names and its serialized timing asset. The default panel uses the built-in Unity theme and does not include a custom font. Text effects use `TextElement.PostProcessTextVertices`; UI initialization uses `PanelRenderer.RegisterUIReloadCallback`. These are compatibility-sensitive APIs for the targeted Unity version.

## Extraction status

Source algorithms were preserved; game input and localization boundaries were detached. Extracted scripts/assets have fresh GUIDs, with serialized references remapped inside the package. This is not an automatic migration of existing game scenes or serialized type identities.

See `Documentation~/extraction-v1.md` for source comparison, validation and known behavior differences, and `Documentation~/deferred.md` for deliberately deferred issues. The [original audit](Documentation~/History/init.md) was archived unchanged from `audit.md`. Demo scenes and runtime checks live in the adjacent Sandbox.

## Speech bubbles

Use `DialogueSystem.SpeechBubble`. Add a `SpeechBubbleAnchor` to a world transform and a `SpeechBubbleController` per independent speaker. Assign its anchor, camera, screen-space PanelRenderer and `Runtime/SpeechBubble/SpeechBubbleView.uxml` in the Inspector, or configure it at runtime. The demo uses the existing PanelSettings from `Runtime/Dialogue/UI`.

```csharp
bubble.Configure(anchor, camera, panelRenderer, template);
bubble.Show("[effect=wave]Hello![/effect]", 3f);
```

Pass resolved text directly. A second `Show` replaces the message and resets its timer. The default is 2.5 seconds. Call `Hide()` to dismiss early. The scaled timer continues offscreen. Visible text effects use unscaled time. Disabling the controller removes its visual tree. The application supplies the panel and camera, with Camera.main as a fallback. No dialogue session or input adapter is required.

## Unity Test Framework

The package includes two test assemblies in `Tests/`. To discover them in a Unity project, install Unity Test Framework and include `"testables": ["com.ra1ngo.dialogue-system"]` at the top level of Packages/manifest.json. The adjacent Sandbox already has this configuration.

Run `DialogueSystem.Tests.EditMode` and `DialogueSystem.Tests.PlayMode` in Test Runner. Edit Mode covers markup, command ordering, cadence, presentation defaults and pagination. Play Mode creates a fresh instance of the shipped UI prefab for each test, exercises playback and world anchors, and observes animated glyphs. It uses the Editor AssetDatabase and requires graphics. It does not run in a standalone player. No sample scene or physical input is required.

## Validation

Extraction V1 has passed real Unity 6000.5.6f1 import, prefab/asset checks, 33 Sandbox Play Mode checks and a Windows development build. See `Documentation~/sandbox-v1.md` for results, evidence and remaining limits. The adjacent Sandbox uses `"com.ra1ngo.dialogue-system": "file:../../DialogueSystem"` relative to its `Packages` directory.

## License

BSD Zero Clause License (0BSD). See `LICENSE.md`.

## Development note

DialogueSystem was created with the assistance of ChatGPT by OpenAI through an iterative, human-directed design and development process.
