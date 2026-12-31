using System.IO;
using System.Windows;
using Optix.Storage;
using System.Runtime.CompilerServices;
[assembly: InternalsVisibleTo("Optix.UiTests")]

namespace Optix.Desktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OptixPro");
            Directory.CreateDirectory(folder);
            var vm=new WorkspaceViewModel(new DirectoryDb(Path.Combine(folder,"directory.db")));
            new MainWindow(vm,Array.IndexOf(e.Args,"--developer-admin")>=0).Show();
        }
        catch(Exception error)
        {
            MessageBox.Show("啟動失敗。"+error.Message,"OPTIX PRO");
            Shutdown(1);
        }
    }
}
