using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using WebPad.Rendering;
using WebPad.Utilities;

namespace WebPadAvalonia
{
    /// <summary>
    /// The modal child dialogs, each hosted as a nac.Forms child form shown with
    /// <c>DisplayChildForm(isDialog: true)</c> (the Avalonia counterpart of the WPF
    /// <c>Window.ShowDialog()</c> dialogs).
    /// </summary>
    public static class Dialogs
    {
        private static nac.Logging.Logger log = new();

        /// <summary>
        /// The "References" dialog: an editable list of script/style references.  Mirrors
        /// the WPF <c>WebPad.ReferencesWindow</c> (a DataGrid of two-way bound URL text
        /// boxes with add/delete rows).  The collection is edited in place through
        /// <see cref="ReferenceRowModel"/> adapters, so the caller's <see cref="References"/>
        /// instance reflects the changes when the dialog closes.
        /// </summary>
        public static async Task ShowReferences(nac.Forms.Form mainForm, References references)
        {
            IEnumerable<ReferenceRowModel> selected = null;

            // The WPF grid bound directly to the References collection; nac.Forms list rows
            // need an INotifyPropertyChanged item, so wrap each Reference in an adapter that
            // writes Url changes straight back to the wrapped Reference (two-way, like WPF).
            var rows = new ObservableCollection<ReferenceRowModel>(
                references.Select(r => new ReferenceRowModel(r)));

            await mainForm.DisplayChildForm(
                setupChildForm: cf =>
                {
                    cf.Title = "References";

                    cf.Model["references"] = rows;

                    cf.List<ReferenceRowModel>("references",
                        populateItemRow: rowForm =>
                        {
                            // each row is a text box bound two-way to the Reference's Url
                            rowForm.TextBoxFor("Url");
                        },
                        onSelectionChanged: (sel) => selected = sel);

                    cf.HorizontalStack(hori =>
                    {
                        hori.Button("Add", onClick: async () =>
                        {
                            var newRef = new Reference();
                            references.Add(newRef);
                            rows.Add(new ReferenceRowModel(newRef));
                        });

                        hori.Button("Remove", onClick: async () =>
                        {
                            if (selected != null)
                            {
                                foreach (var row in selected.ToList())
                                {
                                    rows.Remove(row);
                                    references.Remove(row.Reference);
                                }
                            }
                        });
                    });
                },
                height: 300,
                width: 500,
                useIsolatedModelForThisChildForm: true,
                isDialog: true);
        }

        /// <summary>
        /// The "Rename recent file" dialog.  Mirrors the WPF <c>MainWindow.RenameRecentFile</c>
        /// prompt.  Returns the edited file name, or null if the dialog could not be shown.
        /// </summary>
        public static async Task<string> ShowRenameRecentFile(nac.Forms.Form mainForm,
            WebPad.Models.RecentFileModel file)
        {
            nac.Forms.Form childForm = null;

            await mainForm.DisplayChildForm(
                setupChildForm: cf =>
                {
                    childForm = cf;
                    cf.Title = "Rename";

                    // pre-populate the text box with the current name
                    cf.Model["FileName"] = file.FileName;
                    cf.TextBoxFor("FileName");

                    cf.Button("OK", onClick: async () =>
                    {
                        cf.Close();
                    });
                },
                height: 150,
                width: 400,
                useIsolatedModelForThisChildForm: true,
                isDialog: true);

            return childForm?.Model["FileName"] as string;
        }

