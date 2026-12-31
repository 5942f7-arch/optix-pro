using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Data.Sqlite;

namespace Optix.Desktop;

public partial class MainWindow : Window
{
    readonly WorkspaceViewModel vm;
    readonly TextBlock[] stats = new TextBlock[4];

    public MainWindow(WorkspaceViewModel model,bool developerAdmin=false)
    {
        vm=model;
        InitializeComponent();
        Ui.Chrome(this,1360,820,1024,640);
        DataContext=vm;
        ApplyLoginBrand();
        string[] labels=["公司","門市","倉庫","員工帳號"], icons=["Building","Store","Warehouse","Badge"];
        for(int i=0;i<4;i++) Stats.Children.Add(Ui.Stat(labels[i],"0",icons[i],out stats[i]));
        vm.PropertyChanged+=(_,_)=>UpdateStats();
        Loaded+=(_,_)=>{Tenant.Focus();if(developerAdmin)DeveloperWindow.TryOpen(this);};
    }

    void ApplyLoginBrand()
    {
        var brand=LoginBrand.Read();
        Showcase.Source=(brand==null?null:Artwork.Load(brand.Background))??Artwork.Login();
        if(Showcase.Source!=null)Fallback.Visibility=Visibility.Collapsed;
        if(brand==null)return;
        if(brand.Name!="")BrandName.Text=brand.Name;
        if(Artwork.Load(brand.Logo) is {} logo){BrandLogo.Source=logo;BrandLogo.Visibility=Visibility.Visible;}
        if(AdminWindow.Brush(brand.Accent) is {} accent){AccentBar.Background=accent;}
    }

    void UpdateStats()
    {
        if(!vm.SignedIn)return;
        stats[0].Text=vm.Rows.Count(r=>r.Kind=="company").ToString();
        stats[1].Text=vm.Rows.Count(r=>r.Kind=="store").ToString();
        stats[2].Text=vm.Rows.Count(r=>r.Kind=="warehouse").ToString();
        stats[3].Text=vm.CanList?((System.Collections.IEnumerable)vm.Employees).Cast<object>().Count().ToString():"—";
    }

    void Run(Action action,string result)
    {
        try
        {
            action();
            Status.Foreground=Ui.B("B.Gold300");
            Status.Text=result;
        }
        catch(Exception ex) when(ex is ArgumentException or UnauthorizedAccessException or SqliteException)
        {
            if(ex is UnauthorizedAccessException && vm.SignedIn) SignOut();
            Status.Foreground=new SolidColorBrush(Color.FromRgb(255,170,160));
            Status.Text=ex switch {
                SqliteException { SqliteExtendedErrorCode: 2067 or 1555 }=>"同一範圍內已有相同名稱或帳號。",
                SqliteException sql=>$"資料庫作業失敗（{sql.SqliteExtendedErrorCode}），請重新整理並確認檔案權限。",
                _=>ex.Message
            };
            LoginStatus.Foreground=Ui.B("B.Danger");
        }
    }

    void Manage(object sender,RoutedEventArgs e)=>Run(()=>{
        vm.Refresh();new AdminWindow(vm){Owner=this}.ShowDialog();vm.Refresh();
    },"");
    string NewPassword()=>Ui.NewPassword(this)??throw new ArgumentException("尚未變更密碼");
    void ApplyRole(object sender,RoutedEventArgs e)=>Run(()=>{
        if(Accounts.SelectedItem==null)throw new ArgumentException("請先選擇員工");
        vm.Active.SetRole(((dynamic)Accounts.SelectedItem).Login,Role.SelectedIndex==1?"manager":"viewer");
        vm.Refresh();
    },"角色已更新");
    internal Shell? Workspace {get;private set;}
    void OpenShop(object sender,RoutedEventArgs e)=>Run(()=>{
        vm.Refresh();
        var note=vm.CanCreate?vm.Active.EnsureOutlet():"";
        vm.Refresh();
        var warehouses=vm.Rows.Where(r=>r.Kind=="warehouse").Where(r=>{
            try{vm.Active.Identity(r.Id);return true;}catch(UnauthorizedAccessException){return false;}
        }).ToArray();
        if(warehouses.Length==0){
            if(vm.CanCreate){
                Ui.Alert(this,"尚無可用營業據點。請在門市管理選取公司並新增門市，已有門市請在倉庫管理新增或啟用倉庫。");
                var editor=new AdminWindow(vm){Owner=this};
                editor.Page(1);editor.ShowDialog();vm.Refresh();
                if(vm.Rows.Any(r=>r.Kind=="warehouse"&&Available(r.Id)))OpenShop(sender,e);
                else throw new ArgumentException("請由企業管理中心補建門市及倉庫，再開啟門市首頁。");
                return;
            }
            throw new ArgumentException("沒有可用門市，請聯絡企業老闆指派營業據點。");
        }
        bool Available(string id){try{vm.Active.Identity(id);return true;}catch(UnauthorizedAccessException){return false;}}
        warehouses=DefaultFirst(warehouses);
        var shop=new Shell(vm.Active,warehouses,vm,note);
        Workspace=shop;
        shop.Closed+=(_,_)=>{Workspace=null;SignOut();Show();Activate();Tenant.Focus();};
        shop.Show();Hide();
    },"");
    /// <summary>有權讀取設定時，各門市的預設倉庫排在前面。</summary>
    WorkspaceViewModel.Row[] DefaultFirst(WorkspaceViewModel.Row[] list)
    {
        if(!vm.CanCreate)return list;
        try{
            var s=vm.Active.Admin();var units=vm.Active.Read().Units;
            var defaults=s.Details.Values.Select(d=>d.Warehouse).Where(w=>w!="").ToHashSet();
            return list.OrderBy(r=>defaults.Contains(r.Id)?0:1).ToArray();
        }catch(UnauthorizedAccessException){return list;}
    }
    void Authenticate(object sender,RoutedEventArgs e)
    {
        Run(()=>vm.Login(Tenant.Text,LoginName.Text,Secret.Password,NewPassword),"");
        Secret.Clear();
        UpdateStats();
        if(vm.SignedIn && vm.CanShop) OpenShop(sender,e);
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
        if(!vm.SignedIn && e.Key==Key.D && Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)){e.Handled=true;DeveloperWindow.TryOpen(this);return;}
        if(e.Key==Key.F9 && vm.SignedIn){e.Handled=true;if(Tabs.SelectedIndex==0 && vm.CanWrite)Add(sender,e);else if(Tabs.SelectedIndex==1 && vm.CanCreate)Create(sender,e);return;}
        if(e.Key==Key.F2 && vm.SignedIn && vm.CanWrite){e.Handled=true;UnitName.Clear();Kind.Focus();return;}
        if(e.Key!=Key.Enter) return;
        if(e.OriginalSource is Button){e.Handled=true;return;}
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
