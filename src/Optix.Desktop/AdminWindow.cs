using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;
using Optix.Core;
using Optix.Storage;

namespace Optix.Desktop;

/// <summary>企業管理中心：左側組織樹、中間資料清單、右側詳細資料與編輯。</summary>
internal sealed class AdminWindow : Window
{
    // ───────── 清單資料列（不含任何內部識別碼欄位） ─────────
    public sealed record CompanyRow(string Key, string 名稱, string 統編, string 負責人, string 電話, int 門市數, bool Active) { public string 狀態 => Active ? "啟用" : "停用"; }
    public sealed record StoreRow(string Key, string 名稱, string 公司, string 電話, string 地址, string 預設倉庫, int 倉庫數, bool Active) { public string 狀態 => Active ? "啟用" : "停用"; }
    public sealed record StaffRow(string Key, string 編號, string 姓名, string 帳號, string 職稱, string 角色, string 門市, string 到職日, bool Active) { public string 狀態 => Active ? "在職" : "停權"; }
    public sealed record RoleRow(string Key, string 角色, string 類型, int 授權項目, int 使用人數);
    public sealed record BrandRow(string Key, string 類型, string 單位, string 品牌名稱, string LOGO, string 背景, string 主題色);
    public sealed record AuditRow(DateTime 時間, string 操作人員, string 功能, string 異動內容) { public string Key => 時間.Ticks + 操作人員; }

    static readonly string[] Pages = ["公司管理", "門市管理", "員工管理", "角色權限", "品牌設定", "操作紀錄", "倉庫管理"];
    static readonly string[] PageIcons = ["Building", "Store", "Badge", "Shield", "Palette", "History", "Warehouse"];
    static readonly (string Name, string Hex)[] Accents = [("深海藍", "#0A2744"), ("鈦金銀", "#8597A8"), ("香檳金", "#C9A465"), ("墨綠", "#2E5E4E"), ("酒紅", "#7A2E3A"), ("石墨", "#3A3F47")];

    readonly WorkspaceViewModel vm;
    DirectoryDb.ISession Api => vm.Active;
    DirectorySettings s = new();
    Unit[] units = [];
    int page;
    string? key;               // 目前編輯中的資料
    bool dirty, loading;
    WorkspaceViewModel.Row? scope;   // 組織樹選取
    FormGrid form = new();
    Action? save, disable;

