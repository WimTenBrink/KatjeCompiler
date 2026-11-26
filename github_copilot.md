# GitHub Copilot Instructions: .NET 10 & C# 14 WinForms MDI Architecture

**Target Environment:** Visual Studio 2026, .NET 10, C# 14, Windows Forms (WinForms)  
**Company / Organization:** Knowledge And Technology Joyfully Engaged (Katje)  
**Architecture Paradigm:** Strict Non-Modal Multiple Document Interface (MDI)

**WinForms application base:** Use `Browser/Browser.csproj` as the starting project file for every new WinForms application in this solution. Copy it into the new application folder, then update the application identity, icon, references, documentation links, and publish script. Reuse shared libraries and keep product-specific behavior in the new app.

---

## 1. Core Technology Stack & Language Standards

* **Framework & Language:** Target `net10.0-windows` with `<UseWindowsForms>true</UseWindowsForms>`, `<Nullable>enable</Nullable>`, and `<ImplicitUsings>enable</ImplicitUsings>`.
* **C# 14 Idioms:** Utilize modern C# 14 features including primary constructors for services/forms where clean, collection expressions, `field`-backed properties for UI state binding/invalidation, `Span<T>`/`ReadOnlySpan<T>` for telemetry parsing, and pattern matching.
* **High DPI & Modern Rendering:** Enable `ApplicationConfiguration.Initialize()` with `PerMonitorV2` DPI awareness. Avoid hardcoded pixel coordinates for dynamic layouts; rely on `Dock`, `Anchor`, `TableLayoutPanel`, and `FlowLayoutPanel`.
* **Asynchronous UI and background actions (hard requirement):** Never block the UI thread. Every user-triggered action that performs database, filesystem, network, AI, parsing, indexing, validation, or other substantive work must be represented in the shared **All Tasks** queue and executed by its background worker/processor, with cancellation and useful progress where applicable. Keep only control reads/writes, layout, and other strictly UI-related work on the WinForms thread. Do not execute substantive work synchronously in event handlers, and do not call `.Wait()`, `.Result`, or equivalent blocking waits on the UI thread. All I/O, telemetry polling, and settings persistence must use `async`/`await` with `CancellationToken` support tied to the form's lifecycle (`FormClosing`).
* **Multiline text controls:** Enable word wrap for every `TextBox` or `RichTextBox` that displays or accepts more than one line; do not disable wrapping for multiline content.
* **Reuse project:** If the project Browser.csproj is available, use it as a starting point for new WinForms applications.

### 1.0 KatjeCompiler Core architecture
* Keep the three repositories checked out as siblings: `C:\Projects\FacePage` (`FacePage.slnx`) owns the other applications, `C:\Projects\KatjeCompiler` (`KatjeCompiler.slnx`) owns BasicStudio and its language/runtime cores, and `C:\Projects\KatjeShared` (`KatjeShared.slnx`) owns shared class libraries.
* KatjeCompiler uses `https://gitrepos.org/katje/KatjeCompiler.git`; shared libraries use `https://gitrepos.org/katje/KatjeShared.git`. Both consumer solutions include project references to the same KatjeShared checkout. Do not copy shared project source into either consumer repository; document the sibling-checkout prerequisite for builds.
* Group language Core projects under the solution folder `/Core/Language/` and runtime Core projects under `/Core/Runtime/`; keep their established project paths and do not mix the two groups.
* `LanguageCore` is the merged language-contract and registry library. It must not reference individual language implementation projects. Individual `ILanguageCore` implementations remain in separate assemblies and reference `LanguageCore`.
* `RuntimeCore` is the merged runtime-contract and composer library. It must not reference individual runtime implementation projects. Individual `IRuntimeCore` implementations remain in separate assemblies and reference `RuntimeCore`.
* Do not add separate `LanguageCore.Abstractions` or `RuntimeCore.Abstractions` projects. Merge contracts, definitions, and composition/registry behavior into `LanguageCore` and `RuntimeCore` respectively.
* Every `ILanguageCore` implementation must expose `SupportedRuntimeCoreIds`. Project Setup and project validation must use that language-owned list as the runtime allowlist; a Runtime Core's inverse `SupportedLanguageIds` may remain as documentary metadata but must not be the sole source of filtering.
* Every `IRuntimeCore` implementation must be in one dedicated assembly/project under `Core/Runtime/`; projects with multiple runtime implementations are not allowed.
* Each runtime implementation exposes `IRuntimeCore.LanguageBindings` as a dictionary keyed by language ID, with a binding factory method as each value. Define a language-specific `FeatureBinding` method for every supported language; the keys must exactly match `RuntimeCoreDefinition.SupportedLanguageIds`. Do not infer bindings from API names or use a shared runtime catalog.
* Each language feature binding has separate method and data-type dictionaries keyed by source name. Method values describe overloads, parameter names/types/optionality, optional return types, descriptions, generated-C names, and a C-emission delegate; data-type values describe the source type, generated-C type/declaration, and an emission delegate. Keep all runtime-specific mapping and emission logic in its owning Runtime Core.
* `IRuntimeCore.GenerateC` accepts the selected language and the used feature names, emits only requested methods/types, and emits each generated-C method at most once per generation session. Include only required helper dependencies; never compose every function from a runtime source template.
* Runtime and language cores remain self-contained assemblies with no implementation-to-implementation dependencies. For now, `CompilerCore` references and registers the available core assemblies; preserve this boundary so folder-based discovery can be added without changing core contracts.
* Language implementation projects may reference only `LanguageCore` and `Katje.Dependencies`; runtime implementation projects may reference only `RuntimeCore` and `Katje.Dependencies`.
* `CompilerCore.RuntimeLanguageBindings` and `RuntimeCoreDefinition.LanguageBindings` expose resolved feature metadata to IDE/tooling consumers. Setup must intersect the language Core's runtime allowlist with the runtime's language-binding keys and show only usable runtimes.
* Language implementation projects may depend only on `LanguageCore` and `Katje.Dependencies` (plus embedded project data such as manuals/specifications). Runtime implementation projects may depend only on `RuntimeCore` and `Katje.Dependencies`. Do not introduce implementation-to-implementation project references or separate abstraction assemblies. A project must contain no more than one derived `IRuntimeCore` implementation unless that exception is explicitly approved.
* Each language/runtime combination must be documented in `Core/RuntimeCore/README.md` with: support status, native language functions/procedures, added types/records, invocation syntax, ownership/buffer rules, and any excluded or C-only APIs.
* The Runtime README is the authoritative compatibility matrix. Update it whenever a language or runtime binding changes.
 Copy it into the new application folder, then update the application identity, icon, references, documentation links, and publish script. Reuse shared libraries and keep product-specific behavior in the new app.

