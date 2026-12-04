# Trading Workspace for Windows

Native C# / WPF desktop app with SQLite storage and JSON preferences.

Download the EXE from Releases, run it, then copy the pairing key from Settings into the companion Chrome extension. Existing databases remain in %LOCALAPPDATA%/TradingWorkspace.

Notes offers a rich document editor with headings, fonts, emphasis, lists, alignment, tables, image insertion, capture, and Print/PDF. Capture inserts the image into the note and saves it to Saved Img. Use Save or Ctrl+S. Leaving a note saves edits.

Themes follow the supplied cream/orange and warm dark palette. Bricolage Grotesque, Inter and JetBrains Mono are bundled under the licenses in Fonts.

Chat imports preserve readable text, tables, code, quiz labels and supported image/diagram snapshots. Dynamic widgets are stored as static content where readable. Protected or inaccessible content may require opening the source chat.

Build using the .NET 10 SDK on Windows:

```powershell
dotnet publish TradingWorkspace.csproj -c Release -r win-x64 --self-contained true -o publish
.\publish\TradingWorkspace.exe --smoke-test
```

The workflow verifies document image/table persistence, SQLite storage, both themes and all implemented pages on Windows. A nonzero smoke-test exit writes details to the temporary directory. The distributed EXE contains the .NET runtime and native DLLs and extracts them on launch. Windows x64 is supported.
