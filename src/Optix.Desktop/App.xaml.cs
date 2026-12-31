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
            if(InstallAndRelaunch(folder)){Shutdown(0);return;}
            var vm=new WorkspaceViewModel(new DirectoryDb(Path.Combine(folder,"directory.db")));
            new MainWindow(vm,Array.IndexOf(e.Args,"--developer-admin")>=0).Show();
        }
        catch(Exception error)
        {
            MessageBox.Show("啟動失敗。"+error.Message,"OPTIX PRO");
            Shutdown(1);
        }
    }

    /// <summary>
    /// 單一檔版本的「安裝」：從隨身碟或下載資料夾第一次執行時，複製自己到使用者資料夾，
    /// 在桌面建立捷徑（指向本機副本），再從本機副本啟動。之後從捷徑開啟不會重複安裝。
    /// 回傳 true 表示已改由本機副本啟動，目前這個程序應結束。
    /// </summary>
    static bool InstallAndRelaunch(string folder)
    {
        try
        {
            var exe=Environment.ProcessPath;
            if(exe==null||!string.IsNullOrEmpty(System.Reflection.Assembly.GetEntryAssembly()?.Location))return false; // 開發版（非單一檔）不安裝
            var dir=Path.Combine(folder,"app");var dest=Path.Combine(dir,"OPTIX PRO.exe");
            var link=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"OPTIX PRO.lnk");
            var marker=Path.Combine(folder,"shortcut.done");
            bool inPlace=string.Equals(Path.GetFullPath(exe),Path.GetFullPath(dest),StringComparison.OrdinalIgnoreCase);
            if(!inPlace)
            {
                Directory.CreateDirectory(dir);
                if(!File.Exists(dest)||new FileInfo(dest).Length!=new FileInfo(exe).Length||File.GetLastWriteTimeUtc(dest)!=File.GetLastWriteTimeUtc(exe))
                    File.Copy(exe,dest,true);
                MakeLink(link,dest);File.WriteAllText(marker,DateTime.Now.ToString("O"));
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dest){UseShellExecute=true,WorkingDirectory=dir});
                return true;
            }
            if(!File.Exists(marker)){if(!File.Exists(link))MakeLink(link,dest);File.WriteAllText(marker,DateTime.Now.ToString("O"));}
        }
        catch{}
        return false;
    }
    static void MakeLink(string link,string target)
    {
        dynamic sh=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic lk=sh.CreateShortcut(link);
        lk.TargetPath=target;lk.WorkingDirectory=Path.GetDirectoryName(target);lk.IconLocation=target+",0";lk.Description="OPTIX PRO 眼鏡門市管理系統";
        lk.Save();
    }
}
