using System.Collections.ObjectModel;

namespace WebPadAvalonia.Models
{
    /// <summary>
    /// The main window's view model -- the Avalonia counterpart of the WPF
    /// <c>WebPad.MainWindowModel</c>.  Set as the hosting nac.Forms <c>Form</c>'s
    /// <c>DataContext</c>, so nac.Forms primitives (TextFor/TextBoxFor/List/...) bind
    /// against this model's properties instead of a BindableDynamicDictionary.
    /// </summary>
    public class MainWindowModel : nac.ViewModelBase.ViewModelBase
    {
        /// <summary>
        /// The recent-files list (bound by the dynamic Recent menu and the
        /// EditSnippetOptions recent-snippets context menu).
        /// </summary>
        public ObservableCollection<WebPad.Models.RecentFileModel> RecentFiles
        {
            get { return GetValue(() => this.RecentFiles); }
        }

        /// <summary>
        /// The status-bar message (bound by the status bar's TextFor).
        /// </summary>
        public string StatusMessage
        {
            get { return GetValue(() => this.StatusMessage); }
            set { SetValue(() => this.StatusMessage, value); }
        }

        /// <summary>
        /// The log-pane entries, newest first (bound by the log pane's List).
        /// </summary>
        public ObservableCollection<LogEntry> LogEntries
        {
            get { return GetValue(() => this.LogEntries); }
        }

        /// <summary>
        /// The log-pane item-count text (bound by the log pane's TextFor).
        /// </summary>
        public string LogCount
        {
            get { return GetValue(() => this.LogCount); }
            set { SetValue(() => this.LogCount, value); }
        }
    }
}