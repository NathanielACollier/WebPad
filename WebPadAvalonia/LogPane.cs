using System;
using System.Collections.ObjectModel;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace WebPadAvalonia
{
    /// <summary>
    /// A single log line shown in the <see cref="LogPane"/>.  Avalonia counterpart of the
    /// WPF <c>WebPad.Dependencies.General.WPFUserControls.LogViewer.LogEntry</c>.
    /// </summary>
    public class LogEntry
    {
        public DateTime DateTime { get; set; }

        public int Index { get; set; }

        public string Message { get; set; }

        public string Level { get; set; }

        public string LoggerName { get; set; }
    }

    /// <summary>
    /// The application log viewer tab: streams nac.Logging messages (newest first),
    /// colour-codes the level, and supports export-to-CSV and clear.  Avalonia
    /// counterpart of the WPF
    /// <c>WebPad.Dependencies.General.WPFUserControls.LogViewer.LogViewerControl</c>.
    /// </summary>
    public class LogPane
    {
        private static nac.Logging.Logger log = new();

        private readonly ObservableCollection<LogEntry> _logEntries = new();
        private readonly Window _win;
        private readonly TextBlock _countText;

        /// <summary>The root control of this pane.</summary>
        public Control Root { get; }

        public LogPane(Window win)
        {
            _win = win;

            _countText = new TextBlock();
            UpdateCount();

            var root = new DockPanel();

            // top: Export / Clear buttons
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };

            var exportButton = new Button { Content = "Export", Margin = new Avalonia.Thickness(5, 0, 5, 0) };
            exportButton.Click += async (_s, _args) => await ExportLogButton_Click();
            buttons.Children.Add(exportButton);

            var clearButton = new Button { Content = "Clear", Margin = new Avalonia.Thickness(5, 0, 5, 0) };
            clearButton.Click += (_s, _args) => ClearLogButton_Click();
            buttons.Children.Add(clearButton);

            DockPanel.SetDock(buttons, Dock.Top);
            root.Children.Add(buttons);

            // count
            DockPanel.SetDock(_countText, Dock.Top);
            root.Children.Add(_countText);

            // the entries list
            var list = new ListBox { ItemsSource = _logEntries };
            list.ItemTemplate = new FuncDataTemplate<LogEntry>((entry, nameScope) => BuildEntryRow(entry));
            root.Children.Add(list); // last child fills the remaining space

            Root = root;

            _logEntries.CollectionChanged += (_s, _args) => UpdateCount();

            // subscribe to the logging notification appender so we receive every log message
            nac.Logging.Appenders.Notification.Setup(onNewMessage: (args) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    var newEntry = new LogEntry
                    {
                        DateTime = DateTime.Now,
                        Message = args.Message,
                        Level = args.Level.ToString(),
                        LoggerName = $"{args.CallingClassType.FullName}.{args.CallingMemberName}"
                    };

                    _logEntries.Insert(0, newEntry); // insert at top so we don't have to do fancy scrolling
                });
            });
        }

        private Control BuildEntryRow(LogEntry entry)
        {
            var brush = entry.Level switch
            {
                "ERROR" => Brushes.Red,
                "WARN" => Brushes.Orange,
                "DEBUG" => Brushes.Blue,
                _ => Brushes.Black
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var dateTime = new TextBlock
            {
                Text = entry.DateTime.ToString(),
                FontWeight = FontWeight.Bold,
                Margin = new Avalonia.Thickness(5, 0, 5, 0)
            };
            Grid.SetColumn(dateTime, 0);
            grid.Children.Add(dateTime);

            var level = new TextBlock { Text = entry.Level, FontWeight = FontWeight.Bold, Margin = new Avalonia.Thickness(0, 0, 5, 0), Foreground = brush };
            Grid.SetColumn(level, 1);
            grid.Children.Add(level);

            var loggerName = new TextBlock { Text = entry.LoggerName, FontWeight = FontWeight.Bold, Margin = new Avalonia.Thickness(0, 0, 5, 0) };
            Grid.SetColumn(loggerName, 2);
            grid.Children.Add(loggerName);

            var message = new TextBlock { Text = entry.Message, Foreground = brush, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(message, 3);
            grid.Children.Add(message);

            return grid;
        }

        private void UpdateCount()
        {
            _countText.Text = $"{_logEntries.Count} Items";
        }

        private async Task ExportLogButton_Click()
        {
            // prompt the user for where to save, and then save it as csv
            var filePath = await NativeWindowHelper.SaveFileDialogAsync(
                _win,
                new[] { ("CSV Files (*.csv)", new[] { "*.csv" }) },
                defaultExtension: "csv",
                title: "Export Log");

            if (string.IsNullOrWhiteSpace(filePath))
            {
                return; // cancelled
            }

            if (!filePath.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            {
                filePath += ".csv";
            }

            var logTable = new DataTable();
            foreach (var name in new[] { "Index", "Date", "Level", "LoggerName", "Message" })
            {
                logTable.Columns.Add(name);
            }

            foreach (var entry in _logEntries)
            {
                var row = logTable.NewRow();
                row["Index"] = entry.Index;
                row["Date"] = $"{entry.DateTime:yyyy-MM-dd hh:mm:ss tt}";
                row["Level"] = entry.Level;
                row["LoggerName"] = entry.LoggerName;
                row["Message"] = entry.Message;
                logTable.Rows.Add(row);
            }

            SaveDataTableToCsv(filePath, logTable);

            var clearQuestionMsg = NativeMessageBox.ShowYesNo("Do you want to clear log?", "");
            if (clearQuestionMsg)
            {
                ClearLog();
            }
        }

        private static void SaveDataTableToCsv(string filePath, DataTable table)
        {
            using var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.Delete);
            using var fout = new StreamWriter(fs);

            // build header
            fout.WriteLine(BuildLine(table.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToArray()));

            // build rows
            foreach (DataRow row in table.Rows)
            {
                fout.WriteLine(BuildLine(row.ItemArray.Select(i => i?.ToString() ?? "").ToArray()));
            }
        }

        private static string BuildLine(params string[] CsvColumns)
        {
            StringBuilder sb = new StringBuilder();
            string prefix = "";
            foreach (string temp in CsvColumns)
            {
                if (temp.Contains('"') || temp.Contains(','))
                {
                    sb.Append(prefix);
                    sb.Append("\"");
                    sb.Append(temp.Replace("\"", "\"\""));
                    sb.Append("\"");
                }
                else
                {
                    sb.Append(prefix);
                    sb.Append(temp);
                }
                prefix = ",";
            }
            return sb.ToString();
        }

        private void ClearLog()
        {
            _logEntries.Clear();
        }

        private void ClearLogButton_Click()
        {
            // the WPF control asked Yes/No/Cancel; our helper offers OK/Cancel which is
            // close enough (OK == yes == clear)
            if (NativeMessageBox.ShowOkCancel("Are you sure you want to clear the log?", "", warning: false))
            {
                ClearLog();
            }
        }
    }
}