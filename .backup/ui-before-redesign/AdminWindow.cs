using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Optix.Storage;
using Microsoft.Win32;

namespace Optix.Desktop;

internal sealed class AdminWindow:Window
{
    readonly WorkspaceViewModel vm;
    DirectoryDb.ISession Api=>vm.Active;
    readonly DockPanel root=new();
    readonly WrapPanel fields=new(),buttons=new();
    readonly DataGrid grid=new(){AutoGenerateColumns=true,MinColumnWidth=105,Margin=new Thickness(14)};
    readonly TextBlock status=new(){Margin=new Thickness(15),Foreground=Brushes.DarkRed};
    readonly List<Control> order=[];
    readonly Dictionary<string,TextBox> boxes=[];
    int page;
    Action? selected,save;
    string[] pages=["公司管理","門市管理","員工管理","角色權限","品牌設定","操作紀錄"];
    public AdminWindow(WorkspaceViewModel model){
        vm=model;Title="OPTIX PRO ｜ 系統設定";Width=1140;Height=770;MinWidth=900;MinHeight=610;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;FontFamily=new FontFamily("Microsoft JhengHei UI");FontSize=15;
        Background=Brushes.AliceBlue;root.Background=Background;Content=root;
        var bar=new WrapPanel{Background=(Brush)FindResource("Navy")};
        foreach(var n in Enumerable.Range(0,pages.Length))bar.Children.Add(Button(pages[n],()=>Page(n)));
        DockPanel.SetDock(status,Dock.Bottom);root.Children.Add(status);
        foreach(var item in new UIElement[]{bar,new ScrollViewer{Content=fields,MaxHeight=365,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=Brushes.White},buttons}){
            DockPanel.SetDock(item,Dock.Top);root.Children.Add(item);
        }
        root.Children.Add(grid);
        grid.SelectionChanged+=(_,_)=>{if(grid.SelectedItem!=null)Run(()=>selected?.Invoke());};
        PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.F2){e.Handled=true;Run(()=>Page(page));}
            if(e.Key==Key.F9){e.Handled=true;Run(()=>save?.Invoke());}
            if(e.Key!=Key.Enter)return;
            e.Handled=true;
            var list=order.Where(x=>x.IsEnabled&&x is not TextBox{IsReadOnly:true}).ToList();
            if(list.Count>0)list[(list.FindIndex(x=>x.IsKeyboardFocusWithin)+list.Count+(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?-1:1))%list.Count].Focus();
        };
        Page(0);
    }
    void Run(Action act){
        status.Text="";
        try{act();}
        catch(UnauthorizedAccessException){MessageBox.Show("權限不足或帳號已失效");Close();}
        catch(Exception e){status.Text=e.Message;}
    }
    Button Button(string label,Action click){
        var b=new Button{Content=label,Margin=new Thickness(5)};
        b.Click+=(_,_)=>Run(click);return b;
    }
    T Add<T>(string name,T control,double width=175) where T:Control{
        var panel=new StackPanel{Margin=new Thickness(10,8,0,0)};
        panel.Children.Add(new TextBlock{Text=name});
        control.Width=width;panel.Children.Add(control);fields.Children.Add(panel);order.Add(control);return control;
    }
    TextBox Box(string name,string text="",double width=175)=>boxes[name]=Add(name,new TextBox{Text=text},width);
    string V(string name)=>boxes[name].Text.Trim();
    void Set(string name,string value)=>boxes[name].Text=value;
    void Commit(Action action){
        save=()=>{action();vm.Refresh();Page(page);status.Text="已儲存";};
        buttons.Children.Add(Button("新增／清空  F2",()=>Page(page)));
        buttons.Children.Add(Button("儲存  F9",save));
    }
    void Rows<T>(IEnumerable<T> rows,Action<T> select){
        grid.ItemsSource=rows.ToArray();selected=()=>select((T)grid.SelectedItem);
    }
    internal void Page(int n){
        page=n;selected=save=null;fields.Children.Clear();buttons.Children.Clear();order.Clear();boxes.Clear();grid.ItemsSource=null;
        Title="OPTIX PRO ｜ "+pages[n];
        var s=Api.Admin();var stores=vm.Rows.Where(x=>x.Kind=="store").ToArray();
        if(n==5){grid.ItemsSource=Api.History();return;}
        if(n==3){
            Box("角色名稱");
            var checks=new Dictionary<string,CheckBox>();
            var panel=new StackPanel{Margin=new Thickness(10)};
            fields.Children.Add(panel);
            foreach(var module in DirectorySettings.Modules){
                var line=new WrapPanel();line.Children.Add(new TextBlock{Text=module,Width=74,FontWeight=FontWeights.Bold});
                foreach(var op in DirectorySettings.Actions){
                    var c=new CheckBox{Content=op,Width=80,Margin=new Thickness(2)};
                    checks[module+"."+op]=c;line.Children.Add(c);order.Add(c);
                }
                panel.Children.Add(line);
            }
            Rows(s.Roles.Select(p=>new{角色=p.Key,授權項目=p.Value.Length}),r=>{
                Set("角色名稱",r.角色);foreach(var (k,c) in checks)c.IsChecked=s.Roles[r.角色].Contains(k);
            });
            Commit(()=>Api.SaveRole(V("角色名稱"),checks.Where(c=>c.Value.IsChecked==true).Select(c=>c.Key).ToArray()));return;
        }
        if(n==2){
            var account=Box("登入帳號");Box("姓名");Box("員工編號");Box("電話");Box("職稱");Box("到職日期",DateTime.Today.ToString("yyyy-MM-dd"));
            var role=Add("角色",new ComboBox{ItemsSource=s.Roles.Keys.Where(x=>x!="企業老闆").ToList(),SelectedItem="門市銷售員"});
            var password=Add("初始／重設密碼（留空保留）",new PasswordBox{MaxLength=128},230);
            var enabled=Add("帳號狀態",new CheckBox{Content="啟用",IsChecked=true,Margin=new Thickness(0,12,0,0)},80);
            var assigned=Add("授權門市（可多選）",new ListBox{SelectionMode=SelectionMode.Multiple,ItemsSource=stores,DisplayMemberPath="Path",Height=108},420);
            var people=s.People.Values.ToList();
            foreach(var staff in Api.Read().Staff.Where(x=>x.Role!="owner"&&s.Find(x.Login)==null))
                people.Add(new(staff.Login,"","","","",DateTime.Today.ToString("yyyy-MM-dd"),"門市銷售員",[],true,false));
            Rows(people.Select(p=>new{帳號=p.Login,姓名=p.Name,編號=p.Number,角色=p.Role,狀態=p.Active?"啟用":"停權",門市=string.Join("、",stores.Where(t=>p.Stores.Contains(t.Id)).Select(t=>t.Path))}),r=>{
                var p=people.Single(x=>x.Login==r.帳號);account.IsReadOnly=true;password.Clear();
                Set("登入帳號",p.Login);Set("姓名",p.Name);Set("員工編號",p.Number);Set("電話",p.Phone);Set("職稱",p.Title);Set("到職日期",p.Joined);
                role.SelectedItem=p.Role;enabled.IsChecked=p.Active;assigned.SelectedItems.Clear();
                foreach(var t in stores.Where(x=>p.Stores.Contains(x.Id)))assigned.SelectedItems.Add(t);
            });
            Commit(()=>Api.SaveEmployee(new(V("登入帳號"),V("姓名"),V("員工編號"),V("電話"),V("職稱"),V("到職日期"),role.Text,
                assigned.SelectedItems.Cast<WorkspaceViewModel.Row>().Select(x=>x.Id).ToArray(),enabled.IsChecked==true),password.Password,!account.IsReadOnly));return;
        }
        string? id=null;
        var parent=Add("所屬公司",new ComboBox{ItemsSource=vm.Rows.Where(x=>x.Kind=="company").ToArray(),DisplayMemberPath="Name",SelectedValuePath="Id",IsEnabled=n==1});
        Box("名稱");Box("統編").IsEnabled=n!=1;Box("地址","",320);Box("電話");Box("負責人");Box("品牌名稱");Box("LOGO","",310);
        var active=Add("營業狀態",new CheckBox{Content="啟用",IsChecked=true});
        buttons.Children.Add(Button("選擇 LOGO",()=>{
            var dlg=new OpenFileDialog{Filter="圖片|*.png;*.jpg;*.jpeg"};
            if(dlg.ShowDialog()==true)Set("LOGO",dlg.FileName);
        }));
        var kind=n==1?"store":"company";
        var items=vm.Rows.Where(x=>x.Kind==kind).ToArray();
        var units=Api.Read().Units;
        Rows(items.Select(x=>new{路徑=x.Path,狀態=s.Details.GetValueOrDefault(x.Id)?.Active==false?"停用":"啟用",品牌=s.Details.GetValueOrDefault(x.Id)?.Brand,識別碼=x.Id}),r=>{
            id=r.識別碼;var d=s.Details.GetValueOrDefault(id)??new();
            var unit=units.Single(x=>x.Id==id);parent.SelectedValue=unit.ParentId;parent.IsEnabled=false;
            Set("名稱",unit.Name);Set("統編",d.Tax);Set("地址",d.Address);Set("電話",d.Phone);Set("負責人",d.Contact);Set("品牌名稱",d.Brand);Set("LOGO",d.Logo);active.IsChecked=d.Active;
        });
        Commit(()=>{
            if(V("LOGO")!=""&&Artwork.Load(V("LOGO"))==null)throw new ArgumentException("圖片無法讀取");
            if(id==null){
                if(n==4)throw new ArgumentException("請先選取公司");
                var company=n==1?parent.SelectedValue as string:null;
                Api.AddUnit(kind,V("名稱"),company);
                id=Api.Read().Units.Single(u=>u.ParentId==company&&u.Name==V("名稱")&&u.Kind==kind).Id;
                if(n==1)Api.AddUnit("warehouse","主倉",id);
            }
            Api.SaveUnit(id,V("名稱"),new(V("地址"),V("電話"),V("統編"),V("負責人"),V("LOGO"),active.IsChecked==true,V("品牌名稱")));
        });
    }
}

