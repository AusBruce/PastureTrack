# PastureTrack – Accessibility and responsive layout

Evidence for NFR-002 and NFR-006 (PT-026). The target is WCAG 2.2 AA for core tasks. **Full conformance is not claimed:** automated scans find only some kinds of problem, and the manual checks below that need a person or a device have not been done.

## Automated checks

`frontend/e2e/journeys/accessibility.spec.ts`, run with the other browser tests:

| Check | Scope |
| --- | --- |
| axe-core, every default rule plus `target-size`; any violation fails | 26 addresses at 1440, 1280, 768, 390, 360 and 320 px |
| No sideways scrolling of the page or its content area | The same addresses and widths |
| Form errors shown and scanned | Register animal, new paddock, thresholds |
| Lost connection shown and scanned | Dashboard at 1280 and 320 px |
| Dialogs at 320 px: fit, focus held, Escape closes, focus returns | Archive animal, acknowledge alert |
| Skip link, menu drawer by keyboard | Application shell |
| One toolbar row while live and while reconnecting, at 390, 360 and 320 px | Application shell |

No rule is disabled. Other journeys cover the keyboard routes: a paddock created, edited and retired from coordinate fields alone, and animals found through the list beside the map.

Found and fixed in PT-026:

- The toolbar wrapped to a second row at 320 px, and at up to 390 px while the status read **Reconnecting** (first seen when CI's Linux fonts ran slightly wider). The brand is smaller below 360 px, and its name now gives way to the status labels where there is no room; the mark and the accessible name remain.
- An intermittent test failure around Escape closing the menu drawer was a race in the test, not in the application: the drawer had not yet taken focus. The test now waits for it.

Already in place and unchanged: a skip link, focus moving to the page heading region on navigation, reduced-motion styles, stale positions shown by shape and words as well as colour, and text alternatives to every map task.

## Manual checks

Done, in desktop Chrome 159 on macOS 26:

- Tabbing through the livestock list, farm map, new paddock and alert pages: 40 stops each, each with a visible focus indicator.
- Looking at screenshots of focused states on the map and alert pages.

**Not done.** Check these before describing the application as accessible:

- [ ] VoiceOver with Safari: headings and landmarks read in a sensible order; tables announce their headers.
- [ ] VoiceOver: a new alert, a lost connection and a saved form are each announced once, without flooding.
- [ ] VoiceOver: drawing a boundary with the coordinate fields is understandable without the map.
- [ ] Keyboard only, in Safari and Firefox: register, assign a collar, move animals, acknowledge.
- [ ] A physical phone: touch targets, map pinch and drag, dragging a paddock point, on-screen keyboard over forms.
- [ ] Browser zoom at 200% and 400%, and larger system text.
- [ ] Windows high contrast mode.
- [ ] Reduced motion turned on: drawer and dialogs.
