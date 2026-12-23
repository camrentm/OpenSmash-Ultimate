# Original launcher artwork baselines

These PNGs were captured from the original Windows Forms launcher at
1440×810 before that implementation was removed. They are launcher artwork,
not game screenshots or game-derived content. The original source was rendered
offscreen, with animation clocks and particle seed fixed; no game or installer
was started. The reference harness previously compared these states to the shared
launcher with zero differing pixels.

`ReferenceImages.cs` compares the shared launcher's current output against these
preserved images on Windows. Only live elapsed-clock text in the build view is
masked, with the same rectangles as the retired reference harness. All other original pixels
remain compared, except where a comment there says what changed. Portable Skia
checks still render all states, but do not claim pixel equivalence to GDI+.

Keep the baselines unchanged when editing the launcher. Changes require deliberate
visual review; do not regenerate expected images from the implementation under test.

**Exception, 2026-12: the settings pages.** Settings no longer looks like the
original launcher: its tabs are a list at the left, its rows and controls are drawn in
the body font on a plain background. Their references (`settings`, `settings-graphics`,
`settings-online`, `settings-controllers`, `settings-update`, `settings-storage`,
`settings-dropdown`) are gone, and the pages are not compared pixel by pixel. What they
hold is checked by `SettingsChecks.cs` (the list, the rows and the cards at four window
sizes) and `tests/test_setting_catalog.py` (the wording). New references can be rendered on
Windows (`OPENSMASH_TEST_SCREENSHOT` set) once a person has looked the new pages over. The
other references are still the original launcher's.
