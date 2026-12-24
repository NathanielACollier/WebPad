using System;
using System.Windows.Input;

namespace WebPad.Models
{
    public class RecentFileModel : nac.ViewModelBase.ViewModelBase
    {
        public event Action<object, EventArgs> OnOpen;
        public event Action<object, EventArgs> OnRename;

        public event Action<object, EventArgs> OnRemove;
        public event Action<object, EventArgs> OnClearAll;

        public string FileName
        {
            get { return GetValue(() => this.FileName); }
            set { SetValue(() => this.FileName, value); }
        }

        public string Path
        {
            get { return GetValue(() => this.Path); }
            set { SetValue(() => this.Path, value); }
        }

        public ICommand OpenRecentFileCommand
        {
            get {
                return new RelayCommand(win =>
                {
                    this.OnOpen?.Invoke(this, null);
                });
            }
        }


        public RelayCommand RenameCommand
        {
            get
            {
                return new RelayCommand((win) =>
                {
                    this.OnRename?.Invoke(this, null);
                });
            }
        }

        public RelayCommand RemoveCommand
        {
            get
            {
                return new RelayCommand((win) =>
                {
                    this.OnRemove?.Invoke(this, null);
                });
            }
        }


        public RelayCommand ClearAllCommand
        {
            get
            {
                return new RelayCommand((win) =>
                {
                    this.OnClearAll?.Invoke(this,null);
                });
            }
        }


    }
}
