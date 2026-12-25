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

            // AvaloniaEdit's TextEditor needs its own styles to render.  nac.Forms'
            // App only loads SimpleTheme, so without this the three code editors show
            // up as empty, non-interactive boxes (see AvaloniaEdit issue #511).  Add
            // the AvaloniaEdit Simple-theme styles to the app nac.Forms just created.
            form._Extend_AccessApp(app =>
            {
                app.Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(baseUri: null)
                {
                    Source = new Uri("avares://AvaloniaEdit/Themes/Simple/AvaloniaEdit.xaml")
                });
            });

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