# AGENTS: WebPad — Migrate Common Code Out of the WPF UI Shell

> Working document for refactoring WebPad so that the `WebPad` project contains **only the WPF UI shell**,
> and all reusable/non-WPF logic lives in `WebPad.Dependencies.General` or dedicated dependency projects.
>
> **End goal:** rewrite the UI in Avalonia. To make that possible, nothing Avalonia-foreign (WPF, WinForms,
> AvalonEdit, WebView2) may remain in code that gets reused, and all business/document/persistence logic
> must be UI-agnostic before the Avalonia UI is written.

---

## 1. Current State

### Solution projects

| Project | Type | Notes |
|---|---|---|
| `WebPad` | WPF `WinExe` (net6.0-windows, `UseWPF=true`) | The app. Currently mixes UI, document logic, persistence, web server, and code completion. |
| `WebPad.Dependencies.General` | Class library (`UseWPF=true`, `UseWindowsForms=true`) | Existing "general" dependency project. Currently holds reusable **WPF** pieces (LogViewer, LocalFolderBrowser, WPF extensions). |
| `WebPad.Tests` | MSTest project | Currently tests `WebPad.Utilities.StringExtensions` (a utility that should move out of the UI project). |
| `WebPad.Dependencies.General.Tests` | MSTest project | Currently only a placeholder test. |

### NuGet dependencies today

**WebPad.csproj**

| Package | WPF-specific? | Role |
|---|---|---|
| `AvalonEdit` | Yes (WPF text editor) | HTML/JS/CSS editing panes + intellisense/completion host. |
| `HtmlAgilityPack` | No | HTML parsing/editing (open, save, line-number injection). |
| `Microsoft.Web.WebView2` | Yes (WPF control) | Chromium results pane. |
| `nac.Database.SQLite` | No | SQLite access for recent files / recent snippets (`DBManager`). |
| `nac.WebServer` | No | In-process HTTP server used to preview snippets. |
| `nac.wpf.forms` | Yes | WinForms-style form dialog for renaming recent files. |

**WebPad.Dependencies.General.csproj**

| Package | WPF-specific? | Role |
|---|---|---|
| `nac.Logging` | No | Logging used everywhere. |
| `nac.ViewModelBase` | Effectively yes (MVVM INotifyPropertyChanged base) | Base for view models. |
| `nac.wpf.controls.BusyControl` | Yes | WPF busy UI. |
| `nac.wpf.utilities` | Yes | WPF utilities incl. `RelayCommand`. |

> ⚠️ **Important nuance:** `WebPad.Dependencies.General` currently targets `net6.0-windows` with
> `UseWPF=true` and `UseWindowsForms=true`. Any *pure* logic moved into it is still blocked from being
> referenced by a future Avalonia app unless it lives in a WPF-free assembly (see §4, Phase 0).

---

## 2. File-by-File Inventory of the `WebPad` Project

Legend for **Destination**:
- **STAYS** — WPF/AvalonEdit/WebView2-specific UI; remains in the `WebPad` project.
- **→ General** — reusable general code; move to `WebPad.Dependencies.General`.
- **→ NEW: \<project\>** — not "general"; needs its own dedicated project.

### 2.1 Root / UI shell (STAYS)

| File | Notes |
|---|---|
| `App.xaml` / `App.xaml.cs` | WPF application entry point. **STAYS.** |
| `MainWindow.xaml` / `MainWindow.xaml.cs` | Main UI. Mostly **STAYS**, but it currently embeds a lot of non-UI workflow logic (recent-file add/rename/remove orchestration, DB calls, open/save handler invocation). Once handlers are extracted, most of this becomes thin UI wiring. **STAYS (with trimming).** |
| `ReferencesWindow.xaml` / `.xaml.cs` | WPF dialog for managing snippet references. **STAYS.** |
| `ChildWindows/EditSnippetOptionsWindow.xaml` / `.xaml.cs` | WPF dialog. Contains non-UI logic (DB recent-snippet population, path resolution) that should call into extracted services instead. **STAYS (with trimming).** |
| `UserControls/SnippetDocumentControl.xaml` / `.xaml.cs` | WPF `UserControl` hosting three AvalonEdit editors. **STAYS**, but the *document data* it holds (`Html`, `Javascript`, `CSS`, `References`, `SaveFilePath`, `ExternalHtmlPath`, `BaseHref`, `IsModified`) must be extracted into a UI-agnostic core model (§4 Phase 1). The control becomes a thin wrapper/view over that model. |
| `UserControls/HtmlEditorCaretPositionChangeEventArgs.cs` | Plain `EventArgs` (no WPF types). **→ NEW: WebPad.Core** (it describes editor state; belongs with the document model). |
| `MainWindowModel.cs` | View model (`nac.ViewModelBase`). **STAYS** in WPF shell for now; an Avalonia equivalent will re-implement it there. |
| `ChildWindows/EditSnippetOptionsWindowModel.cs` | View model. **STAYS** (same caveat). |
| `Properties/AssemblyInfo.cs`, `Properties/app.manifest` | **STAYS.** |
| `Properties/Resources.resx`, `Resources.Designer.cs` | WPF resource access. **STAYS.** |
| `Properties/Settings.cs`, `Settings.Designer.cs`, `Settings.settings`, `app.config` | User-scoped .NET settings (window position, db file path, browser paths). **STAYS** in the UI shell, **but** `nac.Database.SQLite`-backed `DBManager` reads `Settings.Default.DatabaseFilePath` — that coupling must be broken via injection before DB code moves (§4 Phase 1). |
| `Preferences/IUserPreferences.cs` | Interface over `Properties.Settings`; WPF windows implement it. **STAYS** (WPF-shape; Avalonia will need its own). |
| `globe.ico`, `Resources/Images/globe.ico` | App/window icons. **STAYS.** |
| `deploy-Release.ps1` | Deploy script. **STAYS.** |

