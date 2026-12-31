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
        Verify(shop.Entries.Count==1 && !w.IsVisible && vm.Rows.Length==3,"開啟首頁並補建據點");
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
        Click(((ShopDoc)shop.Entries[0].Content).Launchers.Single(b=>b.Tag.ToString()=="系統設定"));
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
        ShopDoc Doc(int page,int nth=-1){var l=shop.Entries.Where(e=>e.Page==page&&e.Content is ShopDoc).Select(e=>(ShopDoc)e.Content).ToArray();return nth<0?l.Last():l[nth];}
        void Hit(ShopDoc d,string label){d.UpdateLayout();Click(d.ActionButtons.Single(b=>b.Tag.ToString()!.StartsWith(label)));}
        void Fill(ShopDoc d,params string[] v){for(int i=0;i<v.Length;i++)d.Inputs[i].Text=v[i];}
        void Select(object content)=>shop.Tabs.SelectedItem=shop.Entries.First(e=>e.Content==content).Tab;
        // ① 同時開啟多項作業
        foreach(var p in new[]{1,3,4,5,6,7,8,10,11,9})shop.Open(p);
        shop.OpenCustomers();
        shop.Open(3,null,false,"配鏡訂單");
        Verify(shop.Tabs.Items.Count==13&&shop.Entries.Count==13,"多作業分頁 "+shop.Tabs.Items.Count);
        Console.WriteLine("PASS "+shop.Tabs.Items.Count+" documents open at once");
        // ② 商品、廠商、進貨
        var wh=shop.CurrentWarehouse;
        Select(Doc(4,0));Fill(Doc(4,0),"4711234560019","鈦合金光學鏡框 PX-8032","PROVISION","鏡框","5800","5");Doc(4,0).CommitProduct();
        Fill(Doc(4,0),"LS1674002","HOYA 1.60 非球面鏡片","HOYA","鏡片","3200","10");Doc(4,0).CommitProduct();
        Select(Doc(5));Fill(Doc(5),"寶視達光學","07-123-4567");Hit(Doc(5),"儲存");
        Select(Doc(6));Fill(Doc(6),"寶視達光學","4711234560019","12","2400");Hit(Doc(6),"儲存");
        Fill(Doc(6),"寶視達光學","LS1674002","20","900");Hit(Doc(6),"儲存");
        Verify(vm.Active.ShopData(wh).Products.Count==2&&vm.Active.ShopData(wh).Stock("LS1674002")==20,"商品進貨 "+Doc(6).Message);
        Select(Doc(4,0));Doc(4,0).UpdateLayout();Capture(shop,"13-shop-inventory");
        Exception? editorFail=null;
        Doc(4,0).Dispatcher.InvokeAsync(()=>{
            var ed=Application.Current.Windows.OfType<Window>().FirstOrDefault(x=>x.Title=="新增商品");
            try{if(ed==null)throw new Exception("未開啟商品編輯視窗");ed.UpdateLayout();Capture(ed,"21-product-editor");}catch(Exception ex){editorFail=ex;}finally{ed?.Close();}
        },System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Click(Doc(4,0).ActionButtons.Single(b=>b.Tag.ToString()!.StartsWith("新增")));
        if(editorFail!=null)throw new Exception("商品編輯視窗",editorFail);
        Verify(vm.Active.ShopData(wh).Products.Count==2,"取消編輯不應改資料");
        // ③ 客戶：新增客戶資料視窗（八個分頁）
        var card=shop.OpenCustomer(null);card.UpdateLayout();
        Verify(card.Pages.Count==8&&!card.Pages[1].IsEnabled,"客戶分頁");
        var nm=(TextBox)card.Inputs["姓名"];var tl=(TextBox)card.Inputs["手機電話"];
        nm.Text="陳先生";nm.Focus();PressEnter(nm);
        Verify(((System.Windows.Controls.Control)card.Inputs["會員等級"]).IsKeyboardFocusWithin||tl.IsKeyboardFocusWithin,"Enter 跳欄位");
        tl.Text="0912345678";((System.Windows.Controls.ComboBox)card.Inputs["會員等級"]).Text="白金會員";
        ((DatePicker)card.Inputs["生日"]).SelectedDate=new DateTime(1985,3,1);
        Verify(card.Dirty,"客戶未存狀態");
        card.SaveActive();
        var member=vm.Active.ShopData(wh).Members["0912345678"];
        Verify(member.Number.StartsWith("M")&&member.Birthday=="1985-03-01"&&!card.Dirty,"客戶儲存 "+card.Message);
        card.ShowTab(4);((TextBox)card.Inputs["成員姓名"]).Text="陳太太";((System.Windows.Controls.ComboBox)card.Inputs["關係"]).Text="配偶";card.SaveActive();
        card.ShowTab(6);((TextBox)card.Inputs["售後項目"]).Text="鏡框保固";card.SaveActive();
        card.ShowTab(7);((TextBox)card.Inputs["回訪主旨"]).Text="三個月配戴回訪";card.SaveActive();
        var snap=vm.Active.ShopData(wh);
        Verify(snap.Relatives.Count==1&&snap.Services.Count==1&&snap.Reminders.Count==1,"家庭/售後/回訪 "+card.Message);
        // ④ 驗光與配鏡（兩份作業同時存在）
        var rxDoc=Doc(3,0);Select(rxDoc);
        Fill(rxDoc,"0912345678","4711234560019","LS1674002","-3.50","-0.75","180","0","64","1.0","30","-3.75","-0.75","175","0","64","1.0","30");Hit(rxDoc,"儲存");
        Verify(vm.Active.ShopData(wh).Exams.Count==1,"驗光儲存 "+rxDoc.Message);
        rxDoc.UpdateLayout();Capture(shop,"12-shop-optometry");
        // ⑤ POS 多開：未完成內容不得因切換而清空
        var pos=Doc(1);Select(pos);
        Fill(pos,"4711234560019","1");Hit(pos,"加入");Fill(pos,"LS1674002","2");Hit(pos,"加入");
        pos.Preset("會員電話","0912345678");pos.Preset("折讓","660");
        Verify(pos.Dirty,"POS 髒狀態");
        pos.UpdateLayout();Capture(shop,"10-shop-pos");
        shop.Open(1,null,true);var pos2=Doc(1);
        Verify(pos2!=pos&&!pos2.Dirty,"第二張收銀");
        Select(rxDoc);Select(pos2);Select(pos);
        Verify(pos.Table.Items.Count==2&&pos.Inputs.Any(t=>t.Text=="660"),"切換後保留內容");
        Console.WriteLine("PASS tab switching keeps unsaved cart and fields");
        Hit(pos,"掛單");
        var order=vm.Active.ShopData(wh).Sales.Single();
        Verify(order.Held&&order.Total==11540,"hold "+pos.Message+" held="+order.Held+" total="+order.Total+" discount="+order.Discount+" lines="+string.Join(";",order.Lines.Select(l=>l.Code+"x"+l.Qty+"@"+l.Price)));
        Select(Doc(7));Fill(Doc(7),order.Number);Hit(Doc(7),"取回掛單");
        Verify(Doc(1)!=pos&&Doc(1).Table.Items.Count==2,"recall 開新收銀");
        Doc(7).UpdateLayout();Capture(shop,"14-shop-sales");
        // ⑥ 獨立視窗
        var inv=shop.Entries.First(e=>e.Content==Doc(4,0));Select(inv.Content);
        int before=shop.Tabs.Items.Count;shop.FloatActive();
        Verify(inv.Float!=null&&inv.Float.IsVisible&&shop.Tabs.Items.Count==before-1,"拆成獨立視窗");
        inv.Float!.UpdateLayout();Capture(inv.Float,"23-float-window");
        inv.Float.Close();
        Verify(inv.Float==null&&shop.Tabs.Items.Contains(inv.Tab),"視窗歸位");
        Console.WriteLine("PASS independent window float and dock-back");
        // ⑦ 客戶清單
        var list=shop.OpenCustomers();list.UpdateLayout();
        Verify(list.Grid.Columns.Count==8&&list.Buttons.Count==9&&list.Grid.Items.Count==1,"客戶清單 "+list.Grid.Items.Count);
        list.Grid.SelectedIndex=0;list.UpdateLayout();Capture(shop,"11-shop-customer");
        int docs=shop.Entries.Count;
        Click(list.Buttons.Single(b=>b.Tag.ToString()=="修改"));
        Verify(shop.Entries.Count==docs&&shop.Entries.Count(e=>e.Page==102)==1,"客戶資料不重複開啟 "+list.Message);
        var same=shop.OpenCustomer("0912345678",3);
        Verify(same==card,"同客戶重用分頁");
        for(int i=0;i<8;i++){card.ShowTab(i);card.UpdateLayout();Capture(shop,"20-customer-"+(i+1));}
        Console.WriteLine("PASS customer list (8 columns, 9 tools) and 8-page customer window");
        // ⑧ 加工、報表、助理、品牌
        if(!existing){
            vm.Active.ShopData(wh,vm.Active.ShopData(wh).Revision,(d,who)=>d.Sell(new Optix.Core.Sale("P0-001","",[new("4711234560019",1,5800)],0,DateTime.Now,who),1500,"現金"));
        }
        var proc=shop.Entries.First(e=>e.Page==10);shop.Tabs.SelectedItem=proc.Tab;
        ((ShopDoc)proc.Content).ShowPage(10);
        ((ShopDoc)proc.Content).Table.SelectedIndex=0;Hit((ShopDoc)proc.Content,"加工中");
        Verify(vm.Active.Tasks(wh).Any(t=>t.編號=="P0-001"&&t.狀態=="加工中"),"加工更新");
        Capture(shop,"17-processing");
        var rep=Doc(11);Select(rep);rep.ShowPage(11);Verify(rep.Table.Items.Count==1,"日報表");Capture(shop,"18-sales-report");
        Select(Doc(9));Doc(9).ShowPage(9);Capture(shop,"15-shop-brand");
        shop.ToggleAssistant();
        Verify(shop.AssistantWindow!=null&&shop.AssistantWindow.IsVisible,"助理視窗開啟");
        var ast=(ShopDoc)shop.AssistantWindow!.Content;ast.Inputs[0].Text="確認鏡片到貨";Hit(ast,"儲存");
        Verify(ast.Table.Items.Count==1,"助理待辦");
        shop.AssistantWindow.UpdateLayout();Capture(shop.AssistantWindow,"19-assistant");
        shop.ToggleAssistant();Verify(!shop.AssistantWindow.IsVisible,"助理隱藏");
        shop.ToggleAssistant();Verify(shop.AssistantWindow.IsVisible,"助理再開");shop.ToggleAssistant();
        Console.WriteLine("PASS assistant window open/hide");
        // ⑨ Ribbon 與導覽
        Verify(shop.RibbonBar.Tabs.Count==9,"Ribbon 九分類");
        shop.Open(0);shop.UpdateLayout();
        foreach(var i in new[]{0,1,2,6})
        {shop.RibbonBar.SelectedTabIndex=i;shop.UpdateLayout();Capture(shop,"30-ribbon-"+(i+1));}
        shop.SetNav(false);shop.UpdateLayout();Verify(!shop.NavVisible,"導覽收合");Capture(shop,"31-nav-collapsed");shop.SetNav(true);
        shop.RibbonBar.SelectedTabIndex=0;shop.Open(0);shop.UpdateLayout();Capture(shop,"09-shop-home");
        Console.WriteLine("PASS ribbon 9 categories, navigation tree");
        shop.CloseAll();
        if(!existing)vm.Active.AddStaff("viewer",password,"viewer");
        shop.Close();
        Console.WriteLine("PASS shell documents");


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