        /// <summary>
        /// The "Edit snippet options" dialog: external HTML template path + base href.
        /// Mirrors the WPF <c>WebPad.ChildWindows.EditSnippetOptionsWindow</c>.  Changes
        /// are written back to <paramref name="doc"/> (and newly-picked snippets to the db),
        /// exactly like the WPF version.
        /// </summary>
        public static async Task ShowEditSnippetOptions(nac.Forms.Form mainForm,
            SnippetEditorPane doc,
            DBManager dbManager)
        {
            var win = NativeWindowHelper.GetWindow(mainForm);

            await mainForm.DisplayChildForm(
                setupChildForm: cf =>
                {
                    cf.Title = "EditSnippetOptionsWindow";

                    // initialise the model from the document
                    setExternalHtmlPathFromRelativePath(cf, doc);
                    cf.Model["BaseHref"] = doc.BaseHref;

                    cf.VerticalStack(vert =>
                    {
                        // Row 1: External HTML Template Path (label + "..." browse button + path)
                        vert.HorizontalGroup(row =>
                        {
                            row.Text("External HTML Template Path",
                                style: new nac.Forms.model.Style { widthPercent = 30 });

                            row.Button("...",
                                onClick: async () => await OpenOrChangeFileButton_Click(cf, doc, dbManager, win),
                                style: new nac.Forms.model.Style { fontWeight = Avalonia.Media.FontWeight.Bold });

                            // attach the recent-snippets context menu to the "..." button that
                            // was just added to this row (nac.Forms has no context-menu API on
                            // its Button primitive, so reach into the row host -- the same
                            // control the WPF XAML styled via Button.ContextMenu)
                            row._Extend_AccessHost(host =>
                            {
                                var browseButton = host.Children.OfType<Button>().LastOrDefault();
                                if (browseButton != null)
                                {
                                    AttachRecentSnippetsContextMenu(browseButton, cf, doc, dbManager);
                                }
                            });

                            row.TextBoxFor("ExternalHtmlTemplatePath",
                                style: new nac.Forms.model.Style { widthPercent = 60 });
                        });

                        // Row 2: Base href (live-saved on every change, like the WPF
                        // BaseHrefTextBox_TextChanged handler)
                        vert.HorizontalGroup(row =>
                        {
                            row.Text("Base href",
                                style: new nac.Forms.model.Style { widthPercent = 30 });

                            row.TextBoxFor("BaseHref",
                                style: new nac.Forms.model.Style { widthPercent = 60 },
                                onTextChanged: (val) =>
                                {
                                    if (doc != null)
                                    {
                                        doc.BaseHref = val;
                                    }
                                });
                        });

                        // Row 3: Save button
                        vert.Button("Save", onClick: async () =>
                        {
                            if (doc != null)
                            {
                                log.Info("Saving options");
                                saveBaseHref(cf, doc);
                                saveExternalHtmlSetting(cf, doc);
                            }
                        });
                    });
                },
                height: 300,
                width: 400,
                useIsolatedModelForThisChildForm: true,
                isDialog: true);
        }

        private static void setExternalHtmlPathFromRelativePath(nac.Forms.Form cf, SnippetEditorPane doc)
        {
            if (string.IsNullOrWhiteSpace(doc.ExternalHtmlPath) ||
                string.IsNullOrWhiteSpace(doc.SaveFilePath))
            {
                log.Error("RelativePath or SaveFilePath is null or empty");
                return;
            }

            var absolute = PathUtilities.MakeAbsolutePath(full: doc.SaveFilePath, relative: doc.ExternalHtmlPath);
            cf.Model["ExternalHtmlTemplatePath"] = absolute;
        }

        private static async Task OpenOrChangeFileButton_Click(nac.Forms.Form cf, SnippetEditorPane doc,
            DBManager dbManager, Window win)
        {
            var currentPath = cf.Model["ExternalHtmlTemplatePath"] as string;

            string initialDirectory = null;
            if (!string.IsNullOrWhiteSpace(currentPath) && File.Exists(currentPath))
            {
                initialDirectory = Path.GetDirectoryName(currentPath);
            }

            var fileName = await NativeWindowHelper.OpenFileDialogAsync(
                win,
                new[] { ("HTML (*.html)", new[] { "*.html" }) },
                initialDirectory: initialDirectory,
                title: "Open");

            if (!string.IsNullOrWhiteSpace(fileName) &&
                !string.Equals(currentPath, fileName, StringComparison.OrdinalIgnoreCase))
            {
                cf.Model["ExternalHtmlTemplatePath"] = fileName;
                await handleAddingRecentSnippetToModel(cf, doc, dbManager);
                saveExternalHtmlSetting(cf, doc);
            }
        }

        private static async Task handleAddingRecentSnippetToModel(nac.Forms.Form cf, SnippetEditorPane doc,
            DBManager dbManager)
        {
            var path = cf.Model["ExternalHtmlTemplatePath"] as string;

            var s = new WebPad.Models.RecentHtmlSnippet
            {
                BaseFilePath = doc.SaveFilePath,
                FilePath = path,
                FileName = Path.GetFileName(path)
            };

            var didAdd = await Task.Run(() => dbManager.AddRecentHtmlSnippetIfNotDuplicate(s));
            if (didAdd)
            {
                // the WPF version added the new snippet to the bound recent-snippets list;
                // do the same by appending it to the live context menu
                appendRecentSnippetToContextMenu(cf, doc, s);
            }
        }

