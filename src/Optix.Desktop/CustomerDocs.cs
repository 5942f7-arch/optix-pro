using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Rectangle = System.Windows.Shapes.Rectangle;
using Line = Optix.Core.Line;
using Microsoft.Win32;
using Optix.Core;
using Optix.Storage;

namespace Optix.Desktop;

static class Tables
{
    public static void Prep(DataGrid g)
    {
        g.IsReadOnly = true; g.AutoGenerateColumns = true; g.CanUserSortColumns = true; g.CanUserResizeColumns = true;
        g.AutoGeneratingColumn += (_, e) =>
        {
            // 語意欄寬：電話/編號/日期不截斷，名稱/備註類吃剩餘空間
            e.Column.MinWidth = 96; e.Column.Width = new DataGridLength(1, DataGridLengthUnitType.Star);
            switch (e.PropertyName)
            {
                case "會員": case "電話": case "手機": case "手機電話": case "聯絡電話": case "成員電話":
                    e.Column.MinWidth = 138; e.Column.Width = new DataGridLength(146); break;
                case "單號": case "銷貨單號": case "會員編號":
                    e.Column.MinWidth = 132; e.Column.Width = new DataGridLength(150); break;
                case "日期": case "時間": case "交班時間": case "預定取件": case "最近配鏡日期": case "生日":
                    e.Column.MinWidth = 128; e.Column.Width = new DataGridLength(148); break;
                case "條碼": e.Column.MinWidth = 138; e.Column.Width = new DataGridLength(156); break;
                case "狀態": case "進度": case "方式": case "關係": case "會員等級":
                    e.Column.MinWidth = 84; e.Column.Width = new DataGridLength(96); break;
                case "姓名": case "品名": case "商品": case "備註": case "事項": case "成員姓名":
                    e.Column.MinWidth = 150; break;
            }
            var type = Nullable.GetUnderlyingType(e.PropertyType) ?? e.PropertyType;
            if (e.Column is DataGridTextColumn t)
            {
                if (type == typeof(decimal)) { t.Binding.StringFormat = "N0"; t.ElementStyle = new Style(typeof(TextBlock)) { Setters = { new Setter(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Right) } }; }
                if (type == typeof(DateTime)) t.Binding.StringFormat = "yyyy/MM/dd HH:mm";
            }
        };
    }
    public static string Csv(DataGrid g)
    {
        var names = g.Columns.Select(c => c.Header.ToString()!).ToArray();
        static string Cell(string v) { if (v.TrimStart().Length > 0 && "=+-@".Contains(v.TrimStart()[0])) v = "'" + v; var q = ((char)34).ToString(); return q + v.Replace(q, q + q) + q; }
        var sb = new System.Text.StringBuilder(string.Join(",", names.Select(Cell)) + "\n");
        foreach (var item in g.Items) sb.AppendLine(string.Join(",", names.Select(n => Cell(item.GetType().GetProperty(n)?.GetValue(item)?.ToString() ?? ""))));
        return sb.ToString();
    }
    public static DateTime? Date(string s) => DateTime.TryParse(s, out var d) ? d : null;
    public static string Number(Shop d, Member m) => m.Number != "" ? m.Number : "M" + (d.Members.Values.ToList().IndexOf(m) + 1).ToString("D5");
    public static decimal Spent(Shop d, string phone) => d.Sales.Where(s => s.Phone == phone && !s.Held && !s.Returned).Sum(s => s.Total);
    public static decimal Owed(Shop d, string phone) => d.Sales.Where(s => s.Phone == phone).Sum(d.Due);
    public static DateTime? LastFitting(Shop d, string phone) => d.Sales.Where(s => s.Phone == phone && !s.Held && !s.Returned && s.Prescription != "").Select(s => (DateTime?)s.Date).Max();
}

