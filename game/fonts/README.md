# Bundled pixel font

`fusion-pixel-12px-proportional-sc-latin.woff2` and
`fusion-pixel-12px-proportional-sc-extra.woff2` are the Latin and CJK subset
files of **Fusion Pixel 12px Proportional SC** by TakWolf.

- Source: https://github.com/TakWolf/fusion-pixel-font
- Fontsource package: https://fontsource.org/fonts/fusion-pixel-12px-proportional-sc
- License: SIL Open Font License 1.1 (see `OFL.txt` in this folder)

The game loads the WOFF2 files straight from disk through `PixelArt.cs`.
If the files are absent, the interface falls back to a system CJK font.
