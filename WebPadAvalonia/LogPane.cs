using System;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using WebPadAvalonia.Models;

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
    ///
    /// The pane is itself a nac.Forms <c>Form</c> (its host grid is the tab content): the
    /// toolbar buttons, the item-count text and the entries list are all nac.Forms
    /// primitives bound against the <see cref="MainWindowModel"/> DataContext -- no
    /// BindableDynamicDictionary is involved.
    /// </summary>
    public class LogPane
    {
        private static nac.Logging.Logger log = new();

        private readonly MainWindowModel _model;
        private readonly Window _win;

        /// <summary>The root control of this pane.</summary>
        public Control Root { get; private set; }

        public LogPane(nac.Forms.Form mainForm, MainWindowModel model)
        {
            _model = model;
            _win = NativeWindowHelper.GetWindow(mainForm);

            // the log pane shares the main form's app + model, whose DataContext is the
            // MainWindowModel view model, so every primitive below binds against it
            var form = new nac.Forms.Form(mainForm);

            // top: Export / Clear buttons
            form.HorizontalStack(hori =>
            {
                hori.Button("Export", onClick: async () => await ExportLogButton_Click());
                hori.Button("Clear", onClick: () =>
                {
                    ClearLogButton_Click();
                    return Task.CompletedTask;
                });
            });

            // the item count
            form.TextFor("LogCount");

            // the entries list (newest first)
            form.List<LogEntry>("LogEntries", populateItemRow: BuildEntryRow);

            form._Extend_AccessHost(host =>
            {
                Root = host;

                // buttons + count rows size to their content; the list fills the rest
                host.RowDefinitions[0].Height = GridLength.Auto;
                host.RowDefinitions[1].Height = GridLength.Auto;
                host.RowDefinitions[2].Height = new GridLength(1, GridUnitType.Star);
            });

            _model.LogEntries.CollectionChanged += (_s, _args) => UpdateCount();

            // subscribe to the logging notification appender so we receive every log message
            nac.Logging.Appenders.Notification.Setup(onNewMessage: (args) =>
            {
                /*
                 nac.Forms logs on every binding update (log.Debug in ConvertFromModelToUI)
                 and on every host-child add (log.Info in AddHostChild).  Inserting an
                 entry for those would feed the pane into an infinite
                 insert -> log -> insert loop -- exactly why nac.Forms' own UITesterApp
                 skips nac.Forms-sourced messages here.  Do the same.
                */
                if (args.CallingClassType?.Assembly == typeof(nac.Forms.Form).Assembly)
                {
                    return;
                }

                Dispatcher.UIThread.Post(() =>
                {
                    var newEntry = new LogEntry
                    {
                        DateTime = DateTime.Now,
                        Message = args.Message,
                        Level = args.Level.ToString(),
                        LoggerName = $"{args.CallingClassType.FullName}.{args.CallingMemberName}"
                    };

                    _model.LogEntries.Insert(0, newEntry); // insert at top so we don't have to do fancy scrolling
                });
            });

            UpdateCount();
        }

        /// <summary>
        /// Builds one log-entry row with nac.Forms primitives.  The row form's DataContext
        /// is the <see cref="LogEntry"/> itself, so the columns are plain (immutable)
        /// <c>Text</c> values; the level colour comes from a per-item <c>Style</c>.
        /// </summary>
        private void BuildEntryRow(nac.Forms.Form rowForm)
        {
            var entry = rowForm.DataContext as LogEntry;

            if (entry == null)
            {
                return;
            }

            var color = entry.Level switch
            {
                "ERROR" => Colors.Red,
                "WARN" => Colors.Orange,
                "DEBUG" => Colors.Blue,
                _ => Colors.Black
            };

            rowForm.HorizontalGroup(group =>
            {
                group.Text(entry.DateTime.ToString(),
                    style: new nac.Forms.model.Style { widthPercent = 25, fontWeight = FontWeight.Bold });

                group.Text(entry.Level,
                    style: new nac.Forms.model.Style { widthPercent = 10, fontWeight = FontWeight.Bold, foregroundColor = color });

                group.Text(entry.LoggerName,
                    style: new nac.Forms.model.Style { widthPercent = 25, fontWeight = FontWeight.Bold });

                group.Text(entry.Message,
                    style: new nac.Forms.model.Style { widthPercent = 40, foregroundColor = color });
            });

            // nac.Forms Style has no text-wrapping support, so wrap the columns here to
            // keep long log lines (exceptions) from being clipped
            rowForm._Extend_AccessHost(host =>
            {
                var groupGrid = host.Children.OfType<Grid>().LastOrDefault();

                foreach (var tb in groupGrid?.Children.OfType<TextBlock>() ?? Enumerable.Empty<TextBlock>())
                {
                    tb.TextWrapping = TextWrapping.Wrap;
                }
            });
        }

        private void UpdateCount()
        {
            _model.LogCount = $"{_model.LogEntries.Count} Items";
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

            foreach (var entry in _model.LogEntries)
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
            _model.LogEntries.Clear();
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