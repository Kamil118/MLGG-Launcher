using System.Configuration;
using System.Data;
using System.Windows;

namespace MLGG_Launcher
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        public static string TMP_FILE_NAME = "./mlgg_update.tmp";
        protected override void OnExit(ExitEventArgs e)
        {
            if (System.IO.File.Exists(TMP_FILE_NAME))
            {
                //todo: auto cleanup when program closes
                System.IO.File.Open(TMP_FILE_NAME, System.IO.FileMode.Open).Close();
                System.IO.File.Delete(TMP_FILE_NAME);
            }

            base.OnExit(e);
        }
    }

}
