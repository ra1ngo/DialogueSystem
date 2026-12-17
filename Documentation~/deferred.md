# Deferred after Extraction V1

- External orchestration adapters (including EcaSystems), async/await support and playback queues.
- Optional Unity Localization adapter, localization automation/table generation and locale-refresh behavior.
- Persistent dialogue/view ownership across scenes. Current runs are interrupted on view teardown.
- Dialogue UI reload interrupts playback; viewport resize does not repaginate an existing line.
- `[event]` currently logs through DialogueController; no completion meaning or gameplay dispatch is assigned to it.
- Instant presentation bypasses typewriter commands, including `[wait]` and `[event]`; inline `[instant]` has different semantics. Preserve until explicitly revisited.
- Shared mutable `TextRichEffectRegistry.Default` and extension ownership.
- Null-safety, malformed data and missing keys; no broad defensive-code changes in this extraction.
- Extend the existing Unity Test Framework suites when adding locale refresh or scene ownership.
- Expand coverage beyond the [validated Sandbox demo](sandbox-v1.md). The existing scene uses Sandbox-only keyboard input and in-memory localization.
- Unity version compatibility beyond 6000.5.6f1, especially PanelRenderer and glyph-processing APIs.
- Existing pagination edge cases, including oversized words and one-shot commands near page boundaries, remain unchanged.
- Existing commented legacy code and obsolete serialized timing fields remain unchanged.