### 1.1 Logging & Telemetry
* Use SeriLog to log as much as possible, especially any actions that are done. Use proper log levels for this.
* In the settings, the user can select the desired log level to make sure what gets logged. The default is 'Debug' meaning all log messages are logged. The user can select 'Information', 'Warning', 'Error' or 'Fatal' to reduce the amount of logging.
* In the application we need a Log document that shows the last 200 log entries, with the newest on top. The log document must have a filter row to filter the log entries by log level, date/time, and message content. The log document must have a context menu to clear the log, export the log to CSV, Excel, or PDF, and copy the selected log entry to the clipboard. Opening a log item should display the log entry with full details, like an exception.

### 1.2 Publishing and Deployment

All projects need a publish script that builds the project and publishes it directly to the Program Files folder in the subfolder "Katje\{ProjectName}". The publish script should also be added to the C:\Projects\FacePage\Publish.ps1 file so that it can be run from there. The publish script should also create a log file of the publish process and place it in the C:\Projects\FacePage\PublishLogs folder. 
All projects need a ReadMe.md file that describes what the application does and what it was made for. They should also update C:\Projects\FacePage\ReadMe.md with a description and purpose of the project. This applies to all projects!
For applications, add a Manual.md file that describes how to use the application. The Manual.md file should also be displayed in the application when the user clicks on the "Help" menu item. The Manual.md 

### 1.3 Application icons

All projects need an appicon.ico that will be visible in the Windows Explorer, the Taskbar and on it's windows. This icon should be related to the purpose of the application.
For menu items and toolbars, the application also needs additional icons to decorate them to make clear what they are for.
In all tree views, each node needs an icon displaying the type of node or the status of the node.
In all grids, each row needs to start with a status icon or type indicator.

---

## 2. File System, Storage & Application Branding

