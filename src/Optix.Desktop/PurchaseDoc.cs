using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Optix.Core;
using Optix.Storage;

namespace Optix.Desktop;

/// <summary>採購單 PO + 應付帳款：建單（廠商/明細/數量/成本）→ 核准 → 收貨入庫（自動產生應付）
/// → 應付付款（部分/全額）→ 帳齡分析。列印走既有 DocPrint A4/A5 預覽。</summary>
public static class PurchasePayables
{
    sealed class ReceiveRow
    {
        public string 條碼 { get; set; } = "";
        public string 品名 { get; set; } = "";
        public int 訂購 { get; set; }
        public int 已收 { get; set; }
        public int 未收 { get; set; }
        public int 本次收貨 { get; set; }
        public decimal 單位成本 { get; set; }
        public decimal 小計 => 訂購 * 單位成本;
    }

    public static void Show(DirectoryDb.ISession session, string warehouse, Window? owner, Action? done = null, int startTab = 0)
    {
        var win = new Window
        {
            Title = "採購單 / 應付帳款",
            Width = 1220,
            Height = 800,
            MinWidth = 980,
            MinHeight = 640,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Owner = owner,
        };
        Shop data = session.ShopData(warehouse);
        var draft = new List<PoLine>();
        string? selectedPo = null;
        string? selectedAp = null;
        string apFilter = "全部";

        TextBlock Head(string t) => new() { Text = t, FontSize = 20, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) };
        TextBlock Note(string t) => new() { Text = t, TextWrapping = TextWrapping.Wrap, Opacity = .78, Margin = new Thickness(0, 0, 0, 10) };
        TextBlock Lab(string t) => new() { Text = t, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 8) };
        TextBox Box(string v = "", double w = 130) => new() { Text = v, Width = w, Height = 38, Margin = new Thickness(0, 0, 12, 8), VerticalContentAlignment = VerticalAlignment.Center };
        Button Act(string text, Action a, string icon = "Check")
        {
            var b = Ui.Btn(text, () => { try { a(); } catch (Exception ex) { MessageBox.Show(win, ex.Message, "採購單 / 應付帳款"); } }, "Btn.Primary", icon);
            b.Height = 42; b.Margin = new Thickness(0, 0, 10, 8); b.Padding = new Thickness(14, 0, 14, 0);
            return b;
        }
        DataGrid MakeGrid(bool editable = false) => new()
        {
            AutoGenerateColumns = true,
            IsReadOnly = !editable,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            MinHeight = 150,
            Margin = new Thickness(0, 4, 0, 10),
        };
        static string Cell(object? row, string prop) =>
            row == null ? "" : row.GetType().GetProperty(prop)?.GetValue(row)?.ToString() ?? "";
        decimal MoneyOf(TextBox box, string name)
        {
            if (!decimal.TryParse(box.Text.Trim(), out var n) || n < 0 || decimal.Round(n, 2) != n)
                throw new ArgumentException(name + " 請輸入非負金額");
            return n;
        }
        int CountOf(TextBox box, string name)
        {
            if (!int.TryParse(box.Text.Trim(), out var n) || n < 0)
                throw new ArgumentException(name + " 數量錯誤");
            return n;
        }
        void Write(Action<Shop, string> act)
        {
            data = session.ShopData(warehouse, session.ShopData(warehouse).Revision, act);
            done?.Invoke();
        }

        var status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };

        // ---------------- 採購單頁籤 ----------------
        var supplierBox = new ComboBox { IsEditable = true, Width = 220, Height = 38, Margin = new Thickness(0, 0, 12, 8) };
        var expectedBox = Box(DateTime.Today.AddDays(7).ToString("yyyy-MM-dd"), 120);
        var payDaysBox = Box("30", 70);
        var poNoteBox = Box("", 220);
        var productBox = new ComboBox { IsEditable = true, Width = 320, Height = 38, Margin = new Thickness(0, 0, 12, 8) };
        var qtyBox = Box("1", 80);
        var costBox = Box("", 120);
        var draftGrid = MakeGrid();
        var apGrid = MakeGrid();
        var apHistory = MakeGrid();
        var agingGrid = MakeGrid();
        var payAmountBox = Box("", 150);
        var apInfo = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 4), TextWrapping = TextWrapping.Wrap };
        var draftTotal = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 12, 8) };
        var poGrid = MakeGrid();
        var detailGrid = MakeGrid(editable: true);
        detailGrid.AutoGeneratingColumn += (_, e) => { e.Column.IsReadOnly = e.PropertyName != "本次收貨"; };
        var poInfo = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 4), TextWrapping = TextWrapping.Wrap };

        string ProductCode()
        {
            var t = productBox.Text.Trim();
            var code = t.Split('｜')[0].Trim();
            if (code == "" || !data.Products.ContainsKey(code))
                throw new ArgumentException("請選擇商品（先在商品庫存建檔），或輸入正確條碼");
            return code;
        }
        void RefreshDraft()
        {
            draftGrid.ItemsSource = draft.Select((l, i) => new
            {
                序 = i + 1,
                條碼 = l.Code,
                品名 = l.Name,
                數量 = l.Qty,
                單位成本 = l.Cost,
                小計 = l.Amount,
            }).ToArray();
            draftTotal.Text = "明細合計 " + draft.Sum(x => x.Amount).ToString("N2") + "（" + draft.Count + " 項）";
        }
        productBox.SelectionChanged += (_, _) =>
        {
            try
            {
                var code = productBox.Text.Split('｜')[0].Trim();
                if (data.Products.ContainsKey(code)) costBox.Text = data.CostOf(code).ToString("0.##");
            }
            catch { }
        };

        var poPanel = new DockPanel();
        var poTop = new StackPanel();
        poTop.Children.Add(Head("採購單 PO"));
        poTop.Children.Add(Note("流程：選廠商＋加入明細（數量/單位成本）→ 建立採購單（草稿）→ 核准 → 收貨入庫（庫存增加並自動產生應付帳款）。新廠商可直接輸入名稱，建單時會一併建立廠商資料。"));
        var row1 = new WrapPanel();
        row1.Children.Add(Lab("廠商")); row1.Children.Add(supplierBox);
        row1.Children.Add(Lab("預計到貨")); row1.Children.Add(expectedBox);
        row1.Children.Add(Lab("付款天數")); row1.Children.Add(payDaysBox);
        row1.Children.Add(Lab("備註")); row1.Children.Add(poNoteBox);
        poTop.Children.Add(row1);
        var row2 = new WrapPanel();
        row2.Children.Add(Lab("商品")); row2.Children.Add(productBox);
        row2.Children.Add(Lab("數量")); row2.Children.Add(qtyBox);
        row2.Children.Add(Lab("單位成本")); row2.Children.Add(costBox);
        row2.Children.Add(Act("加入明細", () =>
        {
            var code = ProductCode();
            int qty = CountOf(qtyBox, "數量");
            if (qty <= 0) throw new ArgumentException("數量須大於 0");
            draft.Add(new PoLine(code, data.Products[code].Name, qty, MoneyOf(costBox, "單位成本")));
            RefreshDraft();
        }, "Plus"));
        row2.Children.Add(Act("移除選取明細", () =>
        {
            if (draftGrid.SelectedIndex < 0 || draftGrid.SelectedIndex >= draft.Count)
                throw new ArgumentException("請先選取要移除的明細");
            draft.RemoveAt(draftGrid.SelectedIndex);
            RefreshDraft();
        }, "Trash"));
        row2.Children.Add(draftTotal);
        row2.Children.Add(Act("建立採購單", () =>
        {
            if (!DateTime.TryParse(expectedBox.Text.Trim(), out var expected))
                throw new ArgumentException("預計到貨日期格式錯誤（yyyy-MM-dd）");
            string number = "";
            var lines = draft.ToList();
            Write((d, user) => number = d.CreatePurchaseOrder(supplierBox.Text, lines, expected, CountOf(payDaysBox, "付款天數"), user, poNoteBox.Text).Number);
            draft.Clear(); RefreshDraft();
            selectedPo = number;
            Reload();
            status.Text = "已建立採購單 " + number + "（草稿），請按「核准採購單」後才能收貨。";
        }, "Inbox"));
        poTop.Children.Add(row2);
        draftGrid.Height = 110;
        poTop.Children.Add(draftGrid);
        var row3 = new WrapPanel();
        row3.Children.Add(Act("核准採購單", () =>
        {
            var no = selectedPo ?? throw new ArgumentException("請先選取採購單");
            Write((d, user) => d.ApprovePurchaseOrder(no, user));
            Reload();
            status.Text = "採購單 " + no + " 已核准，可收貨入庫。";
        }, "Check"));
        row3.Children.Add(Act("收貨入庫（產生應付）", () =>
        {
            var no = selectedPo ?? throw new ArgumentException("請先選取採購單");
            detailGrid.CommitEdit(DataGridEditingUnit.Row, true);
            var rows = (detailGrid.ItemsSource as ReceiveRow[]) ?? Array.Empty<ReceiveRow>();
            var receipt = rows.Where(r => r.本次收貨 > 0).Select(r => (r.條碼, r.本次收貨)).ToList();
            if (receipt.Count == 0) throw new ArgumentException("請在下方明細填寫「本次收貨」數量（預設為全部未收）");
            string apNo = ""; decimal apAmt = 0; DateTime apDue = default;
            Write((d, user) =>
            {
                var ap = d.ReceivePurchaseOrder(no, receipt, user);
                apNo = ap.Number; apAmt = ap.Amount; apDue = ap.Due;
            });
            Reload();
            status.Text = "收貨完成，庫存已增加；應付單 " + apNo + " 金額 " + apAmt.ToString("N2") + "，到期日 " + apDue.ToString("yyyy-MM-dd") + "。";
        }, "Inbox"));
        row3.Children.Add(Act("取消採購單", () =>
        {
            var no = selectedPo ?? throw new ArgumentException("請先選取採購單");
            if (MessageBox.Show(win, "確定取消採購單 " + no + "？（已收貨者不能取消）", "請確認", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            Write((d, _) => d.CancelPurchaseOrder(no));
            Reload();
            status.Text = "採購單 " + no + " 已取消。";
        }, "Trash"));
        row3.Children.Add(Act("列印採購單", () => PrintPo(), "Print"));
        row3.Children.Add(Act("重新整理", () => Reload(), "Search"));
        poTop.Children.Add(row3);
        poTop.Children.Add(poInfo);
        DockPanel.SetDock(poTop, Dock.Top);
        poPanel.Children.Add(poTop);
        var poLists = new Grid();
        poLists.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        poLists.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(poGrid, 0); Grid.SetRow(detailGrid, 1);
        poLists.Children.Add(poGrid); poLists.Children.Add(detailGrid);
        poPanel.Children.Add(poLists);
        poGrid.SelectionChanged += (_, _) =>
        {
            var no = Cell(poGrid.SelectedItem, "採購單號");
            if (no != "") { selectedPo = no; RefreshDetail(); }
        };

        void RefreshDetail()
        {
            var po = data.PurchaseOrders.SingleOrDefault(x => x.Number == selectedPo);
            if (po == null)
            {
                poInfo.Text = "尚未選取採購單（點上方清單選取，下方顯示明細與收貨數量）。";
                detailGrid.ItemsSource = Array.Empty<ReceiveRow>();
                return;
            }
            poInfo.Text = po.Number + "　廠商：" + po.Supplier + "　狀態：" + po.Status
                + "　總額：" + po.Total.ToString("N2") + "　已收金額：" + po.ReceivedTotal.ToString("N2")
                + "　預計到貨：" + po.Expected.ToString("yyyy-MM-dd") + "　付款天數：" + po.PayDays
                + (po.ApprovedBy != "" ? "　核准：" + po.ApprovedBy : "")
                + (po.Note != "" ? "　備註：" + po.Note : "");
            detailGrid.ItemsSource = po.Lines.Select(l => new ReceiveRow
            {
                條碼 = l.Code,
                品名 = l.Name,
                訂購 = l.Qty,
                已收 = l.Received,
                未收 = l.Remaining,
                本次收貨 = l.Remaining,
                單位成本 = l.Cost,
            }).ToArray();
        }

        // ---------------- 應付帳款頁籤 ----------------
        var payMethodBox = new ComboBox { Width = 130, Height = 38, Margin = new Thickness(0, 0, 12, 8), ItemsSource = new[] { "轉帳", "現金", "支票", "刷卡", "其他" }, SelectedIndex = 0 };
        var payNoteBox = Box("", 220);

        var apPanel = new DockPanel();
        var apTop = new StackPanel();
        apTop.Children.Add(Head("應付帳款"));
        apTop.Children.Add(Note("採購收貨後自動產生應付單。選取應付單後可部分付款或全額付清；逾期未付會標示狀態與逾期天數。"));
        var apRow = new WrapPanel();
        foreach (var f in new[] { "全部", "未付清", "逾期" })
        {
            var filter = f;
            apRow.Children.Add(Act(filter, () => { apFilter = filter; Reload(); }, "Search"));
        }
        apRow.Children.Add(Lab("付款金額")); apRow.Children.Add(payAmountBox);
        apRow.Children.Add(Lab("付款方式")); apRow.Children.Add(payMethodBox);
        apRow.Children.Add(Lab("備註")); apRow.Children.Add(payNoteBox);
        apRow.Children.Add(Act("付款（可部分）", () =>
        {
            var no = selectedAp ?? throw new ArgumentException("請先選取應付單");
            decimal amount = MoneyOf(payAmountBox, "付款金額");
            if (amount <= 0) throw new ArgumentException("付款金額須大於 0");
            Write((d, user) => d.PayPayable(no, amount, payMethodBox.Text, user, payNoteBox.Text));
            Reload();
            status.Text = "應付單 " + no + " 已付款 " + amount.ToString("N2") + "。";
        }, "Cash"));
        apRow.Children.Add(Act("全額付清", () =>
        {
            var no = selectedAp ?? throw new ArgumentException("請先選取應付單");
            decimal amount = 0;
            Write((d, user) =>
            {
                var ap = d.Payables.SingleOrDefault(x => x.Number == no) ?? throw new ArgumentException("查無應付單：" + no);
                amount = d.PayableDue(ap);
                if (amount <= 0) throw new ArgumentException("此應付單已付清");
                d.PayPayable(no, amount, payMethodBox.Text, user, payNoteBox.Text);
            });
            Reload();
            status.Text = "應付單 " + no + " 已全額付清 " + amount.ToString("N2") + "。";
        }, "Check"));
        apRow.Children.Add(Act("列印應付清單", () => PrintPayables(), "Print"));
        apTop.Children.Add(apRow);
        apTop.Children.Add(apInfo);
        DockPanel.SetDock(apTop, Dock.Top);
        apPanel.Children.Add(apTop);
        var apLists = new Grid();
        apLists.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) });
        apLists.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
        Grid.SetRow(apGrid, 0); Grid.SetRow(apHistory, 1);
        apLists.Children.Add(apGrid); apLists.Children.Add(apHistory);
        apPanel.Children.Add(apLists);
        apGrid.SelectionChanged += (_, _) =>
        {
            var no = Cell(apGrid.SelectedItem, "應付單號");
            if (no != "") { selectedAp = no; payAmountBox.Text = ""; RefreshApDetail(); }
        };

        void RefreshApDetail()
        {
            var ap = data.Payables.SingleOrDefault(x => x.Number == selectedAp);
            if (ap == null)
            {
                apInfo.Text = "尚未選取應付單（點上方清單選取，下方顯示付款紀錄）。";
                apHistory.ItemsSource = Array.Empty<object>();
                return;
            }
            apInfo.Text = ap.Number + "　廠商：" + ap.Supplier + "　採購單：" + ap.PoNumber
                + "　應付：" + ap.Amount.ToString("N2") + "　已付：" + data.PayablePaid(ap.Number).ToString("N2")
                + "　未付：" + data.PayableDue(ap).ToString("N2") + "　到期：" + ap.Due.ToString("yyyy-MM-dd")
                + "　狀態：" + data.PayableStatus(ap);
            if (payAmountBox.Text.Trim() == "") payAmountBox.Text = data.PayableDue(ap).ToString("0.##");
            apHistory.ItemsSource = data.PayablePayments.Where(x => x.Number == ap.Number)
                .Select(x => new { 日期 = x.Date, 付款金額 = x.Amount, 方式 = x.Method, 員工 = x.Clerk, 備註 = x.Note }).ToArray();
        }

        // ---------------- 帳齡分析頁籤 ----------------
        var agingPanel = new DockPanel();
        var agingTop = new StackPanel();
        agingTop.Children.Add(Head("應付帳齡分析"));
        agingTop.Children.Add(Note("依到期日區分未付應付：未到期 / 逾期 1-30 天 / 31-60 天 / 61-90 天 / 90 天以上，按廠商彙總。"));
        var agingRow = new WrapPanel();
        agingRow.Children.Add(Act("重新整理", () => Reload(), "Search"));
        agingRow.Children.Add(Act("列印帳齡表", () => PrintAging(), "Print"));
        agingTop.Children.Add(agingRow);
        DockPanel.SetDock(agingTop, Dock.Top);
        agingPanel.Children.Add(agingTop);
        agingPanel.Children.Add(agingGrid);

        // ---------------- 列印（單據預覽 → A4/A5） ----------------
        void ShowSheet(string title, List<string> lines)
        {
            var sheet = new StackPanel { Background = Brushes.White, Margin = new Thickness(28) };
            sheet.Children.Add(new TextBlock { Text = title, FontSize = 24, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6) });
            sheet.Children.Add(new TextBlock { Text = "列印時間：" + DateTime.Now.ToString("yyyy/MM/dd HH:mm"), Opacity = .7, Margin = new Thickness(0, 0, 0, 14) });
            foreach (var line in lines)
                sheet.Children.Add(new TextBlock { Text = line, FontSize = 14.5, Margin = new Thickness(0, 0, 0, 7), TextWrapping = TextWrapping.Wrap });
            var preview = new Window
            {
                Title = "單據預覽 - " + title,
                Width = 860,
                Height = 900,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Owner = win,
            };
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
        void PrintPo()
        {
            var po = data.PurchaseOrders.SingleOrDefault(x => x.Number == selectedPo)
                ?? throw new ArgumentException("請先選取要列印的採購單");
            var lines = new List<string>
            {
                "採購單號：" + po.Number + "　狀態：" + po.Status,
                "廠商：" + po.Supplier + (data.Suppliers.TryGetValue(po.Supplier, out var contact) && contact != "" ? "（" + contact + "）" : ""),
                "建立：" + po.Created.ToString("yyyy/MM/dd HH:mm") + "　建立者：" + po.Clerk
                    + (po.ApprovedBy != "" ? "　核准：" + po.ApprovedBy + " " + po.ApprovedAt?.ToString("yyyy/MM/dd HH:mm") : "　尚未核准"),
                "預計到貨：" + po.Expected.ToString("yyyy-MM-dd") + "　付款天數：" + po.PayDays + " 天（收貨日起算）",
                po.Note != "" ? "備註：" + po.Note : "",
                "─ 明細 ─",
            };
            foreach (var l in po.Lines)
                lines.Add(l.Code + "｜" + l.Name + "｜訂購 " + l.Qty + "｜已收 " + l.Received + "｜單位成本 " + l.Cost.ToString("N2") + "｜小計 " + l.Amount.ToString("N2"));
            lines.Add("採購總額：" + po.Total.ToString("N2") + "　已收金額：" + po.ReceivedTotal.ToString("N2"));
            ShowSheet("採購單 " + po.Number, lines.Where(x => x != "").ToList());
        }
        void PrintPayables()
        {
            var rows = FilteredPayables();
            var lines = new List<string> { "篩選：" + apFilter + "　共 " + rows.Count + " 筆　未付合計：" + rows.Sum(x => data.PayableDue(x)).ToString("N2"), "─ 明細 ─" };
            foreach (var ap in rows)
                lines.Add(ap.Number + "｜" + ap.Supplier + "｜採購 " + ap.PoNumber + "｜到期 " + ap.Due.ToString("yyyy-MM-dd")
                    + "｜應付 " + ap.Amount.ToString("N2") + "｜已付 " + data.PayablePaid(ap.Number).ToString("N2")
                    + "｜未付 " + data.PayableDue(ap).ToString("N2") + "｜" + data.PayableStatus(ap));
            ShowSheet("應付帳款清單", lines);
        }
        void PrintAging()
        {
            var lines = new List<string> { "未付應付合計：" + data.Payables.Sum(x => data.PayableDue(x)).ToString("N2"), "─ 按廠商彙總 ─" };
            foreach (var r in AgingRows())
                lines.Add(r.廠商 + "｜未到期 " + r.未到期.ToString("N2") + "｜逾期1-30天 " + r.逾期1至30天.ToString("N2")
                    + "｜31-60天 " + r.逾期31至60天.ToString("N2") + "｜61-90天 " + r.逾期61至90天.ToString("N2")
                    + "｜90天以上 " + r.逾期90天以上.ToString("N2") + "｜合計 " + r.未付合計.ToString("N2"));
            ShowSheet("應付帳齡分析表", lines);
        }

        List<Payable> FilteredPayables() => data.Payables
            .Where(ap => apFilter == "全部" || (apFilter == "未付清" && data.PayableDue(ap) > 0) || (apFilter == "逾期" && data.PayableStatus(ap) == "逾期"))
            .OrderBy(ap => ap.Due).ToList();

        List<(string 廠商, decimal 未到期, decimal 逾期1至30天, decimal 逾期31至60天, decimal 逾期61至90天, decimal 逾期90天以上, decimal 未付合計)> AgingRows()
        {
            var open = data.Payables.Where(ap => data.PayableDue(ap) > 0).ToList();
            decimal Sum(string supplier, string bucket) =>
                open.Where(ap => ap.Supplier == supplier && Shop.AgingBucket(ap) == bucket).Sum(ap => data.PayableDue(ap));
            return open.Select(ap => ap.Supplier).Distinct().OrderBy(x => x).Select(s => (
                s,
                Sum(s, "未到期"), Sum(s, "逾期1-30天"), Sum(s, "逾期31-60天"), Sum(s, "逾期61-90天"), Sum(s, "逾期90天以上"),
                open.Where(ap => ap.Supplier == s).Sum(ap => data.PayableDue(ap)))).ToList();
        }

        void Reload()
        {
            data = session.ShopData(warehouse);
            var supplierText = supplierBox.Text;
            supplierBox.ItemsSource = data.Suppliers.Keys.OrderBy(x => x).ToArray();
            supplierBox.Text = supplierText;
            var productText = productBox.Text;
            productBox.ItemsSource = data.Products.Values.OrderBy(p => p.Code)
                .Select(p => p.Code + "｜" + p.Name + "（庫存 " + data.Stock(p.Code) + "）").ToArray();
            productBox.Text = productText;

            poGrid.ItemsSource = data.PurchaseOrders.AsEnumerable().Reverse().Select(po => new
            {
                採購單號 = po.Number,
                廠商 = po.Supplier,
                狀態 = po.Status,
                建立日期 = po.Created,
                預計到貨 = po.Expected,
                總額 = po.Total,
                已收金額 = po.ReceivedTotal,
                明細項數 = po.Lines.Count,
                建立者 = po.Clerk,
            }).ToArray();
            RefreshDetail();

            apGrid.ItemsSource = FilteredPayables().Select(ap => new
            {
                應付單號 = ap.Number,
                廠商 = ap.Supplier,
                採購單號 = ap.PoNumber,
                建立日期 = ap.Created,
                到期日 = ap.Due,
                應付金額 = ap.Amount,
                已付 = data.PayablePaid(ap.Number),
                未付 = data.PayableDue(ap),
                狀態 = data.PayableStatus(ap),
                逾期天數 = Math.Max(0, (DateTime.Today - ap.Due.Date).Days),
            }).ToArray();
            RefreshApDetail();

            var aging = AgingRows();
            agingGrid.ItemsSource = aging.Select(r => new
            {
                廠商 = r.廠商,
                未到期 = r.未到期,
                逾期1至30天 = r.逾期1至30天,
                逾期31至60天 = r.逾期31至60天,
                逾期61至90天 = r.逾期61至90天,
                逾期90天以上 = r.逾期90天以上,
                未付合計 = r.未付合計,
            }).Append(new
            {
                廠商 = "合計",
                未到期 = aging.Sum(r => r.未到期),
                逾期1至30天 = aging.Sum(r => r.逾期1至30天),
                逾期31至60天 = aging.Sum(r => r.逾期31至60天),
                逾期61至90天 = aging.Sum(r => r.逾期61至90天),
                逾期90天以上 = aging.Sum(r => r.逾期90天以上),
                未付合計 = aging.Sum(r => r.未付合計),
            }).ToArray();

            var overdue = data.Payables.Where(ap => data.PayableStatus(ap) == "逾期").ToList();
            if (status.Text == "" || status.Text.StartsWith("待核准"))
                status.Text = "待核准採購單 " + data.PurchaseOrders.Count(x => x.Status == "草稿")
                    + " 張　待收貨 " + data.PurchaseOrders.Count(x => x.Status is "已核准" or "部分收貨")
                    + " 張　未付應付 " + data.Payables.Sum(x => data.PayableDue(x)).ToString("N2")
                    + "　逾期 " + overdue.Count + " 筆 / " + overdue.Sum(x => data.PayableDue(x)).ToString("N2");
        }

        var tabs = new TabControl { Margin = new Thickness(16, 12, 16, 8) };
        tabs.Items.Add(new TabItem { Header = "採購單 PO", Content = poPanel });
        tabs.Items.Add(new TabItem { Header = "應付帳款", Content = apPanel });
        tabs.Items.Add(new TabItem { Header = "帳齡分析", Content = agingPanel });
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
        RefreshDraft();
        Reload();
        win.ShowDialog();
    }
}
