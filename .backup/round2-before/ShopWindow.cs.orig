using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rectangle = System.Windows.Shapes.Rectangle;
using Path = System.Windows.Shapes.Path;
using Line = Optix.Core.Line;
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
            if(string.IsNullOrWhiteSpace(path)||!File.Exists(path))return null;
            using var stream=File.OpenRead(path);
            return BitmapFrame.Create(stream,BitmapCreateOptions.IgnoreImageCache,BitmapCacheOption.OnLoad);
        } catch {return null;}
    }
    static readonly Lazy<BitmapSource?> Sheet=new(()=>Load(System.IO.Path.Combine(AppContext.BaseDirectory,"assets","main_design.png")) as BitmapSource);
    public static ImageSource? Module(int i){
        var custom=Load(System.IO.Path.Combine(AppContext.BaseDirectory,"assets",i<0?"settings.png":$"module-{i}.png"));
        if(custom!=null || Sheet.Value is not {} sheet)return custom;
        var (x,y)=i switch{1=>(105,361),2=>(194,361),3=>(279,361),4=>(364,361),5=>(105,437),6=>(450,361),7=>(536,361),8=>(194,437),10=>(279,437),11=>(621,361),12=>(450,437),_=>(536,437)};
        return new CroppedBitmap(sheet,new Int32Rect((x-34)*sheet.PixelWidth/800,(y-30)*sheet.PixelHeight/500,68*sheet.PixelWidth/800,60*sheet.PixelHeight/500));
    }
    public static ImageSource? Login()
    {
        var folder=System.IO.Path.Combine(AppContext.BaseDirectory,"assets");
        if(Load(System.IO.Path.Combine(folder,"showcase.png")) is {} custom)return custom;
        if(Load(System.IO.Path.Combine(folder,"login_design.png")) is not BitmapSource b)return null;
        return new CroppedBitmap(b,new Int32Rect(0,0,b.PixelWidth*54/100,b.PixelHeight));
    }
}

/// <summary>門市工作台：頂部模組列、中間作業清單、右側作業面板。</summary>
public sealed class ShopWindow : Window
{
    readonly DirectoryDb.ISession session;
    readonly Dictionary<string,TextBox> inputs=new();
    readonly List<Line> cart=[];
    readonly string[] pages=["首頁","POS 收銀","客戶會員","驗光配鏡","商品庫存","廠商","進貨","銷貨尾款","收款明細","品牌設定","加工取件","財務報表","智慧小助理"];
    static readonly string[] Icons=["Home","Pos","Users","Glasses","Box","Truck","Inbox","Receipt","Cash","Palette","Hand","Receipt","History"];
    static readonly string[] ListTitles=["低庫存商品","銷售明細","會員清單","驗光紀錄","商品清單","廠商清單","進貨異動","銷貨單","收款明細","品牌預覽","加工進度","每日銷售與收退款","待辦與提醒"];

    // 版面
    readonly DataGrid table=new(){AutoGenerateColumns=true,IsReadOnly=true,CanUserSortColumns=false};
    readonly TextBlock message=new(){VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,FontSize=12};
    readonly TextBlock heading=new(){FontSize=12.5,TextTrimming=TextTrimming.CharacterEllipsis};
    readonly TextBlock pageTitle=new(){FontSize=19,FontWeight=FontWeights.SemiBold};
    readonly ComboBox location=new(){DisplayMemberPath="Path",MinWidth=230,MaxWidth=320,Margin=new Thickness(0,0,10,0)};
    readonly Image logo=new(){Height=34,MaxWidth=90,Margin=new Thickness(0,0,10,0),Stretch=Stretch.Uniform};
    readonly RadioButton[] nav=new RadioButton[13];
    readonly WrapPanel actions=new(){Margin=new Thickness(6,4,6,4)};
    readonly WrapPanel inline=new(){Margin=new Thickness(10,8,10,0)};
    readonly WrapPanel hero=new(){Margin=new Thickness(0,0,-10,10)};
    readonly ContentControl listHost=new();
    readonly ScrollViewer side=new(){VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Padding=new Thickness(14,12,10,12)};
    readonly Border listCard,sideCard,body=new();
    readonly ColumnDefinition sideColumn=new(){Width=new GridLength(350)};
    readonly TextBlock stWarehouse=new(),stUser=new();
    readonly List<Button> buttons=[];
    readonly Path headIcon=new();
    FormGrid form=new();
    Grid? rxGrid;
    StackPanel? totals;
    readonly Dictionary<string,TextBlock> sums=[];
    Shop data=new();
    string rxPhone="";
    string warehouse="",held="",rx="",customer="";
    int page;
    bool switching;
    Action? save;
    Action? select;

