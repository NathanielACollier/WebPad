using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using WebPadAvalonia.FolderBrowser;
using WebPadAvalonia.Utilities;

namespace WebPadAvalonia
{
    /// <summary>
    /// A local file-system tree browser (Desktop / My Documents / Favorites / user
    /// profile / drives) with lazy child population and a file-extension filter.
    /// Avalonia counterpart of the WPF
    /// <c>WebPad.Dependencies.General.WPFUserControls.LocalFolderBrowser.LocalFolderBrowser</c>,
    /// rebuilt on a raw Avalonia <see cref="TreeView"/> (nac.Forms has no tree control).
    /// </summary>
    public class FolderBrowserPane
    {
        private static nac.Logging.Logger log = new();

        public event EventHandler<FolderSelectedEventArgs> FolderSelected;
        public event EventHandler<FileSelectedEventArgs> FileSelected;
        public event EventHandler<FileSelectedEventArgs> FileDoubleClicked;

        private readonly TreeView _tree;
        private readonly string[] _fileExtensions;

        private readonly IImage _folderIcon;
        private readonly IImage _fileIcon;

        /// <summary>The root control of this pane.</summary>
        public Control Root { get; }

        public FolderBrowserPane(string fileExtensions = null)
        {
            _fileExtensions = ParseExtensions(fileExtensions);

            _folderIcon = LoadIcon("avares://WebPadAvalonia/Resources/Images/folder.png");
            _fileIcon = LoadIcon("avares://WebPadAvalonia/Resources/Images/file.png");

            _tree = new TreeView();
            _tree.SelectionChanged += Tree_SelectionChanged;

            var root = new DockPanel();

            var header = new TextBlock
            {
                Text = "My Computer",
                FontWeight = FontWeight.Bold,
                FontFamily = new FontFamily("Arial Black"),
                FontSize = 14
            };
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            root.Children.Add(_tree); // last child fills the remaining space

            Root = root;

            AddRootFolders();
        }

        private static IImage LoadIcon(string avaresUri)
        {
            try
            {
                using var stream = AssetLoader.Open(new Uri(avaresUri));
                var ms = new MemoryStream();
                stream.CopyTo(ms);
                ms.Position = 0;
                return new Bitmap(ms);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Parses a WPF-style filter string ("web,html" or "*.web;*.html") into a list of
        /// bare extensions (no leading dot/wildcard).  Mirrors LocalFolderBrowser.FileExtensionsList.
        /// </summary>
        private static string[] ParseExtensions(string fileExtensions)
        {
            if (string.IsNullOrWhiteSpace(fileExtensions))
            {
                return Array.Empty<string>();
            }

            return fileExtensions
                .Split(',', ';', ' ', '\t', '\n')
                .Where(str => !string.IsNullOrWhiteSpace(str))
                .Select(str =>
                {
                    str = str.Trim();
                    if (str.StartsWith("*."))
                    {
                        str = str.Substring(2);
                    }
                    if (str.StartsWith("."))
                    {
                        str = str.Substring(1);
                    }
                    return str;
                })
                .Where(str => !string.IsNullOrWhiteSpace(str))
                .ToArray();
        }

        private void AddRootFolders()
        {
            Task.Run(() =>
            {
                try
                {
                    // create special folders (Top level Desktop)
                    string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                    AddRootFolder("Desktop", desktopPath);

                    string myDocumentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    AddRootFolder("My Documents", myDocumentsPath);

                    string userProfilePath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    string linksFolderPath = Path.Combine(userProfilePath, "Links"); // this is where Favorites that appears in Windows Explorer is
                    AddRootFolder("Favorites", linksFolderPath);

                    AddRootFolder(Environment.UserName, userProfilePath);

                    foreach (var drive in DriveInfo.GetDrives())
                    {
                        AddRootFolder(drive.Name, drive.Name);
                    }
                }
                catch (Exception ex)
                {
                    NativeMessageBox.ShowError(string.Format("Failed to add root folders.  Exception: {0}", ex),
                        "Failed to add root folders");
                }
            });
        }

        private void AddRootFolder(string name, string path)
        {
            var folder = new FolderModel { Name = name, Path = path };

            Dispatcher.UIThread.Post(() =>
            {
                _tree.Items.Add(CreateNode(folder));
            });
        }

        /// <summary>
        /// Builds a TreeViewItem for a folder or file node.  Folders get a placeholder
        /// child so the expand toggle shows; children are populated lazily on expand.
        /// </summary>
        private TreeViewItem CreateNode(FileSystemNodeModel node)
        {
            var item = new TreeViewItem();
            item.Tag = node;
            item.Header = BuildNodeHeader(node);

            if (node is FolderModel folder)
            {
                // add a placeholder child so the expander toggle is shown (the WPF
                // control added an empty FolderModel child for the same reason)
                folder.Children.Add(new FolderModel());
                item.Items.Add(new TreeViewItem { Header = string.Empty });

                item.Expanded += async (_s, _args) =>
                {
                    await PopulateFolderAsync(folder, item);
                };
            }
            else
            {
                item.DoubleTapped += (_s, _args) =>
                {
                    FileDoubleClicked?.Invoke(this, new FileSelectedEventArgs { SelectedFile = node as FileModel });
                };
            }

            return item;
        }

        private Control BuildNodeHeader(FileSystemNodeModel node)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal };

            var icon = node is FolderModel ? _folderIcon : _fileIcon;
            if (icon != null)
            {
                panel.Children.Add(new Image { Source = icon, Width = 15, Height = 15 });
            }

            panel.Children.Add(new TextBlock
            {
                Text = node.Name,
                FontWeight = FontWeight.Bold,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            });

            // context menu: Open Folder (folders only) - mirrors the WPF ContextMenu
            if (node is FolderModel folder)
            {
                var openFolderMenuItem = new MenuItem { Header = "Open Folder" };
                openFolderMenuItem.Click += (_s, _args) =>
                {
                    Process.Start("explorer.exe", folder.Path);
                };

                var contextMenu = new ContextMenu();
                contextMenu.Items.Add(openFolderMenuItem);
                panel.ContextMenu = contextMenu;
            }

            return panel;
        }

