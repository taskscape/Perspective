# Plumb
### Guided perspective correction for Windows x64

Download the Windows x64 setup executable from the [latest release](https://github.com/taskscape/Perspective/releases/latest). Run it to install Plumb for your Windows account and open it from the Start menu. The desktop shortcut is optional. Run a newer installer to upgrade in place, or remove Plumb through Windows Settings under Installed apps.

The portable **Plumb.exe** also works on its own. Both editions bundle the runtime and run locally without Photoshop. The first launch may take a few seconds while the runtime unpacks.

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

## Building and publishing the installer

On Windows, install the .NET 10 SDK and Inno Setup 6.3 or later. Run the following in PowerShell from the repository root. Supply `-Compiler` with the full path to `ISCC.exe` if it is in a custom location outside PATH.

```powershell
./installer/build-installer.ps1 -Version 1.0.0
```

The script writes the setup executable and a SHA-256 checksum to `installer/Output`. Compare the first field of the checksum file to the output of `Get-FileHash` for the downloaded installer.

The [Windows installer workflow](https://github.com/taskscape/Perspective/actions/workflows/publish-installer.yml) runs for every push to `main` and can also be started manually on that branch. It uses `1.0.<run number>` for the app and installer, runs the checks, verifies installation and removal on a hosted Windows runner, then publishes the installer and checksum as workflow artifacts and as a GitHub release tagged `v1.0.<run number>`. A rerun keeps its original version. The installer is unsigned.
