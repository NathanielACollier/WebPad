using System;
using System.Threading.Tasks;

namespace WebPadAvalonia
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            var settings = AppSettings.Load();

            var form = nac.Forms.Form.NewForm();

            var ui = new MainWindowUI(form, settings);
            ui.Build();

            form.Title = "Web Pad";

            form.Display(
                height: (int)settings.WindowHeight,
                width: (int)settings.WindowWidth,
                onClosing: (_form) => Task.FromResult<bool?>(ui.OnClosing()));
        }
    }
}