    readonly RadioButton[] nav = new RadioButton[Pages.Length];
    readonly TreeView tree = new();
    readonly DataGrid grid = new() { Margin = new Thickness(0) };
    readonly Border listCard, detailCard, treeCard;
    readonly ContentControl center = new(), detail = new();
    readonly ScrollViewer detailScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(14, 12, 10, 12) };
    readonly WrapPanel filters = new() { Margin = new Thickness(10, 8, 10, 2) };
    readonly TextBox search = new() { Width = 220, Tag = "搜尋名稱、編號、電話…" };
    readonly ComboBox status = new() { Width = 104 };
    readonly TextBlock count = new() { Foreground = Ui.B("B.InkMuted"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 6, 0) };
    readonly TextBlock stUser = new(), stCompany = new(), stStore = new(), stData = new(), message = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    readonly ColumnDefinition detailColumn = new() { Width = new GridLength(400), MinWidth = 340 };
    readonly Button bNew, bEdit, bSave, bDisable;
    readonly StackPanel previews = new();

    public AdminWindow(WorkspaceViewModel model)
    {
        vm = model;
        Title = "企業管理中心";
        Ui.Chrome(this, 1480, 900, 1180, 680);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new DockPanel();
        Content = root;

        // ── 頂部：模組列 ──
        var head = new DockPanel { Background = Ui.B("G.TopBar"), Height = 62 };
        void GoHome() { if (!dirty || Ui.Confirm(this, "尚有未儲存內容，仍要回首頁？", "未儲存的內容", "仍要回首頁")) Close(); }
        var homeBtn = Ui.Btn("回首頁", GoHome, "Btn.OnDark", "Home");
        homeBtn.Margin = new Thickness(14, 0, 4, 0); homeBtn.VerticalAlignment = VerticalAlignment.Center; homeBtn.ToolTip = "回門市作業首頁";
        head.Children.Add(homeBtn);
        var title = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 22, 0), Cursor = Cursors.Hand, ToolTip = "回首頁" };
        title.Children.Add(new TextBlock { Text = "企業管理中心", Foreground = Brushes.White, FontSize = 17, FontWeight = FontWeights.SemiBold });
        title.Children.Add(new TextBlock { Text = "ENTERPRISE CONSOLE", Foreground = Ui.B("B.Gold300"), FontSize = 10, FontFamily = Ui.Res<FontFamily>("F.Brand"), Margin = new Thickness(0, 1, 0, 0) });
        title.MouseLeftButtonUp += (_, _) => GoHome();
        head.Children.Add(title);
        var who = new TextBlock { Foreground = Ui.B("B.Ti300"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
        DockPanel.SetDock(who, Dock.Right); head.Children.Add(who);
        var modules = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < Pages.Length; i++)
        {
            var n = i;
            var c = new StackPanel();
            c.Children.Add(Ui.Icon(PageIcons[i], "Icon"));
            c.Children.Add(new TextBlock { Text = Pages[i], Margin = new Thickness(0, 3, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
            nav[i] = new RadioButton { Style = Ui.S("Nav.Module"), Content = c, GroupName = "admin", ToolTip = Pages[i] };
            nav[i].Checked += (_, _) => { if (!loading) Run(() => Page(n)); };
            modules.Children.Add(nav[i]);
        }
        head.Children.Add(modules);
        DockTo(root, head, System.Windows.Controls.Dock.Top);
        DockTo(root, new Rectangle { Height = 2, Fill = Ui.B("G.GoldLine") }, System.Windows.Controls.Dock.Top);

        // ── 工具列 ──
        bNew = Ui.Tool("Plus", "新增", () => Run(NewRecord), "F2");
        bEdit = Ui.Tool("Edit", "修改", () => Run(FocusEditor));
        bSave = Ui.Tool("Save", "儲存", () => Run(SaveCurrent), "F9");
        bDisable = Ui.Tool("Ban", "停用", () => Run(() => disable?.Invoke()));
        search.Style = Ui.S("Input.Search");
        search.TextChanged += (_, _) => { if (!loading) Run(FillList); };
        var bar = new ToolBar();
        foreach (var item in new UIElement[] { bNew, bEdit, bSave, bDisable, new Separator(), Ui.Tool("Refresh", "重新整理", () => Run(Reload), "F5"), new Separator() })
            bar.Items.Add(item);
        bar.Items.Add(new Border { Child = search, Margin = new Thickness(4, 0, 0, 0) });
        DockTo(root, bar, System.Windows.Controls.Dock.Top);

        // ── 底部狀態列 ──
        var foot = new DockPanel { Background = Ui.B("B.Navy900"), Height = 28 };
        var info = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        foreach (var (label, block) in new[] { ("登入身分", stUser), ("公司", stCompany), ("門市", stStore), ("資料狀態", stData) })
        {
            info.Children.Add(new TextBlock { Text = label + "  ", Foreground = Ui.B("B.Ti400"), FontSize = 12 });
            block.Foreground = Brushes.White; block.FontSize = 12; block.Margin = new Thickness(0, 0, 22, 0);
            info.Children.Add(block);
        }
        foot.Children.Add(info);
        message.Foreground = Ui.B("B.Gold300"); message.FontSize = 12; message.VerticalAlignment = VerticalAlignment.Center; message.Margin = new Thickness(0, 0, 14, 0); message.HorizontalAlignment = HorizontalAlignment.Right;
        foot.Children.Add(message);
        DockTo(root, foot, System.Windows.Controls.Dock.Bottom);

        // ── 三區 ──
        var body = new Grid { Margin = new Thickness(10) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250), MinWidth = 200, MaxWidth = 380 });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 420 });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        body.ColumnDefinitions.Add(detailColumn);
        treeCard = Ui.Card("組織架構", tree, "Layers");
        tree.Margin = new Thickness(2, 4, 2, 4);
        tree.SelectedItemChanged += (_, _) => Run(() => { scope = (tree.SelectedItem as TreeViewItem)?.Tag as WorkspaceViewModel.Row; Scoped(); });
        Place(body, treeCard, 0);
        body.Children.Add(Splitter(1)); body.Children.Add(Splitter(3));

        var listBody = new DockPanel();
        var filterBorder = new Border { Child = filters, BorderBrush = Ui.B("B.BorderSoft"), BorderThickness = new Thickness(0, 0, 0, 1) };
        DockPanel.SetDock(filterBorder, System.Windows.Controls.Dock.Top); listBody.Children.Add(filterBorder);
        var gridHost = new Border { Child = grid, Margin = new Thickness(10, 8, 10, 10) };
        listBody.Children.Add(gridHost);
        status.ItemsSource = new[] { "全部狀態", "啟用", "停用" };
        status.SelectedIndex = 0;
        status.SelectionChanged += (_, _) => { if (!loading) Run(FillList); };
        listCard = Ui.Card("資料清單", listBody, "Layers", count);
        center.Content = listCard;
        Place(body, center, 2);
        detail.Content = detailScroll;
        detailCard = Ui.Card("詳細資料", detail, "Edit");
        Place(body, detailCard, 4);
        root.Children.Add(body);

        grid.SelectionChanged += (_, _) => { if (!loading && grid.SelectedItem != null) Run(LoadSelected); };
        PreviewKeyDown += Keys;
        Loaded += (_, _) => who.Text = stUser.Text;
        Reload();
        loading = true; nav[0].IsChecked = true; loading = false;
        Page(0);
    }

    static void DockTo(DockPanel p, UIElement e, System.Windows.Controls.Dock d) { DockPanel.SetDock(e, d); p.Children.Add(e); }
    static void Place(Grid g, UIElement e, int col) { Grid.SetColumn(e, col); g.Children.Add(e); }
    static GridSplitter Splitter(int col)
    {
        var sp = new GridSplitter { Width = 8, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent, ResizeBehavior = GridResizeBehavior.PreviousAndNext };
        Grid.SetColumn(sp, col); return sp;
    }

    // ───────── 共用流程 ─────────
    void Run(Action act)
    {
        message.Foreground = Ui.B("B.Gold300");
        try { act(); }
        catch (UnauthorizedAccessException) { Ui.Alert(this, "權限不足或帳號已失效，視窗將關閉。"); Close(); }
        catch (Microsoft.Data.Sqlite.SqliteException e) { Say(e.SqliteExtendedErrorCode is 2067 or 1555 ? "同一範圍內已有相同名稱或帳號。" : $"資料庫作業失敗（{e.SqliteExtendedErrorCode}），請重新整理後再試。", true); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or FormatException) { Say(e.Message, true); }
    }
    internal string Message => message.Text;
    void Say(string text, bool error = false)
    {
        message.Text = text;
        message.Foreground = error ? new SolidColorBrush(Color.FromRgb(255, 170, 160)) : Ui.B("B.Gold300");
    }
    void Mark(bool changed) { dirty = changed; Data(); }
    void Data()
    {
        var mode = key == null ? (page is 0 or 1 or 2 or 3 or 6 ? "新增模式" : "未選取") : dirty ? "已修改・未儲存" : "檢視中";
        stData.Text = $"{grid.Items.Count} 筆　{mode}";
        stData.Foreground = dirty ? Ui.B("B.Gold300") : Brushes.White;
    }

    void Reload()
    {
        vm.Refresh();
        s = Api.Admin();
        units = Api.Read().Units;
        var w = Api.Read();
        stUser.Text = $"{w.User.Login}（{(w.User.Role == "owner" ? "企業老闆" : s.Find(w.User.Login)?.Role ?? "主管")}）";
        BuildTree();
        if (grid.ItemsSource != null) { FillList(); }
        Say("資料已更新");
    }

    void BuildTree()
    {
        var keep = scope?.Id;
        tree.Items.Clear();
        var rootNode = Node(Api.Read().Tenant, "Layers", null, true);
        tree.Items.Add(rootNode);
        foreach (var c in vm.Rows.Where(r => r.Kind == "company"))
        {
            var cn = Node(c.Name, "Building", c, Active(c.Id));
            rootNode.Items.Add(cn);
            foreach (var st in Children(c.Id, "store"))
            {
                var sn = Node(st.Name, "Store", st, Active(st.Id));
                cn.Items.Add(sn);
                foreach (var wh in Children(st.Id, "warehouse")) sn.Items.Add(Node(wh.Name, "Warehouse", wh, Active(wh.Id)));
            }
        }
        var target = keep == null ? rootNode : Find(rootNode, keep) ?? rootNode;
        loading = true; target.IsSelected = true; loading = false;
        scope = target.Tag as WorkspaceViewModel.Row;
        Status();
    }
    static TreeViewItem? Find(TreeViewItem n, string id)
    {
        if (n.Tag is WorkspaceViewModel.Row r && r.Id == id) return n;
        foreach (TreeViewItem c in n.Items) if (Find(c, id) is { } f) return f;
        return null;
    }
    TreeViewItem Node(string name, string icon, WorkspaceViewModel.Row? row, bool active)
    {
        var h = new StackPanel { Orientation = Orientation.Horizontal };
        h.Children.Add(Ui.Icon(icon, "IconSm", Ui.B(row == null ? "B.Navy700" : icon == "Warehouse" ? "B.Ti500" : "B.Navy600")));
        h.Children.Add(new TextBlock { Text = name, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.B(active ? "B.Ink" : "B.InkMuted") });
        if (!active) h.Children.Add(new Border { Style = Ui.S("Pill"), Background = Ui.B("B.DangerBg"), Margin = new Thickness(6, 0, 0, 0), Child = new TextBlock { Text = "停用", FontSize = 10.5, Foreground = Ui.B("B.Danger") } });
        return new TreeViewItem { Header = h, Tag = row };
    }
    IEnumerable<WorkspaceViewModel.Row> Children(string parent, string kind) =>
        vm.Rows.Where(r => r.Kind == kind && units.Single(u => u.Id == r.Id).ParentId == parent);
    new string? Parent(string id) => units.Single(u => u.Id == id).ParentId;
    bool Active(string id) => s.Details.GetValueOrDefault(id)?.Active != false;
    Details D(string id) => s.Details.GetValueOrDefault(id) ?? new();
    new string Name(string? id) => id == null ? "" : vm.Rows.SingleOrDefault(r => r.Id == id)?.Name ?? "";
    string? CompanyOf(WorkspaceViewModel.Row? r) => r?.Kind switch { "company" => r.Id, "store" => Parent(r.Id), "warehouse" => Parent(Parent(r.Id)!), _ => null };
    string? StoreOf(WorkspaceViewModel.Row? r) => r?.Kind switch { "store" => r.Id, "warehouse" => Parent(r.Id), _ => null };
    void Status()
    {
        stCompany.Text = CompanyOf(scope) is { } c ? Name(c) : "全部公司";
        stStore.Text = StoreOf(scope) is { } st ? Name(st) : "全部門市";
    }
    void Scoped()
    {
        Status();
        if (loading) return;
        if (page == 4 && scope is { Kind: "company" or "store" }) { FillList(); Select(scope.Id); return; }
        FillList();
        if (page == 0 && scope is { Kind: "company" }) Select(scope.Id);
        if (page == 1 && scope is { Kind: "store" }) Select(scope.Id);
        if (page == 6 && scope is { Kind: "warehouse" }) Select(scope.Id);
    }
    void Select(string id)
    {
        foreach (var item in grid.Items)
            if ((string?)item.GetType().GetProperty("Key")?.GetValue(item) == id) { grid.SelectedItem = item; grid.ScrollIntoView(item); return; }
    }
    bool Match(params string?[] values) => search.Text.Trim() is var q && (q == "" || values.Any(v => v?.Contains(q, StringComparison.OrdinalIgnoreCase) == true));
    bool StatusOk(bool active) => status.SelectedIndex == 0 || (status.SelectedIndex == 1) == active;

    void Keys(object sender, KeyEventArgs e)
    {
        var k = e.Key == Key.System ? e.SystemKey : e.Key;
        if (k == Key.F2) { e.Handled = true; Run(NewRecord); return; }
        if (k == Key.F9) { e.Handled = true; Run(SaveCurrent); return; }
        if (k == Key.F5) { e.Handled = true; Run(Reload); return; }
        if (k == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; search.Focus(); return; }
        if (k != Key.Enter) return;
        if (e.OriginalSource is Button || Keyboard.FocusedElement is Button){e.Handled=true;return;}
        if (search.IsKeyboardFocusWithin || grid.IsKeyboardFocusWithin) { e.Handled = true; FocusEditor(); return; }
        if (KeyFlow.Move(form.Order, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))) e.Handled = true;
    }
    void FocusEditor() { var first = form.Order.FirstOrDefault(c => c.IsEnabled && c is not TextBox { IsReadOnly: true }); first?.Focus(); if (first is TextBox t) t.SelectAll(); }

    // ───────── 頁面切換 ─────────
    internal void Page(int n)
    {
        page = n;
        loading = true;
        if (nav[n].IsChecked != true) nav[n].IsChecked = true;
        search.Text = ""; status.SelectedIndex = 0;
        loading = false;
        Title = "企業管理中心 ｜ " + Pages[n];
        Ui.Retitle(listCard, Pages[n]);
        filters.Children.Clear();
        filters.Children.Add(FilterLabel("狀態")); filters.Children.Add(status);
        detailColumn.Width = new GridLength(n == 3 ? 590 : n == 4 ? 430 : 400);
        if(listCard.Parent is Grid previous) previous.Children.Remove(listCard);
        center.Content = listCard;
        bNew.IsEnabled = n is 0 or 1 or 2 or 3 or 6;
        bSave.IsEnabled = bEdit.IsEnabled = n != 5;
        bDisable.IsEnabled = n is 0 or 1 or 2 or 6;
        Columns();
        FillList();
        NewRecord();
        if (n == 4) BrandLayout();
        if (n == 5) AuditFilters();
    }
    static TextBlock FilterLabel(string t) => new() { Text = t, Style = Ui.S("Text.Label"), Margin = new Thickness(0, 0, 6, 6) };

    void Columns()
    {
        grid.Columns.Clear();
        switch (page)
        {
            case 0: Col("公司名稱", "名稱", 2, 140); Col("統一編號", "統編", 1, 92); Col("負責人", "負責人", 1, 80); Col("聯絡電話", "電話", 1, 110); Col("門市數", "門市數", .6, 62, true); StatusCol(); break;
            case 1: Col("門市名稱", "名稱", 1.6, 120); Col("所屬公司", "公司", 1.4, 110); Col("電話", "電話", 1, 104); Col("地址", "地址", 2, 140); Col("預設倉庫", "預設倉庫", 1, 86); StatusCol(); break;
            case 2: Col("員工編號", "編號", .9, 80); Col("姓名", "姓名", 1, 80); Col("帳號", "帳號", 1, 90); Col("職稱", "職稱", 1, 80); Col("角色", "角色", 1.1, 90); Col("所屬門市", "門市", 1.8, 120); StatusCol(); break;
            case 3: Col("角色名稱", "角色", 1.6, 120); Col("類型", "類型", 1, 80); Col("授權項目", "授權項目", 1, 80, true); Col("使用人數", "使用人數", 1, 80, true); break;
            case 4: Col("類型", "類型", .6, 56); Col("單位", "單位", 1.6, 120); Col("品牌名稱", "品牌名稱", 1.6, 110); Col("LOGO", "LOGO", .7, 64); Col("登入背景", "背景", .8, 72); ColorCol(); break;
            case 6: Col("倉庫名稱","名稱",1,110);Col("所屬公司及門市","公司",2,160);StatusCol();break;
            case 5: Col("時間", "時間", 1.2, 140, false, "yyyy/MM/dd HH:mm:ss"); Col("操作人員", "操作人員", .9, 86); Col("功能", "功能", .9, 86); Col("異動內容", "異動內容", 3, 220); break;
        }
    }
    void Col(string header, string path, double star, double min, bool right = false, string? format = null)
    {
        var binding = new Binding(path) { StringFormat = format };
        var c = new DataGridTextColumn { Header = header, Binding = binding, Width = new DataGridLength(star, DataGridLengthUnitType.Star), MinWidth = min, CanUserSort = true };
        if (right)
        {
            c.ElementStyle = new Style(typeof(TextBlock)) { Setters = { new Setter(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Right), new Setter(TextBlock.FontFamilyProperty, Ui.Res<FontFamily>("F.Num")) } };
            c.HeaderStyle = new Style(typeof(DataGridColumnHeader), (Style)Application.Current.FindResource(typeof(DataGridColumnHeader))) { Setters = { new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Right) } };
        }
        grid.Columns.Add(c);
    }
    void StatusCol()
    {
        var pill = new FrameworkElementFactory(typeof(Border));
        pill.SetValue(Border.StyleProperty, Ui.S("Pill"));
        pill.SetBinding(Border.BackgroundProperty, new Binding("Active") { Converter = new Pick(Ui.B("B.SuccessBg"), Ui.B("B.DangerBg")) });
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new Binding("狀態"));
        text.SetValue(TextBlock.FontSizeProperty, 11.5);
        text.SetBinding(TextBlock.ForegroundProperty, new Binding("Active") { Converter = new Pick(Ui.B("B.Success"), Ui.B("B.Danger")) });
        pill.AppendChild(text);
        grid.Columns.Add(new DataGridTemplateColumn { Header = "狀態", Width = 74, MinWidth = 70, SortMemberPath = "Active", CellTemplate = new DataTemplate { VisualTree = pill } });
    }
    void ColorCol()
    {
        var row = new FrameworkElementFactory(typeof(StackPanel));
        row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        var dot = new FrameworkElementFactory(typeof(Border));
        dot.SetValue(WidthProperty, 14.0); dot.SetValue(HeightProperty, 14.0); dot.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
        dot.SetBinding(Border.BackgroundProperty, new Binding("主題色") { Converter = new HexBrush() });
        var t = new FrameworkElementFactory(typeof(TextBlock));
        t.SetBinding(TextBlock.TextProperty, new Binding("主題色")); t.SetValue(MarginProperty, new Thickness(6, 0, 0, 0)); t.SetValue(TextBlock.FontFamilyProperty, Ui.Res<FontFamily>("F.Num"));
        row.AppendChild(dot); row.AppendChild(t);
        grid.Columns.Add(new DataGridTemplateColumn { Header = "主題色", Width = new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = 96, CellTemplate = new DataTemplate { VisualTree = row } });
    }
    sealed class Pick(object yes, object no) : IValueConverter
    {
        public object Convert(object v, Type t, object p, System.Globalization.CultureInfo c) => v is true ? yes : no;
        public object ConvertBack(object v, Type t, object p, System.Globalization.CultureInfo c) => throw new NotSupportedException();
    }
    sealed class HexBrush : IValueConverter
    {
        public object Convert(object v, Type t, object p, System.Globalization.CultureInfo c) => Brush(v as string) ?? Brushes.Transparent;
        public object ConvertBack(object v, Type t, object p, System.Globalization.CultureInfo c) => throw new NotSupportedException();
    }
    internal static Brush? Brush(string? hex)
    {
        try { return string.IsNullOrWhiteSpace(hex) ? null : new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); } catch { return null; }
    }

    // ───────── 清單 ─────────
    void FillList()
    {
        loading = true;
        var keep = key;
        IEnumerable<object> rows = page switch
        {
            0 => vm.Rows.Where(r => r.Kind == "company").Select(r => { var d = D(r.Id); return new CompanyRow(r.Id, r.Name, d.Tax, d.Contact, d.Phone, Children(r.Id, "store").Count(), d.Active); })
                 .Where(r => StatusOk(r.Active) && Match(r.名稱, r.統編, r.負責人, r.電話)),
            1 => vm.Rows.Where(r => r.Kind == "store" && (CompanyOf(scope) is not { } c || Parent(r.Id) == c))
                 .Select(r => { var d = D(r.Id); var whs = Children(r.Id, "warehouse").ToArray(); return new StoreRow(r.Id, r.Name, Name(Parent(r.Id)), d.Phone, d.Address, whs.FirstOrDefault(w => w.Id == d.Warehouse)?.Name ?? whs.FirstOrDefault()?.Name ?? "—", whs.Length, d.Active); })
                 .Where(r => StatusOk(r.Active) && Match(r.名稱, r.公司, r.電話, r.地址)),
            2 => StaffRows(),
            3 => s.Roles.Select(p => new RoleRow(p.Key, p.Key, p.Key == "企業老闆" ? "系統保留" : Defaults.Contains(p.Key) ? "預設角色" : "自訂角色", p.Value.Length, s.People.Values.Count(x => x.Role == p.Key) + (p.Key == "企業老闆" ? 1 : 0)))
                 .Where(r => Match(r.角色)),
            4 => vm.Rows.Where(r => r.Kind is "company" or "store").Select(r => { var d = D(r.Id); return new BrandRow(r.Id, r.Type, r.Path, d.Brand == "" ? "（沿用上層）" : d.Brand, d.Logo == "" ? "未設定" : "已設定", d.Background == "" ? "預設" : "自訂", d.Accent == "" ? "預設" : d.Accent); })
                 .Where(r => Match(r.單位, r.品牌名稱)),
            6 => vm.Rows.Where(x=>x.Kind=="warehouse" && (StoreOf(scope)==null||Parent(x.Id)==StoreOf(scope)) && (CompanyOf(scope)==null||CompanyOf(x)==CompanyOf(scope)))
                .Select(x=>new StoreRow(x.Id,x.Name,Stores.Single(t=>t.Id==Parent(x.Id)).Path,"","","",0,Active(x.Id))).Where(x=>StatusOk(x.Active)&&Match(x.名稱,x.公司)),
            _ => AuditRows()
        };
        var list = rows.ToList();
        grid.ItemsSource = list;
        count.Text = $"共 {list.Count} 筆";
        status.Visibility = page is 0 or 1 or 2 or 6 ? Visibility.Visible : Visibility.Collapsed;
        if (filters.Children.Count > 0) filters.Children[0].Visibility = status.Visibility;
        loading = false;
        if (keep != null) Select(keep);
        Data();
    }
    static readonly string[] Defaults = ["公司管理員", "門市店長", "驗光師", "門市銷售員", "收銀員", "倉管人員", "財務會計"];
    WorkspaceViewModel.Row[] Stores => vm.Rows.Where(r => r.Kind == "store").ToArray();
    List<Employee> People()
    {
        var people = s.People.Values.ToList();
        foreach (var staff in Api.Read().Staff.Where(x => x.Role != "owner" && s.Find(x.Login) == null))
            people.Add(new(staff.Login, "", "", "", "", DateTime.Today.ToString("yyyy-MM-dd"), "門市銷售員", [], true, false));
        return people;
    }
    IEnumerable<StaffRow> StaffRows()
    {
        var company = CompanyOf(scope); var store = StoreOf(scope);
        return People().Where(p => (store == null || p.Stores.Contains(store)) && (company == null || p.Stores.Any(x => Parent(x) == company)) && StatusOk(p.Active))
            .Select(p => new StaffRow(p.Login, p.Number, p.Name, p.Login, p.Title, p.Role, string.Join("、", Stores.Where(t => p.Stores.Contains(t.Id)).Select(t => t.Name)), p.Joined, p.Active))
            .Where(r => Match(r.編號, r.姓名, r.帳號, r.職稱, r.角色, r.門市)).OrderBy(r => r.編號);
    }
    // 操作紀錄篩選
    readonly ComboBox auditUser = new() { Width = 120 }, auditKind = new() { Width = 110 };
    readonly DatePicker auditFrom = new() { Width = 132 }, auditTo = new() { Width = 132 };
    static string Kind(string action) => action.Split(' ')[0] switch
    {
        "組織" => "組織管理", "員工" => "員工管理", "角色" => "角色權限", "變更登入密碼" => "帳號安全", "新增單位" or "新增" => "組織管理", _ => "系統作業"
    };
    static string Detail(string action) => action.Split(' ', 2) is { Length: 2 } p && p[0] is "組織" or "員工" or "角色" ? p[1] : action;
    IEnumerable<AuditRow> AuditRows()
    {
        var from = auditFrom.SelectedDate; var to = auditTo.SelectedDate?.AddDays(1);
        return Api.History().Select(a => new AuditRow(a.時間, a.操作者, Kind(a.作業), Detail(a.作業)))
            .Where(a => (auditUser.SelectedIndex <= 0 || a.操作人員 == (string)auditUser.SelectedItem) && (auditKind.SelectedIndex <= 0 || a.功能 == (string)auditKind.SelectedItem)
                     && (from == null || a.時間 >= from) && (to == null || a.時間 < to) && Match(a.操作人員, a.功能, a.異動內容));
    }
    void AuditFilters()
    {
        var all = Api.History();
        loading = true;
        auditUser.ItemsSource = new[] { "全部人員" }.Concat(all.Select(a => a.操作者).Distinct()).ToList(); auditUser.SelectedIndex = 0;
        auditKind.ItemsSource = new[] { "全部功能", "組織管理", "員工管理", "角色權限", "帳號安全", "系統作業" }; auditKind.SelectedIndex = 0;
        auditFrom.SelectedDate = null; auditTo.SelectedDate = null;
        loading = false;
        foreach (var (label, c) in new (string, Control)[] { ("操作人員", auditUser), ("功能", auditKind), ("日期", auditFrom), ("至", auditTo) })
        {
            filters.Children.Add(FilterLabel(label)); c.Margin = new Thickness(0, 0, 14, 6); filters.Children.Add(c);
        }
        auditUser.SelectionChanged -= AuditChanged; auditUser.SelectionChanged += AuditChanged;
        auditKind.SelectionChanged -= AuditChanged; auditKind.SelectionChanged += AuditChanged;
        auditFrom.SelectedDateChanged -= AuditChanged; auditFrom.SelectedDateChanged += AuditChanged;
        auditTo.SelectedDateChanged -= AuditChanged; auditTo.SelectedDateChanged += AuditChanged;
        filters.Children.Add(Ui.Btn("清除條件", () => Run(() => Page(5)), "Btn.Link"));
        FillList();
    }
    void AuditChanged(object? sender, EventArgs e) { if (!loading) Run(FillList); }

    // ───────── 右側編輯面板 ─────────
    internal FormGrid Form => form;
    internal DataGrid List => grid;
    internal TreeView Tree => tree;
    internal IReadOnlyList<RadioButton> Navigation=>nav;

    void Editor(string title, string icon)
    {
        form = new FormGrid(1, page == 3 ? 70 : 82);
        save = disable = null;
        Ui.Retitle(detailCard, title);
        detailScroll.Content = form.Grid;
        Mark(false);
    }
    void Watch()
    {
        foreach (var c in form.Order)
            switch (c)
            {
                case TextBox t: t.TextChanged += (_, _) => { if (!loading) Mark(true); }; break;
                case PasswordBox p: p.PasswordChanged += (_, _) => { if (!loading) Mark(true); }; break;
                case ComboBox b: b.SelectionChanged += (_, _) => { if (!loading) Mark(true); }; break;
                case CheckBox x: x.Click += (_, _) => Mark(true); break;
                case DatePicker d: d.SelectedDateChanged += (_, _) => { if (!loading) Mark(true); }; break;
            }
    }
    internal void NewRecord()
    {
        if (page is 4 or 5) { key = null; Edit(null); return; }
        loading = true; grid.SelectedItem = null; loading = false;
        key = null;
        Edit(null);
        FocusEditor();
    }
    void LoadSelected()
    {
        key = (string?)grid.SelectedItem?.GetType().GetProperty("Key")?.GetValue(grid.SelectedItem);
        Edit(grid.SelectedItem);
    }
    internal void SaveCurrent()
    {
        if (save == null) return;
        save();
        Mark(false);
    }
    void Saved(string text, string? select = null)
    {
        Reload();
        if (select != null) { key = select; FillList(); Select(select); if (grid.SelectedItem != null) Edit(grid.SelectedItem); }
        Say(text);
    }

    void Edit(object? row)
    {
        loading = true;
        try
        {
            switch (page)
            {
                case 0: CompanyEditor(row as CompanyRow); break;
                case 1: StoreEditor(row as StoreRow); break;
                case 2: StaffEditor(row as StaffRow); break;
                case 3: RoleEditor(row as RoleRow); break;
                case 4: BrandEditor(row as BrandRow); break;
                case 6: WarehouseEditor(row as StoreRow);break;
                case 5: AuditEditor(row as AuditRow); break;
            }
            Watch();
        }
        finally { loading = false; }
        Mark(false);
    }

    static CheckBox Switch(bool on, string text = "啟用") => new() { Style = Ui.S("Switch"), IsChecked = on, Content = text, Margin = new Thickness(0, 4, 0, 8) };
    TextBlock Note(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Ui.B("B.InkMuted"), FontSize = 12, LineHeight = 18 };
    static void Tax(string v) { if (v != "" && (v.Length != 8 || !v.All(char.IsAsciiDigit))) throw new ArgumentException("統一編號須為 8 位數字"); }
    void Confirmed(string text, Action act) { if (Ui.Confirm(this, text, "停用確認", "停用")) act(); }

    // 公司
    void CompanyEditor(CompanyRow? r)
    {
        Editor(r == null ? "新增公司" : "公司資料｜" + r.名稱, "Building");
        var d = r == null ? new Details() : D(r.Key);
        form.Section("公司資訊");
        form.Box("公司名稱", r?.名稱 ?? "", required: true, max: 80);
        form.Box("統一編號", d.Tax, max: 8);
        form.Box("負責人", d.Contact, max: 40);
        var active = form.Add("營業狀態", Switch(d.Active));
        form.Section("聯絡資料");
        form.Box("聯絡電話", d.Phone, max: 30);
        form.Add("公司地址", new TextBox { Text = d.Address, MaxLength = 160, Style = Ui.S("Input.Multiline"), Height = 54 });
        form.Section("組織摘要");
        form.Wide(Note(r == null ? "公司建立後，可於「門市管理」選擇此公司新增門市；新門市會自動建立主倉。"
            : $"轄下門市 {r.門市數} 間。品牌名稱「{(d.Brand == "" ? "未設定" : d.Brand)}」，LOGO {(d.Logo == "" ? "未設定" : "已設定")}，可於品牌設定調整。"));
        save = () =>
        {
            var name = Policy.Name(form.V("公司名稱")); Tax(form.V("統一編號"));
            var id = r?.Key;
            if (id == null) { Api.AddUnit("company", name, null); id = Api.Read().Units.Single(u => u.Kind == "company" && u.ParentId == null && u.Name == name).Id; }
            var old = D(id);
            Api.SaveUnit(id, name, old with { Tax = form.V("統一編號"), Contact = form.V("負責人"), Phone = form.V("聯絡電話"), Address = form.V("公司地址"), Active = active.IsChecked == true });
            Saved(r == null ? "已新增公司 " + name : "已儲存公司 " + name, id);
        };
        if (r != null) disable = () => Confirmed($"停用公司「{r.名稱}」？停用後其門市與倉庫無法進入工作台，歷史交易保留。", () => { active.IsChecked = false; save(); });
    }

    // 門市
    void WarehouseEditor(StoreRow? r)
    {
        Editor(r==null?"新增倉庫":"倉庫資料","Warehouse");
        var parent=form.Add("所屬門市",new ComboBox{ItemsSource=Stores,DisplayMemberPath="Path",SelectedValuePath="Id",IsEnabled=r==null},required:true);
        parent.SelectedValue=r==null?StoreOf(scope)??Stores.FirstOrDefault()?.Id:Parent(r.Key);
        form.Box("倉庫名稱",r?.名稱??"",required:true,max:80);
        var active=form.Add("啟用狀態",Switch(r?.Active??true));
        save=()=>{
            string store=parent.SelectedValue as string??throw new ArgumentException("請先新增門市");
            var name=Policy.Name(form.V("倉庫名稱"));var id=r?.Key;
            if(id==null){Api.AddUnit("warehouse",name,store);id=Api.Read().Units.Single(x=>x.ParentId==store&&x.Name==name).Id;}
            Api.SaveUnit(id,name,D(id) with{Active=active.IsChecked==true});
            Saved("已儲存倉庫 "+name,id);
        };
        if(r!=null)disable=()=>Confirmed("停用此倉庫並保留歷史資料？",()=>{active.IsChecked=false;save();});
    }
    void StoreEditor(StoreRow? r)
    {
        Editor(r == null ? "新增門市" : "門市資料｜" + r.名稱, "Store");
        var d = r == null ? new Details() : D(r.Key);
        var companies = vm.Rows.Where(x => x.Kind == "company").ToArray();
        form.Section("門市資訊");
        var parent = form.Add("所屬公司", new ComboBox { ItemsSource = companies, DisplayMemberPath = "Name", SelectedValuePath = "Id", IsEnabled = r == null }, required: true);
        parent.SelectedValue = r != null ? Parent(r.Key) : CompanyOf(scope) ?? companies.FirstOrDefault()?.Id;
        form.Box("門市名稱", r?.名稱 ?? "", required: true, max: 80);
        form.Box("店長", d.Contact, max: 40);
        var active = form.Add("營業狀態", Switch(d.Active));
        form.Section("聯絡資料");
        form.Box("門市電話", d.Phone, max: 30);
        form.Add("門市地址", new TextBox { Text = d.Address, MaxLength = 160, Style = Ui.S("Input.Multiline"), Height = 54 });
        form.Section("倉儲設定");
        var whs = r == null ? [] : Children(r.Key, "warehouse").ToArray();
        var wh = form.Add("預設倉庫", new ComboBox { ItemsSource = whs, DisplayMemberPath = "Name", SelectedValuePath = "Id", IsEnabled = r != null });
        wh.SelectedValue = whs.Any(x => x.Id == d.Warehouse) ? d.Warehouse : whs.FirstOrDefault()?.Id;
        if (r == null) form.Wide(Note("新門市儲存後自動建立「主倉」並設為預設倉庫。"));
        else
        {
            var newWh = new TextBox { MaxLength = 80 };
            var add = Ui.Btn("新增倉庫", () => Run(() =>
            {
                var name = Policy.Name(newWh.Text);
                Api.AddUnit("warehouse", name, r.Key);
                Saved("已新增倉庫 " + name, r.Key);
            }), "Btn.Base", "Plus");
            var line = new DockPanel(); DockPanel.SetDock(add, System.Windows.Controls.Dock.Right); add.Margin = new Thickness(8, 0, 0, 0);
            line.Children.Add(add); line.Children.Add(newWh);
            form.Wide(new StackPanel { Children = { Ui.Text("新增倉庫名稱"), new Border { Height = 4 }, line } });
            form.Wide(Note($"目前倉庫：{string.Join("、", whs.Select(x => x.Name))}。帳務與商品依倉庫保存。"));
        }
        save = () =>
        {
            var name = Policy.Name(form.V("門市名稱"));
            var id = r?.Key; string? warehouse = wh.SelectedValue as string;
            if (id == null)
            {
                var company = parent.SelectedValue as string ?? throw new ArgumentException("請選擇所屬公司");
                Api.AddUnit("store", name, company);
                id = Api.Read().Units.Single(u => u.ParentId == company && u.Name == name && u.Kind == "store").Id;
                Api.AddUnit("warehouse", "主倉", id);
                warehouse = Api.Read().Units.Single(u => u.ParentId == id && u.Kind == "warehouse").Id;
            }
            var old = D(id);
            Api.SaveUnit(id, name, old with { Contact = form.V("店長"), Phone = form.V("門市電話"), Address = form.V("門市地址"), Active = active.IsChecked == true, Warehouse = warehouse ?? "" });
            Saved(r == null ? "已新增門市 " + name + "（含主倉）" : "已儲存門市 " + name, id);
        };
        if (r != null) disable = () => Confirmed($"停用門市「{r.名稱}」？停用後無法進入此門市工作台，歷史交易保留。", () => { active.IsChecked = false; save(); });
    }

    // 員工
    void StaffEditor(StaffRow? r)
    {
        var p = r == null ? null : People().Single(x => x.Login == r.Key);
        Editor(r == null ? "新增員工" : "員工資料｜" + (p!.Name == "" ? p.Login : p.Name), "Badge");
        form.Section("帳號");
        var login = form.Box("登入帳號", p?.Login ?? "", required: true, max: 80);
        login.IsReadOnly = p != null;
        var pass = form.Add(p == null ? "初始密碼" : "重設密碼", new PasswordBox { MaxLength = 128 }, required: p == null);
        if (p != null) form.Wide(Note("留空表示保留原密碼；填寫新密碼後員工須於下次登入時變更。"));
        var active = form.Add("帳號狀態", Switch(p?.Active ?? true, "在職啟用"));
        form.Section("員工資料");
        form.Box("姓名", p?.Name ?? "", required: true, max: 40);
        form.Box("員工編號", p?.Number ?? "", required: true, max: 20);
        form.Box("電話", p?.Phone ?? "", max: 30);
        var joined = form.Add("到職日期", new DatePicker { SelectedDate = DateTime.TryParse(p?.Joined, out var j) ? j : DateTime.Today }, required: true);
        form.Section("職務與門市");
        form.Box("職稱", p?.Title ?? "", max: 40);
        var role = form.Add("角色", new ComboBox { ItemsSource = s.Roles.Keys.Where(x => x != "企業老闆").ToList() }, required: true);
        role.SelectedItem = p?.Role ?? "門市銷售員";
        var stores = new ListBox { Height = 132 };
        var preset = StoreOf(scope);
        foreach (var st in Stores)
            stores.Items.Add(new CheckBox { Content = Name(Parent(st.Id)) + " ／ " + st.Name, Tag = st, IsChecked = p?.Stores.Contains(st.Id) ?? st.Id == preset, Margin = new Thickness(2, 3, 2, 3) });
        form.Add("所屬門市", stores, required: true);
        save = () =>
        {
            var chosen = stores.Items.Cast<CheckBox>().Where(c => c.IsChecked == true).Select(c => ((WorkspaceViewModel.Row)c.Tag).Id).ToArray();
            var account = form.V("登入帳號");
            Api.SaveEmployee(new(account, form.V("姓名"), form.V("員工編號"), form.V("電話"), form.V("職稱"),
                (joined.SelectedDate ?? DateTime.Today).ToString("yyyy-MM-dd"), role.SelectedItem as string ?? "", chosen, active.IsChecked == true), pass.Password, p == null);
            pass.Clear();
            Saved((p == null ? "已新增員工 " : "已儲存員工 ") + account, Api.Admin().Find(account)?.Login ?? account);
        };
        if (p != null) disable = () => Confirmed($"停權員工「{(p.Name == "" ? p.Login : p.Name)}」？停權後無法登入，已完成交易保留。", () => { active.IsChecked = false; save(); });
    }
    internal PasswordBox StaffPassword => (PasswordBox)form.Fields.First(f => f.Value is PasswordBox).Value;
    internal ListBox StaffStores => (ListBox)form.Fields["所屬門市"];

    // 角色權限（矩陣）
    readonly Dictionary<string, CheckBox> matrix = [];
    void RoleEditor(RoleRow? r)
    {
        Editor(r == null ? "新增角色" : "角色權限｜" + r.角色, "Shield");
        var owner = r?.Key == "企業老闆";
        form.Section("角色");
        form.Box("角色名稱", r?.角色 ?? "", required: true, max: 40).IsReadOnly = owner;
        form.Wide(Note(owner ? "企業老闆為系統保留角色，擁有全部權限，無法修改。"
            : "以相同名稱儲存即更新；輸入新名稱則另存為新角色。只有已提供對應業務操作的權限才會生效。"));
        form.Section("權限矩陣");
        matrix.Clear();
        var grants = r == null ? [] : s.Roles[r.Key];
        var m = new Grid { Background = Brushes.White };
        var acts = DirectorySettings.Actions; var mods = DirectorySettings.Modules;
        m.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        foreach (var _ in acts) m.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 44 });
        for (int i = 0; i <= mods.Length; i++) m.RowDefinitions.Add(new RowDefinition { Height = new GridLength(i == 0 ? 34 : 30) });
        var headBg = new Border { Background = Ui.B("G.Header"), BorderBrush = Ui.B("B.Ti300"), BorderThickness = new Thickness(0, 0, 0, 1) };
        Grid.SetColumnSpan(headBg, acts.Length + 1); m.Children.Add(headBg);
        m.Children.Add(new TextBlock { Text = "模組", FontWeight = FontWeights.SemiBold, FontSize = 12, Foreground = Ui.B("B.Navy900"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
        for (int c = 0; c < acts.Length; c++)
        {
            var a = acts[c];
            var h = Ui.Btn(a, () => Toggle(mods.Select(x => x + "." + a)), "Btn.Link");
            h.ToolTip = "整欄切換：" + a; h.FontWeight = FontWeights.SemiBold; h.Foreground = Ui.B("B.Navy900"); h.HorizontalAlignment = HorizontalAlignment.Center; h.IsEnabled = !owner;
            Grid.SetColumn(h, c + 1); m.Children.Add(h);
        }
        for (int rI = 0; rI < mods.Length; rI++)
        {
            var mod = mods[rI];
            if (rI % 2 == 1) { var alt = new Border { Background = Ui.B("B.RowAlt") }; Grid.SetRow(alt, rI + 1); Grid.SetColumnSpan(alt, acts.Length + 1); m.Children.Add(alt); }
            var line = new Border { BorderBrush = Ui.B("B.GridLine"), BorderThickness = new Thickness(0, 0, 0, 1) }; Grid.SetRow(line, rI + 1); Grid.SetColumnSpan(line, acts.Length + 1); m.Children.Add(line);
            var rh = Ui.Btn(mod, () => Toggle(acts.Select(x => mod + "." + x)), "Btn.Link");
            rh.ToolTip = "整列切換：" + mod; rh.HorizontalAlignment = HorizontalAlignment.Left; rh.Margin = new Thickness(4, 0, 0, 0); rh.Foreground = Ui.B("B.Ink"); rh.IsEnabled = !owner;
            Grid.SetRow(rh, rI + 1); m.Children.Add(rh);
            for (int c = 0; c < acts.Length; c++)
            {
                var k = mod + "." + acts[c];
                var box = new CheckBox { IsChecked = owner || grants.Contains(k), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsEnabled = !owner, ToolTip = mod + "｜" + acts[c] };
                box.Click += (_, _) => Mark(true);
                matrix[k] = box; Grid.SetRow(box, rI + 1); Grid.SetColumn(box, c + 1); m.Children.Add(box);
            }
        }
        form.Wide(new Border { Child = m, BorderBrush = Ui.B("B.BorderSoft"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), ClipToBounds = true });
        var summary = Note($"已授權 {grants.Length} / {mods.Length * acts.Length} 項。點選欄名或模組名稱可整欄、整列切換。");
        form.Wide(summary);
        if (owner) { save = null; bSave.IsEnabled = false; return; }
        bSave.IsEnabled = true;
        save = () =>
        {
            var name = Policy.Name(form.V("角色名稱"));
            Api.SaveRole(name, matrix.Where(x => x.Value.IsChecked == true).Select(x => x.Key).ToArray());
            Saved("已儲存角色 " + name, name);
        };
    }
    void Toggle(IEnumerable<string> keys)
    {
        var boxes = keys.Select(k => matrix[k]).ToArray();
        var on = boxes.Any(b => b.IsChecked != true);
        foreach (var b in boxes) b.IsChecked = on;
        Mark(true);
    }
    internal IReadOnlyDictionary<string, CheckBox> Matrix => matrix;

    // 品牌設定
    Image logoPreview = new() { Stretch = Stretch.Uniform, MaxHeight = 92 };
    Border loginPreview = new() { CornerRadius = new CornerRadius(4), ClipToBounds = true }, receiptPreview = new();
    void BrandLayout()
    {
        // 中間：上方單位清單＋下方三格預覽
        var g = new Grid();
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 150 });
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.25, GridUnitType.Star), MinHeight = 250 });
        center.Content=null;
        logoPreview=new Image{Stretch=Stretch.Uniform,MaxHeight=92};
        loginPreview=new Border{CornerRadius=new CornerRadius(4),ClipToBounds=true};receiptPreview=new Border();
        g.Children.Add(listCard);
        previews.Orientation = Orientation.Horizontal;
        var cols = new Grid();
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(.8, GridUnitType.Star) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var logoBox = new Border { Background = Ui.B("B.Pearl"), BorderBrush = Ui.B("B.BorderSoft"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Margin = new Thickness(12), Padding = new Thickness(12), Child = logoPreview };
        Place(cols, Ui.Card("LOGO 預覽", logoBox, "Image"), 0);
        loginPreview.Margin = new Thickness(12);
        Place(cols, Ui.Card("登入畫面預覽", loginPreview, "Lock"), 2);
        receiptPreview.Margin = new Thickness(12, 10, 12, 10);
        Place(cols, Ui.Card("單據品牌預覽", new ScrollViewer { Content = receiptPreview, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, "Receipt"), 4);
        Grid.SetRow(cols, 2); g.Children.Add(cols);
        center.Content = g;
        if (scope is { Kind: "company" or "store" }) Select(scope.Id);
        else if (grid.Items.Count > 0) grid.SelectedIndex = 0;
        if (grid.SelectedItem == null) Preview("", "", "", "", "", "");
    }
    void BrandEditor(BrandRow? r)
    {
        Editor(r == null ? "品牌設定" : "品牌設定｜" + r.單位, "Palette");
        if (r == null) { form.Wide(Note("請由中間清單或左側組織樹選取公司或門市。門市未設定時沿用公司品牌；倉庫品牌由門市工作台設定，優先順序為倉庫、門市、公司。")); Preview("", "", "", "", "", ""); return; }
        var d = D(r.Key);
        var isCompany = r.類型 == "公司";
        form.Section("店家識別");
        var brand = form.Box("店家名稱", d.Brand, max: 60);
        var logo = PathField("LOGO 圖片", d.Logo);
        var bg = PathField("登入背景", d.Background);
        form.Section("主題色");
        var hex = new TextBox { Text = d.Accent == "" ? "#0A2744" : d.Accent, MaxLength = 9, FontFamily = Ui.Res<FontFamily>("F.Num") };
        var sw = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        foreach (var (n, h) in Accents)
        {
            var dot = new Button { Width = 30, Height = 30, Margin = new Thickness(0, 0, 8, 6), ToolTip = n, Padding = new Thickness(0), Background = Brush(h), BorderBrush = Ui.B("B.Border"), Content = null };
            dot.Template = SwatchTemplate();
            dot.Click += (_, _) => hex.Text = h;
            sw.Children.Add(dot);
        }
        form.Wide(sw);
        form.Add("色碼", hex);
        form.Section("單據");
        var footer = form.Add("單據頁尾", new TextBox { Text = d.Footer, MaxLength = 120, Style = Ui.S("Input.Multiline"), Height = 54 });
        CheckBox? apply = null;
        if (isCompany) apply = form.Add("登入畫面", new CheckBox { Content = "套用此品牌至本機登入畫面", IsChecked = LoginBrand.Read()?.Source == r.Key, Margin = new Thickness(0, 6, 0, 8) });
        void Refresh() => Preview(brand.Text.Trim() == "" ? r.單位.Split("  /  ")[^1] : brand.Text.Trim(), logo.Text.Trim(), bg.Text.Trim(), hex.Text.Trim(), footer.Text.Trim(), r.Key);
        foreach (var t in new[] { brand, logo, bg, hex, footer }) t.TextChanged += (_, _) => Refresh();
        Refresh();
        save = () =>
        {
            foreach (var path in new[] { logo.Text.Trim(), bg.Text.Trim() }) if (path != "" && Artwork.Load(path) == null) throw new ArgumentException("圖片無法讀取：" + path);
            if (hex.Text.Trim() != "" && Brush(hex.Text.Trim()) == null) throw new ArgumentException("主題色碼格式錯誤，例如 #0A2744");
            var name = units.Single(u => u.Id == r.Key).Name;
            Api.SaveUnit(r.Key, name, D(r.Key) with { Brand = brand.Text.Trim(), Logo = logo.Text.Trim(), Background = bg.Text.Trim(), Accent = hex.Text.Trim(), Footer = footer.Text.Trim() });
            if (apply?.IsChecked == true) LoginBrand.Write(new(r.Key, brand.Text.Trim() == "" ? name : brand.Text.Trim(), logo.Text.Trim(), bg.Text.Trim(), hex.Text.Trim()));
            else if (apply != null && LoginBrand.Read()?.Source == r.Key) LoginBrand.Clear();
            Saved("已儲存品牌設定 " + name, r.Key);
        };
    }
    static ControlTemplate SwatchTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var b = new FrameworkElementFactory(typeof(Border));
        b.SetValue(Border.CornerRadiusProperty, new CornerRadius(15));
        b.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
        b.SetValue(Border.BorderBrushProperty, Brushes.White); b.SetValue(Border.BorderThicknessProperty, new Thickness(2));
        b.SetValue(EffectProperty, new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Opacity = .3 });
        t.VisualTree = b; return t;
    }
    TextBox PathField(string label, string value)
    {
        var box = new TextBox { Text = value, MaxLength = 260 };
        var pick = Ui.Btn("選擇", () =>
        {
            var dlg = new OpenFileDialog { Filter = "圖片|*.png;*.jpg;*.jpeg;*.bmp" };
            if (dlg.ShowDialog(this) == true) box.Text = dlg.FileName;
        }, "Btn.Base", "Image");
        var clear = Ui.Btn("清除", () => box.Text = "", "Btn.Link");
        var line = new DockPanel();
        var right = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 0) };
        right.Children.Add(pick); right.Children.Add(clear);
        DockPanel.SetDock(right, System.Windows.Controls.Dock.Right); line.Children.Add(right);
        form.Add(label, box);
        // 以 DockPanel 包住輸入框與按鈕
        var cell = (Grid)form.Grid; var row = Grid.GetRow(box); var col = Grid.GetColumn(box);
        cell.Children.Remove(box); line.Children.Add(box); box.Margin = new Thickness(0);
        line.Margin = new Thickness(0, 0, 0, 8); Grid.SetRow(line, row); Grid.SetColumn(line, col); cell.Children.Add(line);
        return box;
    }
    void Preview(string name, string logo, string background, string accent, string footer, string id)
    {
        var accentBrush = Brush(accent) ?? Ui.B("B.Navy900");
        var logoImg = Artwork.Load(logo);
        logoPreview.Source = logoImg;
        if (logoImg == null) logoPreview.Source = null;
        // 登入畫面縮圖
        var bgImg = Artwork.Load(background) ?? Artwork.Login();
        var stage = new Grid { Height = 220, Background = Ui.B("B.Navy950") };
        if (bgImg != null) stage.Children.Add(new Image { Source = bgImg, Stretch = Stretch.UniformToFill, Opacity = .85 });
        stage.Children.Add(new Border { Background = new LinearGradientBrush(Color.FromArgb(0, 6, 26, 46), Color.FromArgb(200, 6, 26, 46), 0) });
        var cardIn = new StackPanel { Margin = new Thickness(14) };
        if (logoImg != null) cardIn.Children.Add(new Image { Source = logoImg, Height = 26, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) });
        cardIn.Children.Add(new TextBlock { Text = name == "" ? "OPTIX PRO" : name, FontWeight = FontWeights.SemiBold, FontSize = 13, Foreground = Ui.B("B.Navy900"), TextTrimming = TextTrimming.CharacterEllipsis });
        foreach (var _ in new[] { 0, 1 }) cardIn.Children.Add(new Border { Height = 16, Margin = new Thickness(0, 7, 0, 0), CornerRadius = new CornerRadius(2), BorderBrush = Ui.B("B.Border"), BorderThickness = new Thickness(1), Background = Brushes.White });
        cardIn.Children.Add(new Border { Height = 18, Margin = new Thickness(0, 9, 0, 0), CornerRadius = new CornerRadius(2), Background = accentBrush, Child = new TextBlock { Text = "登入", Foreground = Brushes.White, FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
        stage.Children.Add(new Border { Width = 170, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0), Background = new SolidColorBrush(Color.FromArgb(242, 255, 255, 255)), CornerRadius = new CornerRadius(5), Child = cardIn, Effect = Ui.Res<System.Windows.Media.Effects.Effect>("E.Card") });
        loginPreview.Child = stage;
        // 單據
        var d = id == "" ? new Details() : D(id);
        var company = id == "" ? null : CompanyOf(vm.Rows.SingleOrDefault(x => x.Id == id));
        var cd = company == null ? new Details() : D(company);
        var paper = new StackPanel { Margin = new Thickness(16, 14, 16, 14) };
        if (logoImg != null) paper.Children.Add(new Image { Source = logoImg, Height = 30, Margin = new Thickness(0, 0, 0, 4) });
        paper.Children.Add(new TextBlock { Text = name == "" ? "店家名稱" : name, FontSize = 14, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, Foreground = accentBrush });
        paper.Children.Add(new TextBlock { Text = "銷 貨 明 細", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Ui.B("B.InkSoft"), Margin = new Thickness(0, 2, 0, 6) });
        void Line(string a, string b, bool bold = false)
        {
            var l = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
            var right = new TextBlock { Text = b, FontFamily = Ui.Res<FontFamily>("F.Num"), FontSize = 11, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal };
            DockPanel.SetDock(right, System.Windows.Controls.Dock.Right); l.Children.Add(right);
            l.Children.Add(new TextBlock { Text = a, FontSize = 11, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, Foreground = Ui.B("B.Ink") });
            paper.Children.Add(l);
        }
        void Rule() => paper.Children.Add(new Rectangle { Height = 1, Margin = new Thickness(0, 5, 0, 5), Stroke = Ui.B("B.Ti400"), StrokeDashArray = [3, 2] });
        Line("單號", "SA" + DateTime.Today.ToString("yyyyMMdd") + "0001"); Line("日期", DateTime.Now.ToString("yyyy/MM/dd HH:mm"));
        Rule(); Line("光學鏡框 × 1", "5,800"); Line("非球面鏡片 × 2", "6,400"); Line("會員折扣", "-610"); Rule();
        Line("應收合計", "11,590", true); Rule();
        var addr = d.Address != "" ? d.Address : cd.Address; var tel = d.Phone != "" ? d.Phone : cd.Phone;
        foreach (var t in new[] { cd.Tax == "" ? "" : "統一編號 " + cd.Tax, addr, tel == "" ? "" : "電話 " + tel, footer == "" ? "謝謝光臨" : footer }.Where(t => t != ""))
            paper.Children.Add(new TextBlock { Text = t, FontSize = 10.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Ui.B("B.InkSoft"), Margin = new Thickness(0, 1, 0, 1) });
        receiptPreview.Child = new Border { Background = Brushes.White, BorderBrush = Ui.B("B.Ti300"), BorderThickness = new Thickness(1), MaxWidth = 250, Child = paper, Effect = Ui.Res<System.Windows.Media.Effects.Effect>("E.Card") };
    }

    // 操作紀錄
    void AuditEditor(AuditRow? r)
    {
        Editor("紀錄明細", "History");
        if (r == null)
        {
            var all = Api.History();
            form.Section("統計");
            form.Add("今日異動", new TextBox { Text = all.Count(a => a.時間.Date == DateTime.Today) + " 筆", IsReadOnly = true });
            form.Add("全部紀錄", new TextBox { Text = all.Count + " 筆", IsReadOnly = true });
            form.Add("操作人數", new TextBox { Text = all.Select(a => a.操作者).Distinct().Count() + " 人", IsReadOnly = true });
            form.Wide(Note("選取紀錄可檢視完整異動內容。紀錄由系統寫入，不可修改或刪除。"));
            return;
        }
        form.Section("異動資訊");
        form.Add("時間", new TextBox { Text = r.時間.ToString("yyyy/MM/dd HH:mm:ss"), IsReadOnly = true });
        form.Add("操作人員", new TextBox { Text = r.操作人員, IsReadOnly = true });
        form.Add("功能", new TextBox { Text = r.功能, IsReadOnly = true });
        form.Add("異動內容", new TextBox { Text = r.異動內容, IsReadOnly = true, Style = Ui.S("Input.Multiline"), Height = 96 });
    }
}

/// <summary>本機登入畫面品牌（存於使用者 LocalAppData，不影響資料庫）。</summary>
sealed record LoginBrand(string Source, string Name, string Logo, string Background, string Accent)
{
    static string FilePath => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OptixPro", "login-brand.json");
    public static LoginBrand? Read()
    {
        try { return File.Exists(FilePath) ? System.Text.Json.JsonSerializer.Deserialize<LoginBrand>(File.ReadAllText(FilePath)) : null; } catch { return null; }
    }
    public static void Write(LoginBrand b) { Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath)!); File.WriteAllText(FilePath, System.Text.Json.JsonSerializer.Serialize(b)); }
    public static void Clear() { try { File.Delete(FilePath); } catch { } }
}