    void Try(Action act)
    {
        message.Text="";message.Foreground=Ui.B("B.Gold300");
        try{act();}
        catch(UnauthorizedAccessException ex){Ui.Alert(this,ex.Message);Close();}
        catch(Exception ex){message.Text=ex.Message;message.Foreground=new SolidColorBrush(Color.FromRgb(255,170,160));}
    }
    readonly WorkspaceViewModel? model;
    internal string CurrentWarehouse=>warehouse;
    internal int CurrentPage=>page;
    internal Button[] Launchers=[];
    void Settings(){
        if(cart.Count>0)throw new ArgumentException("進入設定前請先掛單或清空購物車");
        if(model==null||!model.CanCreate)throw new ArgumentException("限企業老闆使用");
        var admin=new AdminWindow(model){Owner=this};
        admin.ShowDialog();model.Refresh();
        var rows=model.Rows.Where(r=>r.Kind=="warehouse").Where(r=>{
            try{session.Identity(r.Id);return true;}catch(UnauthorizedAccessException){return false;}
        }).ToArray();
        if(rows.Length==0){Close();return;}
        location.ItemsSource=rows;
        location.SelectedItem=rows.FirstOrDefault(r=>r.Id==warehouse)??rows[0];
    }
    public ShopWindow(DirectoryDb.ISession api,WorkspaceViewModel.Row[] locations,WorkspaceViewModel? vm=null,string notice="")
    {
        model=vm;session=api; Title="門市工作台";
        Ui.Chrome(this,1500,900,1100,680);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        var root=new DockPanel();Content=root;
        void Place(UIElement item,Dock dock){DockPanel.SetDock(item,dock);root.Children.Add(item);}

        // 頂部：品牌、模組、門市
        var top=new DockPanel{Background=Ui.B("G.TopBar"),Height=64};
        var brand=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(16,0,14,0),VerticalAlignment=VerticalAlignment.Center};
        brand.Children.Add(logo);
        var brandText=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        brandText.Children.Add(new TextBlock{FontFamily=Ui.Res<FontFamily>("F.Brand"),FontWeight=FontWeights.Bold,FontSize=19,Foreground=Brushes.White,
            Inlines={new System.Windows.Documents.Run("OPTIX"),new System.Windows.Documents.Run(" PRO"){Foreground=Ui.B("B.Gold300"),FontWeight=FontWeights.Light}}});
        brandText.Children.Add(new TextBlock{Text="門市工作台",Foreground=Ui.B("B.Ti400"),FontSize=11});
        brand.Children.Add(brandText);
        top.Children.Add(brand);
        var right=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(10,0,14,0)};
        right.Children.Add(new TextBlock{Text="作業倉庫",Foreground=Ui.B("B.Ti400"),FontSize=12,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)});
        right.Children.Add(location);
        foreach(var (icon,text,act) in new (string,string,Action)[]{("Settings","系統設定",()=>Try(Settings)),("Export","匯出",()=>Try(Export)),("Refresh","重新載入",()=>Try(()=>Switch()))}){
            var b=Ui.Btn(text,act,"Btn.OnDark",icon);b.Margin=new Thickness(0,0,6,0);right.Children.Add(b);
        }
        DockPanel.SetDock(right,Dock.Right);top.Children.Add(right);
        var modules=new StackPanel{Orientation=Orientation.Horizontal};
        foreach(var index in Enumerable.Range(0,pages.Length)){
            var group=new StackPanel();
            var custom=Artwork.Load(System.IO.Path.Combine(AppContext.BaseDirectory,"assets",$"module-{index}.png"));
            group.Children.Add(custom!=null?new Image{Source=custom,Height=20,Width=22}:Ui.Icon(Icons[index]));
            group.Children.Add(new TextBlock{Text=pages[index],Margin=new Thickness(0,3,0,0),HorizontalAlignment=HorizontalAlignment.Center});
            nav[index]=new RadioButton{Style=Ui.S("Nav.Module"),Content=group,GroupName="shop",MinWidth=66};
            nav[index].IsEnabled=index==0||((index!=11||api.Can("收款.查詢"))&&api.Can(DirectorySettings.Modules[index>=10?7:index]+".查詢"));
            nav[index].Checked+=(_,_)=>{if(!switching)Try(()=>ShowPage(index));};
            modules.Children.Add(nav[index]);
        }
        top.Children.Add(new ScrollViewer{Content=modules,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled});
        Place(top,Dock.Top);
        Place(new Rectangle{Height=2,Fill=Ui.B("G.GoldLine")},Dock.Top);

        // 底部狀態列
        var foot=new DockPanel{Background=Ui.B("B.Navy900"),Height=28};
        var info=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0)};
        foreach(var (label,block) in new[]{("登入身分",stUser),("作業倉庫",stWarehouse)}){
            info.Children.Add(new TextBlock{Text=label+"  ",Foreground=Ui.B("B.Ti400"),FontSize=12});
            block.Foreground=Brushes.White;block.FontSize=12;block.Margin=new Thickness(0,0,22,0);info.Children.Add(block);
        }
        info.Children.Add(new TextBlock{Text="F2 重開　F3 客戶　F4 商品　F8 收銀　F9 儲存　F10 列印　Enter 下一欄",Foreground=Ui.B("B.Ti500"),FontSize=11.5});
        foot.Children.Add(info);
        message.Margin=new Thickness(12,0,14,0);message.HorizontalAlignment=HorizontalAlignment.Right;
        foot.Children.Add(message);
        Place(foot,Dock.Bottom);
        stUser.Text=api.Read().User.Login;

        // 主要區域
        var grid=new Grid{Margin=new Thickness(12)};
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star),MinWidth=460});
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(10)});
        grid.ColumnDefinitions.Add(sideColumn);
        var main=new DockPanel();
        var title=new DockPanel{Margin=new Thickness(2,0,0,10)};
        headIcon.Style=Ui.S("IconLg");headIcon.Stroke=Ui.B("B.Navy700");headIcon.Margin=new Thickness(0,0,10,0);
        title.Children.Add(headIcon);
        var titles=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        pageTitle.Foreground=Ui.B("B.Navy900");heading.Foreground=Ui.B("B.InkSoft");
        titles.Children.Add(pageTitle);titles.Children.Add(heading);
        title.Children.Add(titles);
        DockPanel.SetDock(title,Dock.Top);main.Children.Add(title);
        DockPanel.SetDock(hero,Dock.Top);main.Children.Add(hero);
        var listBody=new DockPanel();
        var bar=new Border{Child=actions,CornerRadius=new CornerRadius(6,6,0,0),Background=Ui.B("G.Titanium"),BorderBrush=Ui.B("B.BorderSoft"),BorderThickness=new Thickness(0,0,0,1)};
        DockPanel.SetDock(bar,Dock.Top);listBody.Children.Add(bar);
        DockPanel.SetDock(inline,Dock.Top);listBody.Children.Add(inline);
        listHost.Content=table;listHost.Margin=new Thickness(10,8,10,10);
        listBody.Children.Add(listHost);
        listCard=new Border{Style=Ui.S("Panel"),Child=listBody};
        main.Children.Add(listCard);
        grid.Children.Add(main);
        sideCard=Ui.Card("作業面板",side,"Edit");
        Grid.SetColumn(sideCard,2);grid.Children.Add(sideCard);
        body.Child=grid;
        root.Children.Add(body);

        table.AutoGeneratingColumn+=(_,e)=>{
            e.Column.MinWidth=84;
            e.Column.Width=new DataGridLength(1,DataGridLengthUnitType.Star);
            if(e.PropertyName is "單號" or "日期" or "時間" or "右眼" or "左眼" or "處方" or "來源")e.Column.Width=DataGridLength.SizeToCells;
            var type=Nullable.GetUnderlyingType(e.PropertyType)??e.PropertyType;
            if(type==typeof(decimal)||type==typeof(int)){
                if(e.Column is DataGridTextColumn t){
                    t.ElementStyle=new Style(typeof(TextBlock)){Setters={new Setter(TextBlock.HorizontalAlignmentProperty,HorizontalAlignment.Right),new Setter(TextBlock.FontFamilyProperty,Ui.Res<FontFamily>("F.Num"))}};
                    if(type==typeof(decimal))t.Binding.StringFormat="N2";
                }
                e.Column.HeaderStyle=new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader),(Style)FindResource(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader))){Setters={new Setter(HorizontalContentAlignmentProperty,HorizontalAlignment.Right)}};
                e.Column.MinWidth=72;
            }
            if(e.PropertyType==typeof(DateTime)&&e.Column is DataGridTextColumn d)d.Binding.StringFormat="yyyy/MM/dd HH:mm";
        };
        table.SelectionChanged+=(_,_)=>{if(table.SelectedItem!=null)Try(()=>select?.Invoke());};
        location.ItemsSource=locations;
        location.SelectionChanged+=(_,_)=>{if(location.SelectedItem!=null)Try(Switch);};
        location.SelectedIndex=0;
        if(notice!="")message.Text=notice;
        PreviewKeyDown+=Keys;
    }
    // 測試與鍵盤共用
    internal IReadOnlyList<TextBox> Inputs=>inputs.Values.ToList();
    internal IReadOnlyList<Button> ActionButtons=>buttons;
    internal DataGrid Table=>table;
    internal string Message=>message.Text;

    void AuthorizeOutput(string operation){
        if(page is 0 or 9)throw new ArgumentException("請切換至明細表格後操作");
        if(page==11&&!session.Can("收款."+operation))throw new ArgumentException("缺少收款輸出權限");
        session.Output(warehouse,DirectorySettings.Modules[page>=10?7:page],operation,data.Revision);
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
        warehouse=id;data=fresh;stWarehouse.Text=((WorkspaceViewModel.Row)location.SelectedItem).Path;ShowPage(0);
    }
    void Keys(object sender,KeyEventArgs e)
    {
        var k=e.Key==Key.System?e.SystemKey:e.Key;
        if(k==Key.Enter){
            if(e.OriginalSource is Button){e.Handled=true;return;}
            e.Handled=true;
            var fields=inputs.Values.ToList();
            int i=fields.FindIndex(x=>x.IsFocused);
            if(!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)&&page==1&&i==0&&V("條碼")!=""){Try(AddLine);return;}
            if(fields.Count>0){var next=fields[(i<0?0:i+fields.Count+(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?-1:1))%fields.Count];next.Focus();next.SelectAll();}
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
    static readonly string[] EyeMetrics=["SPH","CYL","AX","ADD","PD","視力","瞳高"];
    void Field(string key,string value="",int width=142)
    {
        var box=new TextBox{Text=value};
        inputs[key]=box;
        if((page==1&&key is "條碼" or "數量")||key=="查詢"){
            box.Width=key=="數量"?70:key=="條碼"?240:260;
            if(key=="查詢"){box.Style=Ui.S("Input.Search");box.Tag="輸入關鍵字後按查詢";}
            var label=new TextBlock{Text=key=="條碼"?"條碼掃描":key,Style=Ui.S("Text.Label"),Margin=new Thickness(0,0,6,8)};
            box.Margin=new Thickness(0,0,14,8);
            inline.Children.Add(label);inline.Children.Add(box);
            inline.Visibility=Visibility.Visible;
            return;
        }
        if(page==3&&key.Length>1&&(key[0]=='右'||key[0]=='左')&&EyeMetrics.Contains(key[1..])){
            if(rxGrid==null){
                rxGrid=new Grid();
                rxGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(54)});
                foreach(var _ in EyeMetrics)rxGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star),MinWidth=52});
                for(int r=0;r<3;r++)rxGrid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(r==0?30:38)});
                var hb=new Border{Background=Ui.B("G.Header"),BorderBrush=Ui.B("B.Ti300"),BorderThickness=new Thickness(0,0,0,1)};
                Grid.SetColumnSpan(hb,EyeMetrics.Length+1);rxGrid.Children.Add(hb);
                for(int c=0;c<EyeMetrics.Length;c++){var h=new TextBlock{Text=EyeMetrics[c],FontWeight=FontWeights.SemiBold,FontSize=12,Foreground=Ui.B("B.Navy900"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(h,c+1);rxGrid.Children.Add(h);}
                string[] eyes=["右眼 R","左眼 L"];
                for(int r=0;r<2;r++){var h=new TextBlock{Text=eyes[r],FontWeight=FontWeights.SemiBold,Foreground=Ui.B("B.Navy800"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)};Grid.SetRow(h,r+1);rxGrid.Children.Add(h);}
                form.Section("處方（必填）");
                form.Wide(new Border{Child=rxGrid,BorderBrush=Ui.B("B.BorderSoft"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(4),Padding=new Thickness(0,0,4,2)});
            }
            box.Margin=new Thickness(4,4,0,2);box.HorizontalContentAlignment=HorizontalAlignment.Center;box.FontFamily=Ui.Res<FontFamily>("F.Num");box.Padding=new Thickness(2,0,2,0);
            Grid.SetRow(box,key[0]=='右'?1:2);Grid.SetColumn(box,Array.IndexOf(EyeMetrics,key[1..])+1);
            rxGrid.Children.Add(box);
            return;
        }
        if(width>=300)form.Add(key,box);else form.Add(key,box);
    }
    void Set(string key,string value)=>inputs[key].Text=value;
    string V(string key)=>inputs[key].Text.Trim();
    string Required(string key)=>V(key)!=""?V(key):throw new ArgumentException("請填寫"+key);
    decimal Num(string key)=>decimal.TryParse(V(key),out var n)&&n>=0&&decimal.Round(n,2)==n?n:throw new ArgumentException(key+" 請輸入非負金額");
    int Count(string key)=>int.TryParse(V(key),out var n)&&n>=0?n:throw new ArgumentException(key+" 數量錯誤");
    static readonly Dictionary<string,string> ActionIcons=new(){
        ["新增銷售"]="Pos",["客戶查詢"]="Users",["商品查詢"]="Box",["未收款"]="Receipt",["加入"]="Plus",["移除選取"]="Trash",["掛單"]="Hand",["全額"]="Cash",
        ["清空"]="Undo",["查詢"]="Search",["儲存"]="Save",["驗光紀錄"]="Glasses",["帶入收銀"]="Pos",["消費明細"]="Receipt",["歷史比較"]="History",
        ["配鏡開單"]="Receipt",["加入收銀"]="Pos",["進貨"]="Inbox",["全部"]="Layers",["收款"]="Cash",["退款"]="Undo",["整單退貨"]="Undo",["取回掛單"]="Hand",
        ["本人交班"]="Check",["交班紀錄"]="History",["收款明細"]="Cash",["選擇LOGO"]="Image",["選擇背景"]="Image"};
    void ButtonFor(string name,Action act,bool primary=false)
    {
        var plain=name.Split("  ")[0];
        var hint=name.Contains("  ")?name.Split("  ")[1]:null;
        ActionIcons.TryGetValue(plain,out var icon);
        Button b;
        if(page==1&&plain=="結帳"){
            b=Ui.Btn(plain,()=>Try(act),"Btn.Accent","Check",hint);
            b.MinHeight=48;b.FontSize=18;b.Margin=new Thickness(0,6,0,0);b.HorizontalAlignment=HorizontalAlignment.Stretch;
            form.Wide(b);
        }else{
            b=primary?Ui.Btn(plain,()=>Try(act),"Btn.Primary",icon,hint):Ui.Tool(icon??"Chevron",plain,()=>Try(act),hint);
            if(primary)b.Margin=new Thickness(2,0,6,0);
            actions.Children.Add(b);
        }
        b.Tag=name;
        buttons.Add(b);
    }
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
    Border Tile(string label,string value,string icon,bool gold=false)
    {
        var v=new TextBlock{Text=value,Style=Ui.S("Text.Number"),FontSize=20};
        var col=new StackPanel{Margin=new Thickness(10,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        col.Children.Add(new TextBlock{Text=label,Style=Ui.S("Text.Caption")});col.Children.Add(v);
        var badge=new Border{Width=36,Height=36,CornerRadius=new CornerRadius(18),Background=Ui.B(gold?"B.Gold100":"B.Navy050"),Child=Ui.Icon(icon,"Icon",Ui.B(gold?"B.Gold600":"B.Navy700"))};
        var row=new DockPanel();row.Children.Add(badge);row.Children.Add(col);
        return new Border{Style=Ui.S("Panel"),Padding=new Thickness(12,9,16,9),Child=row,Margin=new Thickness(0,0,10,0),MinWidth=180};
    }
    internal void ShowPage(int index)
    {
        if(index==11&&!session.Can("收款.查詢"))throw new ArgumentException("需要收款查詢權限");
        if(index!=0 && !session.Can(DirectorySettings.Modules[index>=10?7:index]+".查詢"))throw new ArgumentException("此角色無查詢權限");
        data=session.ShopData(warehouse);
        page=index;save=select=null;inputs.Clear();actions.Children.Clear();buttons.Clear();inline.Children.Clear();hero.Children.Clear();sums.Clear();
        inline.Visibility=Visibility.Collapsed;hero.Visibility=index==0?Visibility.Visible:Visibility.Collapsed;
        rxGrid=null;totals=null;
        form=new FormGrid(1,index==3?84:78);
        side.Content=form.Grid;
        listHost.Content=table;
        table.ItemsSource=null;message.Text="";
        switching=true;nav[index].IsChecked=true;switching=false;
        sideColumn.Width=new GridLength(index==3?560:index==9?420:index==1?380:340);
        Ui.Retitle(sideCard,index switch{1=>"收款資訊",2=>"會員資料",3=>"驗光處方",4=>"商品資料",5=>"廠商資料",6=>"進貨登錄",7=>"收退款作業",8=>"交班作業",9=>"品牌資料",_=>"今日概況"});
        headIcon.Data=Ui.Res<Geometry>("I."+Icons[index]);
        pageTitle.Text=pages[page];
        var identity=session.Identity(warehouse);
        heading.Text=(data.Brand.Name==""?(identity.Name==""?"OPTIX PRO":identity.Name):data.Brand.Name)+"   ›   "+ListTitles[page];
        logo.Source=Artwork.Load(data.Brand.Logo)??Artwork.Load(identity.Logo);
        logo.Visibility=logo.Source==null?Visibility.Collapsed:Visibility.Visible;
        body.Background=Artwork.Load(data.Brand.Background) is {} image?new ImageBrush(image){Stretch=Stretch.UniformToFill,Opacity=.35}:Ui.B("B.Pearl");
        switch(page){
        case 0:
            if(session.Can("銷貨.查詢")){
                heading.Text+=$"     累計銷售 {data.Revenue:N2}    未收 {data.Sales.Sum(data.Due):N2}    會員 {data.Members.Count}";
                hero.Children.Add(Tile("累計銷售",data.Revenue.ToString("N0"),"Receipt",true));
                hero.Children.Add(Tile("未收尾款",data.Sales.Sum(data.Due).ToString("N0"),"Cash"));
            }
            hero.Children.Add(Tile("會員人數",data.Members.Count.ToString(),"Users"));
            hero.Children.Add(Tile("商品品項",data.Products.Count.ToString(),"Box"));
            hero.Children.Add(Tile("低庫存",data.Products.Values.Count(p=>data.Stock(p.Code)<=p.Minimum).ToString(),"Ban"));
            ButtonFor("新增銷售  F8",()=>ShowPage(1),true);
            ButtonFor("客戶查詢  F3",()=>ShowPage(2));
            ButtonFor("商品查詢  F4",()=>ShowPage(4));
            ButtonFor("未收款",()=>{ShowPage(7);Orders(true);});
            ListRows(data.Products.Values.Where(p=>data.Stock(p.Code)<=p.Minimum).Select(p=>new{低庫存商品=p.Name,條碼=p.Code,現有量=data.Stock(p.Code),安全量=p.Minimum}));
            heading.Text=stWarehouse.Text;
            var menu=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Rows=4,Margin=new Thickness(6)};
            foreach(int dest in new[]{1,2,3,7,10,4,6,11,12,5,8,-1}){
                string title=dest switch{-1=>"系統設定",4=>"商品管理",6=>"進銷存",7=>"訂金尾款",_=>pages[dest]};
                var b=Ui.Btn(title,()=>Try(()=>{if(dest<0)Settings();else ShowPage(dest);}),dest==1?"Btn.Primary":"Btn.Base",dest<0?"Settings":Icons[dest]);
                var label=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
                var art=new Image{Source=Artwork.Module(dest),Width=49,Height=44,Stretch=Stretch.UniformToFill};
                art.Clip=new RectangleGeometry(new Rect(0,0,49,44),7,7);
                label.Children.Add(art);
                var copy=new StackPanel{Margin=new Thickness(12,0,0,0),VerticalAlignment=VerticalAlignment.Center};
                copy.Children.Add(new TextBlock{Text=title,FontWeight=FontWeights.SemiBold});
                copy.Children.Add(new TextBlock{Text=dest switch{1=>"掃碼 · 結帳  F8",2=>"會員查詢  F3",3=>"處方與開單",4=>"品項查詢  F4",5=>"供應商資料",6=>"進貨與異動",7=>"分次收款與退款",8=>"付款與交班",10=>"進度與取件",11=>"每日銷售與淨收",12=>"待辦與延後",_=>"組織與權限"},FontSize=12,Opacity=.78,Margin=new Thickness(0,3,0,0)});
                label.Children.Add(copy);b.Content=label;b.HorizontalContentAlignment=HorizontalAlignment.Left;
                b.FontSize=16;b.Margin=new Thickness(5);b.MinHeight=48;b.Height=double.NaN;
                b.IsEnabled=dest<0?model?.CanCreate==true:(dest!=11||session.Can("收款.查詢"))&&session.Can(DirectorySettings.Modules[dest>=10?7:dest]+".查詢");
                menu.Children.Add(b);
            }
            Launchers=menu.Children.Cast<Button>().ToArray();listHost.Content=menu;
            form.Section("今日");
            var today=data.Sales.Where(s=>s.Date.Date==DateTime.Today&&!s.Held&&!s.Returned).ToArray();
            form.Add("今日單數",new TextBox{Text=today.Length+" 筆",IsReadOnly=true});
            if(session.Can("銷貨.查詢"))form.Add("今日銷售",new TextBox{Text=today.Sum(s=>s.Total).ToString("N0"),IsReadOnly=true});
            form.Add("掛單待處理",new TextBox{Text=data.Sales.Count(s=>s.Held)+" 筆",IsReadOnly=true});
            form.Add("今日驗光",new TextBox{Text=data.Exams.Count(x=>x.Date.Date==DateTime.Today)+" 筆",IsReadOnly=true});
            form.Section("待辦與庫存");
            if(session.Can("銷貨.查詢")){
                var activeTasks=session.Tasks(warehouse).Where(x=>x.編號.StartsWith("todo-")&&x.狀態!="完成").ToArray();
                form.Wide(Ui.Btn($"未完成事項　{activeTasks.Length} 筆",()=>Try(()=>ShowPage(12)),"Btn.Base","History"));
            }
            foreach(var p in data.Products.Values.Where(p=>data.Stock(p.Code)<=p.Minimum).Take(3))form.Wide(Ui.Text(p.Name+"　剩餘 "+data.Stock(p.Code)));
            form.Section("快速作業");
            foreach(var (t,i,n) in new[]{("POS 收銀","Pos",1),("驗光配鏡","Glasses",3),("客戶會員","Users",2),("商品庫存","Box",4)}){
                var b=Ui.Btn(t,()=>Try(()=>ShowPage(n)),"Btn.Base",i);b.HorizontalContentAlignment=HorizontalAlignment.Left;b.MinHeight=36;form.Wide(b);
            }
            break;
        case 1:
            Field("條碼");Field("數量","1",70);
            form.Section("客戶");
            Field("會員電話",customer);
            form.Section("收款");
            Field("折讓","0",90);Field("本次收款","0",100);Field("付款方式","現金");
            ButtonFor("加入",AddLine);ButtonFor("移除選取",()=>{if(table.SelectedIndex>=0)cart.RemoveAt(table.SelectedIndex);Cart();});
            ButtonFor("掛單",()=>Checkout(true));ButtonFor("全額",()=>Set("本次收款",(cart.Sum(x=>x.Price*x.Qty)-Num("折讓")).ToString()));
            ButtonFor("清空",()=>{ClearCart();ShowPage(1);});
            totals=new StackPanel{Margin=new Thickness(0,4,0,4)};
            foreach(var (k,big) in new[]{("商品合計",false),("折讓金額",false),("應收金額",true),("本次收款",false),("尾款",true)}){
                var line=new DockPanel{Margin=new Thickness(0,big?4:2,0,big?4:2)};
                var val=new TextBlock{Style=Ui.S("Text.Number"),FontSize=big?22:15,Text="0"};
                DockPanel.SetDock(val,Dock.Right);line.Children.Add(val);
                line.Children.Add(new TextBlock{Text=k,VerticalAlignment=VerticalAlignment.Center,Foreground=Ui.B(big?"B.Navy900":"B.InkSoft"),FontWeight=big?FontWeights.SemiBold:FontWeights.Normal});
                sums[k]=val;
                totals.Children.Add(big?new Border{Background=Ui.B("B.Gold100"),BorderBrush=Ui.B("B.Gold300"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(4),Padding=new Thickness(10,2,10,2),Child=line,Margin=new Thickness(0,3,0,3)}:new Border{Padding=new Thickness(10,0,10,0),Child=line});
            }
            form.Section("金額");
            form.Wide(totals);
            ButtonFor("結帳  F8",()=>Checkout(false),true);
            inputs["折讓"].TextChanged+=(_,_)=>Totals();inputs["本次收款"].TextChanged+=(_,_)=>Totals();
            Cart();break;
        case 2:
            form.Section("會員資料");
            Field("電話");Field("姓名");Field("等級");Field("家庭關係");Field("回訪日期");Field("查詢");
            void Members()=>ListRows(data.Members.Values.Where(m=>(m.Name+m.Phone).Contains(V("查詢"))).Select(m=>new{電話=m.Phone,姓名=m.Name,等級=m.Level,家庭=m.Family,回訪=m.Follow,累計消費=data.Sales.Where(s=>s.Phone==m.Phone&&!s.Returned&&!s.Held).Sum(s=>s.Total)}),
                r=>{Set("電話",r.電話);Set("姓名",r.姓名);Set("等級",r.等級);Set("家庭關係",r.家庭);Set("回訪日期",r.回訪);});
            Members();ButtonFor("查詢",Members);
            Save(()=>Write((d,_)=>d.Members[Required("電話")]=new(V("電話"),Required("姓名"),V("等級"),V("家庭關係"),V("回訪日期"))));
            ButtonFor("驗光紀錄",()=>{customer=Required("電話");ShowPage(3);});
            ButtonFor("帶入收銀",()=>{customer=Required("電話");ShowPage(1);});
            ButtonFor("消費明細",()=>{var tel=Required("電話");ShowPage(7);Orders(false,tel);});break;
        case 3:
            form.Section("會員與商品");
            Field("會員電話",customer);Field("鏡框條碼");Field("鏡片條碼");
            string[] eyes=["右","左"], metrics=EyeMetrics;
            foreach(var eye in eyes)foreach(var m in metrics)Field(eye+m,"",95);
            form.Wide(new TextBlock{Text="AX 為 0 至 180 的整數。配鏡前請先儲存驗光紀錄，開單預設框、片各一個銷售單位。",TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=Ui.B("B.InkMuted"),Margin=new Thickness(0,8,0,0)});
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
            form.Section("商品資料");
            Field("條碼");Field("品名");Field("品牌");Field("分類");
            form.Section("價格與庫存");
            Field("售價","0");Field("安全量","0");Field("查詢");
            void Products()=>ListRows(data.Products.Values.Where(p=>(p.Code+p.Name+p.Brand).Contains(V("查詢"))).Select(p=>new{條碼=p.Code,品名=p.Name,品牌=p.Brand,分類=p.Category,售價=p.Price,庫存=data.Stock(p.Code),安全量=p.Minimum}),
                r=>{Set("條碼",r.條碼);Set("品名",r.品名);Set("品牌",r.品牌);Set("分類",r.分類);Set("售價",r.售價.ToString());Set("安全量",r.安全量.ToString());});
            Products();ButtonFor("查詢",Products);
            Save(()=>Write((d,_)=>d.Products[Required("條碼")]=new(V("條碼"),Required("品名"),V("品牌"),V("分類"),Num("售價"),Count("安全量"))));
            ButtonFor("加入收銀",()=>{cart.Add(ProductLine(Required("條碼"),1));ShowPage(1);});
            ButtonFor("進貨",()=>{var c=Required("條碼");ShowPage(6);Set("條碼",c);});break;
        case 5:
            form.Section("廠商資料");
            Field("廠商");Field("聯絡方式","",300);
            ListRows(data.Suppliers.Select(x=>new{廠商=x.Key,聯絡方式=x.Value}),r=>{Set("廠商",r.廠商);Set("聯絡方式",r.聯絡方式);});
            Save(()=>Write((d,_)=>d.Suppliers[Required("廠商")]=Required("聯絡方式")));break;
        case 6:
            ButtonFor("庫存查詢",()=>ShowPage(4));ButtonFor("廠商",()=>ShowPage(5));ButtonFor("銷貨明細",()=>ShowPage(7));
            form.Section("進貨單");
            Field("廠商");Field("條碼");Field("數量","1");Field("單位成本");
            ListRows(data.Moves.AsEnumerable().Reverse().Select(m=>new{時間=m.Date,條碼=m.Code,異動=m.Qty,單位成本=m.Cost,來源=m.Source,員工=m.Clerk}));
            Save(()=>Write((d,user)=>d.Receive(Required("條碼"),Count("數量"),Num("單位成本"),Required("廠商"),user)));break;
        case 7:
            form.Section("單據");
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
            form.Section("本班統計");
            form.Add("未交班淨額",new TextBox{Text=pending.Sum(x=>x.Amount).ToString("N2"),IsReadOnly=true});
            form.Add("其中現金",new TextBox{Text=pending.Where(x=>x.Method=="現金").Sum(x=>x.Amount).ToString("N2"),IsReadOnly=true});
            form.Section("交班");
            Field("實點現金淨額");
            ButtonFor("本人交班",()=>{
                if(!decimal.TryParse(V("實點現金淨額"),out var actual))throw new ArgumentException("請填寫實點淨額");
                if(Confirm($"確認交班？實點現金淨額 {actual}"))Write((d,u)=>d.CloseShift(u,actual));
            },true);
            ButtonFor("交班紀錄",()=>ListRows(data.Shifts.AsEnumerable().Reverse().Select(x=>new{員工=x.Clerk,交班時間=x.Closed,淨收款=x.Net,現金=x.Cash,實點=x.Actual,差額=x.Actual-x.Cash})));
            ButtonFor("收款明細",()=>ShowPage(8));
            ListRows(data.Payments.AsEnumerable().Reverse().Select(p=>new{時間=p.Date,單號=p.Number,收退金額=p.Amount,方式=p.Method,員工=p.Clerk}));break;
        case 10:
        case 12:
            bool job=page==10;
            var tasks=session.Tasks(warehouse);
            if(job){
                Field("銷貨單號");Field("加工備註");Field("預定取件",DateTime.Now.AddDays(3).ToString("yyyy-MM-dd HH:mm"));
                ListRows(data.Sales.Where(s=>!s.Held&&!s.Returned).Select(s=>{
                    var task=tasks.FirstOrDefault(t=>t.編號==s.Number);
                    return new{單號=s.Number,進度=task?.狀態??"未排程",預定取件=task?.預定時間,備註=task?.事項??"",尾款=data.Due(s)};
                }),r=>{Set("銷貨單號",r.單號);Set("加工備註",r.備註);if(r.預定取件!=null)Set("預定取件",r.預定取件.Value.ToString("yyyy-MM-dd HH:mm"));});
                foreach(var stage in new[]{"已訂片","加工中","品檢","待取件","已取件"})ButtonFor(stage,()=>{
                    var id=Required("銷貨單號");
                    if(!data.Sales.Any(s=>s.Number==id&&!s.Returned&&!s.Held))throw new ArgumentException("請選擇有效銷貨單");
                    session.RecordTask(warehouse,id,V("加工備註")==""?stage:V("加工備註"),stage,DateTime.Parse(Required("預定取件")));
                    ShowPage(10);
                });
            }else{
                string? selected=null;
                Field("提醒事項");Field("提醒時間",DateTime.Now.AddHours(1).ToString("yyyy-MM-dd HH:mm"));
                var todo=tasks.Where(t=>t.編號.StartsWith("todo-")).ToArray();
                void Reminder(string state,int minutes=0){
                    if(selected==null&&state!="待辦")throw new ArgumentException("請選取事項");
                    session.RecordTask(warehouse,selected??"todo-"+Guid.NewGuid().ToString("N"),Required("提醒事項"),state,minutes>0?DateTime.Now.AddMinutes(minutes):DateTime.Parse(Required("提醒時間")));
                    ShowPage(12);
                }
                void Todos(bool all)=>ListRows(todo.Where(t=>all||t.狀態!="完成"),t=>{selected=t.編號;Set("提醒事項",t.事項);Set("提醒時間",t.預定時間.ToString("yyyy-MM-dd HH:mm"));});
                Todos(false);Save(()=>Reminder("待辦"));ButtonFor("延後 15 分鐘",()=>Reminder("延後",15));ButtonFor("完成",()=>Reminder("完成"));ButtonFor("含已完成",()=>Todos(true));
                form.Wide(new TextBlock{Text="目前提供本機待辦。語音、背景通知與真人助理尚未啟用。",TextWrapping=TextWrapping.Wrap});
            }
            break;
        case 11:

            var sales=data.Sales.Where(s=>!s.Returned&&!s.Held).ToArray();
            var dates=sales.Select(x=>x.Date.Date).Union(data.Payments.Select(x=>x.Date.Date));
            ListRows(dates.OrderDescending().Select(day=>new{日期=day.ToString("yyyy-MM-dd"),有效銷售=sales.Where(x=>x.Date.Date==day).Sum(x=>x.Total),實收淨額=data.Payments.Where(x=>x.Date.Date==day).Sum(x=>x.Amount),尚欠=sales.Where(x=>x.Date.Date==day).Sum(data.Due)}));
            form.Section("本倉累計");form.Add("有效銷售",new TextBox{Text=data.Revenue.ToString("N2"),IsReadOnly=true});
            form.Add("淨收款",new TextBox{Text=data.Payments.Sum(x=>x.Amount).ToString("N2"),IsReadOnly=true});
            form.Wide(new TextBlock{Text="排除已退貨與掛單。尚欠按原銷售日顯示目前餘額。毛利、應付與跨店比較尚未提供。",TextWrapping=TextWrapping.Wrap});
            ButtonFor("收款明細",()=>ShowPage(8));ButtonFor("銷貨明細",()=>ShowPage(7));break;
        case 9:
            form.Section("倉庫品牌");
            Field("店名",data.Brand.Name);Field("LOGO",data.Brand.Logo,320);Field("背景",data.Brand.Background,320);
            form.Wide(new TextBlock{Text="品牌優先順序為倉庫、門市、公司。未設定時沿用上層設定。",TextWrapping=TextWrapping.Wrap,FontSize=12,Foreground=Ui.B("B.InkMuted")});
            foreach(var k in new[]{"LOGO","背景"})ButtonFor("選擇"+k,()=>{
                var dlg=new OpenFileDialog{Filter="圖片|*.png;*.jpg;*.jpeg;*.bmp"};
                if(dlg.ShowDialog()==true)Set(k,dlg.FileName);});
            Save(()=>{foreach(var key in new[]{"LOGO","背景"})if(V(key)!=""&&Artwork.Load(V(key))==null)throw new ArgumentException("圖片無法讀取");
                Write((d,_)=>d.Brand=new(V("店名"),V("LOGO"),V("背景")));});
            foreach(var k in new[]{"店名","LOGO","背景"})inputs[k].TextChanged+=(_,_)=>BrandPreview();
            BrandPreview();
            break;
        }
        inputs.Values.FirstOrDefault()?.Focus();
    }
    void BrandPreview()
    {
        var img=Artwork.Load(V("LOGO"));var bg=Artwork.Load(V("背景"));
        var stage=new Grid{Background=Ui.B("B.Navy050"),MinHeight=260};
        if(bg!=null)stage.Children.Add(new Image{Source=bg,Stretch=Stretch.UniformToFill});
        var bar=new DockPanel{Background=Ui.B("G.TopBar"),Height=52,VerticalAlignment=VerticalAlignment.Top};
        if(img!=null)bar.Children.Add(new Image{Source=img,Height=30,Margin=new Thickness(12,0,0,0)});
        bar.Children.Add(new TextBlock{Text=V("店名")==""?"OPTIX PRO":V("店名"),Foreground=Brushes.White,FontSize=16,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0)});
        stage.Children.Add(bar);
        stage.Children.Add(new Border{Style=Ui.S("Card"),Width=260,Height=120,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
            Child=new TextBlock{Text="工作台畫面預覽",Foreground=Ui.B("B.InkMuted"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}});
        listHost.Content=new Border{CornerRadius=new CornerRadius(4),ClipToBounds=true,Child=stage};
    }
    void Totals()
    {
        if(page!=1||sums.Count==0)return;
        static decimal P(string t)=>decimal.TryParse(t,out var n)?n:0;
        var goods=cart.Sum(l=>l.Price*l.Qty);var discount=P(V("折讓"));var pay=P(V("本次收款"));
        sums["商品合計"].Text=goods.ToString("N0");sums["折讓金額"].Text=discount==0?"0":"-"+discount.ToString("N0");
        sums["應收金額"].Text=(goods-discount).ToString("N0");sums["本次收款"].Text=pay.ToString("N0");sums["尾款"].Text=(goods-discount-pay).ToString("N0");
        sums["折讓金額"].Foreground=discount==0?Ui.B("B.Navy900"):Ui.B("B.Danger");
    }
    bool Confirm(string text)=>Ui.Confirm(this,text);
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
        heading.Text="商品合計 "+cart.Sum(l=>l.Price*l.Qty).ToString("N2")+"    "+(rx==""?"":"處方　"+rx);
        ListRows(cart.Select((l,i)=>new{序=i+1,條碼=l.Code,品名=data.Products[l.Code].Name,數量=l.Qty,單價=l.Price,小計=l.Qty*l.Price}));
        Totals();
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