### 2.2 File handling (SPLIT)

| File | WPF-specific parts | Reusable parts | Plan |
|---|---|---|---|
| `File/OpenHandler.cs` | `System.Windows.Forms.OpenFileDialog` in `Open(SnippetDocumentControl)`; returns WPF `SnippetDocumentControl`. | `ParseSnippetFromWebPadXML`, `ParseSnippetFromWebPadFile`, `Open(string filePath)` (extension dispatch, external-html resolution, default references). | **SPLIT** → parsing/opening into **NEW: WebPad.Core** operating on the core `Snippet` document model; dialog + `SnippetDocumentControl` construction stay in the WPF shell. |
| `File/SaveHandler.cs` | `SaveFileDialog`; operates on `SnippetDocumentControl`. | `SaveToXDocument`, `SaveToWebFile`, extension dispatch in `Save`. | **SPLIT** → same pattern: file-writing logic into **WebPad.Core** keyed off the core document model (path passed in by caller); dialogs stay in UI. |
| `File/SaveToHtmlHandler.cs` | None (only depends on HtmlAgilityPack + `SnippetDocumentControl` property reads). | Entire file: builds a standalone HTML document from snippet parts. | **→ NEW: WebPad.Core.** Replace the `SnippetDocumentControl` parameter with the core document model. |

### 2.3 Parsing / Persistence / Models