/// <summary>客戶會員清單：八欄清單、九個工具鈕、搜尋與篩選。</summary>
public sealed class CustomerList : UserControl, IDoc
{
    public record Row(string 會員編號, string 姓名, string 電話, string 生日, string 會員等級, string 最近配鏡日期, decimal 累計消費, decimal 未收尾款, bool 啟用);
    readonly DirectoryDb.ISession session; readonly string warehouse; readonly Shell shell;
    Shop data = new();
    readonly DataGrid grid = new() { AutoGenerateColumns = false, IsReadOnly = true, CanUserSortColumns = true, CanUserResizeColumns = true, SelectionMode = DataGridSelectionMode.Single };
    readonly TextBox search = new() { Width = 240, Style = null };
    readonly ComboBox level = new() { Width = 130, IsEditable = false };
    readonly CheckBox inactive = new() { Content = "含停用", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
    readonly TextBlock summary = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
    readonly TextBlock message = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
    readonly List<Button> buttons = [];
    bool reminders;

    public string DocTitle => "客戶會員";
    public bool Dirty => false;
    internal DataGrid Grid => grid;
    internal IReadOnlyList<Button> Buttons => buttons;
    internal TextBox SearchBox => search;
    internal string Message => message.Text;

    public CustomerList(DirectoryDb.ISession api, string warehouseId, Shell host)
    {
        session = api; warehouse = warehouseId; shell = host;
        if (!api.Can("會員.查詢")) throw new ArgumentException("此角色無查詢權限");
        var root = new DockPanel { Margin = new Thickness(12) }; Content = root;
        // 工具列
        var bar = new WrapPanel { Margin = new Thickness(6, 4, 6, 4) };
        void Tool(string icon, string text, Action act, string? hint = null)
        {
            var b = Ui.Tool(icon, text, () => Try(act), hint); b.Tag = text; bar.Children.Add(b); buttons.Add(b);
        }
        Tool("Plus", "新增", () => shell.OpenCustomer(null), "F2");
        Tool("Edit", "修改", () => shell.OpenCustomer(Selected().電話));
        Tool("Search", "查詢", () => { Apply(); search.Focus(); search.SelectAll(); });
        Tool("Ban", "停用", Toggle);
        Tool("Glasses", "驗光紀錄", () => shell.OpenCustomer(Selected().電話, 1));
        Tool("Layers", "配鏡紀錄", () => shell.OpenCustomer(Selected().電話, 2));
        Tool("Receipt", "消費明細", () => shell.OpenCustomer(Selected().電話, 3));
        Tool("Print", "列印", () => Output(true));
        Tool("Export", "匯出", () => Output(false));
        var filter = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 6, 10, 0) };
        search.Style = Ui.S("Input.Search"); search.Tag = "姓名、電話、會員編號";
        filter.Children.Add(new TextBlock { Text = "關鍵字", Style = Ui.S("Text.Label"), Margin = new Thickness(0, 0, 6, 0) });
        filter.Children.Add(search);
        filter.Children.Add(new TextBlock { Text = "等級", Style = Ui.S("Text.Label"), Margin = new Thickness(14, 0, 6, 0) });
        filter.Children.Add(level); filter.Children.Add(inactive); filter.Children.Add(summary);
        var head = new StackPanel(); head.Children.Add(bar); head.Children.Add(filter);
        var top = new Border { Style = Ui.S("Panel"), Child = head, Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        var foot = new Border { Background = Ui.B("G.Titanium"), Height = 28, Child = message };
        DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);
        // 清單
        Col("會員編號", 108); Col("姓名", 122); Col("電話", 142); Col("生日", 112); Col("會員等級", 108); Col("最近配鏡日期", 134);
        Col("累計消費", 114, true); Col("未收尾款", 114, true);
        grid.LoadingRow += (_, e) => { if (e.Row.Item is Row { 啟用: false }) e.Row.Foreground = Ui.B("B.DisabledText"); };
        grid.MouseDoubleClick += (_, e) => { if (e.OriginalSource is DependencyObject o && FindRow(o) != null) Open(); };
        grid.SelectionChanged += (_, _) => Describe();
        grid.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && grid.SelectedItem != null) { e.Handled = true; Open(); } };
        level.SelectionChanged += (_, _) => { if (IsLoaded) Apply(); };
        inactive.Click += (_, _) => Apply();
        var card = new Border { Style = Ui.S("Panel"), Child = grid, Padding = new Thickness(10) };
        root.Children.Add(card);
        PreviewKeyDown += Keys;
        Reload();
    }
    static DataGridRow? FindRow(DependencyObject o) { while (o != null && o is not DataGridRow) o = VisualTreeHelper.GetParent(o); return o as DataGridRow; }
    void Col(string name, double width, bool right = false)
    {
        var c = new DataGridTextColumn { Header = name, Binding = new System.Windows.Data.Binding(name) { StringFormat = right ? "N0" : null }, Width = new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = width };
        if (right) c.ElementStyle = new Style(typeof(TextBlock)) { Setters = { new Setter(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Right), new Setter(TextBlock.FontFamilyProperty, Ui.Res<FontFamily>("F.Num")) } };
        grid.Columns.Add(c);
    }
    void Try(Action a)
    {
        message.Text = "";
        try { a(); }
        catch (UnauthorizedAccessException ex) { Ui.Alert(Window.GetWindow(this), ex.Message); }
        catch (Exception ex) { message.Text = ex.Message; message.Foreground = Ui.B("B.Danger"); }
    }
    Row Selected() => grid.SelectedItem as Row ?? throw new ArgumentException("請先選擇客戶");
    void Open() => Try(() => shell.OpenCustomer(Selected().電話));
    void Keys(object s, KeyEventArgs e)
    {
        if (e.Key == Key.F2) { e.Handled = true; Try(() => shell.OpenCustomer(null)); return; }
        if (e.Key != Key.Enter || e.OriginalSource is Button) return;
        if (search.IsKeyboardFocusWithin || level.IsKeyboardFocusWithin || inactive.IsKeyboardFocusWithin)
        {
            e.Handled = true;
            if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && search.IsKeyboardFocusWithin) Apply();
            KeyFlow.Move([search, level, inactive], Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        }
    }
    internal void OnlyReminders() { reminders = true; Apply(); Try(() => message.Text = "僅顯示需要回訪的客戶（按「查詢」鈕可重設）"); }
    public void Reload() { data = session.ShopData(warehouse); var keep = level.SelectedItem as string; level.ItemsSource = new[] { "全部" }.Concat(data.Members.Values.Select(m => m.Level).Where(x => x != "").Distinct().OrderBy(x => x)).ToArray(); level.SelectedItem = keep ?? "全部"; if (level.SelectedIndex < 0) level.SelectedIndex = 0; Apply(); }
    void Apply()
    {
        var key = search.Text.Trim(); var lv = level.SelectedItem as string ?? "全部";
        var soon = DateTime.Today.AddDays(7);
        var rows = data.Members.Values.Where(m => (inactive.IsChecked == true || m.Active)
                && (key == "" || (m.Name + m.Phone + Tables.Number(data, m)).Contains(key, StringComparison.OrdinalIgnoreCase))
                && (lv == "全部" || m.Level == lv)
                && (!reminders || (Tables.Date(m.Follow) is { } f && f <= soon) || data.Reminders.Any(r => r.Phone == m.Phone && !r.Done && r.Due <= soon)))
            .Select(m =>
            {
                var last = Tables.LastFitting(data, m.Phone);
                return new Row(Tables.Number(data, m), m.Name, m.Phone, m.Birthday, m.Level, last?.ToString("yyyy/MM/dd") ?? "—", Tables.Spent(data, m.Phone), Tables.Owed(data, m.Phone), m.Active);
            }).ToArray();
        var sel = (grid.SelectedItem as Row)?.電話;
        grid.ItemsSource = rows;
        if (sel != null) grid.SelectedItem = rows.FirstOrDefault(r => r.電話 == sel);
        reminders = reminders && key == "" && lv == "全部" ? reminders : false;
        summary.Text = $"共 {rows.Length} 位　累計消費 {rows.Sum(r => r.累計消費):N0}　未收尾款 {rows.Sum(r => r.未收尾款):N0}";
        Describe();
    }
    void Describe()
    {
        if (grid.SelectedItem is Row r) message.Text = $"已選 {r.姓名}　{r.電話}　{r.會員等級}　雙擊或按 Enter 開啟客戶資料";
    }
    void Toggle()
    {
        var r = Selected();
        if (!Ui.Confirm(Window.GetWindow(this), (r.啟用 ? "停用" : "啟用") + "客戶 " + r.姓名 + "？\n（停用不會刪除任何歷史資料）")) return;
        session.ShopData(warehouse, session.ShopData(warehouse).Revision, (d, _) => d.Members[r.電話] = d.Members[r.電話] with { Active = !r.啟用 });
        shell.Changed(null); Reload();
        message.Text = r.啟用 ? "已停用" : "已啟用";
    }
    internal void Output(bool print)
    {
        data = session.ShopData(warehouse);
        session.Output(warehouse, DirectorySettings.Modules[2], print ? "列印" : "匯出", data.Revision);
        if (print) { DocPrint.PrintSized(grid, "客戶資料", Window.GetWindow(this)); return; }
        var dlg = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "客戶會員.csv" };
        if (dlg.ShowDialog() != true) return;
        session.Output(warehouse, DirectorySettings.Modules[2], "匯出", data.Revision);
        File.WriteAllText(dlg.FileName, Tables.Csv(grid), new System.Text.UTF8Encoding(true));
    }
}