        private static void saveExternalHtmlSetting(nac.Forms.Form cf, SnippetEditorPane doc)
        {
            var path = cf.Model["ExternalHtmlTemplatePath"] as string;

            if (File.Exists(doc.SaveFilePath))
            {
                if (File.Exists(path))
                {
                    doc.ExternalHtmlPath = PathUtilities.MakeRelativePath(doc.SaveFilePath, path);
                    doc.Html = File.ReadAllText(path);
                }
                else
                {
                    log.Error($"External html file path [{path}] does not exist");
                }
            }
        }

        private static void saveBaseHref(nac.Forms.Form cf, SnippetEditorPane doc)
        {
            doc.BaseHref = cf.Model["BaseHref"] as string;
        }

        private static void AttachRecentSnippetsContextMenu(Button browseButton, nac.Forms.Form cf,
            SnippetEditorPane doc, DBManager dbManager)
        {
            var contextMenu = new ContextMenu();
            var recentHeader = new MenuItem { Header = "RecentFiles" };
            contextMenu.Items.Add(recentHeader);
            browseButton.ContextMenu = contextMenu;

            // remembers the submenu so a newly-added snippet can be appended live
            // (mirrors the WPF binding to the RecentSnippets collection)
            recentSnippetsMenuHeader = recentHeader;

            // load the recent html snippets (same source the WPF version bound to)
            _ = Task.Run(() =>
            {
                try
                {
                    IEnumerable<WebPad.Models.RecentHtmlSnippet> snippets;
                    var basePath = doc.SaveFilePath;
                    if (string.IsNullOrWhiteSpace(basePath))
                    {
                        snippets = dbManager.GetAllRecentHtmlSnippets();
                    }
                    else
                    {
                        snippets = dbManager.GetAllRecentHTMLSnippetsForBasePath(basePath);
                    }

                    foreach (var snippet in snippets.ToList())
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            addRecentSnippetMenuItem(recentHeader, cf, doc, snippet);
                        });
                    }
                }
                catch (Exception ex)
                {
                    log.Error($"Failed to load recent snippets.  Exception: {ex}");
                }
            });
        }

        // the live "RecentFiles" submenu of the EditSnippetOptions dialog, so newly added
        // snippets can be appended without rebuilding the menu (mirrors the WPF binding)
        private static MenuItem recentSnippetsMenuHeader;

        private static void appendRecentSnippetToContextMenu(nac.Forms.Form cf, SnippetEditorPane doc,
            WebPad.Models.RecentHtmlSnippet snippet)
        {
            if (recentSnippetsMenuHeader == null)
            {
                return; // menu not built yet (or dialog closed); it is rebuilt on next open
            }

            Dispatcher.UIThread.Post(() =>
            {
                addRecentSnippetMenuItem(recentSnippetsMenuHeader, cf, doc, snippet);
            });
        }

        private static void addRecentSnippetMenuItem(MenuItem recentHeader, nac.Forms.Form cf,
            SnippetEditorPane doc, WebPad.Models.RecentHtmlSnippet snippet)
        {
            var item = new MenuItem { Header = snippet.FileName };
            var captured = snippet;
            item.Click += (_s, _args) =>
            {
                // WPF: snippet.OnOpen -> model.ExternalHtmlTemplatePath = snippet.FilePath;
                //        saveExternalHtmlSetting();
                cf.Model["ExternalHtmlTemplatePath"] = captured.FilePath;
                saveExternalHtmlSetting(cf, doc);
            };
            recentHeader.Items.Add(item);
        }
    }

    /// <summary>
    /// A list-row adapter around a <see cref="Reference"/> so the nac.Forms list can bind a
    /// two-way URL text box (nac.Forms rows need an INotifyPropertyChanged item; the WPF
    /// DataGrid bound the POCO directly).  Url changes are written straight back to the
    /// wrapped Reference, so the caller's collection stays edited-in-place.
    /// </summary>
    internal class ReferenceRowModel : INotifyPropertyChanged
    {
        private readonly Reference _reference;
        private string _url;

        public ReferenceRowModel(Reference reference)
        {
            _reference = reference;
            _url = reference.Url;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public Reference Reference
        {
            get { return _reference; }
        }

        public string Url
        {
            get { return _url; }
            set
            {
                _url = value;
                _reference.Url = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Url)));
            }
        }
    }
}