| File | WPF-specific parts | Plan |
|---|---|---|
| `Parsing/HTMLToSnippet.cs` | None (HtmlAgilityPack only), but currently *constructs* `SnippetDocumentControl` and reads/writes its properties. | **→ NEW: WebPad.Core.** Parse into the core `Snippet` document model instead of the WPF control. |
| `Persistence/Snippet.cs` | Constructor overload taking `SnippetDocumentControl`. | **→ NEW: WebPad.Core.** This is the serialized `.web` file model — keep the serialization-friendly members; the control-based constructor moves to the UI layer (adapter) or is deleted in favor of mapping. |
| `Rendering/Reference.cs` | None. | **→ General** (or WebPad.Core; it's pure data + HTML generation). |
| `Rendering/ReferenceTypes.cs` | None. | **→ General** (same note as above). |
| `Rendering/References.cs` | None (`ObservableCollection` is `System.Collections.ObjectModel`, not WPF). | **→ General** (same note). |
| `Models/HtmlTagInjectedAttributes.cs` | None (JSON DTO). | **→ General.** |
| `Models/RecentFileModel.cs` | `nac.ViewModelBase`, `nac.wpf.utilities.RelayCommand`, WPF `EventArgs`. | **SPLIT.** The data (FileName/Path) is UI-agnostic and needed by persistence; the `RelayCommand`s are WPF. Either keep in UI shell for now, or move a POCO into Core and re-derive commands in the WPF model. |
| `Models/RecentHtmlSnippet.cs` | Same pattern as `RecentFileModel`. | **SPLIT** (same note). |
| `Utilities/DBManager.cs` | None, **except** `Properties.Settings.Default.DatabaseFilePath` in `setupDatabase()`. | **→ NEW: WebPad.Dependencies.Database** (dedicated project — DB persistence is not "general"). Requires the Settings coupling to be broken first: take the database file path as a parameter/constructor argument injected by the UI. |

### 2.4 Rendering / Preview

| File | WPF-specific parts | Plan |
|---|---|---|
| `Rendering/HtmlRenderer.cs` | WebView2 WPF control, `System.Windows.MessageBox`, `Panel` hosting. | **STAYS** in the WPF shell (this is *the* WPF preview pane). For Avalonia this becomes an Avalonia WebView control later. Only the `WebBrowserElementClicked` event plumbing is UI. |
| `Rendering/HtmlTemplate.cs` | None — pure string templating — but reads `SnippetDocumentControl` properties. | **→ NEW: WebPad.Core.** Depends on core document model + embedded `ResultsPage.html` / `startupCode.js` resources (those move with it). |
| `Rendering/HtmlInjectLineNumberAnchors.cs` | None (HtmlAgilityPack only). | **→ NEW: WebPad.Core.** |
| `Rendering/WebBrowserElementClickedEventArgs.cs` | None (plain `EventArgs`). | **→ NEW: WebPad.Core** (shared event contract between preview and editor). |

### 2.5 Web server

| File | WPF-specific parts | Plan |
|---|---|---|
| `WebServer/WebPadServerManager.cs` | `SnippetDocumentControl` property reads and a `Dispatcher.InvokeAsync` call to build the page text. | **→ NEW: WebPad.Core.** The whole thing is conceptually non-UI (it serves an HTML document over `nac.WebServer`). Refactor to take the core document model (or a snapshot/provider delegate) instead of the WPF control; the Dispatcher hop disappears once the UI passes data instead of controls. |

### 2.6 Code completion

| File | WPF-specific parts | Plan |
|---|---|---|
| `CodeCompletion/jQueryAPI/Entry.cs` | None — pure POCOs (`MemberType`, `Entry`, `Signature`, `Argument`, `Example`, `JQueryDocs`). | **→ General** (pure data model). |
| `CodeCompletion/jQueryAPI/Loader.cs` | None — pure XML parsing; embeds the resource name `"WebPad.Resources.jQuery1.6.4_api.xml"` and uses `WebPad.Utilities` extensions. | **→ General.** Must move with the `jQuery*_api.xml` embedded resources and have the resource name adjusted (or be parameterized). |
| `CodeCompletion/CodeCompletionBase.cs` | AvalonEdit (`TextEditor`, `CompletionWindow`), WPF `TextCompositionEventArgs`. | **STAYS** (AvalonEdit-specific plumbing). |
| `CodeCompletion/CodeCompletionDataBase.cs` | AvalonEdit `ICompletionData`, WPF `ImageSource`. | **STAYS.** |
| `CodeCompletion/CSSCodeCompletion.cs` | AvalonEdit-specific. | **STAYS.** (The completion *word lists* could later be data-driven, but that's an enhancement, not a migration.) |
| `CodeCompletion/HtmlCodeCompletion.cs` | AvalonEdit-specific. | **STAYS.** |
| `CodeCompletion/JQueryCodeCompletion.cs` | AvalonEdit-specific. | **STAYS.** Consumes the moved `jQueryAPI.Loader`/`Entry` data. |
| `CodeCompletion/JQueryCodeCompletionData.cs` | AvalonEdit `ICompletionData`, WPF `ImageSource`, `Grid`/`TextBlock` rendering. | **STAYS.** |

### 2.7 Utilities

| File | WPF-specific? | Destination |
|---|---|---|
| `Utilities/PathUtilities.cs` | No | **→ General** (pure path helpers). |
| `Utilities/ResourceUtilities.cs` | No | **→ General** — but it hardcodes `Assembly.GetExecutingAssembly()`; parameterize by assembly or resource name when moving so the template/loader resources can move with their consumers. |
| `Utilities/StringExtensions.cs` | No | **→ General** (`ContainedWithin`, `NotContainedWithin`, `AsTemplated`). |
| `Utilities/ReflectionUtilities.cs` | No | **→ General** (used by `AsTemplated`). |
| `Utilities/EnumerableExtensions.cs` | No | **→ General** (`Apply`). |
| `Utilities/XElementExtensions.cs` | No | **→ General.** |
| `Utilities/XmlExtensions.cs` | No | **→ General.** |
| `Utilities/XmlSerialization.cs` | No | **→ General** (needed by File handlers / `Snippet` persistence). |
| `Utilities/BitmapUtilities.cs` | **Yes** (WPF `BitmapImage`/`ImageSource`) | **STAYS** (WPF shell). |

### 2.8 Resources

| Resource | Consumers | Destination |
|---|---|---|
| `Resources/Templates/ResultsPage.html` | `HtmlTemplate` (non-UI) | **→ NEW: WebPad.Core** (embedded, moves with `HtmlTemplate`). |
| `Resources/startupCode.js` | `HtmlTemplate` (non-UI) | **→ NEW: WebPad.Core** (embedded). |
| `Resources/jQuery1.4.3_api.xml`, `jQuery1.5.1_api.xml`, `jQuery1.6.4_api.xml` | `jQueryAPI.Loader` (non-UI) | **→ General** (embedded; 1.6.4 is the one actually loaded — 1.4.3/1.5.1 appear unused and are candidates for deletion). |
| `Resources/Images/Intellisense/*.bmp` (5 files) | `JQueryCodeCompletionData` (WPF) | **STAYS** in the WPF shell. |

---

## 3. Coupling Problems That Must Be Resolved (Order of Work Matters)

1. **`SnippetDocumentControl` (WPF control) is the de-facto document model.**
   `OpenHandler`, `SaveHandler`, `SaveToHtmlHandler`, `HTMLToSnippet`, `HtmlTemplate`,
   `Snippet`, and `WebPadServerManager` all take/read it. **This is the single biggest blocker.**
   Introduce a UI-agnostic document model (e.g. `SnippetDocument` with
   `Html, Javascript, Css, References, SaveFilePath, ExternalHtmlPath, BaseHref, IsModified`)
   in a new `WebPad.Core` project; make the WPF control (and later an Avalonia control) a view over it.

2. **UI dialogs are invoked from inside "handler" classes.**
   `OpenHandler.Open(currentDoc)` and `SaveHandler.GetNewFilePath` show WinForms
   `OpenFileDialog`/`SaveFileDialog`. Extracted handlers must accept a file path from the caller;
   dialog display remains a UI concern (the WPF shell — or a small WPF dialog-service — calls them).

3. **`DBManager` reads `Properties.Settings.Default.DatabaseFilePath`.**
   Break this by passing the DB file path in (from the UI shell at startup / composition root).
   Also `MainWindow.RecentFileClearAllItemsMenuItem_Click` uses a raw `db.Command("delete from ...")`
   — that belongs behind `DBManager.ClearAllRecentFiles()` (which already exists) or similar.

4. **Embedded-resource name assumptions.**
   `ResourceUtilities.GetEmbeddedResourceString("WebPad.Resources....")` and
   `Loader.LoadFromResource()` hardcode `WebPad.Resources.jQuery1.6.4_api.xml`.
   When resources move to another assembly, update logical names (or set
   `<RootNamespace>`/resource names explicitly) and parameterize the loader.

5. **`WebPad.Dependencies.General` is WPF-enabled.**
   Pure utilities moved there are still not referenceable from a future Avalonia app while
   `UseWPF=true`. Acceptable as an intermediate step per the user's instruction
   ("General or separate projects"), but a later phase should split General into
   a WPF-free core-utilities assembly + a WPF-UI-controls assembly.

6. **`nac.wpf.forms` usage** in `MainWindow.RenameRecentFile` is UI — fine for now;
   it stays in the shell and is simply out of scope for extraction.

---

## 4. Proposed Target Structure & Migration Phases

> **STATUS (implementation log):** Phases 0–5 have been implemented. See the
> "Implementation Status" section at the bottom of this document for the authoritative
> record of what landed and any deviations from the original plan.

### Target dependency graph

```
WebPad (WPF shell: windows, user controls, AvalonEdit completion, WebView2 preview)
  ├──> WebPad.Core                       (NEW — UI-agnostic)
  │       ├──> WebPad.Dependencies.General   (pure utilities + jQuery API model/loader)
  │       ├──> WebPad.Dependencies.Database  (NEW — DBManager over nac.Database.SQLite)
  │       └──> NuGet: HtmlAgilityPack, nac.WebServer, nac.Logging
  └──> WebPad.Dependencies.General       (WPF user controls stay here for now)
```

> Alternative accepted shape: fold `WebPad.Core` and `WebPad.Dependencies.Database` into a single
> `WebPad.Core` project if a separate DB project feels excessive; keep the split if tests warrant it.
> Decide at Phase 1 implementation time.

### Phase 0 — Prep (no behavior change)

- [x] Decide final project names/locations for `WebPad.Core` (and whether `WebPad.Dependencies.Database` is separate).
      **Decision:** both projects created; `WebPad.Core` stays separate from `WebPad.Dependencies.Database`.
- [x] Add new project(s) to `WebPad.sln`; target `net6.0` (WPF-free) for `WebPad.Core`.
      **Note:** `WebPad.Core` targets `net6.0-windows` *without* `UseWPF` — it must reference
      `WebPad.Dependencies.General` (itself `net6.0-windows`), so plain `net6.0` is not possible yet.
      `WebPad.Dependencies.Database` is plain `net6.0` (fully WPF-free).
- [x] Confirm which `jQuery*_api.xml` files are actually needed (1.6.4 loaded; 1.4.3/1.5.1 likely dead).
      **Confirmed:** only 1.6.4 is loaded by `jQueryAPI.Loader`; 1.4.3/1.5.1 were deleted.

### Phase 1 — Core document model (the keystone)

- [x] Create `SnippetDocument` (POCO) in `WebPad.Core` with the data currently living on `SnippetDocumentControl`
      (`Html`, `Javascript`, `Css`, `References`, `SaveFilePath`, `ExternalHtmlPath`, `BaseHref`, `IsModified`).
- [x] Move `Rendering/Reference.cs`, `References.cs`, `ReferenceTypes.cs`,
      `WebBrowserElementClickedEventArgs.cs`, `UserControls/HtmlEditorCaretPositionChangeEventArgs.cs`
      (General if pure-utility framing is preferred, otherwise Core — pick one home for `Reference*`).
      **Deviation:** `Reference*` moved to `WebPad.Core` (namespace kept: `WebPad.Rendering`).
      The two `*EventArgs` classes **stayed in the WPF shell** — every consumer (control, renderer,
      MainWindow) is UI-side, so moving them would add nothing for Avalonia.
- [x] Move `Persistence/Snippet.cs` to Core; replace the `SnippetDocumentControl` constructor with mapping
      to/from `SnippetDocument`.
- [x] Re-base `WebPad.UserControls.SnippetDocumentControl` on the new model (view over model),
      keeping all AvalonEdit/UI behavior identical.
      **Note:** the control keeps ownership of editor state and exposes `CaptureDocument()` to produce
      a `SnippetDocument` snapshot; `EnsureServer()` feeds the Core web server through a
      Dispatcher-marshaled provider so live editing still works.

### Phase 2 — Move pure utilities to `WebPad.Dependencies.General`

- [x] `Utilities/`: `PathUtilities`, `ResourceUtilities` (parameterize assembly/resource names),
      `StringExtensions`, `ReflectionUtilities`, `EnumerableExtensions`,
      `XElementExtensions`, `XmlExtensions`, `XmlSerialization`.
      **Note:** `ResourceUtilities` gained a `GetEmbeddedResourceString(Assembly, string)` overload
      because `GetExecutingAssembly()` now resolves to General, not the caller's assembly.
- [x] `Models/HtmlTagInjectedAttributes.cs`.
      **Deviation:** moved to `WebPad.Core` (namespace kept: `WebPad.Models`), not General — it is not
      general-purpose; it is the WebView2 preview messaging contract and pairs with the renderer.
- [x] `CodeCompletion/jQueryAPI/` (`Entry.cs`, `Loader.cs`) + embedded `jQuery*_api.xml` resources;
      fix resource-name references.
      **Note:** resource logical name is now `WebPad.Dependencies.General.Resources.jQuery1.6.4_api.xml`.
- [x] Move `WebPad.Tests/Utilities/StringExtensionsTests.cs` into `WebPad.Dependencies.General.Tests`.
      **Note:** `WebPad.Tests` is now empty (only `AssemblyInfo.cs`); it was left in the solution and
      can be deleted when convenient.
- [x] Update namespaces/usings across `WebPad` (mechanical).
      **Note:** moved types kept their original namespaces (`WebPad.Utilities`, `WebPad.Rendering`, etc.)
      to keep the diff small and behavior-preserving; a future namespace-consolidation pass is optional.

### Phase 3 — Move document/file/server logic to `WebPad.Core`

- [x] `Parsing/HTMLToSnippet.cs` → Core (parse into `SnippetDocument`).
- [x] `File/SaveToHtmlHandler.cs` → Core (parameterize by `SnippetDocument`).
- [x] `File/OpenHandler.cs` → split: parsing/open-by-path logic to Core (`SnippetFileOpener`);
      `OpenFileDialog` + control creation stays in WPF shell (`WebPad.SnippetFile.OpenHandler` kept its public API).
- [x] `File/SaveHandler.cs` → split: serialize/save-by-path logic to Core (`SnippetFileSaver`);
      `SaveFileDialog` stays in WPF shell (`WebPad.SnippetFile.SaveHandler` kept its public API).
- [x] `Rendering/HtmlTemplate.cs` + `Rendering/HtmlInjectLineNumberAnchors.cs` +
      embedded `Resources/Templates/ResultsPage.html`, `Resources/startupCode.js` → Core.
- [x] `WebServer/WebPadServerManager.cs` → Core; take `SnippetDocument` (or a data provider) instead of the control;
      remove the `Dispatcher` hop.
      **Note:** the server now takes a `Func<SnippetDocument>` provider; the WPF control's provider marshals
      through its Dispatcher (same threading behavior as the old `Dispatcher.InvokeAsync(...).Wait()`).
- [x] Update `HtmlRenderer` / `MainWindow` / `SnippetDocumentControl` to use the new Core APIs.
      **Note:** `HtmlRenderer` needed no changes (it stays WPF-side and still talks to the control).

### Phase 4 — Move persistence to `WebPad.Dependencies.Database` (or Core)

- [x] `Utilities/DBManager.cs` → new project; inject the database file path instead of reading `Properties.Settings`.
      **Note:** `DBManager` is an instance class — the database file path is passed into its constructor
      (`new DBManager(Settings.Default.DatabaseFilePath)` in `MainWindow`'s ctor); the single instance is
      held by `MainWindow` and injected into `EditSnippetOptionsWindow`.
- [x] `Models/RecentFileModel.cs` / `Models/RecentHtmlSnippet.cs`: decide split (POCO in persistence project vs.
      WPF model with `RelayCommand`s in shell). Simplest: keep WPF-flavored models in the shell initially,
      move raw DB access only.
      **Decision (different from plan):** the models moved *whole* to `WebPad.Dependencies.Database` with
      `nac.wpf.utilities.RelayCommand` replaced by a new WPF-free `WebPad.Models.RelayCommand`
      (identical semantics; the WPF `CommandManager` re-query hook was dropped — no model ever supplied a
      `canExecute` predicate). XAML command bindings are unaffected because they bind to `ICommand`.
- [x] Fix `MainWindow.RecentFileClearAllItemsMenuItem_Click` to use `DBManager` API instead of raw SQL on the window.

### Phase 5 — Verify WebPad is a thin UI shell

Remaining in `WebPad` should be **only**:

- `App.xaml(.cs)`, `MainWindow.xaml(.cs)`, `ReferencesWindow.xaml(.cs)`,
  `ChildWindows/EditSnippetOptionsWindow*`, `UserControls/SnippetDocumentControl*`,
  `MainWindowModel.cs`, `Preferences/IUserPreferences.cs`, `Properties/*` (Settings, manifest, resources),
  `CodeCompletion/*` (AvalonEdit-bound classes), `Utilities/BitmapUtilities.cs`,
  `Rendering/HtmlRenderer.cs` (WebView2 preview pane), icons and Intellisense images.
- [x] (verified — matches the list above; `File/OpenHandler.cs` + `File/SaveHandler.cs` remain as thin
      dialog wrappers delegating to `WebPad.Core.File.SnippetFileOpener`/`SnippetFileSaver`.)

- [x] `WebPad.csproj` package refs shrink to: `AvalonEdit`, `Microsoft.Web.WebView2`, `nac.wpf.forms`
      (+ `nac.ViewModelBase`/`nac.wpf.utilities` transitively via General) — i.e., no
      `HtmlAgilityPack`, `nac.WebServer`, `nac.Database.SQLite` directly.
- [x] Solution builds with 0 errors (warnings only; most are pre-existing nullable warnings in General).
- [x] All automated tests green (`dotnet test`: 8/8 passed in `WebPad.Dependencies.General.Tests`,
      including the moved `StringExtensionsTests` and the fixed pre-existing STA test).
- [ ] Manual smoke test (needs a human run): new tab, type, preview render, open .html/.web,
      save/save-as, recent files, references dialog, snippet options (external html/base href), clone tab.

### Phase 6 (future, out of scope for this doc) — Avalonia UI

- Re-implement the shell in Avalonia against `WebPad.Core` (+ General's WPF-free parts once General is split).
- Replace AvalonEdit completion with an Avalonia-native editor/intellisense, WebView2 preview with an
  Avalonia web view, `nac.wpf.forms` dialogs with Avalonia dialogs.

---

## 5. Quick Reference — What Moves Where

> This table reflects the **as-implemented** destinations (deviations from the original plan are
> noted inline and in the Phase checklists above).

| Current location | Destination |
|---|---|
| `Utilities/PathUtilities.cs` | WebPad.Dependencies.General |
| `Utilities/ResourceUtilities.cs` | WebPad.Dependencies.General (+ `Assembly` overload) |
| `Utilities/StringExtensions.cs` | WebPad.Dependencies.General |
| `Utilities/ReflectionUtilities.cs` | WebPad.Dependencies.General |
| `Utilities/EnumerableExtensions.cs` | WebPad.Dependencies.General |
| `Utilities/XElementExtensions.cs` | WebPad.Dependencies.General |
| `Utilities/XmlExtensions.cs` | WebPad.Dependencies.General |
| `Utilities/XmlSerialization.cs` | WebPad.Dependencies.General |
| `Utilities/BitmapUtilities.cs` | **stays** (WPF) |
| `Utilities/DBManager.cs` | WebPad.Dependencies.Database (instance class; db path passed via constructor) |
| `Models/HtmlTagInjectedAttributes.cs` | WebPad.Core *(plan said General; moved to Core — not general-purpose)* |
| `Models/RecentFileModel.cs`, `Models/RecentHtmlSnippet.cs` | WebPad.Dependencies.Database *(whole, with WPF-free `RelayCommand`)* |
| `Persistence/Snippet.cs` | WebPad.Core |
| `Parsing/HTMLToSnippet.cs` | WebPad.Core |
| `File/OpenHandler.cs` | split — logic to `WebPad.SnippetFile.SnippetFileOpener` (Core), dialogs stay in `WebPad.SnippetFile.OpenHandler` (WPF) |
| `File/SaveHandler.cs` | split — logic to `WebPad.SnippetFile.SnippetFileSaver` (Core), dialogs stay in `WebPad.SnippetFile.SaveHandler` (WPF) |
| `File/SaveToHtmlHandler.cs` | WebPad.Core (`WebPad.SnippetFile.SaveToHtmlHandler`) |
| `Rendering/Reference.cs`, `ReferenceTypes.cs`, `References.cs` | WebPad.Core |
| `Rendering/HtmlTemplate.cs` | WebPad.Core |
| `Rendering/HtmlInjectLineNumberAnchors.cs` | WebPad.Core |
| `Rendering/WebBrowserElementClickedEventArgs.cs` | **stays** (WPF — all consumers are UI) |
| `Rendering/HtmlRenderer.cs` | **stays** (WebView2/WPF) |
| `WebServer/WebPadServerManager.cs` | WebPad.Core (takes `Func<SnippetDocument>` provider) |
| `CodeCompletion/jQueryAPI/Entry.cs`, `Loader.cs` | WebPad.Dependencies.General |
| `CodeCompletion/*Completion*.cs` (4 files + base) | **stays** (AvalonEdit) |
| `Resources/Templates/ResultsPage.html`, `Resources/startupCode.js` | WebPad.Core (embedded) |
| `Resources/jQuery1.6.4_api.xml` | WebPad.Dependencies.General (embedded); 1.4.3/1.5.1 deleted (unused) |
| `Resources/Images/**` | **stays** (WPF) |
| `UserControls/HtmlEditorCaretPositionChangeEventArgs.cs` | **stays** (WPF — all consumers are UI) |
| `UserControls/SnippetDocumentControl.xaml(.cs)` | **stays** (view over core model via `CaptureDocument()`) |
| `App`, `MainWindow*`, `ReferencesWindow*`, `ChildWindows/*`, `MainWindowModel.cs`, `Preferences/*`, `Properties/*` | **stays** (WPF shell) |
| `WebPad.Tests/Utilities/StringExtensionsTests.cs` | WebPad.Dependencies.General.Tests |

---

## 6. Ground Rules for Agents Working on This Migration

1. **Never introduce a WPF/WinForms/AvalonEdit/WebView2 type into `WebPad.Core` or into
   `WebPad.Dependencies.General`'s non-WPF namespaces.** General is WPF-enabled today only because it
   also hosts WPF user controls; treat it as "not yet Avalonia-safe."
2. Move code **behavior-preservingly**: same file formats (.web XML, .html round-trip), same UI flow.
   Refactors that change behavior need explicit sign-off.
3. When a class must be split (dialog vs. logic), keep the UI-facing method signatures used by
   `MainWindow`/dialogs stable within the phase; change internals only.
4. Update `WebPad.csproj` `<ItemGroup>`s when embedded resources move — the logical names
   (`WebPad.Resources.*`) are load-bearing.
5. Keep both test projects building and passing after every phase.
6. This document is the source of truth for scope; update its checkboxes as phases land.

---

## 7. Implementation Status (authoritative record)

**Date:** 2026-12-23 — Phases 0–5 implemented in one pass; solution builds with 0 errors.

### What landed

- **New project `WebPad.Core`** (`net6.0-windows`, no `UseWPF`; references General +
  `HtmlAgilityPack`, `nac.WebServer`, `nac.Logging`):
  - `SnippetDocument.cs` — new UI-agnostic document model (`WebPad.Core`).
  - `File/SnippetFileOpener.cs`, `File/SnippetFileSaver.cs` — new UI-agnostic open/save services.
  - Moved (namespaces kept): `File/SaveToHtmlHandler.cs`, `Parsing/HTMLToSnippet.cs`,
    `Persistence/Snippet.cs`, `Rendering/Reference.cs`, `Rendering/References.cs`,
    `Rendering/ReferenceTypes.cs`, `Rendering/HtmlTemplate.cs`,
    `Rendering/HtmlInjectLineNumberAnchors.cs`, `WebServer/WebPadServerManager.cs`,
    `Models/HtmlTagInjectedAttributes.cs`.
  - Embedded resources moved with it: `Resources/Templates/ResultsPage.html`,
    `Resources/startupCode.js` (logical names now `WebPad.Core.Resources.*`).
- **New project `WebPad.Dependencies.Database`** (plain `net6.0`, WPF-free; references
  `nac.Database.SQLite`, `nac.ViewModelBase`):
  - `Utilities/DBManager.cs` — instance class; the database file path is passed into its
    constructor (injected by `MainWindow`) instead of read from WPF `Settings`.
  - `Models/RecentFileModel.cs`, `Models/RecentHtmlSnippet.cs` — moved whole; use the new
    WPF-free `Models/RelayCommand.cs`.
- **`WebPad.Dependencies.General`** gained: the 8 pure utility classes, `jQueryAPI/Entry.cs` +
  `Loader.cs`, embedded `jQuery1.6.4_api.xml`, and a `ResourceUtilities.GetEmbeddedResourceString(Assembly, string)`
  overload. Pre-existing NU1605 package-downgrade error in `General.Tests` fixed
  (`nac.wpf.utilities` 2.0.1 → 2.0.4).
- **`WebPad` (WPF shell)** now contains only UI: windows, user controls, AvalonEdit completion,
  WebView2 preview (`HtmlRenderer`), thin `File/OpenHandler`/`File/SaveHandler` dialog wrappers,
  settings/preferences, and `BitmapUtilities`. `WebPad.csproj` no longer references
  `HtmlAgilityPack`, `nac.WebServer`, or `nac.Database.SQLite`.
- **Tests:** `StringExtensionsTests` moved to `WebPad.Dependencies.General.Tests`.
  `WebPad.Tests` is now empty and can be deleted when convenient.
- **Pre-existing test fixed:** `General.Tests` → `WPFUserControls/LocalFolderBrowser/UnitTest1.cs`
  `FileExtensionParsingTest` constructed a WPF control on the MTA test thread and could never pass
  (broken since the dotnet 6 conversion, commit `d5fae22`; unrelated to this migration). It now
  marshals through `runWPF.runWithUIThread` like its sibling tests.
- **Deleted:** `Resources/jQuery1.4.3_api.xml`, `Resources/jQuery1.5.1_api.xml` (unused; only
  1.6.4 is loaded by `jQueryAPI.Loader`).

### Deliberate deviations from the original plan

1. `WebPad.Core` targets `net6.0-windows` (not `net6.0`) because it references the WPF-enabled
   General project; it does **not** enable `UseWPF` and contains no WPF types.
2. `WebBrowserElementClickedEventArgs` and `HtmlEditorCaretPositionChangeEventArgs` stayed in the
   WPF shell (every consumer is UI-side).
3. `HtmlTagInjectedAttributes` went to `WebPad.Core`, not General (it is the WebView2 preview
   messaging contract, not general-purpose code).
4. The recent-file/snippet models moved *whole* to the DB project with a WPF-free `RelayCommand`
   replacement, rather than being split between projects.
5. Moved types kept their original namespaces (`WebPad.Rendering`, …) to keep the diff minimal
   and behavior-preserving. **Exception:** `WebPad.File` was renamed to `WebPad.SnippetFile`
   (source folders renamed `File/` → `SnippetFile/` in both `WebPad.Core` and `WebPad`) because the
   old name shadowed `System.IO.File` in any file with `using System.IO;`, breaking `File.Exists` /
   `File.WriteAllText` resolution.

### Behavior notes reviewers should double-check in the smoke test

- `WebPadServerManager` now pulls documents through a `Func<SnippetDocument>` provider; the WPF
  control marshals through its `Dispatcher` (equivalent to the old `Dispatcher.InvokeAsync(...).Wait()`).
- `SnippetDocumentControl.CaptureDocument()` snapshots editor text + document state; save/open/clone
  flows go through it.
- `DBManager` is constructed by `MainWindow` with `Settings.Default.DatabaseFilePath` and injected
  into `EditSnippetOptionsWindow`; the SQLite database/tables are still created lazily on first use.