/// <summary>專業客戶資料視窗：八個分頁。</summary>
public sealed class CustomerCard : UserControl, IDoc
{
    readonly DirectoryDb.ISession session; readonly string warehouse; readonly Shell shell;
    string? phone; Shop data = new();
    bool dirty;
    readonly TabControl tabs = new();
    readonly TextBlock title = new() { FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Ui.B("B.Navy900") };
    readonly TextBlock sub = new() { Foreground = Ui.B("B.InkSoft") };
    readonly TextBlock initial = new() { FontSize = 22, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.Bold };
    readonly TextBlock message = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
    readonly StackPanel chips = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    readonly Dictionary<TabItem, List<Control>> flow = [];
    readonly Dictionary<TabItem, Action> save = [];
    readonly string[] heads = ["基本資料", "驗光歷史", "配鏡紀錄", "消費紀錄", "家庭成員", "訂金尾款", "保固售後", "回訪提醒"];
    // 基本資料
    readonly TextBox number = new() { IsReadOnly = true }, name = new() { MaxLength = 40 }, tel = new() { MaxLength = 20 }, family = new() { MaxLength = 80 }, notes = new() { MaxLength = 200 };
    readonly DatePicker birth = new(), follow = new();
    readonly ComboBox level = new() { IsEditable = true };
    readonly CheckBox active = new() { Content = "啟用中", IsChecked = true };
    // 清單
    readonly DataGrid exams = new(), fittings = new(), sales = new(), relatives = new(), deposits = new(), payments = new(), services = new(), remind = new();
    Relative[] relItems = []; Service[] svcItems = []; Reminder[] remItems = [];
    readonly Dictionary<string, Control> inputs = [];

