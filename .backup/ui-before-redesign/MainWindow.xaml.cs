using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Data.Sqlite;

namespace Optix.Desktop;

public partial class MainWindow : Window
{
    readonly WorkspaceViewModel vm;

    public MainWindow(WorkspaceViewModel model)
    {
        vm=model;
        InitializeComponent();
        DataContext=vm;
        Showcase.Source=Artwork.Login();
        if(Showcase.Source!=null)Fallback.Visibility=Visibility.Collapsed;
        Loaded+=(_,_)=>Tenant.Focus();
    }

    void Run(Action action,string result)
    {
        try
        {
            action();
            Status.Foreground=Brushes.DarkSlateGray;
            Status.Text=result;
        }
        catch(Exception ex) when(ex is ArgumentException or UnauthorizedAccessException or SqliteException)
        {
            if(ex is UnauthorizedAccessException && vm.SignedIn) SignOut();
            Status.Foreground=Brushes.Firebrick;
            Status.Text=ex switch {
                SqliteException { SqliteExtendedErrorCode: 2067 or 1555 }=>"同一範圍內已有相同名稱或帳號。",
                SqliteException sql=>$"資料庫作業失敗（{sql.SqliteExtendedErrorCode}），請重新整理並確認檔案權限。",
                _=>ex.Message
            };
        }
    }

    void Manage(object sender,RoutedEventArgs e)=>Run(()=>{
        vm.Refresh();new AdminWindow(vm){Owner=this}.ShowDialog();vm.Refresh();
    },"");
    string NewPassword(){
        var dialog=new Window{Title="首次登入 ｜ 變更密碼",Owner=this,Width=400,Height=290,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var panel=new StackPanel{Margin=new Thickness(22)};dialog.Content=panel;
        var first=new PasswordBox();var again=new PasswordBox();
        var ok=new Button{Content="確認變更"};
        panel.Children.Add(new TextBlock{Text="新密碼（至少 6 字元）"});panel.Children.Add(first);
        panel.Children.Add(new TextBlock{Text="再次輸入新密碼"});panel.Children.Add(again);panel.Children.Add(ok);
        ok.Click+=(_,_)=>{if(first.Password==again.Password)dialog.DialogResult=true;else MessageBox.Show("兩次輸入不同");};
        dialog.PreviewKeyDown+=(_,k)=>{if(k.Key==Key.Enter){k.Handled=true;if(first.IsFocused)again.Focus();else first.Focus();}};
        if(dialog.ShowDialog()!=true)throw new ArgumentException("尚未變更密碼");
        return first.Password;
    }
    void ApplyRole(object sender,RoutedEventArgs e)=>Run(()=>{
        if(Accounts.SelectedItem==null)throw new ArgumentException("請先選擇員工");
        vm.Active.SetRole(((dynamic)Accounts.SelectedItem).Login,Role.SelectedIndex==1?"manager":"viewer");
        vm.Refresh();
    },"角色已更新");
    void OpenShop(object sender,RoutedEventArgs e)=>Run(()=>{
        vm.Refresh();
        var warehouses=vm.Rows.Where(r=>r.Kind=="warehouse").Where(r=>{
            try{vm.Active.Identity(r.Id);return true;}catch(UnauthorizedAccessException){return false;}
        }).ToArray();
        if(warehouses.Length==0)throw new ArgumentException("請先依序新增公司、門市與倉庫");
        new ShopWindow(vm.Active,warehouses){Owner=this}.ShowDialog();
    },"");
    void Authenticate(object sender,RoutedEventArgs e)
    {
        Run(()=>vm.Login(Tenant.Text,LoginName.Text,Secret.Password,NewPassword),"");
        Secret.Clear();
        if(vm.SignedIn && vm.CanShop && vm.Rows.Any(r=>r.Kind=="warehouse")) OpenShop(sender,e);
    }
    void SignOut()
    {
        Tabs.SelectedIndex=0;
        NewLogin.Clear();
        NewSecret.Clear();
        Role.SelectedIndex=0;
        UnitName.Clear();
        LoginName.Clear();
        Tenant.Clear();
        Secret.Clear();
        vm.Logout();
        Tenant.Focus();
    }
    void Logout(object sender,RoutedEventArgs e) => Run(SignOut,"已登出");
    void Reload(object sender,RoutedEventArgs e) => Run(vm.Refresh,"資料已更新");
    void ChangeKind(object sender,SelectionChangedEventArgs e)
    {
        if(sender is ComboBox { SelectedIndex: >=0 } box && IsLoaded)
        {
            vm.KindIndex=box.SelectedIndex;
            vm.Notify();
        }
    }
    void Add(object sender,RoutedEventArgs e) => Run(()=>{
        vm.Add(UnitName.Text,ParentUnit.SelectedItem as WorkspaceViewModel.Row);
        UnitName.Clear();
    },"已新增單位");
    void Create(object sender,RoutedEventArgs e)
    {
        Run(()=>{
            vm.Create(NewLogin.Text,NewSecret.Password,Role.SelectedIndex);
            NewLogin.Clear();
        },"已新增員工");
        NewSecret.Clear();
    }

    void Navigate(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.F9 && vm.SignedIn){e.Handled=true;if(Tabs.SelectedIndex==0 && vm.CanWrite)Add(sender,e);else if(Tabs.SelectedIndex==1 && vm.CanCreate)Create(sender,e);return;}
        if(e.Key!=Key.Enter) return;
        e.Handled=true;
        MoveInput(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
    }
    internal void MoveInput(bool reverse)
    {
        Control[] fields = !vm.SignedIn ? [Tenant,LoginName,Secret] :
            Tabs.SelectedIndex==0 ? [Kind,ParentUnit,UnitName] : [Role,NewLogin,NewSecret];
        var inputs=fields.Where(c=>c.IsVisible && c.IsEnabled).ToArray();
        if(inputs.Length==0) return;
        int i=Array.FindIndex(inputs,c=>c.IsKeyboardFocusWithin);
        inputs[i<0 ? 0 : (i+(reverse?-1:1)+inputs.Length)%inputs.Length].Focus();
    }
}



