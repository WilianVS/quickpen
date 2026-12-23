# QuickPen

Lightweight, zero-dependency native Windows WPF screen-drawing overlay built for annotating over any app while recording in OBS.

- **Zero dependencies:** Compiles from a single C# file (`QuickPen.cs`) using Windows' built-in `.NET Framework 4.8` `csc.exe` (~36 KB executable).
- **OBS-ready:** Works seamlessly with OBS **Display Capture**, with a 1-click **OBS Stealth Mode** (`Ctrl+Shift+O`) that hides the floating toolbar from capture (`WDA_EXCLUDEFROMCAPTURE`) while keeping all drawings visible.
- **Click-through passthrough:** Toggle between drawing and clicking apps underneath without losing your annotations.

## Build & Run

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
.\QuickPen.exe
```

## Tools & Features

- **Cursor (Click-Through)**, **Pen**, **Highlighter**, **Arrow**, **Line**, **Rectangle**, **Ellipse**, **Text**, **Object Eraser**
- **8 colors**, **4 preset sizes** + live **mouse-wheel brush resizing** in Draw mode
- Hold **`Shift`** while drawing Arrows/Lines to snap to 45°, or Rectangles/Ellipses for perfect squares/circles
- **Undo / Redo** (including erasures and Clear All)
- **Board mode toggle:** Transparent desktop / Dark Blackboard / Whiteboard
- **Hide / Show ink** without clearing strokes
- **Collapsible & draggable** floating dark-glass toolbar

## Global Hotkeys

| Hotkey | Action |
|---|---|
| `Ctrl+Shift+D` | Toggle **Draw** / **Click-Through** |
| `Ctrl+Shift+P` | Pen |
| `Ctrl+Shift+H` | Highlighter |
| `Ctrl+Shift+A` | Arrow |
| `Ctrl+Shift+R` | Rectangle |
| `Ctrl+Shift+T` | Text (`Enter` commits, `Esc` cancels) |
| `Ctrl+Shift+E` | Eraser (click or drag over strokes) |
| `Ctrl+Shift+Z` | Undo (`Ctrl+Y` redoes while overlay focused) |
| `Ctrl+Shift+C` | Clear all (undoable) |
| `Ctrl+Shift+V` | Hide / Show ink |
| `Ctrl+Shift+O` | Hide / Show toolbar in OBS |
