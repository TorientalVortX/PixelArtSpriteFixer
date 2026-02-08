# Pixel Art Sprite Fixer

A Windows desktop tool that automatically detects and corrects the pixel grid of upscaled or misaligned pixel art sprites, producing clean, snapped output at the original logical resolution.

## Features

- **Automatic grid detection** — analyzes gradient profiles to find the underlying pixel grid, even on sprites with sub-pixel offsets or non-integer scaling.
- **K-means color quantization** — reduces palette noise before grid analysis for more reliable edge detection.
- **Majority-vote resampling** — each output pixel is chosen by the most common color in its source cell, preserving hard edges.
- **Target size override** — optionally specify an exact output resolution instead of relying on auto-detection.
- **Before / After preview** — side-by-side panels with nearest-neighbor zoom, pan, and checkerboard transparency.
- **Drag & drop** — drop an image file directly onto the window to load it.

## Screenshot

> *Add a screenshot here* — drop a PNG into the repo and update the path:
>
> ```
> ![screenshot](screenshot.png)
> ```

## Requirements

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (Windows)

## Build & Run

```bash
dotnet build
dotnet run --project PixelArtSpriteFixer
```

Or open `PixelArtSpriteFixer.sln` in Visual Studio / Rider and press **F5**.

## Usage

1. **Load** an upscaled pixel art image (PNG, BMP, GIF, JPEG, TIFF) via the toolbar button or drag & drop.
2. Adjust settings in the right-hand config panel if needed (palette colors, peak distance, target size, etc.).
3. Click **Process** — the fixed sprite appears in the Result panel.
4. Click **Save Result** to export as PNG.

## Configuration

| Setting | Default | Description |
|---|---|---|
| Palette Colors (K) | 16 | Number of colors for k-means quantization |
| Max K-Means Iter | 15 | Maximum iterations before convergence |
| Peak Distance | 4 | Minimum distance between detected profile peaks |
| Min Cuts / Axis | 4 | Minimum grid lines required per axis |
| Fallback Segments | 64 | Segment count used when no peaks are detected |
| Target Width / Height | Auto | Optional exact output dimensions |

## License

This project is licensed under the [MIT License](LICENSE).
