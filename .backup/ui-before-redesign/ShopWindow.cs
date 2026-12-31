using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using Optix.Storage;
using Optix.Core;
using Microsoft.Win32;

namespace Optix.Desktop;

static class Artwork
{
    public static ImageSource? Load(string path)
    {
        try{
            if(!File.Exists(path))return null;
            using var stream=File.OpenRead(path);
            return BitmapFrame.Create(stream,BitmapCreateOptions.IgnoreImageCache,BitmapCacheOption.OnLoad);
        } catch {return null;}
    }
    public static ImageSource? Login()
    {
        var folder=Path.Combine(AppContext.BaseDirectory,"assets");
        if(Load(Path.Combine(folder,"showcase.png")) is {} custom)return custom;
        if(Load(Path.Combine(folder,"login_design.png")) is not BitmapSource b)return null;
        return new CroppedBitmap(b,new Int32Rect(0,b.PixelHeight/5,b.PixelWidth*52/100,b.PixelHeight*74/100));
    }
}

public sealed class ShopWindow : Window
{
    readonly DirectoryDb.ISession session;
    readonly DockPanel root=new();
    readonly WrapPanel form=new(),actions=new();
    readonly DataGrid table=new(){FontSize=14,AutoGenerateColumns=true,IsReadOnly=true,CanUserSortColumns=false};
    readonly TextBlock message=new(){Margin=new Thickness(14),Foreground=Brushes.DarkRed};
    readonly TextBlock heading=new(){FontSize=21,FontWeight=FontWeights.Bold,Margin=new Thickness(10)};
    readonly ComboBox location=new(){DisplayMemberPath="Path",MinWidth=250,Margin=new Thickness(8)};
    readonly Dictionary<string,TextBox> inputs=new();
    readonly List<Line> cart=[];
    readonly Image logo=new(){Width=72,Height=49};
    readonly string[] pages=["首頁","POS 收銀","客戶會員","驗光配鏡","商品庫存","廠商","進貨","銷貨尾款","收款明細","品牌設定"];
    Shop data=new();
    string rxPhone="";
    string warehouse="",held="",rx="",customer="";
    int page;
    Action? save;
    Action? select;
    static Brush Navy=>new SolidColorBrush(Color.FromRgb(12,36,65));
    static Brush Gold=>new LinearGradientBrush(Colors.LemonChiffon,Color.FromRgb(215,167,91),90);
    static Button Btn(string name,Action click,bool primary=false)
    {
        var b=new Button{Content=name,Margin=new Thickness(3),Padding=new Thickness(12,0,12,0),FontSize=14,
            Background=primary?Gold:Navy,Foreground=primary?Navy:Brushes.White};
        b.Click+=(_,_)=>click();
        return b;
    }
    void Try(Action act)
    {
        message.Text="";
        try{act();}
        catch(UnauthorizedAccessException ex){MessageBox.Show(ex.Message);Close();}
        catch(Exception ex){message.Text=ex.Message;}
    }
    public ShopWindow(DirectoryDb.ISession api,WorkspaceViewModel.Row[] locations)
    {
        session=api; Title="OPTIX PRO ｜ 門市工作台"; Width=1250;Height=780;MinWidth=960;MinHeight=640;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        FontFamily=new FontFamily("Microsoft JhengHei UI");FontSize=15;Foreground=Navy;
        Background=new SolidColorBrush(Color.FromRgb(238,243,249));Content=root;
        void Place(UIElement item,Dock dock){DockPanel.SetDock(item,dock);root.Children.Add(item);}
        var top=new DockPanel{Background=Navy};
        top.Children.Add(logo);
        top.Children.Add(new TextBlock{Text="OPTIX PRO",Foreground=Brushes.White,FontSize=24,FontStyle=FontStyles.Italic,FontWeight=FontWeights.Bold,Margin=new Thickness(8)});
        top.Children.Add(location);
        top.Children.Add(Btn("企業設定",Close));
        top.Children.Add(Btn("匯出",()=>Try(Export)));
        top.Children.Add(Btn("重新載入",()=>Try(()=>Switch())));
        top.Children.Add(new TextBlock{Text="   "+api.Read().User.Login,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center});
        Place(top,Dock.Top);
        var nav=new WrapPanel{Background=Navy};
        var sheet=Artwork.Load(Path.Combine(AppContext.BaseDirectory,"assets","main_design.png")) as BitmapSource;
        int[] cols=[0,0,1,2,4,1,5,6,2,5], rows=[1,0,0,0,0,1,0,0,1,1], centers=[105,194,279,364,450,536,621,710];
        foreach(var index in Enumerable.Range(0,pages.Length)){
            var button=Btn(pages[index],()=>Try(()=>ShowPage(index)));
            var group=new StackPanel();
            var icon=Artwork.Load(Path.Combine(AppContext.BaseDirectory,"assets",$"module-{index}.png"));
            if(icon==null && sheet!=null)icon=new CroppedBitmap(sheet,new Int32Rect((centers[cols[index]]-35)*sheet.PixelWidth/800,(330+rows[index]*75)*sheet.PixelHeight/500,70*sheet.PixelWidth/800,62*sheet.PixelHeight/500));
            group.Children.Add(new Image{Source=icon,Height=40,Width=47});
            group.Children.Add(new TextBlock{Text=pages[index],HorizontalAlignment=HorizontalAlignment.Center});
            button.Content=group;button.Height=70;button.Width=86;button.Padding=new Thickness(0);
            nav.Children.Add(button);
        }
        table.AutoGeneratingColumn+=(_,e)=>{
            e.Column.MinWidth=95;
            e.Column.Width=new DataGridLength(1,DataGridLengthUnitType.Star);
            if(e.PropertyName is "單號" or "日期" or "時間" or "右眼" or "左眼" or "處方" or "來源")e.Column.Width=DataGridLength.SizeToCells;
        };
        var header=new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
        header.Setters.Add(new Setter(BackgroundProperty,new LinearGradientBrush(Color.FromRgb(52,82,115),Color.FromRgb(12,36,65),90)));
        header.Setters.Add(new Setter(ForegroundProperty,Brushes.White));
        header.Setters.Add(new Setter(PaddingProperty,new Thickness(7,2,7,2)));
        table.ColumnHeaderStyle=header;
        Place(nav,Dock.Top);
        Place(new Border{Background=Brushes.White,Child=message},Dock.Bottom);
        Place(new Border{Background=Brushes.White,Child=heading},Dock.Top);
        Place(new ScrollViewer{Content=form,MaxHeight=240,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=Brushes.White},Dock.Top);
        Place(new Border{Child=actions,Background=Brushes.White,Padding=new Thickness(6)},Dock.Top);
        table.ClipboardCopyMode=DataGridClipboardCopyMode.None;table.Margin=new Thickness(12);root.Children.Add(table);
        table.SelectionChanged+=(_,_)=>{if(table.SelectedItem!=null)Try(()=>select?.Invoke());};
        location.ItemsSource=locations;
        location.SelectionChanged+=(_,_)=>Try(Switch);
        location.SelectedIndex=0;
        PreviewKeyDown+=Keys;
    }
    void AuthorizeOutput(string operation){
        session.Output(warehouse,DirectorySettings.Modules[page],operation,data.Revision);
        var current=session.ShopData(warehouse);
        if(System.Text.Json.JsonSerializer.Serialize(current)!=System.Text.Json.JsonSerializer.Serialize(data))
            throw new ArgumentException("權限或資料變更，請重新載入");
    }
    void Export(){
        AuthorizeOutput("匯出");
        var dlg=new SaveFileDialog{Filter="CSV|*.csv",FileName=pages[page]+".csv"};
        if(dlg.ShowDialog()!=true)return;
        AuthorizeOutput("匯出");
        using var file=new StreamWriter(dlg.FileName,false,new System.Text.UTF8Encoding(true));
        string Cell(string v){
            if(v.TrimStart().Length>0&&"=+-@".Contains(v.TrimStart()[0]))v="'"+v;
            var quote=((char)34).ToString();return quote+v.Replace(quote,quote+quote)+quote;
        }
        var names=table.Columns.Select(c=>c.Header.ToString()!).ToArray();
        file.WriteLine(string.Join(",",names.Select(Cell)));
        foreach(var item in table.Items)file.WriteLine(string.Join(",",names.Select(n=>Cell(item.GetType().GetProperty(n)?.GetValue(item)?.ToString()??""))));
    }
    void Switch()
    {
        var id=((WorkspaceViewModel.Row)location.SelectedItem).Id;
        var fresh=session.ShopData(id);
        if(id!=warehouse && cart.Count>0){location.SelectedItem=location.Items.Cast<WorkspaceViewModel.Row>().First(r=>r.Id==warehouse);throw new ArgumentException("請先掛單或清空購物車");}
        if(id!=warehouse){cart.Clear();held=rx=customer="";}
        warehouse=id;data=fresh;ShowPage(0);
    }
    void Keys(object sender,KeyEventArgs e)
    {
        var k=e.Key==Key.System?e.SystemKey:e.Key;
        if(k==Key.Enter){
            e.Handled=true;
            var fields=inputs.Values.ToList();
            int i=fields.FindIndex(x=>x.IsFocused);
            if(!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)&&page==1&&i==0&&V("條碼")!=""){Try(AddLine);return;}
            if(fields.Count>0)fields[(i+fields.Count+(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?-1:1))%fields.Count].Focus();
            return;
        }
        if(k is not (Key.F2 or Key.F3 or Key.F4 or Key.F8 or Key.F9 or Key.F10))return;
        e.Handled=true;
        Try(()=>{
            if(k==Key.F2)ShowPage(page);
            if(k==Key.F3)ShowPage(2);
            if(k==Key.F4)ShowPage(4);
            if(k==Key.F8){if(page==1)Checkout(false);else ShowPage(1);}
            if(k==Key.F9)save?.Invoke();
            if(k==Key.F10){AuthorizeOutput("列印");var d=new PrintDialog();if(d.ShowDialog()==true)d.PrintVisual(table,heading.Text);}
        });
    }
    void Field(string key,string value="",int width=142)
    {
        var box=new TextBox{Text=value,Width=width,Margin=new Thickness(0,3,0,6)};
        inputs[key]=box;
        var group=new StackPanel{Margin=new Thickness(9,4,3,0)};
        group.Children.Add(new TextBlock{Text=key,FontSize=13});group.Children.Add(box);form.Children.Add(group);
    }
    void Set(string key,string value)=>inputs[key].Text=value;
    string V(string key)=>inputs[key].Text.Trim();
    string Required(string key)=>V(key)!=""?V(key):throw new ArgumentException("請填寫"+key);
    decimal Num(string key)=>decimal.TryParse(V(key),out var n)&&n>=0&&decimal.Round(n,2)==n?n:throw new ArgumentException(key+" 請輸入非負金額");
    int Count(string key)=>int.TryParse(V(key),out var n)&&n>=0?n:throw new ArgumentException(key+" 數量錯誤");
    void ButtonFor(string name,Action act,bool primary=false)=>actions.Children.Add(Btn(name,()=>Try(act),primary));
    void Save(Action act){save=act;ButtonFor("儲存  F9",act,true);}
    void Write(Action<Shop,string> act)
    {
        data=session.ShopData(warehouse,data.Revision,act);
        ShowPage(page);message.Text="已儲存";
    }
    void ListRows<T>(IEnumerable<T> rows,Action<T>? choose=null)
    {
        select=null;table.ItemsSource=rows.ToArray();
        if(choose!=null)select=()=>choose((T)table.SelectedItem);
    }
    internal void ShowPage(int index)
    {
        if(index!=0 && !session.Can(DirectorySettings.Modules[index]+".查詢"))throw new ArgumentException("此角色無查詢權限");
        page=index;save=select=null;inputs.Clear();form.Children.Clear();actions.Children.Clear();
        table.ItemsSource=null;message.Text="";
        var identity=session.Identity(warehouse);
        heading.Text=(data.Brand.Name==""?(identity.Name==""?"OPTIX PRO":identity.Name):data.Brand.Name)+"   /   "+pages[page];
        logo.Source=Artwork.Load(data.Brand.Logo)??Artwork.Load(identity.Logo);
        root.Background=Artwork.Load(data.Brand.Background) is {} image?new ImageBrush(image){Stretch=Stretch.UniformToFill}:Background;
        table.Background=new SolidColorBrush(Color.FromArgb(225,255,255,255));
        switch(page){
        case 0:
            if(session.Can("銷貨.查詢"))heading.Text+=$"     累計銷售 {data.Revenue:N2}    未收 {data.Sales.Sum(data.Due):N2}    會員 {data.Members.Count}";
            ButtonFor("新增銷售  F8",()=>ShowPage(1),true);
            ButtonFor("客戶查詢  F3",()=>ShowPage(2));
            ButtonFor("商品查詢  F4",()=>ShowPage(4));
            ButtonFor("未收款",()=>{ShowPage(7);Orders(true);});
            ListRows(data.Products.Values.Where(p=>data.Stock(p.Code)<=p.Minimum).Select(p=>new{低庫存商品=p.Name,條碼=p.Code,現有量=data.Stock(p.Code),安全量=p.Minimum}));
            break;
        case 1:
            Field("條碼");Field("數量","1",70);Field("會員電話",customer);Field("折讓","0",90);Field("本次收款","0",100);Field("付款方式","現金");
            ButtonFor("加入",AddLine);ButtonFor("移除選取",()=>{if(table.SelectedIndex>=0)cart.RemoveAt(table.SelectedIndex);Cart();});
            ButtonFor("掛單",()=>Checkout(true));ButtonFor("全額",()=>Set("本次收款",(cart.Sum(x=>x.Price*x.Qty)-Num("折讓")).ToString()));
            ButtonFor("結帳  F8",()=>Checkout(false),true);ButtonFor("清空",()=>{ClearCart();ShowPage(1);});
            Cart();break;
        case 2:
            Field("電話");Field("姓名");Field("等級");Field("家庭關係");Field("回訪日期");Field("查詢");
            void Members()=>ListRows(data.Members.Values.Where(m=>(m.Name+m.Phone).Contains(V("查詢"))).Select(m=>new{電話=m.Phone,姓名=m.Name,等級=m.Level,家庭=m.Family,回訪=m.Follow,累計消費=data.Sales.Where(s=>s.Phone==m.Phone&&!s.Returned&&!s.Held).Sum(s=>s.Total)}),
                r=>{Set("電話",r.電話);Set("姓名",r.姓名);Set("等級",r.等級);Set("家庭關係",r.家庭);Set("回訪日期",r.回訪);});
            Members();ButtonFor("查詢",Members);
            Save(()=>Write((d,_)=>d.Members[Required("電話")]=new(V("電話"),Required("姓名"),V("等級"),V("家庭關係"),V("回訪日期"))));
            ButtonFor("驗光紀錄",()=>{customer=Required("電話");ShowPage(3);});
            ButtonFor("帶入收銀",()=>{customer=Required("電話");ShowPage(1);});
            ButtonFor("消費明細",()=>{var tel=Required("電話");ShowPage(7);Orders(false,tel);});break;
        case 3:
            Field("會員電話",customer);Field("鏡框條碼");Field("鏡片條碼");
            string[] eyes=["右","左"], metrics=["SPH","CYL","AX","ADD","PD","視力","瞳高"];
            foreach(var eye in eyes)foreach(var m in metrics)Field(eye+m,"",95);
            string Eye(string eye)=>string.Join(" / ",metrics.Select(m=>{
                var v=Required(eye+m);
                if(!decimal.TryParse(v,out var n)||m=="AX"&&(n<0||n>180||n%1!=0))throw new ArgumentException(eye+m+" 格式錯誤");
                return v;}));
            void Exams()=>ListRows(data.Exams.Where(x=>x.Phone==V("會員電話")).Reverse().Select(x=>new{日期=x.Date,右眼=x.Right,左眼=x.Left,鏡框=x.Frame,鏡片=x.Lens}),r=>{
                Set("鏡框條碼",r.鏡框);Set("鏡片條碼",r.鏡片);
                foreach(var eye in eyes){var a=(eye=="右"?r.右眼:r.左眼).Split(" / ");for(int i=0;i<metrics.Length;i++)Set(eye+metrics[i],a[i]);}
            });
            Exams();ButtonFor("歷史比較",Exams);
            Save(()=>{customer=Required("會員電話");Write((d,_)=>{
                if(!d.Members.ContainsKey(customer))throw new ArgumentException("查無會員");
                d.Exams.Add(new(customer,Eye("右"),Eye("左"),V("鏡框條碼"),V("鏡片條碼"),DateTime.Now));});});
            ButtonFor("配鏡開單",()=>{
                if(cart.Count>0 || held!="")throw new ArgumentException("請先處理購物車");
                var lines=new[]{Required("鏡框條碼"),Required("鏡片條碼")}.Select(c=>ProductLine(c,1)).ToArray();
                var tel=Required("會員電話");if(!data.Members.ContainsKey(tel))throw new ArgumentException("查無會員");
                rxPhone=tel;rx="右 "+Eye("右")+" 左 "+Eye("左");customer=tel;cart.AddRange(lines);ShowPage(1);});break;
        case 4:
            Field("條碼");Field("品名");Field("品牌");Field("分類");Field("售價","0");Field("安全量","0");Field("查詢");
            void Products()=>ListRows(data.Products.Values.Where(p=>(p.Code+p.Name+p.Brand).Contains(V("查詢"))).Select(p=>new{條碼=p.Code,品名=p.Name,品牌=p.Brand,分類=p.Category,售價=p.Price,庫存=data.Stock(p.Code),安全量=p.Minimum}),
                r=>{Set("條碼",r.條碼);Set("品名",r.品名);Set("品牌",r.品牌);Set("分類",r.分類);Set("售價",r.售價.ToString());Set("安全量",r.安全量.ToString());});
            Products();ButtonFor("查詢",Products);
            Save(()=>Write((d,_)=>d.Products[Required("條碼")]=new(V("條碼"),Required("品名"),V("品牌"),V("分類"),Num("售價"),Count("安全量"))));
            ButtonFor("加入收銀",()=>{cart.Add(ProductLine(Required("條碼"),1));ShowPage(1);});
            ButtonFor("進貨",()=>{var c=Required("條碼");ShowPage(6);Set("條碼",c);});break;
        case 5:
            Field("廠商");Field("聯絡方式","",300);
            ListRows(data.Suppliers.Select(x=>new{廠商=x.Key,聯絡方式=x.Value}),r=>{Set("廠商",r.廠商);Set("聯絡方式",r.聯絡方式);});
            Save(()=>Write((d,_)=>d.Suppliers[Required("廠商")]=Required("聯絡方式")));break;
        case 6:
            Field("廠商");Field("條碼");Field("數量","1");Field("單位成本");
            ListRows(data.Moves.AsEnumerable().Reverse().Select(m=>new{時間=m.Date,條碼=m.Code,異動=m.Qty,單位成本=m.Cost,來源=m.Source,員工=m.Clerk}));
            Save(()=>Write((d,user)=>d.Receive(Required("條碼"),Count("數量"),Num("單位成本"),Required("廠商"),user)));break;
        case 7:
            Field("單號","",215);Field("金額");Field("付款方式","現金");
            Orders(false);ButtonFor("未收款",()=>Orders(true));ButtonFor("全部",()=>Orders(false));
            ButtonFor("收款",()=>Collect(1),true);ButtonFor("退款",()=>Collect(-1));
            ButtonFor("整單退貨",()=>{
                var id=Required("單號");
                if(Confirm("退貨並退回已收款 "+data.Paid(id)+"？"))Write((d,u)=>d.Return(id,Required("付款方式"),u));});
            ButtonFor("取回掛單",()=>{
                var s=data.Sales.SingleOrDefault(x=>x.Held&&x.Number==V("單號"))??throw new ArgumentException("請選擇掛單");
                if(cart.Count>0 || held!="")throw new ArgumentException("請先清空購物車");
                held=s.Number;customer=s.Phone;rx=s.Prescription;rxPhone=s.Phone;cart.AddRange(s.Lines);ShowPage(1);Set("折讓",s.Discount.ToString());});
            break;
        case 8:
            var clerk=session.Read().User.Login;
            var pending=data.Pending(clerk);
            heading.Text+=$"   本人未交班淨額 {pending.Sum(x=>x.Amount):N2}    現金 {pending.Where(x=>x.Method=="現金").Sum(x=>x.Amount):N2}";
            Field("實點現金淨額");
            ButtonFor("本人交班",()=>{
                if(!decimal.TryParse(V("實點現金淨額"),out var actual))throw new ArgumentException("請填寫實點淨額");
                if(Confirm($"確認交班？實點現金淨額 {actual}"))Write((d,u)=>d.CloseShift(u,actual));
            },true);
            ButtonFor("交班紀錄",()=>ListRows(data.Shifts.AsEnumerable().Reverse().Select(x=>new{員工=x.Clerk,交班時間=x.Closed,淨收款=x.Net,現金=x.Cash,實點=x.Actual,差額=x.Actual-x.Cash})));
            ButtonFor("收款明細",()=>ShowPage(8));
            ListRows(data.Payments.AsEnumerable().Reverse().Select(p=>new{時間=p.Date,單號=p.Number,收退金額=p.Amount,方式=p.Method,員工=p.Clerk}));break;
        case 9:
            Field("店名",data.Brand.Name);Field("LOGO",data.Brand.Logo,320);Field("背景",data.Brand.Background,320);
            foreach(var k in new[]{"LOGO","背景"})ButtonFor("選擇"+k,()=>{
                var dlg=new OpenFileDialog{Filter="圖片|*.png;*.jpg;*.jpeg;*.bmp"};
                if(dlg.ShowDialog()==true)Set(k,dlg.FileName);});
            Save(()=>{foreach(var key in new[]{"LOGO","背景"})if(V(key)!=""&&Artwork.Load(V(key))==null)throw new ArgumentException("圖片無法讀取");
                Write((d,_)=>d.Brand=new(V("店名"),V("LOGO"),V("背景")));});break;
        }
        inputs.Values.FirstOrDefault()?.Focus();
    }
    bool Confirm(string text)=>MessageBox.Show(this,text,"OPTIX PRO",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    void Collect(int direction)
    {
        var amount=Num("金額")*direction;
        var id=Required("單號");
        if(Confirm(id+"  確認收退 "+amount+"？"))Write((d,u)=>d.Pay(id,amount,Required("付款方式"),u));
    }
    void Orders(bool due,string? phone=null)=>ListRows(data.Sales.Where(s=>(phone==null||phone==s.Phone)&&(!due||data.Due(s)>0)).Reverse()
        .Select(s=>new{單號=s.Number,狀態=s.Held?"掛單":s.Returned?"已退":data.Due(s)>0?"未清":"已清",會員=s.Phone,總額=s.Total,已收=data.Paid(s.Number),尾款=data.Due(s),日期=s.Date,員工=s.Clerk,商品=string.Join("、",s.Lines.Select(l=>l.Code+" × "+l.Qty)),處方=s.Prescription}),
        r=>{Set("單號",r.單號);Set("金額",r.尾款.ToString());});
    Line ProductLine(string code,int qty)=>data.Products.TryGetValue(code,out var p)&&qty>0?new(code,qty,p.Price):throw new ArgumentException("請核對條碼與數量");
    void AddLine(){cart.Add(ProductLine(Required("條碼"),Count("數量")));Set("條碼","");Set("數量","1");Cart();inputs["條碼"].Focus();}
    void Cart()
    {
        heading.Text="POS 收銀   /   商品合計 "+cart.Sum(l=>l.Price*l.Qty).ToString("N2")+"    "+rx;
        ListRows(cart.Select(l=>new{條碼=l.Code,品名=data.Products[l.Code].Name,數量=l.Qty,單價=l.Price,小計=l.Qty*l.Price}));
    }
    void ClearCart(){cart.Clear();customer=held=rx="";}
    void Checkout(bool hold)
    {
        if(rx!=""&&V("會員電話")!=rxPhone)throw new ArgumentException("配鏡會員不符");if(cart.Count==0)throw new ArgumentException("請加入商品");
        var amount=hold?0:Num("本次收款");
        var discount=Num("折讓");var phone=V("會員電話");var method=Required("付款方式");
        var total=cart.Sum(l=>l.Price*l.Qty)-discount;
        if(!hold&&!Confirm($"應收 {total}   {method} {amount}   尾款 {total-amount}。確認入帳？"))return;
        var id=held==""?Guid.NewGuid().ToString("N")[..14]:held;
        data=session.ShopData(warehouse,data.Revision,(d,u)=>{
            if(held!="" && d.Sales.RemoveAll(s=>s.Number==held&&s.Held)!=1)throw new ArgumentException("掛單已處理");
            d.Sell(new(id,phone,[..cart],discount,DateTime.Now,u,hold,false,rx),amount,method);
        });
        ClearCart();ShowPage(1);message.Text=(hold?"已掛單 ":"已結帳 ")+id;
    }
}





