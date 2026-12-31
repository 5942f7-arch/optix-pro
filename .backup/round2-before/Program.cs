using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Optix.Desktop;
using Optix.Storage;

class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Out=Directory.Exists(@"G:\OPTIX")?@"G:\OPTIX\logs\ui":"logs/ui";
        Directory.CreateDirectory(Out);
        var app=new Application();
        app.Resources=new ResourceDictionary{Source=new Uri("/Optix.Desktop;component/Brand.xaml",UriKind.Relative)};
        app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        bool existing=args.Length==1&&args[0]=="--existing";
        if(existing){Out=Path.Combine(Out,"existing");Directory.CreateDirectory(Out);}
        var sizes=existing?new[]{(0d,0d)}:args.Length==2?new[]{(double.Parse(args[0]),double.Parse(args[1]))}:new[]{(0d,0d),(1366d,768d)};
        try{
            foreach(var (wd,ht) in sizes){
                var folder=Directory.CreateTempSubdirectory("optix-").FullName;
                var file=Path.Combine(folder,"directory.db");
                try
                {
                    if(existing)File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OptixPro","directory.db"),file);
                    var vm=new WorkspaceViewModel(new DirectoryDb(file));
                    var w=new MainWindow(vm);
                    if(wd>0){w.WindowState=WindowState.Normal;w.Width=wd;w.Height=ht;}
                    w.Show();
                    w.UpdateLayout();
                    if(existing){
                        w.Title="驗收副本 ｜ 僅限本機登入 ｜ 不寫入原資料";
                        w.Tenant.Text="好實在眼鏡";w.LoginName.Text="eric";w.Secret.Focus();
                        var frame=new System.Windows.Threading.DispatcherFrame();
                        w.Closed+=(_,_)=>frame.Continue=false;
                        w.SignIn.Click+=(_,_)=>{if(w.Workspace!=null)frame.Continue=false;};
                        System.Windows.Threading.Dispatcher.PushFrame(frame);
                        if(w.Workspace==null)return;
                        if(vm.Active.Read().User.Login!="eric")throw new Exception("unexpected login");
                    }
                    Smoke(w,vm,wd>0?$"-{wd}x{ht}":"");
                    w.Close();
                    Console.WriteLine(existing?"PASS existing local account":"PASS WPF navigation, setup, hierarchy, employee, logout, viewer "+wd);
                }
                finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); try{File.Delete(file); Directory.Delete(folder);}catch{} }
            }
            File.WriteAllText(Path.Combine(Out,"result.txt"),"PASS "+DateTime.Now);
        }catch(Exception e){File.WriteAllText(Path.Combine(Out,"result.txt"),"FAIL "+e);throw;}
        finally{app.Shutdown();}
    }
    static string Out="logs/ui";

    static void PressEnter(Control field)
    {
        var key=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(field),0,Key.Enter)
            { RoutedEvent=Keyboard.PreviewKeyDownEvent };
        field.RaiseEvent(key);
        if(!key.Handled) throw new Exception("Enter was not handled");
    }

    static string suffix="";
    static void Capture(Window w,string name)
    {
        w.UpdateLayout();
        w.Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var root=(FrameworkElement)VisualTreeHelperChild(w);
        var dpi=System.Windows.Media.VisualTreeHelper.GetDpi(root);
        var bitmap=new RenderTargetBitmap((int)(root.ActualWidth*dpi.DpiScaleX),(int)(root.ActualHeight*dpi.DpiScaleY),dpi.PixelsPerInchX,dpi.PixelsPerInchY,System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream=File.Create(Path.Combine(Out,$"{name}{suffix}.png"));
        encoder.Save(stream);
    }
    static System.Windows.Media.Visual VisualTreeHelperChild(Window w)=>(System.Windows.Media.Visual)System.Windows.Media.VisualTreeHelper.GetChild(w,0);

    static void Smoke(MainWindow w,WorkspaceViewModel vm,string size)
    {
        suffix=size;
        static void Click(Button button)
        {
            if(!button.IsVisible) throw new Exception(button.Name+" hidden");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        void Verify(bool ok,string step)
        {
            if(!ok) throw new Exception(step+" "+w.Status.Text);
        }
        var password=Guid.NewGuid().ToString();
        bool existing=w.Workspace!=null;
        if(!existing){
        Capture(w,"01-login");
        w.Tenant.Text="晨禾光學";
        w.LoginName.Text="admin";
        w.Secret.Password=password;
        w.Tenant.Focus();
        PressEnter(w.Tenant);
        Verify(w.LoginName.IsFocused,"next input");
        w.MoveInput(true);
        Verify(w.Tenant.IsFocused && !vm.SignedIn,"previous input");
        Click(w.SignIn);
        w.UpdateLayout();
        Verify(vm.CanCreate && w.Secret.Password=="","provision");
        }
        var shop=w.Workspace??throw new Exception("未開啟工作台 "+w.Status.Text);
        if(size!=""){shop.WindowState=WindowState.Normal;shop.Width=w.Width;shop.Height=w.Height;}
        shop.UpdateLayout();
        Verify(shop.CurrentPage==0 && !w.IsVisible && vm.Rows.Length==3,"開啟首頁並補建據點");
        Capture(shop,"02-enterprise-home");
        Console.WriteLine("PASS LOGIN "+vm.Identity+" / "+vm.Rows.Single(x=>x.Kind=="warehouse").Path);
        Exception? failure=null;bool opened=false;
        shop.Dispatcher.InvokeAsync(()=>{
            var admin=Application.Current.Windows.OfType<AdminWindow>().SingleOrDefault();
            try{
                if(admin==null)throw new Exception("未開啟系統設定");
                opened=true;TestAdmin(admin);
            }catch(Exception ex){failure=ex;}finally{admin?.Close();}
        },System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Click(shop.Launchers.Single(b=>b.Tag.ToString()=="系統設定"));
        if(failure!=null)throw new Exception("Admin test",failure);
        Verify(opened,"系統設定導覽");
        void TestAdmin(AdminWindow admin){
        if(size!=""){admin.WindowState=WindowState.Normal;admin.Width=w.Width;admin.Height=w.Height;}
        admin.Navigation[6].IsChecked=true;admin.UpdateLayout();Verify(admin.List.Items.Count==1,"倉庫清單");Capture(admin,"16-warehouse");
        string[] pages=["03-admin-company","04-admin-store","05-admin-employee","06-admin-role","07-admin-brand","08-admin-audit"];
        for(int i=0;i<6;i++){admin.Navigation[i].IsChecked=true;admin.UpdateLayout();Capture(admin,pages[i]);}
        // 公司：選取並補齊資料
        admin.Page(0);admin.List.SelectedIndex=0;admin.UpdateLayout();
        ((TextBox)admin.Form.Fields["統一編號"]).Text="24681357";
        ((TextBox)admin.Form.Fields["負責人"]).Text="陳光映";
        ((TextBox)admin.Form.Fields["聯絡電話"]).Text="08-7654321";
        ((TextBox)admin.Form.Fields["公司地址"]).Text="屏東縣屏東市民生路 100 號";
        admin.SaveCurrent();
        Verify(vm.Active.Admin().Details.Values.Any(d=>d.Tax=="24681357"),"WPF 公司儲存 "+admin.Message);
        // 新增第二間門市（自動主倉）
        admin.Page(1);admin.NewRecord();
        ((TextBox)admin.Form.Fields["門市名稱"]).Text="高雄巨蛋店";
        ((TextBox)admin.Form.Fields["門市電話"]).Text="07-5550000";
        admin.SaveCurrent();
        Verify(vm.Rows.Count(r=>r.Kind=="store")==2 && vm.Rows.Count(r=>r.Kind=="warehouse")==2,"WPF 門市建立 "+admin.Message);
        admin.UpdateLayout();Capture(admin,"04-admin-store");
        // 員工
        admin.Page(2);admin.NewRecord();
        ((TextBox)admin.Form.Fields["登入帳號"]).Text="optician";
        ((TextBox)admin.Form.Fields["姓名"]).Text="王小琳";
        ((TextBox)admin.Form.Fields["員工編號"]).Text="E01";
        ((TextBox)admin.Form.Fields["職稱"]).Text="驗光師";
        ((ComboBox)admin.Form.Fields["角色"]).SelectedItem="驗光師";
        admin.StaffPassword.Password=password;
        ((CheckBox)admin.StaffStores.Items[0]).IsChecked=true;
        admin.SaveCurrent();
        Verify(vm.Active.Admin().People["optician"].Role=="驗光師","WPF 員工建立 "+admin.Message);
        admin.UpdateLayout();Capture(admin,"05-admin-employee");
        // 角色：自訂角色
        admin.Page(3);admin.List.SelectedIndex=3;admin.UpdateLayout();Capture(admin,"06-admin-role");
        admin.NewRecord();
        ((TextBox)admin.Form.Fields["角色名稱"]).Text="門市助理";
        admin.Matrix["會員.查詢"].IsChecked=true;admin.Matrix["收銀.查詢"].IsChecked=true;
        admin.SaveCurrent();
        Verify(vm.Active.Admin().Roles["門市助理"].Length==2,"WPF 角色 "+admin.Message);
        // 品牌
        admin.Page(4);admin.List.SelectedIndex=0;admin.UpdateLayout();
        var logo=Path.Combine(Out,"logo-test.png");
        var bmp=new RenderTargetBitmap(128,48,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        var mark=new TextBlock{Text="OPTIX",FontSize=30,Foreground=System.Windows.Media.Brushes.Navy};mark.Measure(new Size(128,48));mark.Arrange(new Rect(0,0,128,48));bmp.Render(mark);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using(var fs=File.Create(logo))png.Save(fs);
        ((TextBox)admin.Form.Fields["LOGO 圖片"]).Text=logo;
        ((TextBox)admin.Form.Fields["店家名稱"]).Text="光映眼鏡";
        ((TextBox)admin.Form.Fields["單據頁尾"]).Text="感謝您的光臨，配鏡保固一年。";
        ((TextBox)admin.Form.Fields["色碼"]).Text="#C9A465";
        admin.SaveCurrent();
        Verify(vm.Active.Admin().Details.Values.Any(d=>d.Logo==logo&&d.Brand=="光映眼鏡"&&d.Accent=="#C9A465"),"WPF 品牌 "+admin.Message);
        admin.UpdateLayout();Capture(admin,"07-admin-brand");
        admin.Page(5);admin.UpdateLayout();Capture(admin,"08-admin-audit");
        Console.WriteLine("PASS WPF enterprise center: company, store, employee, role matrix, brand, audit");
        }
        foreach(var (label,index) in new[]{("POS 收銀",1),("客戶會員",2),("驗光配鏡",3),("商品管理",4),("廠商",5),("進銷存",6),("訂金尾款",7),("收款明細",8),("加工取件",10),("財務報表",11),("智慧小助理",12)}){
            shop.ShowPage(0);shop.UpdateLayout();Click(shop.Launchers.Single(b=>b.Tag.ToString()==label));
            Verify(shop.CurrentPage==index,"導覽失敗 "+label+" "+shop.Message);
            Console.WriteLine("PASS CLICK "+label);
        }
        shop.ShowPage(12);shop.Inputs[0].Text="回訪";Hit("儲存");
        Verify(shop.Table.Items.Count==1,"提醒儲存");
        shop.Table.SelectedIndex=0;Hit("完成");Verify(shop.Table.Items.Count==0,"提醒完成");
        void Fill(params string[] values){
            for(int i=0;i<values.Length;i++) shop.Inputs[i].Text=values[i];
        }
        void Hit(string label){
            shop.UpdateLayout();
            Click(shop.ActionButtons.Single(b=>b.Tag.ToString()!.StartsWith(label)));
        }
        shop.ShowPage(4);Fill("4711234560019","鈦合金光學鏡框 PX-8032","PROVISION","鏡框","5800","5");Hit("儲存");
        Fill("LS1674002","HOYA 1.60 非球面鏡片","HOYA","鏡片","3200","10");Hit("儲存");
        shop.ShowPage(5);Fill("寶視達光學","07-123-4567");Hit("儲存");
        shop.ShowPage(6);Fill("寶視達光學","4711234560019","12","2400");Hit("儲存");
        Fill("寶視達光學","LS1674002","20","900");Hit("儲存");
        shop.ShowPage(2);Fill("0912345678","陳先生","白金會員","本人","2027-03-01");Hit("儲存");
        shop.UpdateLayout();Capture(shop,"11-shop-customer");
        shop.ShowPage(3);Fill("0912345678","4711234560019","LS1674002","-3.50","-0.75","180","0","64","1.0","30","-3.75","-0.75","175","0","64","1.0","30");Hit("儲存");
        shop.UpdateLayout();Capture(shop,"12-shop-optometry");
        shop.ShowPage(4);shop.UpdateLayout();Capture(shop,"13-shop-inventory");
        shop.ShowPage(1);Fill("4711234560019","1");Hit("加入");Fill("LS1674002","2");Hit("加入");
        shop.Inputs[2].Text="0912345678";shop.Inputs[3].Text="660";
        shop.UpdateLayout();Capture(shop,"10-shop-pos");
        Hit("掛單");
        var wh=shop.CurrentWarehouse;
        var order=vm.Active.ShopData(wh).Sales.Single();
        Verify(order.Held && order.Total==11540,"hold "+shop.Message);
        shop.ShowPage(7);Fill(order.Number);Hit("取回掛單");
        Verify(shop.Table.Items.Count==2,"recall");
        Hit("清空");
        shop.ShowPage(0);shop.UpdateLayout();Capture(shop,"09-shop-home");
        shop.ShowPage(7);shop.UpdateLayout();Capture(shop,"14-shop-sales");
        if(!existing){
            var snapshot=vm.Active.ShopData(wh);
            vm.Active.ShopData(wh,snapshot.Revision,(d,who)=>d.Sell(new Optix.Core.Sale("P0-001","",[new("4711234560019",1,5800)],0,DateTime.Now,who),1500,"現金"));
            shop.ShowPage(10);shop.Table.SelectedIndex=0;Hit("加工中");
            Verify(vm.Active.Tasks(wh).Any(t=>t.編號=="P0-001"&&t.狀態=="加工中"),"加工更新");
            Capture(shop,"17-processing");
            shop.ShowPage(11);Verify(shop.Table.Items.Count==1,"日報表");Capture(shop,"18-sales-report");
            shop.ShowPage(12);shop.Inputs[0].Text="確認鏡片到貨";Hit("儲存");Capture(shop,"19-assistant");
        }
        shop.ShowPage(9);shop.UpdateLayout();Capture(shop,"15-shop-brand");
        Console.WriteLine("PASS WPF product, supplier, purchase, member, exam, hold and recall");
        if(!existing)vm.Active.AddStaff("viewer",password,"viewer");
        shop.Close();
        Console.WriteLine("PASS 13 WPF store views");


        if(existing)return;
        Verify(!vm.SignedIn && w.Tenant.Text=="" && vm.Rows.Length==0,"logout");
        w.Tenant.Text="晨禾光學";
        w.LoginName.Text="viewer";
        w.Secret.Password=password;
        Click(w.SignIn);
        w.UpdateLayout();
        Verify(vm.Rows.Length==5 && !w.SaveUnit.IsVisible && !vm.CanList,"viewer");
    }
}