### 2.1 Storage Locations
* **Configuration & Sensitive Data:** Store all application settings, window states, document preferences, and encrypted/sensitive data in:
  `%AppData%\Katje\{ProjectName}\` (resolved via `Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)`).
* **Credential preflight and migration:** Before opening an authenticated mailbox or enabling an SMTP send, check that the required credential is available. If absent or undecryptable, guide the user directly to the owning account's credential editor and explain how to restore it; do not let an expected missing-credential condition reach a generic exception dialog. Migrate encrypted credentials only when the legacy format and protection scope are known and successfully decrypted for the current Windows user. Never treat ciphertext as plaintext, guess a key/entropy scheme, or silently report migration as successful: count and surface unavailable credentials without logging account addresses or secret material.
* **User/Application Data:** Store operational data, logs, exports, and databases in a user-configurable Data Folder (defaulting to `%LocalAppData%\Katje\{ProjectName}\Data` or `%UserProfile%\Documents\Katje\{ProjectName}`), configurable via the **Settings Document**.
* **Serialization:** Use `System.Text.Json` with source generation (`JsonSerializerContext`) for fast, reflection-free serialization of settings and state files.

### 2.2 Application Icon
* Every project **must** define `<ApplicationIcon>Resources\appicon.ico</ApplicationIcon>` in the `.csproj` file.
* Assign this exact icon (`appicon.ico`) to the Main MDI Parent Form (`this.Icon`) and ensure it renders cleanly in the Windows Taskbar, Alt+Tab switcher, and Windows Explorer.

---

## 3. Main MDI Parent Window Architecture

The main application entry point must be a dedicated `MainMdiForm` (`IsMdiContainer = true`).

### 3.1 Window State & Geometry Persistence
* On `FormClosing`, save the main window's `WindowState` (`Normal`, `Maximized`), `Location` (`X`, `Y`), and `Size` (`Width`, `Height`) to `%AppData%\Katje\{ProjectName}\window-state.json`.
* **Multi-Monitor Validation:** On startup (`Load`), restore the exact `Location` and `Size`, **provided** the bounding rectangle intersects with at least one active screen (`Screen.AllScreens`). If the saved monitor was disconnected, center the form on `Screen.PrimaryScreen`.

### 3.2 Menu Bar (`MenuStrip`) & Toolbar (`ToolStrip`)
* **Required top-level menus:** `&File`, `&Edit`, `&View`, `&Tools`, `&Window`, and `&Help`. Add clearly named product/domain menus (for example, `Browser`, `Workspace`, or `AI`) when they represent a major feature area; do not hide core application commands inside a domain menu.
* **Minimum command set:** Provide the applicable commands below in the stated menu, using standard labels and shortcuts. Disable commands that are not valid for the active document rather than presenting success-shaped behavior.
  * **File:** New/open (including the application's primary data/document type), Save/Save As when supported, Print and Printer Setup when supported, Close Document, and Exit. Keep import/export beside the relevant file/data workflow when applicable.
  * **Edit:** Undo/Redo when supported, Cut/Copy/Paste where applicable, Select All, and Find/Search when the active document supports it. Context-sensitive actions may also appear in document menus.
  * **View:** Show/hide the toolbar and status bar, refresh/reload where applicable, and document zoom or presentation options when supported.
  * **Tools:** Settings; System Information & Application Diagnostics; Application Log; and the shared All Tasks document when the app performs background work. Include AI Providers & Models when AI is used. Place product-specific utilities in this menu or a clearly named domain menu.
  * **Window:** Set `MenuStrip.MdiWindowListItem` to this menu so open MDI documents are listed and the active one is indicated. Include Cascade (`LayoutMdi(MdiLayout.Cascade)`), Tile Horizontal, Tile Vertical, Arrange Icons, Close Active Document, and Close All Documents.
  * **Help:** Open the application Manual in an MDI document and provide About/application-purpose information. Keep diagnostics/help links discoverable here where appropriate.
* **Toolbar:** Dock a `ToolStrip` directly beneath the `MenuStrip`, with clearly recognizable high-DPI icons and tooltips for frequent actions. At minimum, expose the primary new/open action, save when supported, Settings, System Information & Application Diagnostics, and common Window layout actions. Toolbar commands must invoke the same implementation as their menu counterparts; do not add redundant controls for rare commands.
* **Discoverability and consistency:** Frequently used domain actions should appear in both the menu hierarchy and toolbar when useful. Use icons alongside readable text or accessible names; icons alone are insufficient. Preserve menu labels, enabled state, and behavior as MDI documents activate or close.

### 3.3 Main Application Status Bar (`StatusStrip`)
Dock a `StatusStrip` to the bottom of `MainMdiForm` containing the following distinct panels (from left to right):
1. **Dynamic Status Message Panel (`Spring = true`, single-line):**
   * Displays single-line operational messages (`TextAlign = ContentAlignment.MiddleLeft`, ellipsis trimming if overflowing).
   * **30-Second Auto-Revert Rule:** Any transient status message displayed here must trigger a `System.Windows.Forms.Timer` (interval: `30,000 ms`). When the timer elapses, it must automatically revert the text to the default idle status message (e.g., `"Ready"`). Subsequent messages reset the 30-second timer.
2. **Performance Telemetry Panels:**
   * **CPU Usage:** Real-time CPU utilization percentage for the application/system (e.g., `CPU: 14%`).
   * **Network Usage:** Real-time throughput (Send/Receive KB/s or MB/s) on the primary active network interface (`NetworkInterface`).
3. **Keyboard Lock Indicators:**
   * Three compact panels indicating live states of `Control.IsKeyLocked(Keys.CapsLock)`, `Control.IsKeyLocked(Keys.NumLock)`, and `Control.IsKeyLocked(Keys.Scroll)` (e.g., `CAPS`, `NUM`, `SCRL`—rendered in bold/active text when ON, muted/grayed when OFF).
4. **Copyright Notice Panel (Far Right):**
   * Displays: `© {DateTime.Now.Year} Knowledge And Technology Joyfully Engaged (Katje)`

### 3.4 Default document types.

Each application should have a default document type to display various file types. Each document will be optimized to display it in a user-friendly way. The default document types are:
* TextDocumentForm - for text files, CSV files, and other text-based files. CSV files would be displayed as grids. Text files just as plain text. Other text-based files would be displayed as plain text.
* JSONDocumentForm - for JSON files. JSON files would be displayed as a tree view with the ability to expand and collapse nodes. JSON files would also be displayed as plain text. The tree field only shows fields. A textbox on the right side of the document shows the value of the selected field. The user can edit the value and save it back to the JSON file.
* ImageDocumentForm - for image files like PNG, JPG, BMP, GIF, and other image types. The image would be displayed in the center of the document with the ability to zoom in and out using the scroll wheel or CTRL+ and CTRL-. The user is also able to pan and scroll the image using the mouse. The user can also rotate the image using the CTRL-left and CTRL-right arrow keys. The user can also reset the image to its original orientation and zoom using the R key. The user can also save the image as a different file type using the Save As button in the toolbar.
* AudioDocumentForm - for audio files like MP3, WAV, FLAC, and other audio files. Do not auto-play these files but add a timeline for the user to select a starting point and play/pause buttons. The user can also adjust the volume using the mouse wheel or the CTRL+ and CTRL- keys. The user can also save the audio file as a different file type using the Save As button in the toolbar.
* VideoDocumentForm - for video files like MP4, AVI, MKV, and other video files. Do not auto-play these files but add a timeline for the user to select a starting point and play/pause buttons. The user can also adjust the volume using the mouse wheel or the CTRL+ and CTRL- keys. The user can also save the video file as a different file type using the Save As button in the toolbar.
* PdfDocumentForm - for PDF files. Use a WebView2 control for this. The PDF would be displayed in the center of the document with the ability to zoom in and out using the scroll wheel or CTRL+ and CTRL-. The user is also able to pan and scroll the PDF using the mouse. The user can also navigate between pages using the page up/down keys or the mouse wheel.
* SpreadsheetDocumentForm - for Excel files like XLSX, XLS, and other spreadsheet files.
* DatabaseDocumentForm - for database files like SQLite, Access, and other database files.
* WebDocumentForm - for HTML, CSS, JS, and other web files.
* WebBrowserDocumentForm - for websites. Use a WebView2 control for this. This needs a special 'Browser' menu which will list various browser sessions that have been used before and an 'All sessions' document allowing CRUD on all sessions. We will keep track of the browser history and allow the user to navigate back and forward through the history. The user can also clear the history by clicking the 'Clear History' button. The user can also export the history to a CSV file by clicking the 'Export History' button. The user can also import the history from a CSV file by clicking the 'Import History' button. This document should behave like a normal web browser. This means it also has a favorites bar and a favorites menu. The user can add a favorite by clicking the 'Add Favorite' button. The user can also delete a favorite by clicking the 'Delete Favorite' button. The user can also rename a favorite by clicking the 'Rename Favorite' button. The user can also export the favorites to a CSV file by clicking the 'Export Favorites' button. The user can also import the favorites from a CSV file by clicking the 'Import Favorites' button. These favorites will be visible to all browser sessions.
* WebSessionsDocumentForm - for managing the sessions of the web browser document. This document will display the sessions in a grid with the ability to add, edit, delete, and export/import sessions. Each session will be given an unique ID and name which will be linked to a folder in the data folder. The web data from this session, like cookies, is stored inside this folder. Thus, browser documents from the same session share the same data. The user can provide the default home page for each session, which will be visible in the grid. The user can also create new sessions by clicking the 'New Session' button. The user can also delete a session by clicking the 'Delete Session' button. The user can also rename a session by clicking the 'Rename Session' button. These sessions will be visible to all browser sessions.
* WebFavoritesDocumentForm - for managing the favorites of the web browser document. This document will display the favorites in a grid with the ability to add, edit, delete, and export/import favorites. Favorites can be divided into groups, and the favorites bar will display these groups as pulldown buttons. The user can also create new groups by clicking the 'New Group' button. The user can also delete a group by clicking the 'Delete Group' button. The user can also rename a group by clicking the 'Rename Group' button. These groups will be visible to all browser sessions.
* OtherDocumentForm - for other file types that don't fit into the above categories. This document will display the file in a hex editor view.

### 3.5 Rules for the WebView control

When we use the WebView2 control, we need to make sure that we use the latest version of the WebView2 runtime. We also need to make sure that we use the latest version of the WebView2 SDK. We also need to make sure that we use the latest version of the WebView2 NuGet package. We also need to make sure that we use the latest version of the WebView2 control.
Each Webview will be linked to a session, and this session handles the storage of cookies and other browser data in it's own folder.
We will need to track the browser history also so we can go back and forth and show the history.
Each WebView needs to look for cookies and trackers and maintain a list of these, plus any domain used by the WebView. Separate documents will be used to display and manage these all per session on tabs in the session document for a session. In one tab we will display the cookies, in another tab we will display the trackers, and in another tab we will display the domains. The user can delete cookies, trackers, and domains from these documents. In the domains overview, we need a 'Block' option to block those domains from being used from any WebView, so we can prevent data leaking to bad operators.
If the application uses Providers.AI then the Session document we will also have a tab to analyze the trackers, cookies and domains from the session. The AI is to make a report on the session and provide a risk assessment of the session. The AI will also provide recommendations on how to improve the security and privacy of the session. The AI will also provide a summary of the session, including the number of cookies, trackers, and domains used in the session. This should mention the organization or site related to the cookie, tracker or domain and DNS information for each domain. I need company details when available to identify the involved parties. 
For all WebViews, when a site wants to send notifications or do other things that need user interaction, use a dialog box for this so the user can allow or block it. For example, when the site tries to push notifications, ask the user.

### 3.5 Rules for resizeable panels

For every resizable `SplitContainer` or pane, calculate its available client width/height after the handle and layout are established. Set panel minimums only when their combined minimums fit; clamp `SplitterDistance` to the valid range on initial display and every resize, using 10% of the available dimension as the narrow-layout fallback. Do not rely on catching `InvalidOperationException` after assigning an invalid distance; prevent invalid assignments. Persist each user-resized panel dimension and restore it only after validating it against the current client size. Splitter sizing failures are layout conditions to handle locally, never user-facing exception reports.


---

## 4. Strict Non-Modal MDI Document Rules

### 4.1 Zero Modal Dialogs Mandate
* **CRITICAL RULE:** **Never** call `.ShowDialog()`, `MessageBox.Show()`, `OpenFileDialog.ShowDialog()`, or any blocking modal dialog anywhere in the codebase.
* Every user interaction, prompt, configuration screen, file picker, alert, and error report **must** be implemented as a non-modal MDI child form (`childForm.MdiParent = mainMdiForm; childForm.Show();`).
* If an operation requires user input before continuing a workflow, pass an `Action<TResult>` callback or `TaskCompletionSource<TResult>` into the non-modal MDI document so the rest of the MDI workspace remains completely interactive and unblocked.

### 4.2 Base MDI Document Layout (`BaseMdiDocumentForm`)
All MDI child forms must inherit from a standardized `BaseMdiDocumentForm` that enforces a strict, uniform structural anatomy:

```text
+-----------------------------------------------------------------------+
| HEADER PANEL (Full Width, Fixed Height)                               |
| [Tab 1 Btn]  [Tab 2 Btn]  [Tab 3 Btn]                 [About Doc Btn] |
+---------------+---------------------------------------+---------------+
| LEFT          | CENTER CONTENT AREA                   | RIGHT         |
| SIDE-PANEL    | (Headerless TabControl)               | SIDE-PANEL    |
| (Optional)    |                                       | (Optional)    |
|               | [Active TabPage Content]              |               |
| Fixed 18%     |                                       | Fixed 18%     |
| of Doc Width  |                                       | of Doc Width  |
+---------------+---------------------------------------+---------------+
| FOOTER PANEL (Full Width, Fixed Height) - Document Status Information |
+-----------------------------------------------------------------------+
```

1. **Header Panel (`Panel`, `Dock = DockStyle.Top`):**
   * Spans 100% of the document width.
   * Contains navigation toggle buttons/pills corresponding 1-to-1 with the pages in the central `TabControl`.
   * Visually highlights the currently active tab button.
2. **Footer Panel (`Panel`, `Dock = DockStyle.Bottom`):**
   * Spans 100% of the document width.
   * Displays document-specific status text, validation warnings, record counts, or save states.
3. **Left & Right Side-Panels (`Panel`, `Dock = DockStyle.Left` / `Dock = DockStyle.Right`):**
   * Optional per document type (enabled via boolean properties `HasLeftPanel` and `HasRightPanel`).
   * **Proportional Fixed-Width Rule:** Whenever enabled, each active side-panel must maintain a strict width equal to **18%** (`0.18`) of the document's current `ClientSize.Width` (yielding a balanced ~18% / 64% / 18% split when both are active, or 18% / 82% when one is active).
   * Hook into the document's `Resize` / `SizeChanged` event to recalculate `sidePanel.Width = (int)Math.Round(this.ClientSize.Width * 0.18);` smoothly without splitter drift.
4. **Headerless Multi-Tabbed Workspace (`TabControl`, `Dock = DockStyle.Fill`):**
   * **Hidden Native Tabs:** Native WinForms tab headers must **always be hidden**. Achieve this by subclassing `TabControl` (e.g., `HeaderlessTabControl`) and intercepting `WndProc` for `TCM_ADJUSTRECT` (`0x1328`) to eliminate the tab strip area and borders completely.
   * Tab switching occurs exclusively via the buttons in the Header Panel.
5. **Mandatory Final "About / Documentation" Tab:**
   * **Every** MDI document type must automatically append a final `TabPage` (and corresponding right-aligned header button, e.g., `"Overview"` or `"About"`) that clearly explains:
     * What the document is for.
     * How to use its controls and side-panels.
     * What settings it persists.

### 4.3 Per-Document-Type State Persistence
* Each document class must define a strongly-typed settings model (e.g., `DocumentTypeSettings`) saved under `%AppData%\Katje\{ProjectName}\Documents\{DocumentTypeName}.json`.
* Persisted properties must include: last active tab index, default size when opened in `Normal` state, side-panel visibility/collapsed preferences, and document-specific filter/view states.

---

## 5. Required Built-In System Documents

Every generated application must include three foundational non-modal MDI documents accessible from the main Menu/Toolbar (and triggered automatically where applicable):

### 5.1 Shared System Information & Application Diagnostics Document (`SystemInformationDocumentForm`)
A multi-tabbed diagnostic document modeled after Windows Task Manager, implemented once in `Desktop.WinForms` and exposed from every application's menu and toolbar:
* **Tab 1 — System information:** Computer/hardware identity, OS, installed memory, application identity/version, process ID/start time, and current managed-heap summary.
* **Tab 2 — CPU:** Live application CPU normalized to total machine capacity plus system utilization charts for each logical processor.
* **Tab 3 — Networks:** Per-adapter status, addresses, cumulative send/receive counters, live traffic rates, and history graphs.
* **Disk usage and memory:** Application process I/O/read-write history, volume capacity/free-space grid, application working set/private/virtual memory, and system physical/page-file usage.
* **Running processes:** System-wide process list with PID, CPU, working set, thread count, priority, status highlighting, and a live aggregate CPU graph. Mark inaccessible or short-lived processes as unavailable in the summary rather than implying complete visibility.
* **Garbage collector:** Application-process heap, fragmentation, total allocation, allocation-rate graph, generation collection counts, latency mode, and server-GC status.
* **Additional tabs:** Operating system, displays, runtime/process, and storage details. Keep scope explicit: network and core utilization are system-wide; application CPU and process I/O/GC are process-specific. Document OS/API limitations instead of implying unsupported per-process physical-disk attribution.
* Capture counters off the UI thread, marshal bounded updates back to the UI, preserve readable/sortable grids with status highlights, and dispose timers and process resources when the document closes.

### 5.2 Application Settings Document (`SettingsDocumentForm`)
A single-instance MDI document (focuses existing window if already open) for configuring global application behavior:
* **Tab 1 — General & Storage:**
  * **Data Folder Path:** TextBox + non-modal folder browser trigger, allowing the user to set where application data is stored (validates write permissions immediately).
  * Startup behavior (e.g., restore open documents, confirm on exit).
* **Tab 2 — Appearance & Workspace:** Default MDI window layout preferences, status bar telemetry polling rate (e.g., 500ms–5000ms), and theme/accent options.
* **Tab 3 — Security & Sensitive Data:** Management of sensitive credentials/API keys stored via Windows DPAPI (`ProtectedData.Protect` with `DataProtectionScope.CurrentUser`) inside `%AppData%\Katje\{ProjectName}\`.
* **Tab 4 — About Settings:** Explains where configuration files live and how changes are applied.
* **Footer Actions:** Non-modal `Apply`, `Save`, and `Reset to Defaults` buttons in the document footer.

### 5.3 Global Exception Document (`ExceptionDocumentForm`)
Wire up `Application.ThreadException`, `AppDomain.CurrentDomain.UnhandledException`, and `TaskScheduler.UnobservedTaskException` (with `Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException)`) to route all errors into a non-modal `ExceptionDocumentForm`.

* **Layout & Content:**
  * **Top Section:** Displays the human-readable **Action** that was being attempted when the failure occurred (e.g., `"Saving workspace configuration"`), followed immediately by the primary **Exception Message** (`ex.Message`).
  * **Main Panel:** A scrollable, read-only monospace `TextBox` / `RichTextBox` (`Dock = DockStyle.Fill`) displaying the full exception details (`ex.ToString()`, including inner exceptions, stack trace, and environment metadata).
  * **Bottom Action Bar (Footer / Button Strip):**
    * **Bottom-Left:** **`Copy`** button — Copies a formatted report containing the timestamp, the attempted Action, and the full Exception stack trace to `Clipboard.SetText(...)`, updating the document footer to `"Exception details copied to clipboard."`
    * **Bottom-Right:** Three distinct action buttons:
      1. **`Retry`**: Invokes the captured `Func<Task>` / `Action` retry delegate that caused the error and closes the Exception document if successful. (Disabled if no retry delegate was supplied).
      2. **`Continue`**: Closes the Exception document and allows the user to continue working in the MDI workspace.
      3. **`Quit`**: Initiates a graceful shutdown of the main MDI application (`MainMdiForm.Close()`), ensuring window geometry and open settings are flushed safely.
  * **Last Tab:** Standard explanation tab describing error recovery options (`Retry`, `Continue`, `Quit`).

### 5.4 Rules for all grids.
All grids used must have column headers. Clicking a header will sort the grid by that column. A second click will reverse the sort order. Grids must support multi-column sorting with Shift+Click. Grids must support filtering via a filter row or a filter panel. Grids must support exporting to CSV, Excel, and PDF. Grids must support printing.
Each grid has a context menu with options to add, edit, delete, and refresh items. Grids must support keyboard navigation and accessibility features.
Each grid has an icon in the first column that displays the type of item in that row. Grids must support grouping by one or more columns. Grids must support column resizing and reordering. Grids must support row selection and multi-row selection. Grids must support virtual mode for large datasets. Grids must support custom cell rendering and formatting. Grids must support inline editing of cells. Grids must support validation of cell values. Grids must support undo and redo of edits. Grids must support copy and paste of cell values. Grids must support drag and drop of rows. Grids must support context-sensitive help for each column.
All grids will allow items to be added or opened in a related Item document. To open an item, the user can use the 'Insert' key or the context menu. To edit an item, the user can use the 'Enter' key or the context menu. To delete an item, the user can use the 'Delete' key or the context menu. To refresh the grid, the user can use the 'F5' key or the context menu.
In grids, text is left-aligned, numbers are right-aligned, and dates are center-aligned. Split date/time fields into a date and time column. Grids must support localization and internationalization. Grids must support theming and styling. Grids must support accessibility features such as screen readers and keyboard navigation. Grids must support high-DPI displays. Grids must support touch input. Grids must support printing and exporting to various formats. Grids must support custom cell editors and renderers. Grids must support data binding to various data sources. Grids must support virtual scrolling for large datasets. Grids must support grouping and aggregation of data. Grids must support filtering and searching of data. Grids must support sorting of data by multiple columns. Grids must support pagination of data for large datasets.
In grids, use light colors for highlighting selected rows odd/even rows or rows that are in the same group.

### 5.4 Application background and branding
The main MDI form must have a custom background image or color that reflects the application's branding. The user can set the background in the settings document by selecting a PNG or JPG file. The background image must scale to fit the MDI client area while maintaining its aspect ratio. The background image must not interfere with the visibility of MDI child windows or controls. The background image must be rendered with high quality and without flickering. The background image must be updated immediately when the user changes it in the settings document. The background image must be persisted in the application settings and restored on application startup. Save the selected image path in the settings document and load it on application startup. If the image file is missing or invalid, revert to a default background color or image.
The brand name is "Knowledge And Technology Joyfully Engaged (Katje)" and must be displayed in the main MDI form's title bar, status bar, and about dialog. The brand name must be localized for different languages and cultures. The brand name must be consistent across all documents and forms in the application. The brand name must be used in the application icon, splash screen, and installer. The brand name must be protected by trademark and copyright laws. The brand name must not be altered or modified without permission from the company.

### 5.5 Multi-tasking requirements
The application must support multi-tasking and allow the user to work on multiple documents simultaneously. Every user action that performs substantive work (I/O, database, network, AI, parsing, indexing, validation, or other non-UI processing) is a background task: enqueue it in the shared All Tasks system and run it on a worker/processor separate from the UI thread. Never leave substantive work merely as an untracked fire-and-forget task or run it synchronously in a UI event handler. The UI thread is reserved for control access, rendering, layout, and other strictly UI-related code; do not block it with `.Wait()`, `.Result`, synchronous I/O, or expensive data processing. Use asynchronous programming, lifecycle-bound cancellation, progress/activity reporting, and explicit error reporting. Use bounded multi-worker concurrency (not a single serialized worker), thread-pool workers, and synchronization primitives for shared resources; size concurrency to avoid unbounded resource usage and UI blocking. The task queue is the operational record for user actions and must show queued, active, completed, failed, and cancelled work.
The preferred technique to handle background tasks is by using the Channel class in System.Threading.Channels. This allows for a producer-consumer pattern where background tasks can produce results and the main UI thread can consume them without blocking. The application must ensure that the channel is properly bounded to avoid excessive memory usage and to provide backpressure when the consumer is slower than the producer. The application must also handle cancellation and completion of the channel gracefully to avoid resource leaks. Each background task should show a status icon in the application's status bar to indicate if it is running a task or just waiting. A tooltip on the icon tells which task is running and how long it has been running. The status bar should also show the number of tasks currently running and the number of tasks waiting to be executed. The application must provide a way for the user to view the details of each background task, including its progress, status, and any errors that have occurred. The application must provide a way for the user to cancel or pause background tasks if needed. The application must ensure that background tasks do not interfere with the responsiveness of the main UI thread and that they are executed in a timely manner.
The preferred way to see these background tasks and the details that they are doing is by adding a Task document that has a grid displaying the tasks and their details. This would include the name of a parent task, if another task generated them. Opening a task should provide the details for this task, including it's status and any errors it encountered. The task document should also have a filter row to filter the tasks by status, name, and parent task. The task document should also have a context menu to cancel or pause a task, export the tasks to CSV, Excel, or PDF, and copy the selected task to the clipboard.

---

## 6. Essential MDI Best Practices & Edge-Case Handling

When generating WinForms MDI code, Copilot must enforce the following engineering safeguards:

1. **Single-Instance Document Enforcement:** Utility documents (`SettingsDocumentForm`, `SystemInformationDocumentForm`) must check `MdiChildren` before instantiation. If an instance already exists, call `existingForm.Activate()` and restore it if minimized rather than opening duplicates.
2. **MDI Child Activation & Menu Merging:**
   * Handle `MainMdiForm.MdiChildActivate` to update main toolbar states (e.g., enabling Save/Print icons only when the active document supports them).
   * If child forms define contextual `MenuStrip` or `ToolStrip` items, configure `AllowMerge = true` and `MergeAction` cleanly so they merge into the parent bar without duplicating menus.
3. **Flicker-Free Rendering (`WS_EX_COMPOSITED` & Double Buffering):**
   * Enable `this.DoubleBuffered = true;` on `BaseMdiDocumentForm` and custom panels.
   * Use `SuspendLayout()` and `ResumeLayout(performLayout: true)` during dynamic control creation and resize calculations of the 18% left/right side-panels.
4. **Graceful MDI Client Background Painting:**
   * Subclass or hook the `MdiClient` control inside `MainMdiForm` to handle `Resize` invalidation properly so custom background branding or colors never smear when child windows are dragged or tiled.
5. **Clean Resource & Timer Disposal:**
    * Any MDI child running live timers (such as `SystemInformationDocumentForm`) must stop and dispose its timers in `OnFormClosing` / `Dispose(bool disposing)` and cancel any active `CancellationTokenSource` to prevent `ObjectDisposedException` on background UI updates.
6. **Keyboard Shortcuts & Accessibility:**
   * Support `Ctrl+Tab` / `Ctrl+F6` for cycling between open MDI documents, `Ctrl+W` or `Ctrl+F4` to close the active MDI document, and `F1` to automatically switch the active document to its final **"About / Explanation"** tab.

## 7. Application Conformance Testing and Copilot Audit

* Before calling a generated application complete, follow [`Application-Conformance-Workflow.md`](Application-Conformance-Workflow.md) for both the user acceptance test and the implementation-result audit.
* The user workflow checks observable behavior, including startup and branding, the minimum menu/toolbar contract, MDI documents, data operations, persistence, resizing, accessibility, errors, background work, and shutdown.
* The Copilot audit is read-only unless fixes are separately requested. It must compare every applicable instruction in this file and the applicable `.github/instructions/` overlays with implementation evidence, run an appropriate Release build and targeted tests, and report limitations.
* Report each requirement as **Implemented**, **Partial**, **Missing**, **Not applicable** (with rationale), or **Unverified**. Do not infer completion from filenames, comments, a passing build, or untested UI behavior. Provide concise file/symbol/line evidence and rank actionable gaps by impact. Any applicable required item that is Partial, Missing, or Unverified prevents a claim of full conformance.
