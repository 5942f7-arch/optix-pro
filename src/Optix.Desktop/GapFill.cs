using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;
using Optix.Core;
using Optix.Storage;

namespace Optix.Desktop;

/// <summary>補齊眼鏡 ERP 缺口：盤點、條碼標籤、備份還原、電子發票（待串接）、進階報表、回訪名單。</summary>
public static class GapFill
{
    static Window Win(string title, UIElement content, Window? owner, double w = 900, double h = 640)
    {
        var win = new Window { Title = title, Width = w, Height = h, WindowStartupLocation = WindowStartupLocation.CenterScreen, Owner = owner };
        var root = new DockPanel { Margin = new Thickness(16) };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        var close = Ui.Btn("✕ 關閉", () => win.Close(), "Btn.Primary", "Check");
        close.Height = 42; close.MinWidth = 110; bar.Children.Add(close);
        DockPanel.SetDock(bar, Dock.Bottom); root.Children.Add(bar);
        root.Children.Add(content); win.Content = root;
        win.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) win.Close(); };
        return win;
    }
    static TextBlock Head(string t) => new() { Text = t, FontSize = 20, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) };
    static TextBlock Note(string t) => new() { Text = t, TextWrapping = TextWrapping.Wrap, Opacity = .75, Margin = new Thickness(0, 0, 0, 12) };
    static DataGrid Grid() => new() { AutoGenerateColumns = true, IsReadOnly = true, MinHeight = 300 };
    static Button Act(string text, Action a) { var b = Ui.Btn(text, () => { try { a(); } catch (Exception ex) { MessageBox.Show(ex.Message); } }, "Btn.Primary", "Check"); b.Height = 42; b.Margin = new Thickness(0, 0, 10, 0); return b; }
    static StackPanel Row(params UIElement[] items) { var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) }; foreach (var i in items) p.Children.Add(i); return p; }
    static TextBox Box(string v = "", double w = 140) => new() { Text = v, Width = w, Height = 38, Margin = new Thickness(0, 0, 10, 0), VerticalContentAlignment = VerticalAlignment.Center };
    static TextBlock Lab(string t) => new() { Text = t, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };

    // ---------- 盤點 ----------
    public static void Stocktake(DirectoryDb.ISession session, string warehouse, Window? owner, Action? done)
    {
        var panel = new DockPanel();
        var top = new StackPanel();
        top.Children.Add(Head("庫存盤點"));
        top.Children.Add(Note("選商品、輸入實際盤點數量，按「盤點調整」會以差異異動調整庫存（來源：盤點調整），不會刪除原異動紀錄。"));
        var grid = Grid(); string? code = null;
        var actual = Box("", 110); var info = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        void Load()
        {
            var d = session.ShopData(warehouse);
            grid.ItemsSource = d.Products.Values.OrderBy(p => p.Code).Select(p => new { 條碼 = p.Code, 品名 = p.Name, 分類 = p.Category, 系統庫存 = d.Stock(p.Code), 安全量 = p.Minimum }).ToArray();
        }
        grid.SelectionChanged += (_, _) => { if (grid.SelectedItem != null) { code = (string)grid.SelectedItem.GetType().GetProperty("條碼")!.GetValue(grid.SelectedItem)!; actual.Text = grid.SelectedItem.GetType().GetProperty("系統庫存")!.GetValue(grid.SelectedItem)!.ToString(); info.Text = "已選 " + code; } };
        top.Children.Add(Row(Lab("實際數量"), actual, Act("盤點調整", () =>
        {
            if (code == null) throw new ArgumentException("請先選商品");
            if (!int.TryParse(actual.Text, out var qty) || qty < 0) throw new ArgumentException("實際數量錯誤");
            int diff = 0;
            session.ShopData(warehouse, session.ShopData(warehouse).Revision, (d, user) =>
            {
                diff = qty - d.Stock(code);
                if (diff != 0) d.Moves.Add(new Movement(code, diff, d.CostOf(code), "盤點調整", user, DateTime.Now));
            });
            info.Text = diff == 0 ? "數量相符，無需調整" : $"已調整 {diff:+#;-#;0}，目前庫存 {qty}";
            Load(); done?.Invoke();
        }), info));
        DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top); panel.Children.Add(grid);
        Load(); Win("庫存盤點", panel, owner).ShowDialog();
    }

    // ---------- 條碼標籤 ----------
    static readonly Dictionary<char, string> Code39 = new()
    {
        ['0'] = "nnnwwnwnn", ['1'] = "wnnwnnnnw", ['2'] = "nnwwnnnnw", ['3'] = "wnwwnnnnn", ['4'] = "nnnwwnnnw",
        ['5'] = "wnnwwnnnn", ['6'] = "nnwwwnnnn", ['7'] = "nnnwnnwnw", ['8'] = "wnnwnnwnn", ['9'] = "nnwwnnwnn",
        ['A'] = "wnnnnwnnw", ['B'] = "nnwnnwnnw", ['C'] = "wnwnnwnnn", ['D'] = "nnnnwwnnw", ['E'] = "wnnnwwnnn",
        ['F'] = "nnwnwwnnn", ['G'] = "nnnnnwwnw", ['H'] = "wnnnnwwnn", ['I'] = "nnwnnwwnn", ['J'] = "nnnnwwwnn",
        ['K'] = "wnnnnnnww", ['L'] = "nnwnnnnww", ['M'] = "wnwnnnnwn", ['N'] = "nnnnwnnww", ['O'] = "wnnnwnnwn",
        ['P'] = "nnwnwnnwn", ['Q'] = "nnnnnnwww", ['R'] = "wnnnnnwwn", ['S'] = "nnwnnnwwn", ['T'] = "nnnnwnwwn",
        ['U'] = "wwnnnnnnw", ['V'] = "nwwnnnnnw", ['W'] = "wwwnnnnnn", ['X'] = "nwnnwnnnw", ['Y'] = "wwnnwnnnn",
        ['Z'] = "nwwnwnnnn", ['-'] = "nwnnnnwnw", ['.'] = "wwnnnnwnn", [' '] = "nwwnnnwnn", ['*'] = "nwnnwnwnn",
    };
    static UIElement Barcode(string code)
    {
        var canvas = new Canvas { Height = 54, Width = 300, Background = Brushes.White };
        double x = 6;
        foreach (char ch in ("*" + code.ToUpperInvariant() + "*"))
        {
            if (!Code39.TryGetValue(ch, out var pat)) continue;
            for (int i = 0; i < pat.Length; i++)
            {
                double w = pat[i] == 'w' ? 3.4 : 1.4;
                if (i % 2 == 0) { var r = new Rectangle { Width = w, Height = 54, Fill = Brushes.Black }; Canvas.SetLeft(r, x); canvas.Children.Add(r); }
                x += w;
            }
            x += 1.4;
        }
        canvas.Width = x + 6;
        return canvas;
    }
    public static void Labels(DirectoryDb.ISession session, string warehouse, Window? owner)
    {
        var d = session.ShopData(warehouse);
        var panel = new DockPanel();
        var top = new StackPanel();
        top.Children.Add(Head("條碼標籤列印"));
        top.Children.Add(Note("選商品與張數，產生標籤（品名／條碼 Code39／售價），按列印標籤走 A4／A5 預覽。"));
        var grid = Grid();
        grid.ItemsSource = d.Products.Values.OrderBy(p => p.Code).Select(p => new { 條碼 = p.Code, 品名 = p.Name, 品牌 = p.Brand, 售價 = p.Price, 庫存 = d.Stock(p.Code) }).ToArray();
        var copies = Box("12", 80);
        var sheet = new WrapPanel { Background = Brushes.White, Margin = new Thickness(0, 12, 0, 0) };
        top.Children.Add(Row(Lab("張數"), copies, Act("產生標籤", () =>
        {
            if (grid.SelectedItem == null) throw new ArgumentException("請先選商品");
            string code = (string)grid.SelectedItem.GetType().GetProperty("條碼")!.GetValue(grid.SelectedItem)!;
            var p = d.Products[code];
            int n = int.TryParse(copies.Text, out var v) ? Math.Clamp(v, 1, 200) : 12;
            sheet.Children.Clear();
            for (int i = 0; i < n; i++)
            {
                var card = new StackPanel { Margin = new Thickness(8), Width = 320 };
                card.Children.Add(new TextBlock { Text = p.Name, FontWeight = FontWeights.Bold, FontSize = 15, TextTrimming = TextTrimming.CharacterEllipsis });
                card.Children.Add(Barcode(p.Code));
                card.Children.Add(new TextBlock { Text = p.Code + "　NT$ " + p.Price.ToString("N0"), FontSize = 14 });
                sheet.Children.Add(new Border { Child = card, BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), Margin = new Thickness(4) });
            }
        }), Act("列印標籤", () =>
        {
            if (sheet.Children.Count == 0) throw new ArgumentException("請先產生標籤");
            DocPrint.PrintSized(sheet, "條碼標籤", owner);
        })));
        DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top);
        var scroll = new ScrollViewer { Content = new StackPanel { Children = { grid, sheet } } };
        panel.Children.Add(scroll);
        Win("條碼標籤列印", panel, owner, 980, 720).ShowDialog();
    }

    // ---------- 備份還原 ----------
    public static void Backup(DirectoryDb.ISession session, string warehouse, Window? owner, Action? done)
    {
        var panel = new StackPanel();
        panel.Children.Add(Head("資料備份／還原"));
        panel.Children.Add(Note("備份：把目前門市資料（客戶、商品、處方、銷貨、收款、庫存異動）匯出成 JSON 檔。還原：選備份檔覆蓋目前門市資料，還原前請先備份現況。"));
        var info = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) };
        panel.Children.Add(Row(Act("備份目前資料", () =>
        {
            var dlg = new SaveFileDialog { Filter = "OPTIX 備份|*.json", FileName = "OPTIX-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".json" };
            if (dlg.ShowDialog() != true) return;
            File.WriteAllText(dlg.FileName, JsonSerializer.Serialize(session.ShopData(warehouse), new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(true));
            info.Text = "備份完成：" + dlg.FileName;
        }), Act("還原備份檔", () =>
        {
            var dlg = new OpenFileDialog { Filter = "OPTIX 備份|*.json|所有檔案|*.*" };
            if (dlg.ShowDialog() != true) return;
            var backup = JsonSerializer.Deserialize<Shop>(File.ReadAllText(dlg.FileName)) ?? throw new ArgumentException("備份檔無法讀取");
            if (MessageBox.Show("還原會覆蓋目前門市資料，確定？", "還原確認", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            session.ShopData(warehouse, session.ShopData(warehouse).Revision, (d, _) =>
            {
                d.Members = backup.Members; d.Products = backup.Products; d.Suppliers = backup.Suppliers;
                d.Exams = backup.Exams; d.Sales = backup.Sales; d.Payments = backup.Payments; d.Moves = backup.Moves;
                d.Reminders = backup.Reminders; d.Relatives = backup.Relatives; d.Services = backup.Services;
                d.Shifts = backup.Shifts; d.Transfers = backup.Transfers; d.Brand = backup.Brand;
            });
            info.Text = "還原完成，請重新載入畫面核對。"; done?.Invoke();
        })));
        panel.Children.Add(info);
        Win("資料備份／還原", panel, owner, 760, 420).ShowDialog();
    }

    // ---------- 電子發票（待串接） ----------
    public static void Invoice(DirectoryDb.ISession session, string warehouse, Window? owner)
    {
        var d = session.ShopData(warehouse);
        var panel = new DockPanel();
        var top = new StackPanel();
        top.Children.Add(Head("電子發票"));
        top.Children.Add(Note("目前為開立登記：選銷貨單、填統編或載具後登記待開立。正式上傳財政部需串接加值中心／電子發票服務商，尚未串接前不會真的開出發票。"));
        var grid = Grid(); string? no = null;
        grid.ItemsSource = d.Sales.Where(s => !s.Held && !s.Returned).Reverse().Select(s => new { 單號 = s.Number, 日期 = s.Date, 會員 = s.Phone, 總額 = s.Total, 已收 = d.Paid(s.Number), 尾款 = d.Due(s) }).ToArray();
        grid.SelectionChanged += (_, _) => { if (grid.SelectedItem != null) no = (string)grid.SelectedItem.GetType().GetProperty("單號")!.GetValue(grid.SelectedItem)!; };
        var tax = Box("", 150); var carrier = Box("", 190); var info = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        top.Children.Add(Row(Lab("統一編號"), tax, Lab("手機載具"), carrier, Act("登記待開立", () =>
        {
            if (no == null) throw new ArgumentException("請先選銷貨單");
            session.RecordTask(warehouse, "invoice-" + no, $"電子發票待開立 {no} 統編:{tax.Text.Trim()} 載具:{carrier.Text.Trim()}", "待開立發票", DateTime.Now);
            info.Text = "已登記 " + no + " 待開立（智慧小助理可追蹤）";
        }), info));
        DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top); panel.Children.Add(grid);
        Win("電子發票", panel, owner, 980, 640).ShowDialog();
    }

    // ---------- 進階報表 ----------
    public static void Reports(DirectoryDb.ISession session, string warehouse, Window? owner)
    {
        var d = session.ShopData(warehouse);
        var sales = d.Sales.Where(s => !s.Returned && !s.Held).ToArray();
        var panel = new DockPanel();
        var top = new StackPanel();
        top.Children.Add(Head("進階報表"));
        top.Children.Add(Note("毛利以進貨成本（無進貨紀錄以售價 55% 估算）計算；庫存金額以成本估算。"));
        var grid = Grid();
        void Category() => grid.ItemsSource = sales.SelectMany(s => s.Lines).GroupBy(l => d.Products.TryGetValue(l.Code, out var p) ? p.Category : "其他")
            .Select(g => new { 分類 = g.Key, 銷售額 = g.Sum(l => l.Price * l.Qty), 成本 = g.Sum(l => d.CostOf(l.Code) * l.Qty), 毛利 = g.Sum(l => (l.Price - d.CostOf(l.Code)) * l.Qty), 件數 = g.Sum(l => l.Qty) }).OrderByDescending(x => x.銷售額).ToArray();
        void Clerk() => grid.ItemsSource = sales.GroupBy(s => s.Clerk).Select(g => new { 員工 = g.Key, 單數 = g.Count(), 銷售額 = g.Sum(s => s.Total), 實收 = d.Payments.Where(p => p.Clerk == g.Key).Sum(p => p.Amount) }).OrderByDescending(x => x.銷售額).ToArray();
        void MemberTop() => grid.ItemsSource = sales.Where(s => s.Phone != "").GroupBy(s => s.Phone)
            .Select(g => new { 電話 = g.Key, 姓名 = d.Members.TryGetValue(g.Key, out var m) ? m.Name : "", 單數 = g.Count(), 累計消費 = g.Sum(s => s.Total), 未清尾款 = g.Sum(s => d.Due(s)) }).OrderByDescending(x => x.累計消費).ToArray();
        void Inventory() => grid.ItemsSource = d.Products.Values.Select(p => new { 條碼 = p.Code, 品名 = p.Name, 分類 = p.Category, 庫存 = d.Stock(p.Code), 成本 = d.CostOf(p.Code), 庫存金額 = d.Stock(p.Code) * d.CostOf(p.Code), 售價 = p.Price }).OrderByDescending(x => x.庫存金額).ToArray();
        void Aging() => grid.ItemsSource = sales.Where(s => d.Due(s) > 0).Select(s => new { 單號 = s.Number, 日期 = s.Date, 會員 = s.Phone, 總額 = s.Total, 尾款 = d.Due(s), 逾期天數 = Math.Max(0, (DateTime.Today - s.Date.Date).Days) }).OrderByDescending(x => x.逾期天數).ToArray();
        top.Children.Add(Row(Act("分類毛利", Category), Act("員工績效", Clerk), Act("會員排行", MemberTop), Act("庫存金額", Inventory), Act("尾款帳齡", Aging),
            Act("列印報表", () => DocPrint.PrintSized(grid, "進階報表", owner))));
        DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top); panel.Children.Add(grid);
        Category(); Win("進階報表", panel, owner, 980, 680).ShowDialog();
    }

    // ---------- 回訪名單 ----------
    public static void Recall(DirectoryDb.ISession session, string warehouse, Window? owner)
    {
        var d = session.ShopData(warehouse);
        var rows = d.Members.Values.Where(m => m.Active).Select(m =>
        {
            var mine = d.Sales.Where(s => s.Phone == m.Phone && !s.Returned && !s.Held).ToArray();
            var last = mine.Length > 0 ? mine.Max(s => s.Date) : (DateTime?)null;
            bool birthday = DateTime.TryParse(m.Birthday, out var bd) && (new DateTime(DateTime.Today.Year, bd.Month, Math.Min(bd.Day, DateTime.DaysInMonth(DateTime.Today.Year, bd.Month))) - DateTime.Today).Days is >= 0 and <= 30;
            string reason = string.Join("、", new[]
            {
                birthday ? "生日將近" : "",
                last != null && (DateTime.Today - last.Value).Days >= 180 ? "半年未回購" : "",
                mine.Sum(s => d.Due(s)) > 0 ? "有未清尾款" : "",
                d.Reminders.Any(r => r.Phone == m.Phone && !r.Done && r.Due.Date <= DateTime.Today) ? "回訪到期" : "",
            }.Where(x => x != ""));
            return new { 電話 = m.Phone, 姓名 = m.Name, 等級 = m.Level, 生日 = m.Birthday, 最近消費 = last, 累計消費 = mine.Sum(s => s.Total), 未清尾款 = mine.Sum(s => d.Due(s)), 回訪原因 = reason };
        }).Where(r => r.回訪原因 != "").OrderByDescending(r => r.累計消費).ToArray();
        var panel = new DockPanel();
        var top = new StackPanel();
        top.Children.Add(Head("會員回訪名單"));
        top.Children.Add(Note("生日 30 天內、半年未回購、有未清尾款、回訪到期的會員。可匯出 CSV 給簡訊／LINE 通知使用（系統尚未串接自動發送）。"));
        var grid = Grid(); grid.ItemsSource = rows;
        top.Children.Add(Row(Act("匯出 CSV", () =>
        {
            var dlg = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "回訪名單.csv" };
            if (dlg.ShowDialog() != true) return;
            var sb = new StringBuilder("電話,姓名,等級,生日,最近消費,累計消費,未清尾款,回訪原因\n");
            foreach (var r in rows) sb.AppendLine(string.Join(",", r.電話, r.姓名, r.等級, r.生日, r.最近消費?.ToString("yyyy/MM/dd") ?? "", r.累計消費, r.未清尾款, r.回訪原因));
            File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
            MessageBox.Show("已匯出 " + rows.Length + " 筆");
        }), Act("列印名單", () => DocPrint.PrintSized(grid, "會員回訪名單", owner))));
        DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top); panel.Children.Add(grid);
        Win("會員回訪名單", panel, owner, 980, 680).ShowDialog();
    }
}
