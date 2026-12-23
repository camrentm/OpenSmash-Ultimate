# Original launcher fonts

The shared canvas pins the open-source font files used by the reference Windows
launcher, so font discovery on another desktop cannot change the layout.

- `Inter-Regular.ttf` and `Inter-Bold.ttf`: Inter 3.012, upstream git revision
  `06b166889`, copyright 2020 The Inter Project Authors. SIL Open Font License 1.1;
  see `../Inter-LICENSE.txt` and https://github.com/rsms/inter.
- `CascadiaMono.ttf`: Cascadia Mono 2102.025, Microsoft Corporation. See the
  accompanying `CascadiaMono-LICENSE.txt`, from upstream release `v2102.25`:
  https://github.com/microsoft/cascadia-code.
- `MPLUS1p-Medium.ttf`, `MPLUS1p-ExtraBold.ttf` and `MPLUS1p-Black.ttf`: M PLUS 1p 1.062,
  copyright 2016 The M+ Project Authors. SIL Open Font License 1.1; see
  `MPLUS1p-OFL.txt`. Text, bold text and names in the launcher's pages use them. Taken
  from the `@fontsource/m-plus-1p` 5.3.1 npm package: its Latin, Cyrillic, Greek and
  Vietnamese parts, unpacked from WOFF2 and joined, without hints and layout tables.
  Medium and ExtraBold have Inter's line height (969 and -242 of 1000).
- Anton and the emblem continue to come from `OpenSmash.Launcher/Assets`.

The other font binaries are unmodified. Inter is used in the mod browser's page and the
text boxes. The copies were matched to their embedded font
version and licensing metadata. The GDI+ renderer is Windows-only; other systems
use Skia with these same fonts and the original drawing coordinates.
