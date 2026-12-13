# Plumb
### Guided perspective correction for Windows x64

Open **Plumb.exe**. No installer, sign-in or Photoshop session is required. The Windows app runs locally. The first launch may take a few seconds while the bundled runtime unpacks.

## Learn on the sample

1. Choose **Try a sample**. Trace the left outer wall of the building from its upper corner toward the bottom. Follow the actual slant.
2. Trace the right outer wall. On release the two walls become vertical. For a photo with only one visible vertical and one horizontal, trace one of each instead.
3. Grab a round dot to refine its position. The 4× loupe shows the image under that point. The photo stays still as you drag and the correction updates on release. Drag the middle of a line to move it.
4. For tighter horizontal alignment, trace the top and bottom edges of a row of windows. Use up to two vertical (pink) and two horizontal (green) guides. A single guide waits for a second reference.
5. Switch between **Original** and **Corrected**. Both views allow editing. If a dot disappears outside the crop, choose its guide in the sidebar and click **A** (start) or **B** (end). The app can switch to Original to reveal it.
6. Choose **Export copy** to save the corrected view, even when Original is displayed. The source path is protected. Export saves pixels only. Guides, grid and settings are excluded.

## Precision controls

| Action | Control |
|---|---|
| Select a dot | Click it, or select a guide and click A or B |
| Move the selected dot | Arrow keys for 1 source pixel, Shift + arrow for 10 |
| Start another guide at a shared corner | Shift + drag |
| Cancel a drag | Esc |
| Remove one guide | Select it and press Delete, or use × in its row |
| Show or hide guides, grid or loupe | V, G or L |
| Zoom near the pointer | Mouse wheel |
| Pan while zoomed | Space + drag or middle mouse drag |
| Fit or actual pixels | Ctrl+0 or Ctrl+1 |
| Undo or redo | Ctrl+Z or Ctrl+Y |
| Open or export | Ctrl+O or Ctrl+S |

**Auto-crop empty edges** enlarges the corrected view to cover the frame, which can crop content. Disable it to keep more of the edges. **Fine adjustments** provides guide strength, vertical and horizontal perspective, rotation, aspect, scale and X/Y offset. Double-click a slider label to reset that setting. Manual scale and offsets can expose empty borders even with auto-crop enabled.

## Photo handling

Open JPEG, PNG, TIFF and BMP files using **Open photo**, drag and drop, or pass a file path as the first argument. Exports keep the oriented pixel dimensions, using 8 bits per channel and bicubic interpolation. PNG and TIFF support transparency. JPEG (quality 96) and BMP fill transparent regions with white. Large files need enough memory for decoding and rendering. Input is limited to 160 megapixels.

The app reads the first frame of a multi-page file and does not preserve metadata, embedded color profiles, layers or editing history. Keep your original for archival use. It implements its own projective correction. Framing and proportions can differ from Camera Raw. Use straight edges that should be parallel or perpendicular in the finished photo. Curved lens distortion requires a separate lens correction tool.

## Building the source

Use the .NET 10 SDK on Windows from the extracted source directory.

```powershell
dotnet build Plumb -c Release
dotnet run --project Checks -c Release
dotnet publish Plumb -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

The check program exercises the guide solver, inverse mapping, crop coverage, portrait orientation, adjustments and image codecs on a synthetic test scene.