        private void Tree_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_tree.SelectedItem is TreeViewItem item && item.Tag is FileSystemNodeModel node)
            {
                if (node is FolderModel folder)
                {
                    FolderSelected?.Invoke(this, new FolderSelectedEventArgs { SelectedFolder = folder });
                }
                else if (node is FileModel file)
                {
                    FileSelected?.Invoke(this, new FileSelectedEventArgs { SelectedFile = file });
                }
            }
        }

        /// <summary>
        /// Lazily populates a folder's children on a background thread (large folders must
        /// not block the UI), then marshals the results back to the UI thread.
        /// </summary>
        private async Task PopulateFolderAsync(FolderModel parentFolder, TreeViewItem parentItem)
        {
            parentFolder.Busy = true;

            List<FileSystemNodeModel> children = null;

            await Task.Run(() =>
            {
                children = PopulateChildren(parentFolder);
            });

            parentFolder.Busy = false;

            // marshal to the UI thread
            Dispatcher.UIThread.Post(() =>
            {
                parentItem.Items.Clear();

                if (children != null && children.Any())
                {
                    foreach (var child in children)
                    {
                        parentItem.Items.Add(CreateNode(child));
                    }
                }
                else
                {
                    // nothing (or an error) - add back a placeholder and de-expand so the
                    // user could try expanding it again (mirrors the WPF behaviour)
                    parentItem.Items.Add(new TreeViewItem { Header = string.Empty });
                    parentItem.IsExpanded = false;
                }
            });
        }

        private List<FileSystemNodeModel> PopulateChildren(FolderModel parentFolder)
        {
            var children = new List<FileSystemNodeModel>();

            if (!Directory.Exists(parentFolder.Path))
            {
                return children;
            }

            try
            {
                // enumerate shortcuts
                foreach (string shortcutFile in Directory.EnumerateFiles(parentFolder.Path, "*.lnk",
                             SearchOption.TopDirectoryOnly))
                {
                    // alot of win32 encapsulated stuff is going on here, so stick it in a try/catch
                    try
                    {
                        string shortcutName = Path.GetFileNameWithoutExtension(shortcutFile);
                        string resolvedPath = FileSystemShortcutHandler.ResolveShortcut(shortcutFile);

                        // determine if it's a directory
                        var fileAttrs = File.GetAttributes(resolvedPath);

                        // fileAttrs is a bitmask, so we have to use the & bitwise operater
                        if ((fileAttrs & FileAttributes.Directory) == FileAttributes.Directory)
                        {
                            children.Add(new FolderModel { Name = shortcutName, Path = resolvedPath });
                        }
                    }
                    catch
                    {
                        // shortcut didn't work out (But I don't think we need an error message)
                    }
                }

                // enumerate directories
                foreach (string directoryPath in Directory.EnumerateDirectories(parentFolder.Path, "*.*",
                             SearchOption.TopDirectoryOnly))
                {
                    var dirInfo = new DirectoryInfo(directoryPath);
                    children.Add(new FolderModel { Name = dirInfo.Name, Path = directoryPath });
                }

                // enumerate files
                foreach (string filePath in Directory.EnumerateFiles(parentFolder.Path, "*.*",
                             SearchOption.TopDirectoryOnly))
                {
                    var fileInfo = new FileInfo(filePath);

                    if (_fileExtensions.Length == 0 ||
                        _fileExtensions.Any(ext => string.Equals(fileInfo.Extension, "." + ext,
                            StringComparison.OrdinalIgnoreCase)))
                    {
                        children.Add(new FileModel { Name = fileInfo.Name, Path = filePath });
                    }
                }
            }
            catch (Exception ex)
            {
                // ignore folders that had exceptions (They will de-expand)
                log.Warn($"Failed to populate folder [{parentFolder.Path}]: {ex.Message}");
            }

            return children;
        }
    }
}