    public string DocTitle => phone == null ? "新增客戶" : "客戶 " + (data.Members.TryGetValue(phone, out var m) ? m.Name : phone);
    public bool Dirty => dirty;
    internal IReadOnlyList<TabItem> Pages => tabs.Items.Cast<TabItem>().ToArray();
    internal TabControl Tabs => tabs;
    internal Dictionary<string, Control> Inputs => inputs;
    internal string Message => message.Text;
    internal string? Phone => phone;
    internal DataGrid Exams => exams; internal DataGrid Fittings => fittings; internal DataGrid Sales => sales; internal DataGrid Relatives => relatives;
    internal DataGrid Deposits => deposits; internal DataGrid Services => services; internal DataGrid Reminders => remind;
    internal void SaveActive() { if (tabs.SelectedItem is TabItem t && save.TryGetValue(t, out var a)) Try(a); }

    public CustomerCard(DirectoryDb.ISession api, string warehouseId, Shell host, string? existing)
    {
        session = api; warehouse = warehouseId; shell = host; phone = existing;
        data = session.ShopData(warehouse);
        if (existing != null && !data.Members.ContainsKey(existing)) throw new ArgumentException("查無此客戶");
        var root = new DockPanel { Margin = new Thickness(12) }; Content = root;
        // 標頭
        var head = new DockPanel { Margin = new Thickness(4, 2, 4, 10) };
        var avatar = new Grid { Width = 52, Height = 52, Margin = new Thickness(0, 0, 14, 0) };
        avatar.Children.Add(new Border { CornerRadius = new CornerRadius(26), Background = Ui.B("G.Navy"), BorderBrush = Ui.B("B.Gold500"), BorderThickness = new Thickness(2) });
        avatar.Children.Add(initial); head.Children.Add(avatar);
        DockPanel.SetDock(chips, Dock.Right); head.Children.Add(chips);
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; lines.Children.Add(title); lines.Children.Add(sub);
        head.Children.Add(lines);
        DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);
        var foot = new Border { Background = Ui.B("G.Titanium"), Height = 28, Child = message };
        DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);
        foreach (var h in heads) tabs.Items.Add(new TabItem { Header = h });
        root.Children.Add(tabs);
        BuildBasic(); BuildExams(); BuildFittings(); BuildSales(); BuildRelatives(); BuildDeposits(); BuildServices(); BuildReminders();
        foreach (var g in new[] { exams, fittings, sales, relatives, deposits, payments, services, remind }) Tables.Prep(g);
        level.ItemsSource = new[] { "一般會員", "銀卡會員", "金卡會員", "白金會員", "VIP" };
        AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((s, e) => { if (e.OriginalSource is Control c && c.IsKeyboardFocusWithin && tabs.SelectedIndex == 0) dirty = true; }));
        birth.SelectedDateChanged += (_, _) => { if (birth.IsKeyboardFocusWithin) dirty = true; };
        follow.SelectedDateChanged += (_, _) => { if (follow.IsKeyboardFocusWithin) dirty = true; };
        active.Click += (_, _) => dirty = true;
        PreviewKeyDown += Keys;
        Load(); Refresh();
    }
    public void Reload() { if (!dirty) { data = session.ShopData(warehouse); Load(); } Refresh(); }
    internal void PrintCard() => DocPrint.PrintSized(this, "客戶資料", Window.GetWindow(this));
    internal void ShowTab(int i) { if (i > 0 && phone == null) i = 0; tabs.SelectedIndex = i; }
    void Try(Action a)
    {
        message.Text = "";
        try { a(); }
        catch (UnauthorizedAccessException ex) { Ui.Alert(Window.GetWindow(this), ex.Message); }
        catch (Exception ex) { message.Text = ex.Message; message.Foreground = Ui.B("B.Danger"); }
    }
    void Write(Action<Shop, string> act)
    {
        session.ShopData(warehouse, session.ShopData(warehouse).Revision, act);
        data = session.ShopData(warehouse); Refresh(); shell.Changed(this);
    }
    void Keys(object s, KeyEventArgs e)
    {
        var k = e.Key == Key.System ? e.SystemKey : e.Key;
        if (k == Key.Enter)
        {
            if (e.OriginalSource is Button || e.OriginalSource is DataGridCell || e.OriginalSource is DataGrid) return;
            if (tabs.SelectedItem is TabItem t && flow.TryGetValue(t, out var list)) { e.Handled = true; KeyFlow.Move(list, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)); }
        }
        else if (k == Key.F9) { e.Handled = true; SaveActive(); }
        else if (k == Key.F10) { e.Handled = true; Try(PrintCard); }
        else if (k == Key.F2) { e.Handled = true; Try(() => shell.OpenCustomer(null)); }
    }

    // ───────── 版面工具 ─────────
    TabItem Page(int i) => (TabItem)tabs.Items[i]!;
    static DockPanel Split(UIElement form, UIElement list)
    {
        var p = new DockPanel { Margin = new Thickness(8) };
        DockPanel.SetDock(form, Dock.Bottom); p.Children.Add(form); p.Children.Add(list); return p;
    }
    FrameworkElement Bar(TabItem t, params (string Icon, string Text, Action Act, bool Primary)[] items)
    {
        var w = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (var (icon, text, act, primary) in items)
        {
            var b = primary ? Ui.Btn(text, () => Try(act), "Btn.Primary", icon) : Ui.Tool(icon, text, () => Try(act));
            b.Tag = text; b.Margin = new Thickness(0, 0, 6, 0); w.Children.Add(b);
        }
        return w;
    }
    FrameworkElement Bar(TabItem t, params (string Icon, string Text, Action Act)[] items) => Bar(t, items.Select(x => (x.Icon, x.Text, x.Act, false)).ToArray());
    FormGrid Form(TabItem t, int cols = 2, double label = 84) { var f = new FormGrid(cols, label); flow[t] = f.Order; return f; }
    TextBox Box(FormGrid f, string label, int span = 1, bool required = false) { var b = f.Box(label, "", span, required); inputs[label] = b; return b; }
    DatePicker Pick(FormGrid f, string label, DatePicker p, int span = 1) { f.Add(label, p, span); inputs[label] = p; return p; }
    ComboBox Combo(FormGrid f, string label, IEnumerable<string> items, int span = 1) { var c = new ComboBox { IsEditable = true, ItemsSource = items.ToArray() }; f.Add(label, c, span); inputs[label] = c; return c; }
    FrameworkElement Wrap(DataGrid g) { var b = new Border { Style = Ui.S("Panel"), Child = g, Padding = new Thickness(8) }; return b; }

    void BuildBasic()
    {
        var t = Page(0); var f = Form(t, 2, 90);
        f.Section("會員資料");
        f.Add("會員編號", number); inputs["會員編號"] = number;
        f.Add("會員等級", level); inputs["會員等級"] = level;
        f.Add("姓名", name, 1, true); inputs["姓名"] = name;
        f.Add("手機電話", tel, 1, true); inputs["手機電話"] = tel;
        Pick(f, "生日", birth); Pick(f, "回訪日期", follow);
        f.Add("家庭備註", family, 2); inputs["家庭備註"] = family;
        f.Add("備註", notes, 2); inputs["備註"] = notes;
        f.Add("狀態", active, 1);
        var holder = new StackPanel { Margin = new Thickness(12) };
        holder.Children.Add(f.Grid);
        holder.Children.Add(Bar(t, ("Save", "儲存  F9", SaveBasic, true), ("Plus", "新增客戶  F2", () => shell.OpenCustomer(null), false), ("Print", "列印預覽  F10", PrintCard, false))); 
        t.Content = new ScrollViewer { Content = holder, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        save[t] = SaveBasic;
    }
    void SaveBasic()
    {
        var p = tel.Text.Trim(); var n = name.Text.Trim();
        if (n == "") throw new ArgumentException("請填寫姓名");
        if (p == "") throw new ArgumentException("請填寫手機電話");
        var isNew = phone == null;
        Write((d, _) =>
        {
            if (isNew && d.Members.ContainsKey(p)) throw new ArgumentException("此電話已建立會員");
            d.Members.TryGetValue(phone ?? p, out var old);
            var no = old?.Number is { Length: > 0 } x ? x : Next(d);
            d.Members[phone ?? p] = new Member(phone ?? p, n, level.Text.Trim(), family.Text.Trim(), follow.SelectedDate?.ToString("yyyy-MM-dd") ?? "", no, birth.SelectedDate?.ToString("yyyy-MM-dd") ?? "", active.IsChecked == true, notes.Text.Trim());
        });
        phone ??= p; dirty = false;
        shell.Rename(this, "客戶 " + n, phone);
        Load(); message.Text = "已儲存客戶資料"; message.Foreground = Ui.B("B.Navy700");
    }
    static string Next(Shop d) { for (int i = d.Members.Count + 1; ; i++) { var s = "M" + i.ToString("D5"); if (!d.Members.Values.Any(m => m.Number == s)) return s; } }

    void BuildExams()
    {
        var t = Page(1);
        t.Content = Split(Bar(t, ("Plus", "新增驗光", () => shell.Open(3, d => d.Preset("會員電話", Need()), true)), ("Pos", "開啟驗光作業", () => shell.Open(3, d => d.Preset("會員電話", Need())))), Wrap(exams));
    }
    void BuildFittings()
    {
        var t = Page(2);
        t.Content = Split(Bar(t, ("Layers", "新增配鏡訂單", () => shell.Open(3, d => d.Preset("會員電話", Need()), true, "配鏡訂單")), ("Hand", "加工取件", () => shell.Open(10))), Wrap(fittings));
    }
    void BuildSales()
    {
        var t = Page(3);
        t.Content = Split(Bar(t, ("Pos", "新增銷售", () => shell.Open(1, d => d.Seed(Need(), [], "", ""), true)), ("Receipt", "銷貨單作業", () => shell.Open(7, d => d.Orders(false, Need())))), Wrap(sales));
    }
    void BuildRelatives()
    {
        var t = Page(4); var f = Form(t, 2, 76);
        f.Section("新增家庭成員");
        Box(f, "成員姓名"); Combo(f, "關係", ["配偶", "父母", "子女", "兄弟姊妹", "其他"]); Box(f, "成員電話"); Box(f, "成員備註");
        var bar = Bar(t, ("Plus", "新增成員", AddRelative, true), ("Trash", "刪除選取", DelRelative, false));
        var form = new StackPanel { Margin = new Thickness(0, 8, 0, 0) }; form.Children.Add(f.Grid); form.Children.Add(bar);
        t.Content = Split(form, Wrap(relatives)); save[t] = AddRelative;
    }
    void AddRelative()
    {
        var p = Need(); var n = ((TextBox)inputs["成員姓名"]).Text.Trim();
        if (n == "") throw new ArgumentException("請填寫成員姓名");
        var rel = ((ComboBox)inputs["關係"]).Text.Trim(); var c = ((TextBox)inputs["成員電話"]).Text.Trim(); var note = ((TextBox)inputs["成員備註"]).Text.Trim();
        Write((d, _) => d.Relatives.Add(new Relative(p, n, rel, c, note)));
        foreach (var k in new[] { "成員姓名", "成員電話", "成員備註" }) ((TextBox)inputs[k]).Clear();
        ((ComboBox)inputs["關係"]).Text = ""; ((TextBox)inputs["成員姓名"]).Focus();
    }
    void DelRelative()
    {
        var i = relatives.SelectedIndex; if (i < 0) throw new ArgumentException("請先選取成員");
        var item = relItems[i];
        Write((d, _) => d.Relatives.Remove(item));
    }
    void BuildDeposits()
    {
        var t = Page(5);
        var stack = new DockPanel { Margin = new Thickness(8) };
        var bar = Bar(t, ("Cash", "收款 / 退款作業", () => shell.Open(7, d => d.Orders(false, Need())), true), ("Receipt", "只看未清", () => shell.Open(7, d => d.Orders(true, Need())), false));
        DockPanel.SetDock(bar, Dock.Bottom); stack.Children.Add(bar);
        var cap = new TextBlock { Text = "收款紀錄（訂金、分期款、退款）", Style = Ui.S("Text.Label"), Margin = new Thickness(2, 8, 0, 4) };
        var pay = Wrap(payments); pay.SetValue(FrameworkElement.HeightProperty, 190d);
        var lower = new DockPanel(); DockPanel.SetDock(pay, Dock.Bottom); DockPanel.SetDock(cap, Dock.Bottom);
        lower.Children.Add(pay); lower.Children.Add(cap); lower.Children.Add(Wrap(deposits));
        stack.Children.Add(lower); t.Content = stack;
    }
    void BuildServices()
    {
        var t = Page(6); var f = Form(t, 2, 76);
        f.Section("新增售後紀錄");
        Box(f, "售後項目"); Combo(f, "類別", ["保固", "維修", "調整", "退換"]); Pick(f, "保固至", new DatePicker()); Box(f, "售後備註");
        var bar = Bar(t, ("Plus", "新增售後", AddService, true), ("Check", "標記完成 / 重啟", ToggleService, false), ("Glasses", "以最近配鏡建立一年保固", AutoWarranty, false));
        var form = new StackPanel { Margin = new Thickness(0, 8, 0, 0) }; form.Children.Add(f.Grid); form.Children.Add(bar);
        t.Content = Split(form, Wrap(services)); save[t] = AddService;
    }
    void AddService()
    {
        var p = Need(); var item = ((TextBox)inputs["售後項目"]).Text.Trim();
        if (item == "") throw new ArgumentException("請填寫售後項目");
        var kind = ((ComboBox)inputs["類別"]).Text.Trim(); var until = ((DatePicker)inputs["保固至"]).SelectedDate ?? DateTime.Today; var note = ((TextBox)inputs["售後備註"]).Text.Trim();
        Write((d, _) => d.Services.Add(new Service(p, item, kind == "" ? "保固" : kind, DateTime.Now, until, note)));
        ((TextBox)inputs["售後項目"]).Clear(); ((TextBox)inputs["售後備註"]).Clear();
    }
    void ToggleService()
    {
        var i = services.SelectedIndex; if (i < 0) throw new ArgumentException("請先選取售後紀錄");
        var s = svcItems[i];
        Write((d, _) => { var k = d.Services.IndexOf(s); if (k >= 0) d.Services[k] = s with { Done = !s.Done }; });
    }
    void AutoWarranty()
    {
        var p = Need(); var last = data.Sales.Where(s => s.Phone == p && !s.Held && !s.Returned && s.Prescription != "").OrderBy(s => s.Date).LastOrDefault() ?? throw new ArgumentException("尚無配鏡紀錄");
        if (data.Services.Any(s => s.Phone == p && s.Note == "單號 " + last.Number)) throw new ArgumentException("此配鏡單已建立保固");
        Write((d, _) => d.Services.Add(new Service(p, "配鏡保固", "保固", DateTime.Now, last.Date.AddYears(1), "單號 " + last.Number)));
    }
    void BuildReminders()
    {
        var t = Page(7); var f = Form(t, 2, 76);
        f.Section("新增回訪提醒");
        Box(f, "回訪主旨", 2); Pick(f, "到期日", new DatePicker { SelectedDate = DateTime.Today.AddDays(7) }); Box(f, "回訪備註");
        var bar = Bar(t, ("Plus", "新增提醒", AddReminder, true), ("Check", "標記完成 / 重啟", ToggleReminder, false), ("Trash", "刪除選取", DelReminder, false));
        var form = new StackPanel { Margin = new Thickness(0, 8, 0, 0) }; form.Children.Add(f.Grid); form.Children.Add(bar);
        t.Content = Split(form, Wrap(remind)); save[t] = AddReminder;
    }
    void AddReminder()
    {
        var p = Need(); var s = ((TextBox)inputs["回訪主旨"]).Text.Trim();
        if (s == "") throw new ArgumentException("請填寫回訪主旨");
        var due = ((DatePicker)inputs["到期日"]).SelectedDate ?? throw new ArgumentException("請選擇到期日"); var note = ((TextBox)inputs["回訪備註"]).Text.Trim();
        Write((d, _) => d.Reminders.Add(new Reminder(p, s, due, note)));
        ((TextBox)inputs["回訪主旨"]).Clear(); ((TextBox)inputs["回訪備註"]).Clear();
    }
    void ToggleReminder()
    {
        var i = remind.SelectedIndex; if (i < 0) throw new ArgumentException("請先選取提醒");
        var r = remItems[i];
        Write((d, _) => { var k = d.Reminders.IndexOf(r); if (k >= 0) d.Reminders[k] = r with { Done = !r.Done }; });
    }
    void DelReminder()
    {
        var i = remind.SelectedIndex; if (i < 0) throw new ArgumentException("請先選取提醒");
        var r = remItems[i]; Write((d, _) => d.Reminders.Remove(r));
    }
    string Need() => phone ?? throw new ArgumentException("請先儲存客戶基本資料");

    // ───────── 載入 ─────────
    void Load()
    {
        if (phone != null && data.Members.TryGetValue(phone, out var m))
        {
            number.Text = Tables.Number(data, m); name.Text = m.Name; tel.Text = m.Phone; tel.IsReadOnly = true; level.Text = m.Level;
            family.Text = m.Family; notes.Text = m.Notes; active.IsChecked = m.Active;
            birth.SelectedDate = Tables.Date(m.Birthday); follow.SelectedDate = Tables.Date(m.Follow);
        }
        else { number.Text = "儲存後自動編號"; if (level.Text == "") level.Text = "一般會員"; }
        dirty = false;
    }
    void Refresh()
    {
        for (int i = 1; i < heads.Length; i++) Page(i).IsEnabled = phone != null;
        var nm = phone != null && data.Members.TryGetValue(phone, out var m) ? m : null;
        title.Text = nm?.Name ?? "新增客戶"; initial.Text = nm == null ? "＋" : nm.Name.Length > 0 ? nm.Name[..1] : "?";
        sub.Text = nm == null ? "請填寫基本資料後按 F9 儲存，其他分頁會在儲存後開放" : $"{Tables.Number(data, nm)}　｜　{nm.Phone}　｜　{nm.Level}" + (nm.Active ? "" : "　｜　已停用");
        chips.Children.Clear();
        if (phone != null)
        {
            Chip("累計消費", Tables.Spent(data, phone).ToString("N0"), false);
            Chip("未收尾款", Tables.Owed(data, phone).ToString("N0"), Tables.Owed(data, phone) > 0);
            Chip("最近配鏡", Tables.LastFitting(data, phone)?.ToString("yyyy/MM/dd") ?? "—", false);
        }
        if (phone == null) return;
        var p = phone;
        exams.ItemsSource = data.Exams.Where(x => x.Phone == p).OrderByDescending(x => x.Date).Select(x => new { 日期 = x.Date, 右眼 = x.Right, 左眼 = x.Left, 鏡框 = x.Frame, 鏡片 = x.Lens }).ToArray();
        var mine = data.Sales.Where(s => s.Phone == p).OrderByDescending(s => s.Date).ToArray();
        string Items(Sale s) => string.Join("、", s.Lines.Select(l => (data.Products.TryGetValue(l.Code, out var pr) ? pr.Name : l.Code) + "×" + l.Qty));
        fittings.ItemsSource = mine.Where(s => s.Prescription != "").Select(s => new { 單號 = s.Number, 日期 = s.Date, 處方 = s.Prescription, 商品 = Items(s), 總額 = s.Total, 尾款 = data.Due(s) }).ToArray();
        sales.ItemsSource = mine.Select(s => new { 單號 = s.Number, 狀態 = s.Held ? "掛單" : s.Returned ? "已退" : data.Due(s) > 0 ? "未清" : "已清", 日期 = s.Date, 總額 = s.Total, 已收 = data.Paid(s.Number), 尾款 = data.Due(s), 商品 = Items(s), 員工 = s.Clerk }).ToArray();
        deposits.ItemsSource = mine.Where(s => !s.Held && !s.Returned).Select(s => new { 單號 = s.Number, 日期 = s.Date, 總額 = s.Total, 已收訂金 = data.Paid(s.Number), 尾款 = data.Due(s), 狀態 = data.Due(s) > 0 ? "待收尾款" : "已結清" }).ToArray();
        var nums = mine.Select(s => s.Number).ToHashSet();
        payments.ItemsSource = data.Payments.Where(x => nums.Contains(x.Number)).OrderByDescending(x => x.Date).Select(x => new { 時間 = x.Date, 單號 = x.Number, 收退金額 = x.Amount, 方式 = x.Method, 員工 = x.Clerk }).ToArray();
        relItems = data.Relatives.Where(x => x.Phone == p).ToArray();
        relatives.ItemsSource = relItems.Select(x => new { 姓名 = x.Name, 關係 = x.Relation, 聯絡電話 = x.Contact, 備註 = x.Note }).ToArray();
        svcItems = data.Services.Where(x => x.Phone == p).OrderByDescending(x => x.Date).ToArray();
        services.ItemsSource = svcItems.Select(x => new { 項目 = x.Item, 類別 = x.Kind, 建立日期 = x.Date, 保固至 = x.Until.ToString("yyyy/MM/dd"), 備註 = x.Note, 狀態 = x.Done ? "已完成" : x.Until < DateTime.Today ? "已過期" : "有效" }).ToArray();
        remItems = data.Reminders.Where(x => x.Phone == p).OrderBy(x => x.Due).ToArray();
        remind.ItemsSource = remItems.Select(x => new { 主旨 = x.Subject, 到期日 = x.Due.ToString("yyyy/MM/dd"), 備註 = x.Note, 狀態 = x.Done ? "已完成" : x.Due < DateTime.Today ? "已逾期" : "待回訪" }).ToArray();
    }
    void Chip(string label, string value, bool warn)
    {
        var s = new StackPanel { Margin = new Thickness(18, 0, 0, 0) };
        s.Children.Add(new TextBlock { Text = label, Style = Ui.S("Text.Caption") });
        s.Children.Add(new TextBlock { Text = value, Style = Ui.S("Text.Number"), FontSize = 18, Foreground = Ui.B(warn ? "B.Danger" : "B.Navy900") });
        chips.Children.Add(s);
    }
}
