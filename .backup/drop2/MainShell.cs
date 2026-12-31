using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Rectangle = System.Windows.Shapes.Rectangle;
using Path = System.Windows.Shapes.Path;
using FButton = Fluent.Button;
using Fluent;
using Optix.Storage;

namespace Optix.Desktop;

/// <summary>可放入文件分頁、也可獨立成視窗的作業內容。</summary>
public interface IDoc
{
    string DocTitle { get; }
    bool Dirty { get; }
    void Reload();
}

/// <summary>專業桌面主視窗：品牌列、Ribbon、文件分頁、導覽樹、狀態列。</summary>
public sealed class Shell : Window
{
    internal sealed class Entry
    {
        public int Page; public string Key = "", Base = "", Icon = "";
        public FrameworkElement Content = null!; public IDoc Doc = null!;
        public TabItem Tab = null!; public Window? Float; public TextBlock Caption = null!;
    }

    readonly DirectoryDb.ISession session;
    readonly WorkspaceViewModel? model;
    readonly List<Entry> entries = [];
    readonly TabControl tabs = new() { Padding = new Thickness(0), BorderThickness = new Thickness(0) };
    readonly ComboBox location = new() { DisplayMemberPath = "Path", MinWidth = 300, MaxWidth = 420, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock brandName = new() { FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
    readonly Image logo = new() { Height = 30, MaxWidth = 90, Margin = new Thickness(0, 0, 10, 0), Stretch = Stretch.Uniform };
    readonly TextBlock stUser = new(), stPlace = new(), stDocs = new(), stData = new(), stMsg = new();
    readonly Ribbon ribbon = new();
    readonly ColumnDefinition navColumn = new() { Width = new GridLength(228) };
    readonly TreeView nav = new();
    readonly Button navToggle;
    string warehouse = "", place = "";
    bool switching, closing;
    Window? assistant;
    internal Dictionary<string, Action> Commands { get; } = [];

    internal string CurrentWarehouse => warehouse;
    internal IReadOnlyList<Entry> Entries => entries;
    internal TabControl Tabs => tabs;
    internal Ribbon RibbonBar => ribbon;
    internal TreeView NavTree => nav;
    internal Window? AssistantWindow => assistant;
    internal bool NavVisible => navColumn.Width.Value > 0;
    public string Message => stMsg.Text;
    public bool CanSettings => model?.CanCreate == true;
    internal string Place => place;

    static readonly string[] PageIcons = ["Home", "Pos", "Users", "Glasses", "Box", "Truck", "Inbox", "Receipt", "Cash", "Palette", "Hand", "Receipt", "History"];

    public Shell(DirectoryDb.ISession api, WorkspaceViewModel.Row[] locations, WorkspaceViewModel? vm = null, string notice = "")
    {
        session = api; model = vm; Title = "門市作業中心";
        Ui.Chrome(this, 1560, 940, 1100, 680);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var root = new DockPanel(); Content = root;
        void Place(UIElement e, Dock d) { DockPanel.SetDock(e, d); root.Children.Add(e); }

        // ① 頂部：品牌、公司門市、登入員工
        var top = new DockPanel { Background = Ui.B("G.TopBar"), Height = 46 };
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center };
        brand.Children.Add(logo); brand.Children.Add(brandName);
        top.Children.Add(brand);
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 12, 0) };
        var who = new Border { CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), Padding = new Thickness(10, 4, 12, 4), Margin = new Thickness(0, 0, 10, 0) };
        var whoRow = new StackPanel { Orientation = Orientation.Horizontal };
        whoRow.Children.Add(Ui.Icon("User", "IconSm", Ui.B("B.Gold300")));
        stUser.Foreground = Brushes.White; stUser.Margin = new Thickness(6, 0, 0, 0); stUser.FontSize = 12.5; whoRow.Children.Add(stUser);
        who.Child = whoRow; right.Children.Add(who);
        foreach (var (icon, text, act) in new (string, string, Action)[] { ("History", "智慧助理", () => ToggleAssistant()), ("Refresh", "重新載入", () => ReloadAll()), ("Logout", "登出", () => Close()) })
        { var b = Ui.Btn(text, () => Try(act), "Btn.OnDark", icon); b.Margin = new Thickness(0, 0, 6, 0); right.Children.Add(b); }
        DockPanel.SetDock(right, Dock.Right); top.Children.Add(right);
        var placeBox = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        placeBox.Children.Add(new TextBlock { Text = "公司 / 門市 / 倉庫", Foreground = Ui.B("B.Ti400"), FontSize = 12, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        placeBox.Children.Add(location);
        top.Children.Add(placeBox);
        Place(top, Dock.Top);
        Place(new Rectangle { Height = 2, Fill = Ui.B("G.GoldLine") }, Dock.Top);

        // ⑤ 底部狀態列
        var foot = new DockPanel { Background = Ui.B("B.Navy900"), Height = 28 };
        var info = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        foreach (var (label, block) in new[] { ("登入身分", userStatus), ("作業據點", stPlace), ("開啟作業", stDocs), ("資料狀態", stData) })
        {
            info.Children.Add(new TextBlock { Text = label + "  ", Foreground = Ui.B("B.Ti400"), FontSize = 12 });
            block.Foreground = Brushes.White; block.FontSize = 12; block.Margin = new Thickness(0, 0, 24, 0); info.Children.Add(block);
        }
        foot.Children.Add(info);
        stMsg.Foreground = Ui.B("B.Gold300"); stMsg.FontSize = 12; stMsg.Margin = new Thickness(12, 0, 14, 0); stMsg.HorizontalAlignment = HorizontalAlignment.Right; stMsg.VerticalAlignment = VerticalAlignment.Center;
        foot.Children.Add(stMsg);
        Place(foot, Dock.Bottom);

        // ② Ribbon
        BuildRibbon();
        Place(ribbon, Dock.Top);

        // ③ 文件分頁 + ④ 左側導覽 + 中央工作區
        var body = new Grid();
        body.ColumnDefinitions.Add(navColumn);
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var navPanel = new DockPanel { Background = Ui.B("B.White") };
        var navHead = new Border { Background = Ui.B("G.Header"), BorderBrush = Ui.B("B.BorderSoft"), BorderThickness = new Thickness(0, 0, 1, 1), Height = 32, Child = new TextBlock { Text = "功能導覽", FontWeight = FontWeights.SemiBold, Foreground = Ui.B("B.Navy900"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) } };
        DockPanel.SetDock(navHead, Dock.Top); navPanel.Children.Add(navHead);
        nav.BorderThickness = new Thickness(0, 0, 1, 0); nav.Padding = new Thickness(4);
        BuildNav();
        navPanel.Children.Add(nav);
        body.Children.Add(navPanel);
        var work = new Grid(); Grid.SetColumn(work, 1);
        navToggle = Ui.Tool("Layers", "導覽", () => ToggleNav());
        navToggle.ToolTip = "收合 / 展開左側功能導覽";
        var floatBtn = Ui.Tool("Export", "獨立視窗", () => Try(FloatActive)); floatBtn.ToolTip = "將目前分頁拆成獨立視窗，可拖到其他螢幕";
        var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 6, 0) };
        navToggle.Margin = new Thickness(0, 0, 4, 0); tools.Children.Add(navToggle); tools.Children.Add(floatBtn);
        tabs.SelectionChanged += (_, e) =>
        {
            if (e.OriginalSource != tabs) return;
            if (tabs.SelectedItem is TabItem { Tag: Entry en }) { en.Doc.Reload(); RefreshStatus(); }
        };
        work.Children.Add(tabs); work.Children.Add(tools);
        body.Children.Add(work);
        root.Children.Add(body);

        location.ItemsSource = locations;
        location.SelectionChanged += (_, _) => { if (!switching && location.SelectedItem is WorkspaceViewModel.Row r) Try(() => SwitchPlace(r)); };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.W && Keyboard.Modifiers == ModifierKeys.Control && tabs.SelectedItem is TabItem { Tag: Entry en }) { e.Handled = true; CloseDoc(en); }
        };
        Closing += (_, e) =>
        {
            var dirty = entries.Where(x => x.Doc.Dirty).Select(x => x.Doc.DocTitle).ToArray();
            if (dirty.Length > 0 && !Ui.Confirm(this, "下列作業尚有未儲存內容，仍要登出並關閉？\n" + string.Join("、", dirty), "未儲存的作業", "仍要關閉")) { e.Cancel = true; return; }
            closing = true;
        };
        Closed += (_, _) =>
        {
            foreach (var e in entries.Where(x => x.Float != null).ToArray()) { e.Float!.Content = null; e.Float.Close(); }
            assistant?.Close();
        };
        stUser.Text = Describe(api);
        userStatus.Text = stUser.Text;
        switching = true; location.SelectedIndex = 0; switching = false;
        Enter((WorkspaceViewModel.Row)location.SelectedItem);
        if (notice != "") Status(notice);
    }

    readonly TextBlock userStatus = new();
    static string Describe(DirectoryDb.ISession api)
    {
        var u = api.Read().User;
        var role = u.Role switch { "owner" => "企業老闆", "manager" => "店長", "viewer" => "檢視", var r => r };
        return u.Login + "（" + role + "）";
    }

    // ───────── 站台 / 倉庫 ─────────
    void Enter(WorkspaceViewModel.Row row)
    {
        warehouse = row.Id; place = row.Path;
        var data = session.ShopData(warehouse); var id = session.Identity(warehouse);
        brandName.Text = data.Brand.Name != "" ? data.Brand.Name : id.Name == "" ? "OPTIX PRO" : id.Name;
        logo.Source = Artwork.Load(data.Brand.Logo) ?? Artwork.Load(id.Logo);
        logo.Visibility = logo.Source == null ? Visibility.Collapsed : Visibility.Visible;
        stPlace.Text = place;
        Open(0);
    }
    void SwitchPlace(WorkspaceViewModel.Row row)
    {
        if (row.Id == warehouse) return;
        var dirty = entries.Where(x => x.Doc.Dirty).ToArray();
        if (dirty.Length > 0)
        {
            switching = true; location.SelectedItem = location.Items.Cast<WorkspaceViewModel.Row>().First(r => r.Id == warehouse); switching = false;
            throw new ArgumentException("切換據點前請先儲存或關閉未完成的作業：" + string.Join("、", dirty.Select(x => x.Doc.DocTitle)));
        }
        foreach (var e in entries.ToArray()) Remove(e);
        Enter(row);
    }
    void ReloadAll() { foreach (var e in entries.ToArray()) e.Doc.Reload(); RefreshStatus(); Status("資料已重新載入"); }
    public void Settings()
    {
        if (!CanSettings || model == null) throw new ArgumentException("限企業老闆使用");
        var dirty = entries.Where(x => x.Doc.Dirty).ToArray();
        if (dirty.Length > 0) throw new ArgumentException("進入設定前請先儲存或關閉未完成的作業");
        new AdminWindow(model) { Owner = this }.ShowDialog();
        model.Refresh();
        var rows = model.Rows.Where(r => r.Kind == "warehouse").Where(r => { try { session.Identity(r.Id); return true; } catch (UnauthorizedAccessException) { return false; } }).ToArray();
        if (rows.Length == 0) { Close(); return; }
        switching = true; location.ItemsSource = rows;
        var keep = rows.FirstOrDefault(r => r.Id == warehouse);
        location.SelectedItem = keep ?? rows[0]; switching = false;
        foreach (var e in entries.ToArray()) Remove(e);
        Enter((WorkspaceViewModel.Row)location.SelectedItem);
    }

    // ───────── 文件管理 ─────────
    void Try(Action act)
    {
        try { act(); }
        catch (UnauthorizedAccessException ex) { Ui.Alert(this, ex.Message); }
        catch (Exception ex) { Status(ex.Message, true); Ui.Alert(this, ex.Message); }
    }
    internal void Status(string text, bool error = false) { stMsg.Text = text; stMsg.Foreground = error ? new SolidColorBrush(Color.FromRgb(255, 170, 160)) : Ui.B("B.Gold300"); }
    void RefreshStatus()
    {
        stDocs.Text = entries.Count + " 項";
        try { stData.Text = "本機資料庫連線正常　修訂 " + session.ShopData(warehouse).Revision; } catch { stData.Text = "無法讀取"; }
    }

    static readonly string[] Names = ["首頁", "POS 收銀", "客戶會員", "驗光紀錄", "商品查詢", "廠商資料", "進貨單", "銷貨尾款", "交班收款", "品牌設定", "加工取件", "營業報表", "智慧小助理"];

    /// <summary>開啟或切換到某項作業。fresh=true 一律新開分頁（例如第二張收銀單）。</summary>
    public void Open(int page, Action<ShopDoc>? init = null, bool fresh = false, string? title = null)
    {
        if (page == 2) { OpenCustomers(); return; }
        Entry? e = fresh ? null : entries.LastOrDefault(x => x.Page == page && x.Key == (title ?? ""));
        if (e == null)
        {
            var doc = new ShopDoc(session, warehouse, place, page, this, title);
            e = Add(doc, doc, page, title ?? Names[page], PageIcons[page], title ?? "");
        }
        Activate(e);
        if (init != null && e.Content is ShopDoc d) init(d);
    }
    internal CustomerList OpenCustomers(Action<CustomerList>? init = null)
    {
        var e = entries.FirstOrDefault(x => x.Page == 2);
        if (e == null) { var l = new CustomerList(session, warehouse, this); e = Add(l, l, 2, "客戶會員", "Users", ""); }
        Activate(e);
        var list = (CustomerList)e.Content; init?.Invoke(list); return list;
    }
    internal CustomerCard OpenCustomer(string? phone, int tab = 0)
    {
        var key = phone ?? "";
        var e = phone == null ? null : entries.FirstOrDefault(x => x.Page == 102 && x.Key == key);
        if (e == null)
        {
            var c = new CustomerCard(session, warehouse, this, phone);
            e = Add(c, c, 102, "客戶 " + c.DocTitle.Replace("客戶 ", ""), "User", key);
        }
        Activate(e);
        var card = (CustomerCard)e.Content; card.ShowTab(tab); return card;
    }
    internal void Changed(object? source)
    {
        foreach (var e in entries.ToArray()) if (e.Content != source) e.Doc.Reload();
        RefreshStatus();
    }
    internal DirectoryDb.ISession Session => session;

    Entry Add(FrameworkElement content, IDoc doc, int page, string title, string icon, string key)
    {
        var n = entries.Count(x => x.Base == title);
        var e = new Entry { Page = page, Key = key, Base = title, Icon = icon, Content = content, Doc = doc };
        var caption = new TextBlock { Text = n == 0 ? title : title + " " + (n + 1), Margin = new Thickness(6, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        e.Caption = caption;
        var head = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
        head.Children.Add(Ui.Icon(icon, "IconSm"));
        head.Children.Add(caption);
        var close = new Button { Style = Ui.S("Btn.Link"), Content = new Path { Data = Geometry.Parse("M0,0 L8,8 M8,0 L0,8"), Stroke = Ui.B("B.InkMuted"), StrokeThickness = 1.3, Width = 8, Height = 8 }, ToolTip = "關閉（Ctrl+W）", Padding = new Thickness(4), MinWidth = 0, MinHeight = 0, Focusable = false };
        close.Click += (_, _) => CloseDoc(e);
        head.Children.Add(close);
        var menu = new ContextMenu();
        void Item(string text, Action act) { var m = new MenuItem { Header = text }; m.Click += (_, _) => Try(act); menu.Items.Add(m); }
        Item("拆成獨立視窗", () => Float(e)); Item("關閉", () => CloseDoc(e));
        Item("關閉其他作業", () => { foreach (var o in entries.Where(x => x != e).ToArray()) CloseDoc(o); });
        head.ContextMenu = menu;
        head.MouseLeftButtonDown += (_, a) => { if (a.ClickCount == 2) Try(() => Float(e)); };
        e.Tab = new TabItem { Header = head, Content = content, Tag = e };
        entries.Add(e); tabs.Items.Add(e.Tab);
        RefreshStatus();
        return e;
    }
    void Activate(Entry e)
    {
        if (e.Float != null) { e.Float.Activate(); if (e.Float.WindowState == WindowState.Minimized) e.Float.WindowState = WindowState.Normal; return; }
        tabs.SelectedItem = e.Tab;
        content_Focus(e);
    }
    static void content_Focus(Entry e) { if (e.Content is ShopDoc d) d.Dispatcher.BeginInvoke(d.FocusFirst, System.Windows.Threading.DispatcherPriority.Input); }

    internal void FloatActive()
    {
        if (tabs.SelectedItem is not TabItem { Tag: Entry e }) throw new ArgumentException("沒有可拆出的作業");
        Float(e);
    }
    internal void Float(Entry e)
    {
        if (e.Float != null) return;
        tabs.Items.Remove(e.Tab); e.Tab.Content = null;
        var w = new Window { Title = e.Caption.Text + "（獨立視窗，關閉即歸位）", Owner = null };
        Ui.Chrome(w, 1180, 760, 760, 520);
        w.WindowState = WindowState.Normal;
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        var area = SystemParameters.WorkArea; var shift = 70 + 28 * entries.Count(x => x.Float != null);
        w.Left = Math.Max(area.Left, Left + shift); w.Top = Math.Max(area.Top, Top + shift);
        w.Width = Math.Min(w.Width, Math.Max(760, area.Width - 40)); w.Height = Math.Min(w.Height, Math.Max(520, area.Height - 40));
        w.Content = e.Content; e.Float = w;
        w.Closed += (_, _) =>
        {
            if (e.Float == null) return;           // 已正式關閉
            w.Content = null; e.Float = null;
            if (closing || !entries.Contains(e)) return;
            e.Tab.Content = e.Content; tabs.Items.Add(e.Tab); tabs.SelectedItem = e.Tab;
        };
        w.Show(); RefreshStatus();
    }
    void CloseDoc(Entry e)
    {
        if (e.Doc.Dirty && !Ui.Confirm(this, e.Caption.Text + " 尚有未儲存內容，確定關閉？", "未儲存的作業", "仍要關閉")) return;
        Remove(e);
        if (entries.Count == 0) Open(0);
    }
    void Remove(Entry e)
    {
        entries.Remove(e);
        if (e.Float != null) { var w = e.Float; e.Float = null; w.Content = null; w.Close(); }
        else tabs.Items.Remove(e.Tab);
        e.Tab.Content = null;
        RefreshStatus();
    }
    internal void Rename(IDoc doc, string title, string key)
    {
        var e = entries.FirstOrDefault(x => x.Doc == doc); if (e == null) return;
        e.Caption.Text = title; e.Key = key; e.Base = title; if (e.Float != null) e.Float.Title = title;
    }
    internal void CloseAll() { foreach (var e in entries.ToArray()) Remove(e); }

    void ToggleNav() { navColumn.Width = navColumn.Width.Value > 0 ? new GridLength(0) : new GridLength(228); }
    internal void SetNav(bool visible) => navColumn.Width = new GridLength(visible ? 228 : 0);

    // ───────── 智慧助理（獨立、可移動、縮小、隱藏）─────────
    internal void ToggleAssistant()
    {
        if (assistant == null)
        {
            var w = new Window { Title = "智慧小助理", ShowInTaskbar = true };
            Ui.Chrome(w, 940, 600, 640, 420); w.WindowState = WindowState.Normal;
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            var area = SystemParameters.WorkArea; w.Left = area.Right - w.Width - 30; w.Top = area.Top + 90;
            w.Content = new ShopDoc(session, warehouse, place, 12, this, "智慧小助理");
            w.Closing += (_, e) => { if (!closing) { e.Cancel = true; w.Hide(); } };
            assistant = w; w.Show(); return;
        }
        if (assistant.IsVisible) assistant.Hide(); else { assistant.Show(); assistant.WindowState = WindowState.Normal; assistant.Activate(); }
    }

    // ───────── Ribbon 與導覽樹 ─────────
    static FrameworkElement Badge(string key, double size = 32, bool gold = false)
    {
        var g = new Grid { Width = size, Height = size };
        g.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(size / 4), Background = Ui.B(gold ? "G.Gold" : "G.Navy"), BorderBrush = Ui.B(gold ? "B.Gold600" : "B.Navy950"), BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 5, ShadowDepth = 2, Opacity = .35, Direction = 270, Color = Colors.Black }
        });
        g.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(size / 4 - 1, size / 4 - 1, size / 2, size / 2), Height = size / 2, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(1.5, 1.5, 1.5, 0),
            Background = new LinearGradientBrush(Color.FromArgb(95, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90)
        });
        var p = Ui.Icon(key, size >= 28 ? "IconLg" : "Icon", Brushes.White);
        p.HorizontalAlignment = HorizontalAlignment.Center; p.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(p); return g;
    }

    readonly List<(string Group, string Text, string Icon, Action Act)> menu = [];
    void BuildRibbon()
    {
        ribbon.IsQuickAccessToolBarVisible = false; ribbon.CanCustomizeRibbon = false; ribbon.CanQuickAccessLocationChanged = false;
        ribbon.Margin = new Thickness(0);
        void Tab(string name, params (string Group, (string Text, string Icon, Action Act)[] Items)[] groups)
        {
            var tab = new RibbonTabItem { Header = name };
            foreach (var (gname, items) in groups)
            {
                var box = new RibbonGroupBox { Header = gname };
                foreach (var (text, icon, act) in items)
                {
                    var b = new FButton { Header = text, LargeIcon = Badge(icon, 32), Icon = Badge(icon, 16), SizeDefinition = "Large", ToolTip = text };
                    b.Click += (_, _) => Try(act);
                    box.Items.Add(b);
                    menu.Add((name, text, icon, act)); Commands[name + "/" + text] = act;
                }
                tab.Groups.Add(box);
            }
            ribbon.Tabs.Add(tab);
        }
        Tab("門市營業",
            ("收銀", [("POS 收銀", "Pos", () => Open(1)), ("開新收銀單", "Plus", () => Open(1, null, true)), ("取回掛單", "Hand", () => Open(7))]),
            ("帳務", [("銷貨尾款", "Receipt", () => Open(7)), ("交班收款", "Cash", () => Open(8))]),
            ("門市", [("加工取件", "Hand", () => Open(10)), ("首頁", "Home", () => Open(0))]));
        Tab("客戶會員",
            ("客戶", [("客戶清單", "Users", () => OpenCustomers()), ("新增客戶", "Plus", () => OpenCustomer(null)), ("回訪提醒", "Calendar", () => OpenCustomers(l => l.OnlyReminders()))]),
            ("關聯作業", [("驗光紀錄", "Glasses", () => Open(3)), ("消費明細", "Receipt", () => Open(7))]));
        Tab("驗光配鏡",
            ("驗光", [("驗光紀錄", "Glasses", () => Open(3)), ("新驗光單", "Plus", () => Open(3, null, true))]),
            ("配鏡", [("配鏡訂單", "Layers", () => Open(3, null, false, "配鏡訂單")), ("加工取件", "Hand", () => Open(10))]));
        Tab("商品管理",
            ("商品", [("商品查詢", "Box", () => Open(4)), ("新增商品", "Plus", () => Open(4, null, true)), ("廠商資料", "Truck", () => Open(5))]));
        Tab("進銷存",
            ("進貨", [("進貨單", "Inbox", () => Open(6)), ("新進貨單", "Plus", () => Open(6, null, true))]),
            ("庫存", [("庫存查詢", "Box", () => Open(4)), ("廠商資料", "Truck", () => Open(5))]));
        Tab("財務帳務",
            ("收款", [("銷貨尾款", "Receipt", () => Open(7)), ("交班收款", "Cash", () => Open(8))]),
            ("報表", [("營業報表", "Layers", () => Open(11))]));
        Tab("營業報表",
            ("報表", [("日報表", "Layers", () => Open(11)), ("收款明細", "Cash", () => Open(8))]),
            ("輸出", [("匯出目前清單", "Export", () => Out(false)), ("列印目前清單", "Print", () => Out(true))]));
        Tab("企業管理",
            ("企業", [("企業管理中心", "Building", () => Settings()), ("品牌設定", "Palette", () => Open(9))]));
        Tab("智慧助理",
            ("助理", [("智慧小助理", "History", () => ToggleAssistant()), ("待辦提醒", "Check", () => ToggleAssistant())]));
        ribbon.SelectedTabIndex = 0;
    }
    void Out(bool print)
    {
        if (tabs.SelectedItem is TabItem { Tag: Entry { Content: ShopDoc d } }) { d.Output(print); return; }
        if (tabs.SelectedItem is TabItem { Tag: Entry { Content: CustomerList l } }) { l.Output(print); return; }
        throw new ArgumentException("請先切換到含明細表格的作業");
    }
    void BuildNav()
    {
        foreach (var g in menu.Select(x => x.Group).Distinct())
        {
            var head = new TreeViewItem { IsExpanded = g is "門市營業" or "客戶會員", FontWeight = FontWeights.SemiBold };
            head.Header = Row(g == "門市營業" ? "Pos" : g == "客戶會員" ? "Users" : g == "驗光配鏡" ? "Glasses" : g == "商品管理" ? "Box" : g == "進銷存" ? "Inbox" : g == "財務帳務" ? "Cash" : g == "營業報表" ? "Layers" : g == "企業管理" ? "Building" : "History", g);
            foreach (var m in menu.Where(x => x.Group == g).GroupBy(x => x.Text).Select(x => x.First()))
                head.Items.Add(new TreeViewItem { Header = Row(m.Icon, m.Text), Tag = m.Act, FontWeight = FontWeights.Normal });
            nav.Items.Add(head);
        }
        nav.MouseDoubleClick += (_, _) => Run();
        nav.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Run(); } };
        void Run() { if (nav.SelectedItem is TreeViewItem { Tag: Action a }) Try(a); }
        static StackPanel Row(string icon, string text)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            p.Children.Add(Badge(icon, 20)); p.Children.Add(new TextBlock { Text = text, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            return p;
        }
    }
}
