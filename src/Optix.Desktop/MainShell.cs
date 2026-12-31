using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Rectangle = System.Windows.Shapes.Rectangle;
using Path = System.Windows.Shapes.Path;
using FButton = Fluent.Button;
using Ribbon = Fluent.Ribbon;
using RibbonTabItem = Fluent.RibbonTabItem;
using RibbonGroupBox = Fluent.RibbonGroupBox;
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
    readonly Border logoPlate = new() { Background = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)), CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly Image logo = new() { Height = 28, MaxWidth = 90, Margin = new Thickness(0), Stretch = Stretch.Uniform };
    readonly TextBlock stUser = new(), stPlace = new(), stDocs = new(), stData = new(), stMsg = new(), stLic = new();
    readonly Ribbon ribbon = new();
    readonly ColumnDefinition navColumn = new() { Width = new GridLength(232) };
    readonly TreeView nav = new();
    readonly Button navToggle;
    string warehouse = "", place = "";
    bool switching, closing;
    Window? assistant;
    readonly TextBlock mascotText = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13.5, LineHeight = 20 };
    readonly TextBlock mascotTitle = new() { Text = "智慧小助理", FontWeight = FontWeights.Bold, FontSize = 14.5, Margin = new Thickness(0, 0, 0, 4) };
    readonly Border mascotBubble = new();
    readonly Border mascotBadge = new();
    readonly TextBlock mascotBadgeText = new() { Foreground = Brushes.White, FontWeight = FontWeights.Bold, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
    readonly TranslateTransform mascotBob = new();
    readonly RotateTransform mascotSway = new();
    readonly ScaleTransform mascotScale = new(1, 1);
    readonly ScaleTransform mascotBubbleScale = new(1, 1);
    readonly ScaleTransform mascotBadgeScale = new(1, 1);
    DispatcherTimer? mascotAutoHide, mascotPoll;
    bool mascotOpen = false; // 預設收合：提醒泡泡不遮 POS 付款區，點人物才展開
    bool mascotAutoShown = false;
    string mascotSignature = "";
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
        var top = new DockPanel { Background = Ui.B("G.TopBar"), Height = 48 };
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand, ToolTip = "回首頁" };
        brand.Children.Add(logoPlate); brand.Children.Add(brandName);
        brand.MouseLeftButtonUp += (_, _) => Try(() => Open(0));
        top.Children.Add(brand);
        var homeBtn = Ui.Btn("回首頁", () => Try(() => Open(0)), "Btn.OnDark", "Home");
        homeBtn.Margin = new Thickness(0, 0, 14, 0); homeBtn.VerticalAlignment = VerticalAlignment.Center; homeBtn.ToolTip = "回門市作業首頁";
        top.Children.Add(homeBtn);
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
        var foot = new DockPanel { Background = Ui.B("B.Navy900"), Height = 30 };
        var info = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        foreach (var (label, block) in new[] { ("登入身分", userStatus), ("作業據點", stPlace), ("開啟作業", stDocs), ("資料狀態", stData), ("授權", stLic) })
        {
            info.Children.Add(new TextBlock { Text = label + "  ", Foreground = Ui.B("B.Ti400"), FontSize = 12 });
            if (block == stLic) { block.Cursor = Cursors.Hand; block.ToolTip = "點擊輸入授權碼"; block.MouseLeftButtonUp += (_, _) => { try { if (Ui.LicenseDialog(this, session.Read().Tenant)) RefreshStatus(); } catch (Exception ex) { Ui.Alert(this, ex.Message); } }; }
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
        var navPanel = new DockPanel { Background = Ui.B("B.Navy900") };
        var navHead = new Border { Background = Ui.B("B.Navy950"), BorderBrush = Ui.B("B.Gold500"), BorderThickness = new Thickness(0, 0, 1, 1), Height = 38, Child = new TextBlock { Text = "功能導覽", FontWeight = FontWeights.SemiBold, FontSize = 13.5, Foreground = Ui.B("B.Gold300"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) } };
        DockPanel.SetDock(navHead, Dock.Top); navPanel.Children.Add(navHead);
        nav.Background = Brushes.Transparent; nav.BorderThickness = new Thickness(0, 0, 1, 0); nav.BorderBrush = Ui.B("B.Navy950"); nav.Padding = new Thickness(8, 10, 8, 10); nav.Foreground = Brushes.White;
        BuildNav();
        navPanel.Children.Add(nav);
        body.Children.Add(navPanel);
        var work = new Grid(); Grid.SetColumn(work, 1);
        navToggle = Ui.Tool("Layers", "", () => ToggleNav());
        navToggle.ToolTip = "收合 / 展開左側功能導覽";
        var floatBtn = Ui.Tool("Export", "獨立視窗", () => Try(FloatActive)); floatBtn.ToolTip = "將目前分頁拆成獨立視窗，可拖到其他螢幕";
        var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 6, 0) };
        navToggle.Margin = new Thickness(0, 0, 4, 0); tools.Children.Add(navToggle); tools.Children.Add(floatBtn);
        tabs.Style = Ui.S("Doc.Tabs");
        tabs.SelectionChanged += (_, e) =>
        {
            if (e.OriginalSource != tabs) return;
            if (tabs.SelectedItem is TabItem { Tag: Entry en }) { en.Doc.Reload(); RefreshStatus(); }
        };
        work.Children.Add(tabs); work.Children.Add(tools);
        work.Children.Add(BuildMascot());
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
        logoPlate.Child ??= logo; logo.Margin = new Thickness(0);
        logoPlate.Visibility = logo.Source == null ? Visibility.Collapsed : Visibility.Visible;
        stPlace.Text = place;
        Open(0); RefreshMascot();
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
    void ReloadAll() { foreach (var e in entries.ToArray()) e.Doc.Reload(); RefreshStatus(); RefreshMascot(); Status("資料已重新載入"); }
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
        try { var lic = Licensing.Check(session.Read().Tenant); stLic.Text = lic.Short; stLic.Foreground = lic.CanWrite ? (lic.State == LicenseState.Trial && lic.DaysLeft <= 7 ? Ui.B("B.Gold300") : Brushes.White) : new SolidColorBrush(Color.FromRgb(255, 170, 160)); } catch { stLic.Text = "—"; }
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
    internal BranchDoc OpenBranch()
    {
        var e = entries.FirstOrDefault(x => x.Page == 103);
        if (e == null) { var b = new BranchDoc(session, this); e = Add(b, b, 103, "分店調撥", "Truck", ""); }
        Activate(e);
        var doc = (BranchDoc)e.Content; doc.Reload(); return doc;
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
        RefreshStatus(); RefreshMascot();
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
        e.Tab = new TabItem { Header = head, Content = content, Tag = e, Style = Ui.S("Doc.Tab") };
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

    void ToggleNav() { navColumn.Width = navColumn.Width.Value > 0 ? new GridLength(0) : new GridLength(232); }
    internal void SetNav(bool visible) => navColumn.Width = new GridLength(visible ? 232 : 0);


    // ───────── 小助理人物（左下角大人物 + 動畫 + 數量徽章 + 提醒泡泡）─────────
    FrameworkElement BuildMascot()
    {
        // 左下角（遠離右側 POS 收款面板）：人物放大看得見，泡泡只在左側展開，不蓋現金/刷卡/LINE Pay
        var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8, 0, 0, 6) };
        mascotBubble.Background = Brushes.White; mascotBubble.BorderBrush = Ui.B("B.Gold500"); mascotBubble.BorderThickness = new Thickness(2);
        mascotBubble.CornerRadius = new CornerRadius(14); mascotBubble.Padding = new Thickness(14, 11, 14, 11); mascotBubble.MaxWidth = 302; mascotBubble.Visibility = Visibility.Collapsed;
        mascotBubble.VerticalAlignment = VerticalAlignment.Bottom; mascotBubble.Margin = new Thickness(2, 0, 0, 96);
        mascotBubble.Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 4, Opacity = .32, Direction = 270 };
        mascotBubble.RenderTransform = mascotBubbleScale; mascotBubble.RenderTransformOrigin = new Point(0, 1);
        var bubbleBody = new StackPanel();
        mascotTitle.Foreground = Ui.B("B.Navy900"); bubbleBody.Children.Add(mascotTitle);
        mascotText.Foreground = Ui.B("B.InkSoft"); bubbleBody.Children.Add(mascotText);
        bubbleBody.Children.Add(new TextBlock { Text = "點泡泡看全部提醒 ›", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.B("B.Gold600"), Margin = new Thickness(0, 6, 0, 0) });
        mascotBubble.Child = bubbleBody;
        mascotBubble.Cursor = Cursors.Hand; mascotBubble.ToolTip = "開啟智慧小助理";
        mascotBubble.MouseLeftButtonUp += (_, _) => Try(ToggleAssistant);
        mascotBubble.MouseEnter += (_, _) => mascotAutoHide?.Stop();
        mascotBubble.MouseLeave += (_, _) => { if (mascotAutoShown) mascotAutoHide?.Start(); };

        var img = new Image { Source = Artwork.Assistant(), Width = 104, Height = 148, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Bottom };
        var btn = new Button { Content = img, Width = 104, Height = 148, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), Cursor = Cursors.Hand, ToolTip = "智慧小助理：點一下展開／收合提醒，雙擊開啟助理頁" };
        btn.Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 4, Opacity = .38, Direction = 270 };
        var transforms = new TransformGroup();
        transforms.Children.Add(mascotScale); transforms.Children.Add(mascotSway); transforms.Children.Add(mascotBob);
        btn.RenderTransform = transforms; btn.RenderTransformOrigin = new Point(.5, 1);
        btn.MouseEnter += (_, _) => { AnimateScale(mascotScale, 1.07, 180); WaveMascot(); };
        btn.MouseLeave += (_, _) => AnimateScale(mascotScale, 1.0, 180);
        btn.MouseDoubleClick += (_, _) => { HideMascotBubble(); Try(ToggleAssistant); };
        btn.Click += (_, _) =>
        {
            if (mascotOpen) HideMascotBubble();
            else { RefreshMascot(); ShowMascotBubble(auto: false); }
        };

        // 紅色數量徽章：右上角，一眼看到有幾項提醒；不攔截點擊
        mascotBadge.Background = new SolidColorBrush(Color.FromRgb(0xD9, 0x2D, 0x20));
        mascotBadge.BorderBrush = Brushes.White; mascotBadge.BorderThickness = new Thickness(2);
        mascotBadge.CornerRadius = new CornerRadius(15); mascotBadge.MinWidth = 30; mascotBadge.Height = 30;
        mascotBadge.Padding = new Thickness(6, 0, 6, 1); mascotBadge.Child = mascotBadgeText;
        mascotBadge.HorizontalAlignment = HorizontalAlignment.Right; mascotBadge.VerticalAlignment = VerticalAlignment.Top;
        mascotBadge.Margin = new Thickness(0, 2, 0, 0); mascotBadge.Visibility = Visibility.Collapsed;
        mascotBadge.IsHitTestVisible = false;
        mascotBadge.RenderTransform = mascotBadgeScale; mascotBadge.RenderTransformOrigin = new Point(.5, .5);
        mascotBadge.Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 2, Opacity = .45, Direction = 270 };

        var host = new Grid { Width = 116, Height = 160, VerticalAlignment = VerticalAlignment.Bottom };
        host.Children.Add(btn); host.Children.Add(mascotBadge);
        panel.Children.Add(host); panel.Children.Add(mascotBubble);

        StartMascotIdleAnimation();
        mascotAutoHide = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        mascotAutoHide.Tick += (_, _) => { mascotAutoHide.Stop(); if (mascotAutoShown) HideMascotBubble(); };
        mascotPoll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        mascotPoll.Tick += (_, _) => RefreshMascot();
        mascotPoll.Start();
        Closed += (_, _) => { mascotPoll?.Stop(); mascotAutoHide?.Stop(); };
        return panel;
    }

    void StartMascotIdleAnimation()
    {
        // 上下浮動（bob）＋左右輕搖（wave 感）：持續但幅度小，不干擾操作
        mascotBob.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -7, TimeSpan.FromSeconds(1.15))
        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        StartMascotSway();
    }
    void StartMascotSway() =>
        mascotSway.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(-1.6, 1.6, TimeSpan.FromSeconds(1.6))
        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });

    void WaveMascot()
    {
        // 有新提醒／滑鼠移上時揮手式搖擺幾下，再回到平常輕搖
        var wave = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(.95) };
        foreach (var (t, a) in new[] { (0.0, 0.0), (.18, -6.0), (.38, 6.0), (.58, -4.5), (.78, 3.0), (1.0, 0.0) })
            wave.KeyFrames.Add(new EasingDoubleKeyFrame(a, KeyTime.FromPercent(t), new SineEase { EasingMode = EasingMode.EaseInOut }));
        wave.Completed += (_, _) => StartMascotSway();
        mascotSway.BeginAnimation(RotateTransform.AngleProperty, wave);
    }

    static void AnimateScale(ScaleTransform scale, double to, int ms)
    {
        var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim.Clone());
    }

    void ShowMascotBubble(bool auto)
    {
        mascotOpen = true; mascotAutoShown = auto;
        mascotBubble.Visibility = Visibility.Visible;
        // 泡泡彈出（pop）：由小放大微過衝再定位，同時淡入
        var pop = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(340) };
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(.65, KeyTime.FromPercent(0)));
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.06, KeyTime.FromPercent(.65), new CubicEase { EasingMode = EasingMode.EaseOut }));
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromPercent(1), new CubicEase { EasingMode = EasingMode.EaseOut }));
        mascotBubbleScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        mascotBubbleScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop.Clone());
        mascotBubble.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        if (auto) { mascotAutoHide?.Stop(); mascotAutoHide?.Start(); }
        else mascotAutoHide?.Stop();
    }

    void HideMascotBubble()
    {
        mascotOpen = false; mascotAutoShown = false;
        mascotAutoHide?.Stop();
        mascotBubble.Visibility = Visibility.Collapsed;
    }

    void PulseMascotBadge()
    {
        var pulse = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(520) };
        pulse.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromPercent(0)));
        pulse.KeyFrames.Add(new EasingDoubleKeyFrame(1.4, KeyTime.FromPercent(.45), new CubicEase { EasingMode = EasingMode.EaseOut }));
        pulse.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromPercent(1), new CubicEase { EasingMode = EasingMode.EaseOut }));
        mascotBadgeScale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
        mascotBadgeScale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse.Clone());
    }

    void RefreshMascot()
    {
        try
        {
            var data = session.ShopData(warehouse); var tasks = session.Tasks(warehouse); var lines = new List<string>();
            var dueTasks = tasks.Where(t => !t.編號.StartsWith("todo-") && t.狀態 != "已取件" && t.預定時間.Date <= DateTime.Today).OrderBy(t => t.預定時間).ToList();
            var lowStock = data.Products.Values.Where(p => data.Stock(p.Code) <= p.Minimum).ToList();
            var birthdays = data.Members.Values.Where(m =>
            {
                if (!DateTime.TryParse(m.Birthday, out var bd)) return false;
                var next = new DateTime(DateTime.Today.Year, bd.Month, bd.Day);
                if (next < DateTime.Today) next = next.AddYears(1);
                return next <= DateTime.Today.AddDays(7);
            }).ToList();
            var dueReminders = data.Reminders.Where(r => !r.Done && r.Due.Date <= DateTime.Today).OrderBy(r => r.Due).ToList();
            foreach (var t in dueTasks.Take(2)) lines.Add($"🔔 取件：{t.編號} {t.狀態} {t.預定時間:MM/dd HH:mm}");
            foreach (var p in lowStock.Take(2)) lines.Add($"📦 低庫存：{p.Name} 剩 {data.Stock(p.Code)}");
            foreach (var m in birthdays.Take(1)) lines.Add($"🎂 生日：{m.Name} {m.Birthday}");
            foreach (var r in dueReminders.Take(2)) lines.Add($"📞 回訪：{r.Subject} {r.Due:MM/dd}");
            var overdueAr = data.OverdueReceivables();
            var overdueAp = data.Payables.Where(ap => data.PayableStatus(ap) == "逾期").ToList();
            if (overdueAr.Count > 0) lines.Add($"💰 應收逾期：{overdueAr.Count} 筆 / {overdueAr.Sum(s => data.Due(s)):N0}");
            if (overdueAp.Count > 0) lines.Add($"🧾 應付逾期：{overdueAp.Count} 筆 / {overdueAp.Sum(ap => data.PayableDue(ap)):N0}");
            var total = dueTasks.Count + lowStock.Count + birthdays.Count + dueReminders.Count + overdueAr.Count + overdueAp.Count;
            mascotText.Text = lines.Count == 0 ? "今天沒有待辦提醒，門市一切順利！" : string.Join("\n", lines.Take(5));
            mascotTitle.Text = total == 0 ? "智慧小助理" : $"智慧小助理（{total} 項提醒）";
            mascotBadgeText.Text = total > 99 ? "99+" : total.ToString();
            mascotBadge.Visibility = total > 0 ? Visibility.Visible : Visibility.Collapsed;

            var signature = total + "|" + string.Join("|", lines);
            var changed = signature != mascotSignature;
            mascotSignature = signature;
            if (total > 0 && changed)
            {
                // 新提醒（或剛登入就有提醒）：人物揮手、徽章跳動、泡泡自動彈出約 7 秒後收合，不擋操作
                WaveMascot(); PulseMascotBadge();
                if (!mascotOpen) ShowMascotBubble(auto: true);
                else if (mascotAutoShown) { mascotAutoHide?.Stop(); mascotAutoHide?.Start(); }
            }
            else if (total == 0 && mascotAutoShown) HideMascotBubble();
        }
        catch { mascotText.Text = "點我查看取件、庫存與回訪提醒。"; }
    }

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
    internal static FrameworkElement Badge(string key, double size = 32, bool gold = false)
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
        ribbon.IsQuickAccessToolBarVisible = false; ribbon.CanCustomizeRibbon = false;
        ribbon.Margin = new Thickness(0);
        void Tab(string name, params (string Group, (string Text, string Icon, Action Act)[] Items)[] groups)
        {
            var tab = new RibbonTabItem { Header = name };
            foreach (var (gname, items) in groups)
            {
                var box = new RibbonGroupBox { Header = gname };
                foreach (var (text, icon, act) in items)
                {
                    var b = new FButton { Header = text, LargeIcon = Badge(icon, 32), Icon = Badge(icon, 16), SizeDefinition = "Middle", ToolTip = text };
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
            ("配鏡", [("配鏡訂單", "Layers", () => Open(3, null, false, "配鏡訂單")), ("鏡片訂單", "Glasses", () => Open(3, null, false, "鏡片訂單")), ("隱形眼鏡", "Box", () => Open(4, null, false, "隱形眼鏡")), ("加工取件", "Hand", () => Open(10)), ("取件提醒", "Calendar", () => ToggleAssistant())]));
        Tab("商品管理",
            ("商品", [("商品查詢", "Box", () => Open(4)), ("新增商品", "Plus", () => Open(4, null, true)), ("廠商資料", "Truck", () => Open(5))]));
        Tab("進銷存",
            ("進貨", [("進貨單", "Inbox", () => Open(6)), ("新進貨單", "Plus", () => Open(6, null, true)), ("採購單 PO", "Receipt", () => PurchasePayables.Show(session, warehouse, this, () => Changed(null), 0)), ("應付帳款", "Cash", () => PurchasePayables.Show(session, warehouse, this, () => Changed(null), 1))]),
            ("庫存", [("庫存查詢", "Box", () => Open(4)), ("廠商資料", "Truck", () => Open(5))]),
            ("分店", [("分店調撥", "Truck", () => OpenBranch()), ("分店庫存", "Box", () => OpenBranch()), ("分店報表", "Layers", () => OpenBranch())]));
        Tab("財務帳務",
            ("收款", [("銷貨尾款", "Receipt", () => Open(7)), ("交班收款", "Cash", () => Open(8))]),
            ("應收", [("客戶應收", "Cash", () => Receivables.Show(session, warehouse, this, () => Changed(null), 0)), ("應收帳齡", "Layers", () => Receivables.Show(session, warehouse, this, () => Changed(null), 1)), ("收付款紀錄", "Receipt", () => Receivables.Show(session, warehouse, this, () => Changed(null), 2))]),
            ("應付", [("應付帳款", "Cash", () => PurchasePayables.Show(session, warehouse, this, () => Changed(null), 1)), ("應付帳齡", "Layers", () => PurchasePayables.Show(session, warehouse, this, () => Changed(null), 2))]),
            ("報表", [("營業報表", "Layers", () => Open(11))]));
        Tab("營業報表",
            ("報表", [("日報表", "Layers", () => Open(11)), ("收款明細", "Cash", () => Open(8))]),
            ("輸出", [("匯出目前清單", "Export", () => Out(false)), ("列印目前清單", "Print", () => Out(true))]));
        Tab("企業管理",
            ("企業", [("企業管理中心", "Building", () => Settings()), ("品牌設定", "Palette", () => Open(9))]),
            ("資料移轉", [("舊資料匯入", "Inbox", () => new ImportWindow(session, warehouse, () => Changed(null)) { Owner = this }.ShowDialog())]));
        Tab("智慧助理",
            ("助理", [("智慧小助理", "History", () => ToggleAssistant()), ("待辦提醒", "Check", () => ToggleAssistant())]));
        ribbon.SelectedTabIndex = 0;
    }
    void Out(bool print)
    {
        if (tabs.SelectedItem is TabItem { Tag: Entry { Content: ShopDoc d } }) { d.Output(print); return; }
        if (tabs.SelectedItem is TabItem { Tag: Entry { Content: CustomerList l } }) { l.Output(print); return; }
        if (print && tabs.SelectedItem is TabItem { Tag: Entry e }) { DocPrint.PrintSized(e.Content, e.Base == "" ? "單據" : e.Base, this); return; }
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
        nav.SelectedItemChanged += (_, _) => Run();
        nav.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Run(); } };
        void Run() { if (nav.SelectedItem is TreeViewItem { Tag: Action a }) Try(a); }
        static StackPanel Row(string icon, string text)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            p.Children.Add(Badge(icon, 20)); p.Children.Add(new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 13.5, Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            return p;
        }
    }
}
