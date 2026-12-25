using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using WebPad.Core;
using WebPad.Models;
using WebPad.Rendering;
using WebPad.SnippetFile;
using WebPad.Utilities;
using WebPadAvalonia.FolderBrowser;
using WebPadAvalonia.Models;

namespace WebPadAvalonia
{
    /// <summary>
    /// The main application window: menu bar, snippet editor tabs (with a folder
    /// browser expander), results preview tab and status bar -- the Avalonia
    /// counterpart of the WPF <c>WebPad.MainWindow</c>.
    ///
    /// The shell is a nac.Forms <see cref="nac.Forms.Form"/> whose DataContext is a real
    /// <c>nac.ViewModelBase.ViewModelBase</c> (<see cref="MainWindowModel"/>); rows are
    /// added through nac.Forms primitives (<c>Tabs</c>/<c>TextFor</c>) and
    /// <c>_Extend_AddRowToHost</c>.  Controls nac.Forms has no primitive for (the dynamic
    /// snippet <see cref="TabControl"/>, the menu with its dynamic Recent submenu and
    /// key gestures) are raw Avalonia controls placed into the same host grid, matching
    /// the WPF layout row for row:
    ///   0 menu (22) / 1 editors (star) / 2 splitter (5) / 3 results (star) / 4 status (22)
    /// </summary>
    public class MainWindowUI
    {
        private static nac.Logging.Logger log = new();

        private readonly nac.Forms.Form _form;
        private readonly Window _win;
        private readonly AppSettings _settings;

        /// <summary>
        /// The main window's view model (a real <c>nac.ViewModelBase</c>), set as the
        /// nac.Forms <c>Form</c>'s DataContext so nac.Forms primitives bind against its
        /// properties instead of a BindableDynamicDictionary.
        /// </summary>
        private readonly MainWindowModel _model;

        /// <summary>
        /// The application-wide database manager, created with the settings-provided
        /// database path and shared with child dialogs (same as the WPF window).
        /// </summary>
        private readonly DBManager _dbManager;

        private readonly PreviewPane _resultsRenderer;
        private readonly FolderBrowserPane _folderBrowser;

        // raw Avalonia controls nac.Forms has no dynamic API for (the dynamic snippet
        // TabControl -- tabs are inserted/removed at runtime -- and the menu, whose
        // model.MenuItem has no InputGesture/ContextMenu support)
        private readonly TabControl _documentTab;
        private readonly MenuItem _menuRecent;
        private readonly MenuItem _menuHideEditorPane;
        private readonly MenuItem _menuHideResultsPane;

        // host-grid row definitions for the editors/splitter/results rows; the pane
        // hide/show commands toggle their heights (WPF: EditorsDefinition /
        // ResultSplitterDefinition / ResultDefinition)
        private RowDefinition _editorsRowDef;
        private RowDefinition _resultSplitterRowDef;
        private RowDefinition _resultRowDef;

        private int _newQueryCount = 0;

        // keeps the window-icon stream alive for the lifetime of the window
        private MemoryStream _iconStream;

        public MainWindowUI(nac.Forms.Form form, AppSettings settings)
        {
            _form = form;
            _settings = settings;
            _win = NativeWindowHelper.GetWindow(form);

            // a real view model as the form's DataContext: nac.Forms primitives
            // (TextFor/List/...) created during Build() bind against this model
            _model = new MainWindowModel();
            _form.DataContext = _model;

            _dbManager = new DBManager(settings.DatabaseFilePath);

            _resultsRenderer = new PreviewPane();
            _resultsRenderer.WebBrowserElementClicked += _resultsRenderer_WebBrowserElementClicked;

            _folderBrowser = new FolderBrowserPane("web,html");
            _folderBrowser.FileDoubleClicked += folderBrowser_FileDoubleClicked;

            _documentTab = new TabControl();

            _menuRecent = new MenuItem { Header = "Recent" };
            _menuHideEditorPane = new MenuItem { Header = "Hide E_ditor Pane", InputGesture = new KeyGesture(Key.E, KeyModifiers.Control) };
            _menuHideResultsPane = new MenuItem { Header = "H_ide Results Pane", InputGesture = new KeyGesture(Key.R, KeyModifiers.Control) };
        }

