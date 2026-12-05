# AspectSnap

A lightweight Windows desktop overlay utility for framing and capturing screenshots at a fixed aspect ratio.

## How It Works

1. **Choose an aspect ratio** from the floating control bar (`1:1`, `4:5`, `4:3`, `3:2`, `16:9`, `9:16`, `21:9`, or `Custom` `W:H`).
2. **Position and resize the box**:
   - Drag the **`⠿ AspectSnap`** grip on the floating bar (or hold **Shift + Drag** on any frame border) to move the frame.
   - Drag any of the **4 corners or 4 edges** to resize — the frame stays strictly locked to your chosen aspect ratio.
   - Click the live pixel readout button (e.g., `600 × 600 px`) to set an exact pixel width (`720`, `1080`, `1200`, `1920`, or custom).
3. **Interact freely inside the box**: The interior of the box is completely click-through, so you can drag, scroll, and arrange any window inside the frame.
4. **Capture**: Click **Capture** or press **`Ctrl+Alt+A`** anywhere (even while another window has focus). The overlay hides briefly so only the contents inside the box are captured at exact physical screen resolution.

## Features & Shortcuts

- **Global Capture Hotkey:** `Ctrl + Alt + A` (configurable in `⚙` including `F9`, `Ctrl+Alt+C`, `Alt+Shift+A`, `Ctrl+Shift+F9`, or `Off`)
- **Global Show/Hide Frame Hotkey:** `Ctrl + Alt + H` (configurable in `⚙` including `F8`, `F10`, `Alt+Shift+H`, `Ctrl+Shift+F8`, or `Off`)
- **Minimize to Tray / Exit:** Clicking `✕` minimizes AspectSnap to the system tray; right-click the tray icon and choose **Exit AspectSnap** to quit.
- **Nudge Frame (when bar is focused):** Arrow keys (`1 px`) or `Shift + Arrow keys` (`10 px`)
- **Swap Ratio (`⇄`):** Flip between landscape and portrait orientations
- **Grid:** Toggle rule-of-thirds overlay (click-through)
- **Dim:** Spotlight mode that dims the screen outside the frame (click-through)
- **Lock:** Locks frame position and makes borders click-through so you can't bump the frame
- **Output:** Copies to clipboard and/or auto-saves PNGs to `Pictures\AspectSnap` (configurable in `⚙`)
- **Built-in Annotation Editor (`✎`):** Toggle `✎` on the bar to auto-open after capture, or click **Annotate** on the capture toast. Includes:
  - **Select / Move / Delete (`V`)**, **Freehand Draw (`P`)**, **Highlighter (`H`)**
  - **Line (`L`)**, **Arrow (`A`)**, **Double Arrow (`D`)** *(hold `Shift` to snap 45°)*
  - **Rectangle / Square (`R`)**, **Ellipse / Circle (`O`)** *(hold `Shift` for 1:1)*
  - **Text (`T`)** with optional dark background pill
  - **Step Counter (`N`)** (`1`, `2`, `3`...) & **Blur / Pixelate (`B`)** for redacting sensitive details
  - Full **Undo (`Ctrl+Z`) / Redo (`Ctrl+Y`)**, color palette, stroke sizes (`S/M/L/XL`), zoom, and `Copy (Ctrl+C)` / `Save` / `Save As (Ctrl+S)`.

## Setup & Build (New Machine)

### Prerequisites
- Windows 10 or Windows 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (required only to build from source; no external NuGet packages are needed)

### Build & Run
```powershell
git clone <your-repo-url> AspectSnap
cd AspectSnap
dotnet build -c Release
.\bin\Release\net10.0-windows\AspectSnap.exe
```

### Optional: Publish a Portable Single-File `.exe`
If you want a single standalone executable (with native WPF DLLs bundled inside and compressed) that you can copy to another Windows PC without installing the .NET runtime:
```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o .\publish
```

### User Data Locations
- **Settings:** `%AppData%\AspectSnap\settings.json`
- **Default Captures Folder:** `%UserProfile%\Pictures\AspectSnap` (changeable in `⚙`)

### Project Website (`docs/`)
A static product landing page (with an interactive viewfinder demo) is included in `docs/`:
- Open `docs/index.html` locally in any browser, or
- Enable **GitHub Pages** in your repository settings (**Source: Deploy from a branch → `main` / `/docs`**).

