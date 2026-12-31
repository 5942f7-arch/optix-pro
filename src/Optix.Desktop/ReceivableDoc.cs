using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Optix.Core;
using Optix.Storage;

namespace Optix.Desktop;

/// <summary>客戶應收帳款 + 收付款紀錄：銷貨尾款即應收（到期日預設銷貨日+30天，可逐單調整）
/// → 部分收款/全額收清 → 應收帳齡（按客戶）→ 客戶收款與廠商付款合併紀錄。
/// 逾期應收/應付會進智慧小助理提醒。列印走既有 DocPrint A4/A5 預覽。</summary>
public static class Receivables
{
    public static void Show(DirectoryDb.ISession session, string warehouse, Window? owner, Action? done = null, int startTab = 0)
    {
        var win = new Window
        {
            Title = "客戶應收 / 收付款紀錄",
            Width = 1220, Height = 800, MinWidth = 980, MinHeight = 640,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Owner = owner,
        };
        Shop data = session.ShopData(warehouse);
        string? selected = null;
        string arFilter = "未收清";
        string ledgerFilter = "全部";

        TextBlock Head(string t) => new() { Text = t, FontSize = 20, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) };
        TextBlock Note(string t) => new() { Text = t, TextWrapping = TextWrapping.Wrap, Opacity = .78, Margin = new Thickness(0, 0, 0, 10) };
        TextBlock Lab(string t) => new() { Text = t, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 8) };
        TextBox Box(string v = "", double w = 130) => new() { Text = v, Width = w, Height = 38, Margin = new Thickness(0, 0, 12, 8), VerticalContentAlignment = VerticalAlignment.Center };
        Button Act(string text, Action a, string icon = "Check")
        {
            var b = Ui.Btn(text, () => { try { a(); } catch (Exception ex) { MessageBox.Show(win, ex.Message, "客戶應收 / 收付款紀錄"); } }, "Btn.Primary", icon);
            b.Height = 42; b.Margin = new Thickness(0, 0, 10, 8); b.Padding = new Thickness(14, 0, 14, 0);
            return b;
        }
        DataGrid Grid() => new() { AutoGenerateColumns = true, IsReadOnly = true, CanUserAddRows = false, CanUserDeleteRows = false, MinHeight = 150, Margin = new Thickness(0, 4, 0, 10) };
        static string Cell(object? row, string prop) => row == null ? "" : row.GetType().GetProperty(prop)?.GetValue(row)?.ToString() ?? "";
        decimal MoneyOf(TextBox box, string name)
        {
            if (!decimal.TryParse(box.Text.Trim(), out var n) || n < 0 || decimal.Round(n, 2) != n)
                throw new ArgumentException(name + " 請輸入非負金額");
            return n;
        }
        void Write(Action<Shop, string> act)
        {
            data = session.ShopData(warehouse, session.ShopData(warehouse).Revision, act);
            done?.Invoke();
        }
        string MemberName(string phone) => phone != "" && data.Members.TryGetValue(phone, out var m) ? m.Name : (phone == "" ? "散客" : phone);

        var status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };

        // ---------------- 客戶應收頁籤 ----------------
        var arGrid = Grid();
        var histGrid = Grid();
        var agingGrid = Grid();
        var ledgerGrid = Grid();
        var arInfo = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 4), TextWrapping = TextWrapping.Wrap };
        var amountBox = Box("", 130);
        var methodBox = new ComboBox { Width = 140, Height = 38, Margin = new Thickness(0, 0, 12, 8), ItemsSource = new[] { "現金", "刷卡", "LINE Pay", "轉帳", "分期" }, SelectedIndex = 0 };
        var noteBox = Box("", 200);
        var dueBox = Box("", 120);

        var arPanel = new DockPanel();
        var arTop = new StackPanel();
        arTop.Children.Add(Head("客戶應收帳款"));
        arTop.Children.Add(Note("銷貨未收尾款即應收帳款，到期日預設銷貨日＋30 天，可選單後調整。選取應收單可部分收款或全額收清；逾期會標示狀態與逾期天數，並進智慧小助理提醒。"));
        var filterRow = new WrapPanel();
        foreach (var f in new[] { "全部", "未收清", "逾期" })
        {
            var name = f;
            filterRow.Children.Add(Act(name, () => { arFilter = name; Reload(); }, "Layers"));
        }
        arTop.Children.Add(filterRow);
        var arRow = new WrapPanel();
        arRow.Children.Add(Lab("收款金額")); arRow.Children.Add(amountBox);
        arRow.Children.Add(Lab("收款方式")); arRow.Children.Add(methodBox);
        arRow.Children.Add(Lab("備註")); arRow.Children.Add(noteBox);
        arRow.Children.Add(Act("收款（可部分）", () =>
        {
            var no = selected ?? throw new ArgumentException("請先選取應收單");
            decimal amount = MoneyOf(amountBox, "收款金額");
            if (amount <= 0) throw new ArgumentException("收款金額須大於 0");
            Write((d, user) => d.Pay(no, amount, methodBox.Text, user, noteBox.Text));
            status.Text = "應收單 " + no + " 已收款 " + amount.ToString("N2") + "。";
            amountBox.Text = ""; noteBox.Text = "";
            Reload();
        }, "Cash"));
        arRow.Children.Add(Act("全額收清", () =>
        {
            var no = selected ?? throw new ArgumentException("請先選取應收單");
            decimal amount = 0;
            Write((d, user) =>
            {
                var s = d.Sales.SingleOrDefault(x => x.Number == no) ?? throw new ArgumentException("查無銷貨單：" + no);
                amount = d.Due(s);
                if (amount <= 0) throw new ArgumentException("此應收單已收清");
                d.Pay(no, amount, methodBox.Text, user, noteBox.Text);
            });
            status.Text = "應收單 " + no + " 已全額收清 " + amount.ToString("N2") + "。";
            noteBox.Text = "";
            Reload();
        }, "Check"));
        arTop.Children.Add(arRow);
        var dueRow = new WrapPanel();
        dueRow.Children.Add(Lab("到期日（yyyy-MM-dd）")); dueRow.Children.Add(dueBox);
        dueRow.Children.Add(Act("設定到期日", () =>
        {
            var no = selected ?? throw new ArgumentException("請先選取應收單");
            if (!DateTime.TryParse(dueBox.Text.Trim(), out var due)) throw new ArgumentException("到期日格式請填 yyyy-MM-dd");
            Write((d, _) => d.SetReceivableDueDate(no, due));
            status.Text = "應收單 " + no + " 到期日已設為 " + due.ToString("yyyy-MM-dd") + "。";
            Reload();
        }, "Calendar"));
        dueRow.Children.Add(Act("列印應收清單", () => PrintReceivables(), "Print"));
        arTop.Children.Add(dueRow);
        DockPanel.SetDock(arTop, Dock.Top);
        arPanel.Children.Add(arTop);
        var arBottom = new DockPanel();
        DockPanel.SetDock(arInfo, Dock.Top);
        arBottom.Children.Add(arInfo);
        arBottom.Children.Add(histGrid);
        DockPanel.SetDock(arBottom, Dock.Bottom);
        arPanel.Children.Add(arBottom);
        arPanel.Children.Add(arGrid);
        arGrid.SelectionChanged += (_, _) =>
        {
            var no = Cell(arGrid.SelectedItem, "銷貨單號");
            if (no != "") selected = no;
            RefreshDetail();
        };
        void RefreshDetail()
        {
            var s = data.Sales.SingleOrDefault(x => x.Number == selected);
            if (s == null)
            {
                arInfo.Text = "尚未選取應收單（點上方清單選取，下方顯示收款紀錄）。";
                histGrid.ItemsSource = Array.Empty<object>();
                return;
            }
            dueBox.Text = data.ReceivableDueDate(s).ToString("yyyy-MM-dd");
            arInfo.Text = "銷貨單 " + s.Number + "　客戶：" + MemberName(s.Phone) + (s.Phone != "" ? "（" + s.Phone + "）" : "")
                + "　總額：" + s.Total.ToString("N2") + "　已收：" + data.Paid(s.Number).ToString("N2")
                + "　未收：" + data.Due(s).ToString("N2") + "　到期：" + data.ReceivableDueDate(s).ToString("yyyy-MM-dd")
                + "　狀態：" + data.ReceivableStatus(s);
            histGrid.ItemsSource = data.Payments.Where(x => x.Number == s.Number).OrderBy(x => x.Date)
                .Select(x => new { 日期 = x.Date, 收款金額 = x.Amount, 方式 = x.Method, 員工 = x.Clerk, 備註 = x.Note }).ToArray();
        }

        // ---------------- 應收帳齡頁籤 ----------------
        var agingPanel = new DockPanel();
        var agingTop = new StackPanel();
        agingTop.Children.Add(Head("應收帳齡分析"));
        agingTop.Children.Add(Note("依到期日區分未收應收：未到期 / 逾期 1-30 天 / 31-60 天 / 61-90 天 / 90 天以上，按客戶彙總。"));
        var agingRow = new WrapPanel();
        agingRow.Children.Add(Act("列印帳齡表", () => PrintAging(), "Print"));
        agingTop.Children.Add(agingRow);
        DockPanel.SetDock(agingTop, Dock.Top);
        agingPanel.Children.Add(agingTop);
        agingPanel.Children.Add(agingGrid);

        // ---------------- 收付款紀錄頁籤 ----------------
        var ledgerPanel = new DockPanel();
        var ledgerTop = new StackPanel();
        ledgerTop.Children.Add(Head("收付款紀錄"));
        ledgerTop.Children.Add(Note("客戶收款（含退款，負數）與廠商付款合併顯示，最新在上。可篩選只看客戶收款或廠商付款。"));
        var ledgerRow = new WrapPanel();
        foreach (var f in new[] { "全部", "客戶收款", "廠商付款" })
        {
            var name = f;
            ledgerRow.Children.Add(Act(name, () => { ledgerFilter = name; Reload(); }, "Layers"));
        }
        ledgerRow.Children.Add(Act("列印收付款紀錄", () => PrintLedger(), "Print"));
        ledgerTop.Children.Add(ledgerRow);
        DockPanel.SetDock(ledgerTop, Dock.Top);
        ledgerPanel.Children.Add(ledgerTop);
        ledgerPanel.Children.Add(ledgerGrid);

        // ---------------- 列印（單據預覽 → A4/A5） ----------------
        void ShowSheet(string title, List<string> lines)
        {
            var sheet = new StackPanel { Background = Brushes.White, Margin = new Thickness(28) };
            sheet.Children.Add(new TextBlock { Text = title, FontSize = 24, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });
            sheet.Children.Add(new TextBlock { Text = "列印時間：" + DateTime.Now.ToString("yyyy/MM/dd HH:mm"), Opacity = .7, Margin = new Thickness(0, 0, 0, 14) });
            foreach (var line in lines)
                sheet.Children.Add(new TextBlock { Text = line, FontSize = 14.5, Margin = new Thickness(0, 0, 0, 7), TextWrapping = TextWrapping.Wrap });
            var preview = new Window { Title = "單據預覽 - " + title, Width = 860, Height = 900, WindowStartupLocation = WindowStartupLocation.CenterScreen, Owner = win };
            var root = new DockPanel();
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12, 10, 12, 10) };
            var print = Ui.Btn("列印預覽 A4 / A5", () => DocPrint.PrintSized(sheet, title, preview), "Btn.Primary", "Print");
            print.Height = 44; print.MinWidth = 170; print.Margin = new Thickness(0, 0, 10, 0);
            var close = Ui.Btn("✕ 關閉", () => preview.Close(), "Btn.Primary", "Check");
            close.Height = 44; close.MinWidth = 110;
            close.Background = Brushes.DarkRed; close.Foreground = Brushes.White; close.FontWeight = FontWeights.Bold;
            bar.Children.Add(print); bar.Children.Add(close);
            DockPanel.SetDock(bar, Dock.Top);
            root.Children.Add(bar);
            root.Children.Add(new ScrollViewer { Content = sheet, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            preview.Content = root;
            preview.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) preview.Close(); };
            preview.ShowDialog();
        }
        List<Sale> Filtered() => data.Sales.Where(s => !s.Held && !s.Returned)
            .Where(s => arFilter == "全部" || (arFilter == "未收清" && data.Due(s) > 0) || (arFilter == "逾期" && data.ReceivableStatus(s) == "逾期"))
            .OrderBy(s => data.ReceivableDueDate(s)).ToList();
        void PrintReceivables()
        {
            var rows = Filtered();
            var lines = new List<string> { "篩選：" + arFilter + "　共 " + rows.Count + " 筆　未收合計：" + rows.Sum(x => data.Due(x)).ToString("N2"), "─ 明細 ─" };
            foreach (var s in rows)
                lines.Add(s.Number + "｜" + MemberName(s.Phone) + "｜銷貨 " + s.Date.ToString("yyyy-MM-dd") + "｜到期 " + data.ReceivableDueDate(s).ToString("yyyy-MM-dd")
                    + "｜總額 " + s.Total.ToString("N2") + "｜已收 " + data.Paid(s.Number).ToString("N2")
                    + "｜未收 " + data.Due(s).ToString("N2") + "｜" + data.ReceivableStatus(s));
            ShowSheet("客戶應收清單", lines);
        }
        List<(string 客戶, decimal 未到期, decimal 逾期1至30天, decimal 逾期31至60天, decimal 逾期61至90天, decimal 逾期90天以上, decimal 未收合計)> AgingRows()
        {
            var open = data.Sales.Where(s => data.Due(s) > 0).ToList();
            decimal Sum(string phone, string bucket) =>
                open.Where(s => s.Phone == phone && Shop.ReceivableAgingBucket(s, data) == bucket).Sum(s => data.Due(s));
            return open.Select(s => s.Phone).Distinct().OrderBy(x => MemberName(x)).Select(p => (
                MemberName(p) + (p != "" ? "（" + p + "）" : ""),
                Sum(p, "未到期"), Sum(p, "逾期1-30天"), Sum(p, "逾期31-60天"), Sum(p, "逾期61-90天"), Sum(p, "逾期90天以上"),
                open.Where(s => s.Phone == p).Sum(s => data.Due(s)))).ToList();
        }
        void PrintAging()
        {
            var lines = new List<string> { "未收應收合計：" + data.Sales.Sum(s => data.Due(s)).ToString("N2"), "─ 按客戶彙總 ─" };
            foreach (var r in AgingRows())
                lines.Add(r.客戶 + "｜未到期 " + r.未到期.ToString("N2") + "｜逾期1-30天 " + r.逾期1至30天.ToString("N2")
                    + "｜31-60天 " + r.逾期31至60天.ToString("N2") + "｜61-90天 " + r.逾期61至90天.ToString("N2")
                    + "｜90天以上 " + r.逾期90天以上.ToString("N2") + "｜合計 " + r.未收合計.ToString("N2"));
            ShowSheet("應收帳齡分析表", lines);
        }
        List<(DateTime 日期, string 類別, string 單號, string 對象, decimal 金額, string 方式, string 員工, string 備註)> LedgerRows()
        {
            var rows = new List<(DateTime, string, string, string, decimal, string, string, string)>();
            if (ledgerFilter != "廠商付款")
                foreach (var p in data.Payments)
                {
                    var s = data.Sales.SingleOrDefault(x => x.Number == p.Number);
                    rows.Add((p.Date, p.Amount < 0 ? "客戶退款" : "客戶收款", p.Number, s == null ? "" : MemberName(s.Phone), p.Amount, p.Method, p.Clerk, p.Note));
                }
            if (ledgerFilter != "客戶收款")
                foreach (var p in data.PayablePayments)
                {
                    var ap = data.Payables.SingleOrDefault(x => x.Number == p.Number);
                    rows.Add((p.Date, "廠商付款", p.Number, ap?.Supplier ?? "", -p.Amount, p.Method, p.Clerk, p.Note));
                }
            return rows.OrderByDescending(r => r.Item1).ToList();
        }
        void PrintLedger()
        {
            var rows = LedgerRows();
            var lines = new List<string> { "篩選：" + ledgerFilter + "　共 " + rows.Count + " 筆　淨額（收款為正、付款為負）：" + rows.Sum(r => r.金額).ToString("N2"), "─ 明細 ─" };
            foreach (var r in rows)
                lines.Add(r.日期.ToString("yyyy/MM/dd HH:mm") + "｜" + r.類別 + "｜" + r.單號 + "｜" + r.對象 + "｜" + r.金額.ToString("N2") + "｜" + r.方式 + "｜" + r.員工 + (r.備註 != "" ? "｜" + r.備註 : ""));
            ShowSheet("收付款紀錄", lines);
        }

        void Reload()
        {
            data = session.ShopData(warehouse);
            arGrid.ItemsSource = Filtered().Select(s => new
            {
                銷貨單號 = s.Number,
                客戶 = MemberName(s.Phone),
                電話 = s.Phone,
                銷貨日期 = s.Date,
                到期日 = data.ReceivableDueDate(s),
                總額 = s.Total,
                已收 = data.Paid(s.Number),
                未收 = data.Due(s),
                狀態 = data.ReceivableStatus(s),
                逾期天數 = Math.Max(0, (DateTime.Today - data.ReceivableDueDate(s).Date).Days),
            }).ToArray();
            RefreshDetail();

            var aging = AgingRows();
            agingGrid.ItemsSource = aging.Select(r => new
            {
                客戶 = r.客戶, 未到期 = r.未到期, 逾期1至30天 = r.逾期1至30天, 逾期31至60天 = r.逾期31至60天,
                逾期61至90天 = r.逾期61至90天, 逾期90天以上 = r.逾期90天以上, 未收合計 = r.未收合計,
            }).Append(new
            {
                客戶 = "合計", 未到期 = aging.Sum(r => r.未到期), 逾期1至30天 = aging.Sum(r => r.逾期1至30天),
                逾期31至60天 = aging.Sum(r => r.逾期31至60天), 逾期61至90天 = aging.Sum(r => r.逾期61至90天),
                逾期90天以上 = aging.Sum(r => r.逾期90天以上), 未收合計 = aging.Sum(r => r.未收合計),
            }).ToArray();

            ledgerGrid.ItemsSource = LedgerRows().Select(r => new
            {
                日期 = r.日期, 類別 = r.類別, 單號 = r.單號, 對象 = r.對象, 金額 = r.金額, 方式 = r.方式, 員工 = r.員工, 備註 = r.備註,
            }).ToArray();

            var overdueAr = data.OverdueReceivables();
            var overdueAp = data.Payables.Where(ap => data.PayableStatus(ap) == "逾期").ToList();
            if (status.Text == "" || status.Text.StartsWith("未收應收"))
                status.Text = "未收應收 " + data.Sales.Sum(s => data.Due(s)).ToString("N2")
                    + "（逾期 " + overdueAr.Count + " 筆 / " + overdueAr.Sum(s => data.Due(s)).ToString("N2") + "）"
                    + "　未付應付 " + data.Payables.Sum(x => data.PayableDue(x)).ToString("N2")
                    + "（逾期 " + overdueAp.Count + " 筆 / " + overdueAp.Sum(x => data.PayableDue(x)).ToString("N2") + "）";
        }

        var tabs = new TabControl { Margin = new Thickness(16, 12, 16, 8) };
        tabs.Items.Add(new TabItem { Header = "客戶應收", Content = arPanel });
        tabs.Items.Add(new TabItem { Header = "應收帳齡", Content = agingPanel });
        tabs.Items.Add(new TabItem { Header = "收付款紀錄", Content = ledgerPanel });
        tabs.SelectedIndex = Math.Clamp(startTab, 0, 2);

        var root = new DockPanel();
        var bottom = new DockPanel { Margin = new Thickness(16, 4, 16, 14) };
        var closeBtn = Ui.Btn("✕ 關閉（回主畫面）", () => win.Close(), "Btn.Primary", "Home");
        closeBtn.Height = 44; closeBtn.MinWidth = 180;
        DockPanel.SetDock(closeBtn, Dock.Right);
        bottom.Children.Add(closeBtn);
        bottom.Children.Add(status);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        root.Children.Add(tabs);
        win.Content = root;
        win.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) win.Close(); };
        Reload();
        win.ShowDialog();
    }
}