        /// <summary>
        /// Builds the whole window: preferences, menu, the five host rows, key
        /// gestures, the initial log tab and the first "New Query" document.
        /// Must be called after <c>Form.NewForm()</c> and before <c>Form.Display</c>.
        /// </summary>
        public void Build()
        {
            LoadIcon();
            LoadPreferences();

            BuildMenu();
            BuildEditorRow();
            BuildSplitterRow();
            BuildResultsRow();
            BuildStatusBarRow();
            CaptureRowDefinitions();
            AddKeyBindings();

            AddLogTab();
            log.Info("Application Started");

            CreateNewDocument();

            populateListOfRecentFiles().ContinueWith((t) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    foreach (var entry in t.Result)
                    {
                        AddRecentFileToModel(entry);
                    }
                });
            });
        }

        #region Window chrome (icon / bounds / state)

        private void LoadIcon()
        {
            try
            {
                using (var stream = AssetLoader.Open(new Uri("avares://WebPadAvalonia/Resources/globe.ico")))
                {
                    // copy into a managed MemoryStream so the icon is not tied to the
                    // (disposed) asset stream lifetime
                    _iconStream = new MemoryStream();
                    stream.CopyTo(_iconStream);
                    _iconStream.Position = 0;
                    _win.Icon = new WindowIcon(_iconStream);
                }
            }
            catch (Exception ex)
            {
                // a missing icon must never stop the app from starting
                log.Warn($"Failed to load window icon: {ex.Message}");
            }
        }

        private void LoadPreferences()
        {
            // WPF loaded Top/Left/Width/Height/WindowState from settings; Display()
            // applies the width/height, so only position and state are set here.
            _win.Position = new PixelPoint((int)_settings.WindowLeft, (int)_settings.WindowTop);

            if (Enum.TryParse(_settings.WindowState, out WindowState state))
            {
                _win.WindowState = state;
            }
        }

        /// <summary>
        /// The window's Closing handler (WPF: the OnClosing event + OnClosing
        /// override).  Warns about tabs with unsaved changes and persists the
        /// window/pane preferences.  Returns true to cancel the close.
        /// </summary>
        public bool OnClosing()
        {
            var editedCount = _documentTab.Items
                                    .OfType<TabItem>()
                                    .Where(tab => tab.Tag is SnippetEditorPane)
                                    .Select(tab => (SnippetEditorPane)tab.Tag)
                                    .Where(snippet => snippet.IsModified).Count();

            bool cancel = false;

            if (editedCount > 0)
            {
                if (!NativeMessageBox.ShowOkCancel(String.Format("There {0} with unsaved changes. Are you sure you want to exit?",
                    editedCount == 1 ? "is a tab" : "are " + editedCount + " tabs"),
                    "Unsaved Changes"))
                {
                    // the WPF dialog defaulted to Cancel, which canceled the close
                    cancel = true;
                }
            }

            SavePreferences();
            _settings.Save();

            return cancel;
        }

        private void SavePreferences()
        {
            if (_win.WindowState != WindowState.Minimized)
            {
                _settings.WindowTop = _win.Position.Y;
                _settings.WindowLeft = _win.Position.X;
                _settings.WindowWidth = _win.Bounds.Width;
                _settings.WindowHeight = _win.Bounds.Height;
                _settings.WindowState = _win.WindowState.ToString();
            }

            // pane heights persist as star shares; 0 means the pane is hidden
            _settings.EditorPaneHeight = _editorsRowDef.Height.IsStar ? _editorsRowDef.Height.Value : 0;
            _settings.ResultsPaneHeight = _resultRowDef.Height.IsStar ? _resultRowDef.Height.Value : 0;
        }

        #endregion

        #region Menu

        private void BuildMenu()
        {
            var menu = new Menu();

            // ---- File ----
            var fileMenu = new MenuItem { Header = "_File" };

            var miNew = new MenuItem { Header = "New" };
            miNew.Click += (_s, _e) => ExecuteNew();
            fileMenu.Items.Add(miNew);

            var miOpen = new MenuItem { Header = "Open" };
            miOpen.Click += async (_s, _e) => await ExecuteOpen();
            fileMenu.Items.Add(miOpen);

            // Recent: a dynamic submenu, rebuilt whenever the recent-files list
            // changes (WPF bound it to Model.RecentFiles).  The header itself
            // carries a "Clear" context menu (WPF: RecentFileClearAllItemsMenuItem).
            var miRecentClear = new MenuItem { Header = "Clear" };
            miRecentClear.Click += (_s, _e) => ClearAllRecentFiles();
            var recentClearMenu = new ContextMenu();
            recentClearMenu.Items.Add(miRecentClear);
            _menuRecent.ContextMenu = recentClearMenu;
            fileMenu.Items.Add(_menuRecent);

            var miSave = new MenuItem { Header = "Save" };
            miSave.Click += async (_s, _e) => await ExecuteSave();
            fileMenu.Items.Add(miSave);

            var miSaveAs = new MenuItem { Header = "Save As" };
            miSaveAs.Click += async (_s, _e) => await ExecuteSaveAs();
            fileMenu.Items.Add(miSaveAs);

            fileMenu.Items.Add(new Separator());

            var miExit = new MenuItem { Header = "E_xit", InputGesture = new KeyGesture(Key.F4, KeyModifiers.Alt) };
            miExit.Click += (_s, _e) => ExecuteExit();
            fileMenu.Items.Add(miExit);

            menu.Items.Add(fileMenu);

            // ---- Edit ----
            var editMenu = new MenuItem { Header = "_Edit" };

            var miCopy = new MenuItem { Header = "Copy" };
            miCopy.Click += (_s, _e) => ExecuteClipboard("copy");
            editMenu.Items.Add(miCopy);

            var miCut = new MenuItem { Header = "Cut" };
            miCut.Click += (_s, _e) => ExecuteClipboard("cut");
            editMenu.Items.Add(miCut);

            var miPaste = new MenuItem { Header = "Paste" };
            miPaste.Click += (_s, _e) => ExecuteClipboard("paste");
            editMenu.Items.Add(miPaste);

            editMenu.Items.Add(new Separator());

            var miReferences = new MenuItem { Header = "_References", InputGesture = new KeyGesture(Key.F4) };
            miReferences.Click += async (_s, _e) => await ExecuteReferences();
            editMenu.Items.Add(miReferences);

            var miOptions = new MenuItem { Header = "_Options" };
            miOptions.Click += async (_s, _e) => await ExecuteEditFileOptions();
            editMenu.Items.Add(miOptions);

            menu.Items.Add(editMenu);

            // ---- Build ----
            var buildMenu = new MenuItem { Header = "_Build" };

            var miExecute = new MenuItem { Header = "_Execute", InputGesture = new KeyGesture(Key.F5) };
            miExecute.Click += (_s, _e) => ExecuteBuild();
            buildMenu.Items.Add(miExecute);

            menu.Items.Add(buildMenu);

            // ---- Window ----
            var windowMenu = new MenuItem { Header = "_Window" };

            var miNextPane = new MenuItem { Header = "N_ext Pane", InputGesture = new KeyGesture(Key.F6) };
            miNextPane.Click += (_s, _e) => ExecuteNextPane();
            windowMenu.Items.Add(miNextPane);

            var miPreviousPane = new MenuItem { Header = "P_revious Pane", InputGesture = new KeyGesture(Key.F6, KeyModifiers.Shift) };
            // NOTE: the WPF app never wired this item to a command or gesture;
            // it exists but does nothing, and we keep that behavior.
            windowMenu.Items.Add(miPreviousPane);

            _menuHideEditorPane.Click += (_s, _e) => ExecuteHideEditorPane();
            windowMenu.Items.Add(_menuHideEditorPane);

            _menuHideResultsPane.Click += (_s, _e) => ExecuteHideResultsPane();
            windowMenu.Items.Add(_menuHideResultsPane);

            menu.Items.Add(windowMenu);

            // ---- Browser ----
            var browserMenu = new MenuItem { Header = "_Browser" };

            var miBrowserOpenDefault = new MenuItem { Header = "Open Default Browser" };
            miBrowserOpenDefault.Click += (_s, _e) => ExecuteBrowserDefault();
            browserMenu.Items.Add(miBrowserOpenDefault);

            menu.Items.Add(browserMenu);

            // the menu row mirrors the WPF fixed 22px menu row
            menu.Height = 22;
            _form._Extend_AddRowToHost(menu, rowAutoHeight: false);
        }

        private void AddKeyBindings()
        {
            // the WPF app registered these as InputGestures on its RoutedCommands
            _win.KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.F4),
                Command = new RelayCommand(_ => _ = ExecuteReferences())
            });

            _win.KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.F5),
                Command = new RelayCommand(_ => ExecuteBuild())
            });

            _win.KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.F4, KeyModifiers.Alt),
                Command = new RelayCommand(_ => ExecuteExit())
            });

            _win.KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.F6),
                Command = new RelayCommand(_ => ExecuteNextPane())
            });

            _win.KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.R, KeyModifiers.Control),
                Command = new RelayCommand(_ => ExecuteHideResultsPane())
            });

            _win.KeyBindings.Add(new KeyBinding
            {
                Gesture = new KeyGesture(Key.E, KeyModifiers.Control),
                Command = new RelayCommand(_ => ExecuteHideEditorPane())
            });
        }

        #endregion

        #region Host rows

        private void BuildEditorRow()
        {
            // WPF: DockPanel { Expander(Left) { folder browser + splitter }, TabControl }
            var editorsRow = new DockPanel();

            var folderGrid = new Grid();
            folderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
            folderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });

            Grid.SetColumn(_folderBrowser.Root, 0);
            folderGrid.Children.Add(_folderBrowser.Root);

            var folderSplitter = new GridSplitter
            {
                Width = 5,
                ResizeBehavior = GridResizeBehavior.PreviousAndCurrent,
                ResizeDirection = GridResizeDirection.Columns,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            Grid.SetColumn(folderSplitter, 1);
            folderGrid.Children.Add(folderSplitter);

            var expander = new Expander
            {
                ExpandDirection = ExpandDirection.Left,
                Header = "",
                Content = folderGrid
            };
            DockPanel.SetDock(expander, Dock.Left);
            editorsRow.Children.Add(expander);

            // the TabControl is the DockPanel's last child, so it fills the
            // remaining space (WPF: DockPanel.Dock="Left" + LastChildFill)
            editorsRow.Children.Add(_documentTab);

            _form._Extend_AddRowToHost(editorsRow, rowAutoHeight: false);
        }

        private void BuildSplitterRow()
        {
            var gspResults = new GridSplitter
            {
                Height = 5,
                ResizeDirection = GridResizeDirection.Rows,
                ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };

            _form._Extend_AddRowToHost(gspResults, rowAutoHeight: false);
        }

        private void BuildResultsRow()
        {
            // nac.Forms Tabs: a single static "Result" tab.  The preview WebView is a
            // raw Avalonia control (Avalonia.Controls.WebView) that nac.Forms has no
            // primitive for, so it is dropped into the tab's host grid.
            _form.Tabs(new nac.Forms.model.TabCreationInfo
            {
                Header = "Result",
                Populate = tabForm =>
                {
                    tabForm._Extend_AccessHost(host => host.Children.Add(_resultsRenderer.WebView));
                }
            });
        }

        private void BuildStatusBarRow()
        {
            // nac.Forms TextFor bound to the view model's StatusMessage.  The WPF status
            // bar was a 22px row holding a single TextBlock; the height style reproduces
            // that fixed row.
            _form.TextFor("StatusMessage",
                style: new nac.Forms.model.Style { height = 22 });
        }

        private void CaptureRowDefinitions()
        {
            _form._Extend_AccessHost(host =>
            {
                // rows were added in order: 0=menu, 1=editors, 2=splitter, 3=results, 4=status
                _editorsRowDef = host.RowDefinitions[1];
                _resultSplitterRowDef = host.RowDefinitions[2];
                _resultRowDef = host.RowDefinitions[3];
            });

            // apply the saved pane heights (star shares; 0 = hidden)
            ApplyPaneHeight(_editorsRowDef, _settings.EditorPaneHeight);
            ApplyPaneHeight(_resultRowDef, _settings.ResultsPaneHeight);
        }

        private static void ApplyPaneHeight(RowDefinition rowDef, double share)
        {
            rowDef.Height = share > 0
                ? new GridLength(share, GridUnitType.Star)
                : new GridLength(0);
        }

        #endregion

        #region Recent files

        private Task<System.Collections.Generic.List<RecentFileModel>> populateListOfRecentFiles()
        {
            return Task.Run(() => _dbManager.GetAllRecentFiles().ToList());
        }

        private void AddRecentFileToModel(RecentFileModel file)
        {
            file.OnOpen += (_sender, _args) =>
            {
                OpenRecentFile(_sender as RecentFileModel);
            };

            file.OnRename += (_sender, _args) =>
            {
                _ = RenameRecentFile(_sender as RecentFileModel);
            };

            file.OnRemove += (_sender, _args) =>
            {
                RemoveFromRecentFiles(_sender as RecentFileModel);
            };

            file.OnClearAll += (_sender, _args) =>
            {
                ClearAllRecentFiles();
            };

            _model.RecentFiles.Add(file);

            // WPF's binding refreshed the Recent submenu automatically; rebuild it here
            RebuildRecentFilesMenu();
        }

        private void RebuildRecentFilesMenu()
        {
            _menuRecent.Items.Clear();

            foreach (var file in _model.RecentFiles)
            {
                var item = new MenuItem { Header = file.FileName };
                var captured = file;
                item.Click += (_s, _e) => OpenRecentFile(captured);

                // right-click menu (WPF: the ItemContainerStyle ContextMenu)
                var itemMenu = new ContextMenu();

                var miRename = new MenuItem { Header = "Rename" };
                miRename.Click += async (_s, _e) => await RenameRecentFile(captured);
                itemMenu.Items.Add(miRename);

                var miRemove = new MenuItem { Header = "Remove" };
                miRemove.Click += (_s, _e) => RemoveFromRecentFiles(captured);
                itemMenu.Items.Add(miRemove);

                var miClearAll = new MenuItem { Header = "Clear All" };
                miClearAll.Click += (_s, _e) => ClearAllRecentFiles();
                itemMenu.Items.Add(miClearAll);

                item.ContextMenu = itemMenu;

                _menuRecent.Items.Add(item);
            }
        }

        private void OpenRecentFile(RecentFileModel file)
        {
            var snippet = ToSnippetEditorPane(SnippetFileOpener.Open(file.Path));

            if (snippet != null)
            {
                AddSnippetTab(snippet);
            }
        }

        private async Task RenameRecentFile(RecentFileModel file)
        {
            var newName = await Dialogs.ShowRenameRecentFile(_form, file);

            if (!string.Equals(newName, file.FileName))
            {
                _dbManager.RenameRecentFile(file, newName);
                file.FileName = newName;
            }
        }

        private void RemoveFromRecentFiles(RecentFileModel file)
        {
            _dbManager.RemoveRecentFile(file);
            _model.RecentFiles.Remove(file);
            RebuildRecentFilesMenu();
        }

        private void ClearAllRecentFiles()
        {
            _dbManager.ClearAllRecentFiles();
            _model.RecentFiles.Clear();
            RebuildRecentFilesMenu();
        }

        private async Task handleAddingRecentFile(RecentFileModel file)
        {
            if (await addRecentFile(file) > 0)
            {
                // it was a new recent file so add it to model
                AddRecentFileToModel(file);
            }
        }

        private Task<int> addRecentFile(RecentFileModel file)
        {
            return Task.Run(() =>
            {
                if (_dbManager.AddRecentFileIfNotDuplicate(file))
                {
                    return 1;
                }
                else
                {
                    return -1;
                }
            });
        }

        #endregion

        #region Snippet tabs

        private void AddLogTab()
        {
            var tabItem = new TabItem();
            _documentTab.Items.Insert(0, tabItem);

            tabItem.Header = "Log";
            tabItem.Content = new LogPane(_form, _model).Root;
        }

        private SnippetEditorPane CreateNewDocument(SnippetEditorPane bodyCtrl = null)
        {
            // may need to use a deserialized snippet pane as a clone for a new document
            // so there are things we need to do to clean it up
            if (bodyCtrl != null)
            {
                bodyCtrl.SaveFilePath = "";
            }
            return AddSnippetTab(bodyCtrl: bodyCtrl, tabName: $"New Query {_newQueryCount++}");
        }

        private SnippetEditorPane AddSnippetTab(SnippetEditorPane bodyCtrl = null, string tabName = null)
        {
            var tabItem = new TabItem();
            _documentTab.Items.Insert(0, tabItem);
            _documentTab.SelectedItem = tabItem;

            if (bodyCtrl == null)
            {
                bodyCtrl = new SnippetEditorPane(_form);
            }

            // the WPF tabs carried the SnippetDocumentControl as their Content; here
            // Content is the pane's Grid, so the pane is kept on the Tag instead
            tabItem.Tag = bodyCtrl;

            // docTabHeader template: [Clone context menu] [query name] [X close button]
            var headerCtrl = new StackPanel { Orientation = Orientation.Horizontal };

            var miClone = new MenuItem { Header = "Clone" };
            var capturedTab = tabItem;
            miClone.Click += (_s, _e) => MenuCloneScript_Click(capturedTab);
            var headerMenu = new ContextMenu();
            headerMenu.Items.Add(miClone);
            headerCtrl.ContextMenu = headerMenu;

            var queryNameTB = new TextBlock();
            headerCtrl.Children.Add(queryNameTB);

            var closeBtn = new Button
            {
                Content = "X",
                Background = Brushes.Red,
                Foreground = Brushes.White
            };
            closeBtn.Click += (_s, _e) => CloseTabButton_Click(capturedTab);
            headerCtrl.Children.Add(closeBtn);

            tabItem.Header = headerCtrl;
            tabItem.Content = bodyCtrl.Root;

            UpdateHeaderOfSnippetDocumentControl(bodyCtrl, tabName);

            bodyCtrl.HtmlEditorCaretPositionChangeDelayedEvent += CurrentSnippetDocument_HtmlEditorCaretPositionChangeDelayedEvent;
            bodyCtrl.HtmlEditorTextChangeDelayedEvent += CurrentSnippetDocument_HtmlEditorTextChangeDelayedEvent;

            return bodyCtrl;
        }

        private void UpdateHeaderOfSnippetDocumentControl(SnippetEditorPane ctrl, string tabName = null)
        {
            // find the tab hosting this pane and its header's name TextBlock
            // (WPF used FindVisualParent<TabItem> + FindNameDownTree)
            var tab = _documentTab.Items
                            .OfType<TabItem>()
                            .FirstOrDefault(t => ReferenceEquals(t.Tag, ctrl));

            var headerCtrl = tab?.Header as StackPanel;
            var queryNameTB = headerCtrl?.Children.OfType<TextBlock>().FirstOrDefault();

            if (queryNameTB == null)
            {
                return;
            }

            if (tabName == null)
            {
                // don't blank out the name if there is no save file
                if (!string.IsNullOrWhiteSpace(ctrl.SaveFilePath))
                {
                    queryNameTB.Text = ctrl.SaveFileName;
                }
            }
            else
            {
                queryNameTB.Text = tabName;
            }
        }

        private SnippetEditorPane GetSelectedTabSnippetDocumentControl()
        {
            if (_documentTab.SelectedItem is TabItem currentTab &&
                currentTab.Tag is SnippetEditorPane currentDoc)
            {
                return currentDoc;
            }

            return null;
        }

        private SnippetEditorPane ToSnippetEditorPane(SnippetDocument document)
        {
            if (document == null)
            {
                return null;
            }

            return new SnippetEditorPane(_form)
            {
                CSS = document.Css,
                Html = document.Html,
                Javascript = document.Javascript,
                References = document.References,
                ExternalHtmlPath = document.ExternalHtmlPath,
                SaveFilePath = document.SaveFilePath,
                BaseHref = document.BaseHref
            };
        }

        private void CloseTabButton_Click(TabItem tab)
        {
            if (tab.Tag is SnippetEditorPane document)
            {
                if (document.IsModified &&
                    !NativeMessageBox.ShowOkCancel("You have modified text.  You should save first before closing.  Click cancel to save first.  Click ok to continue on without saving.  You may loose work!!!", "Loose Changes?"))
                {
                    return;
                }

                _documentTab.Items.Remove(tab);

                var snippetControlTabs = _documentTab.Items
                                        .OfType<TabItem>()
                                        .Where(t => t.Tag is SnippetEditorPane);
                if (snippetControlTabs.Any())
                {
                    // just select it, an event handler will take care of everything else
                    snippetControlTabs
                        .Last().IsSelected = true;
                }
                else
                {
                    CreateNewDocument();
                }
            }
        }

        private void MenuCloneScript_Click(TabItem tab)
        {
            if (tab == null)
            {
                NativeMessageBox.ShowError("Something went wrong trying to locate the tab you want to clone.  An application error may be in place.  Check log and report problem.", "Unable to find tab to clone");
                return;
            }

            if (tab.Tag is SnippetEditorPane doc)
            {
                try
                {
                    // use serialization to clone the tab
                    var xmlDoc = SnippetFileSaver.SaveToXDocument(doc.CaptureDocument());

                    var clone = ToSnippetEditorPane(SnippetFileOpener.ParseSnippetFromWebPadXml(xmlDoc));

                    CreateNewDocument(bodyCtrl: clone);
                }
                catch (Exception ex)
                {
                    log.Error($"Failed to clone tab.  Exception: {ex}");
                }
            }
        }

        #endregion

        #region Preview <-> editor sync

        private void _resultsRenderer_WebBrowserElementClicked(object _sender, WebBrowserElementClickedEventArgs args)
        {
            // get current snippet doc
            var currentDocCtrl = GetSelectedTabSnippetDocumentControl();

            if (currentDocCtrl != null)
            {
                currentDocCtrl.SetHTMLEditorPosition(args.LineNumber, args.Column);
            }
        }

        private void CurrentSnippetDocument_HtmlEditorTextChangeDelayedEvent(object sender, EventArgs args)
        {
            var docCtrl = sender as SnippetEditorPane;

            if (docCtrl != null)
            {
                var selectedDoc = this.GetSelectedTabSnippetDocumentControl();

                if (selectedDoc != null)
                {
                    // are we on the doc that fired the event???
                    if (docCtrl != selectedDoc)
                    {
                        docCtrl.HtmlEditorTextChangeDelayedEvent -= CurrentSnippetDocument_HtmlEditorTextChangeDelayedEvent;
                    }

                    // render what we have
                    _resultsRenderer.Render(selectedDoc).ContinueWith(t =>
                    {
                        log.Info("Render completed");
                    });
                }
            }
        }

        private void CurrentSnippetDocument_HtmlEditorCaretPositionChangeDelayedEvent(object sender, HtmlEditorCaretPositionChangeEventArgs args)
        {
            var docCtrl = sender as SnippetEditorPane;

            if (docCtrl != null)
            {
                var selectedDoc = this.GetSelectedTabSnippetDocumentControl();

                if (selectedDoc != null)
                {
                    if (docCtrl != selectedDoc)
                    {
                        // turn the event off, it's not this doc
                        docCtrl.HtmlEditorCaretPositionChangeDelayedEvent -= CurrentSnippetDocument_HtmlEditorCaretPositionChangeDelayedEvent;
                    }

                    // scroll the web browser to the line?
                    this._resultsRenderer.ScrollBrowserTo(args.LineNumber, args.Column);
                }
            }
        }

        private void folderBrowser_FileDoubleClicked(object sender, FileSelectedEventArgs e)
        {
            try
            {
                var snippet = ToSnippetEditorPane(SnippetFileOpener.Open(e.SelectedFile.Path));

                AddSnippetTab(snippet);
            }
            catch (Exception ex)
            {
                NativeMessageBox.ShowError($"Failed to load file from folder browser.  Exception: {ex}", "Failed to load file");
            }
        }

        #endregion

        #region Commands

        private void ExecuteNew()
        {
            CreateNewDocument();
        }

        private async Task ExecuteOpen()
        {
            try
            {
                // determine if we have a file open already
                var currentDoc = GetSelectedTabSnippetDocumentControl();

                // set initial folder to be where our current file is, if we have one
                string initialDirectory = null;
                if (currentDoc != null && File.Exists(currentDoc.SaveFilePath))
                {
                    initialDirectory = Path.GetDirectoryName(currentDoc.SaveFilePath);
                }

                string fileName = await NativeWindowHelper.OpenFileDialogAsync(_win,
                    new[]
                    {
                        ("HTML (*.html)", new[] { "*.html" }),
                        ("HTML (*.htm)", new[] { "*.htm" }),
                        ("WebPad Snippet (*.web)", new[] { "*.web" })
                    },
                    initialDirectory: initialDirectory);

                SnippetEditorPane snippet = null;
                if (!string.IsNullOrWhiteSpace(fileName))
                {
                    snippet = ToSnippetEditorPane(SnippetFileOpener.Open(fileName));
                }

                if (snippet != null)
                {
                    _ = handleAddingRecentFile(new RecentFileModel
                    {
                        Path = snippet.SaveFilePath,
                        FileName = snippet.SaveFileName
                    });

                    AddSnippetTab(snippet);
                }
                else
                {
                    log.Info("Didn't open webpad file, no snippet was found in file");
                }
            }
            catch (Exception ex)
            {
                NativeMessageBox.ShowError(string.Format("Failed to open file.  Exception: {0}", ex), "Failed to Open Web File");
            }
        }

        private async Task ExecuteSave()
        {
            var currentDoc = GetSelectedTabSnippetDocumentControl();

            if (currentDoc == null)
            {
                log.Error("Cannot save selected tab is not a snippet");
                return;
            }

            try
            {
                await SaveDocument(currentDoc, false);
                UpdateHeaderOfSnippetDocumentControl(currentDoc);
            }
            catch (Exception ex)
            {
                NativeMessageBox.ShowError(string.Format("Failed to save web file.  Exception: {0}", ex), "Failed to save web file");
            }
        }

        private async Task ExecuteSaveAs()
        {
            var currentDoc = GetSelectedTabSnippetDocumentControl();

            if (currentDoc == null)
            {
                NativeMessageBox.ShowError("Cannot save as, no document to save in this tab.", "Failed to save as");
                return;
            }

            try
            {
                await SaveDocument(currentDoc, true);
                UpdateHeaderOfSnippetDocumentControl(currentDoc);
            }
            catch (Exception ex)
            {
                NativeMessageBox.ShowError($"Failed to save as.  Exception: {ex}", "Failed to save as");
            }
        }

        /// <summary>
        /// The save logic the WPF SnippetFile.SaveHandler ran, with the save dialog
        /// swapped for the Avalonia storage provider.
        /// </summary>
        private async Task SaveDocument(SnippetEditorPane snippet, bool saveAs)
        {
            string filePath;
            bool newFile = !File.Exists(snippet.SaveFilePath);

            if (newFile || saveAs)
            {
                filePath = await GetNewFilePath(snippet);
            }
            else
            {
                filePath = snippet.SaveFilePath;
            }

            // make sure the filepath is not null or empty, because that might indicate
            // the user canceled out of saving and we want to go back
            if (!string.IsNullOrEmpty(filePath))
            {
                var document = snippet.CaptureDocument();

                SnippetFileSaver.Save(document, filePath);

                // propagate any file-state changes back to the UI pane
                snippet.SaveFilePath = document.SaveFilePath;
                snippet.IsModified = document.IsModified;
            }
        }

        private async Task<string> GetNewFilePath(SnippetEditorPane snippet)
        {
            return await NativeWindowHelper.SaveFileDialogAsync(_win,
                new[]
                {
                    ("HTML (*.html)", new[] { "*.html" }),
                    ("HTML (*.htm)", new[] { "*.htm" }),
                    ("WebPad Snippet (*.web)", new[] { "*.web" })
                },
                defaultExtension: "html");
        }

        private async Task ExecuteReferences()
        {
            var currentDoc = GetSelectedTabSnippetDocumentControl();

            if (currentDoc == null)
            {
                log.Error("Current tab is not a snippet document control so we cannot open referenced");
                return;
            }

            await Dialogs.ShowReferences(_form, currentDoc.References);

            // WPF: currentDoc.References = referencesDialog.GetReferences();
            // the Avalonia dialog edits the collection in place, so there is
            // nothing to reassign here.
            NativeMessageBox.Show(currentDoc.References.GetHtml());
        }

        private async Task ExecuteEditFileOptions()
        {
            var currentDoc = GetSelectedTabSnippetDocumentControl();

            if (currentDoc == null)
            {
                log.Error("Current tab is not a snippet document control so we cannot edit file options");
                return;
            }

            await Dialogs.ShowEditSnippetOptions(_form, currentDoc, _dbManager);
        }

        private void ExecuteBuild()
        {
            var currentDoc = GetSelectedTabSnippetDocumentControl();

            if (currentDoc == null)
            {
                log.Error("Current tab is not a snippet document control so we cannot build");
                return;
            }

            log.Info("Rendering");
            _resultsRenderer.Render(currentDoc).ContinueWith(t =>
            {
                log.Info("Render completed");
            });
        }

        // File Exit Command
        private void ExecuteExit()
        {
            _form.Close();
        }

        private void ExecuteClipboard(string action)
        {
            // WPF routed ApplicationCommands.Copy/Cut/Paste to the focused element;
            // here we target whichever code editor currently has focus.
            var currentDoc = GetSelectedTabSnippetDocumentControl();

            if (currentDoc == null)
            {
                return;
            }

            var editors = new[] { currentDoc.HtmlEditor, currentDoc.JavascriptEditor, currentDoc.CssEditor };
            var focused = editors.FirstOrDefault(e => e.IsKeyboardFocusWithin);

            if (focused == null)
            {
                return;
            }

            focused.Focus();

            switch (action)
            {
                case "copy":
                    focused.Copy();
                    break;
                case "cut":
                    focused.Cut();
                    break;
                case "paste":
                    focused.Paste();
                    break;
            }
        }

        private void ExecuteBrowser(Action<string> cmdWithURL)
        {
            var currentDoc = GetSelectedTabSnippetDocumentControl();

            if (currentDoc == null)
            {
                log.Error("Current tab is not a snippet document control so we cannot Execute Browser");
                return;
            }

            try
            {
                string url = currentDoc.EnsureServer();

                cmdWithURL(url);
            }
            catch (Exception ex)
            {
                NativeMessageBox.ShowError($"Failed to launch browser.  Exception: {ex}", "Failed to navigate browser");
            }
        }

        private void ExecuteBrowserDefault()
        {
            ExecuteBrowser((url) =>
            {
                OpenUrl(url);
            });
        }

        /*
         from: https://stackoverflow.com/questions/4580263/how-to-open-in-default-browser-in-c-sharp
        */
        private void OpenUrl(string url)
        {
            try
            {
                Process.Start(url);
            }
            catch
            {
                // hack because of this: https://github.com/dotnet/corefx/issues/10361
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                {
                    url = url.Replace("&", "^&");
                    Process.Start(new ProcessStartInfo("cmd", $"/c start {url}") { CreateNoWindow = true });
                }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                {
                    Process.Start("xdg-open", url);
                }
                else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                {
                    Process.Start("open", url);
                }
                else
                {
                    throw;
                }
            }
        }

        private void ExecuteNextPane()
        {
            // The WPF app's handler body was entirely commented out (pane focus
            // cycling was never implemented) while the F6 gesture and menu item
            // existed -- keep that exact behavior.
        }

        private void ExecuteHideResultsPane()
        {
            _resultRowDef.Height = (_resultRowDef.Height.IsStar ? new GridLength(0) : new GridLength(CalculateNewPaneHeight(), GridUnitType.Star));
            _resultSplitterRowDef.Height = (_resultSplitterRowDef.Height.Value == 0 ? new GridLength(5) : new GridLength(0));
            _resultSplitterRowDef.MinHeight = _resultSplitterRowDef.MinHeight == 0 ? 5 : 0;
            _menuHideResultsPane.Header = _resultRowDef.Height.Value == 0 ? "Sh_ow Results Pane" : "H_ide Results Pane";
        }

        private void ExecuteHideEditorPane()
        {
            _editorsRowDef.Height = (_editorsRowDef.Height.IsStar ? new GridLength(0) : new GridLength(CalculateNewPaneHeight(), GridUnitType.Star));
            _resultSplitterRowDef.Height = (_resultSplitterRowDef.Height.Value == 0 ? new GridLength(5) : new GridLength(0));
            _resultSplitterRowDef.MinHeight = _resultSplitterRowDef.MinHeight == 0 ? 5 : 0;
            _menuHideEditorPane.Header = _editorsRowDef.Height.Value == 0 ? "Sh_ow Editor Pane" : "H_ide Editor Pane";
        }

        /// <summary>
        /// When the results or editor panes are made visible after being hidden we need
        /// a way to re-calculate the space they should occupy since, when they were
        /// hidden, the others would have filled up the space that remained.
        /// </summary>
        private double CalculateNewPaneHeight()
        {
            double newHeight = 0;

            if (_resultRowDef.Height.Value == 0 && _editorsRowDef.Height.Value == 0)
            {
                newHeight = 300;
            }
            else if (_resultRowDef.Height.Value == 0)
            {
                newHeight = _editorsRowDef.Height.Value / 2;
            }
            else if (_editorsRowDef.Height.Value == 0)
            {
                newHeight = _resultRowDef.Height.Value / 2;
            }

            return newHeight;
        }

        #endregion
    }
}