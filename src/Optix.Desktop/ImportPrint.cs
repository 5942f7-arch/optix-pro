using System.Data;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Microsoft.Win32;
using Optix.Core;
using Optix.Storage;

namespace Optix.Desktop;

/// <summary>單據列印：列印當下選 A4 / A5（A4 一半）。</summary>
public static class DocPrint
{
    public static void PrintSized(FrameworkElement visual, string title, Window? owner = null)
    {
        var w = new Window { Title = "列印尺寸", Width = 430, Height = 260, WindowStartupLocation = WindowStartupLocation.CenterScreen, ResizeMode = ResizeMode.NoResize, Owner = owner };
        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(new TextBlock { Text = title, FontSize = 13, Opacity = .7, Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(new TextBlock { Text = "選擇列印尺寸", FontSize = 19, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 14) });
        string? size = null;
        foreach (var (label, val) in new[] { ("A4（210 × 297 mm）", "A4"), ("A5（A4 一半，148 × 210 mm）", "A5") })
        {
            var b = Ui.Btn(label, () => { size = val; w.DialogResult = true; }, "Btn.Primary", "Print");
            b.Height = 48; b.Margin = new Thickness(0, 0, 0, 10); b.HorizontalAlignment = HorizontalAlignment.Stretch;
            panel.Children.Add(b);
        }
        w.Content = panel;
        if (w.ShowDialog() != true || size == null) return;
        // Preview window: obvious toolbar (A4/A5 switch, print, close) + X top-right + Esc
        string cur = size;
        var viewer = new DocumentViewer { Document = BuildDocument(visual, title, cur) };
        var preview = new Window { Title = "列印預覽 - " + title + " (" + cur + ")", Width = 920, Height = 1020, WindowStartupLocation = WindowStartupLocation.CenterScreen, Owner = owner, ShowInTaskbar = true };
        var root = new DockPanel();
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 10, 12, 10), HorizontalAlignment = HorizontalAlignment.Right };
        var a4 = Ui.Btn("A4", () => { cur = "A4"; viewer.Document = BuildDocument(visual, title, cur); preview.Title = "列印預覽 - " + title + " (A4)"; }, "Btn.Primary", "Print");
        var a5 = Ui.Btn("A5（A4一半）", () => { cur = "A5"; viewer.Document = BuildDocument(visual, title, cur); preview.Title = "列印預覽 - " + title + " (A5)"; }, "Btn.Primary", "Print");
        var print = Ui.Btn("🖨 列印", () => { try { var dlg = new System.Windows.Controls.PrintDialog(); dlg.PrintTicket.PageMediaSize = new System.Printing.PageMediaSize(cur == "A5" ? System.Printing.PageMediaSizeName.ISOA5 : System.Printing.PageMediaSizeName.ISOA4); if (dlg.ShowDialog() == true) dlg.PrintDocument(viewer.Document.DocumentPaginator, title); } catch (Exception ex) { MessageBox.Show("列印失敗：" + ex.Message); } }, "Btn.Primary", "Print");
        var close = Ui.Btn("✕ 關閉", () => preview.Close(), "Btn.Primary", "Check");
        foreach (var b in new[] { a4, a5, print, close }) { b.Height = 44; b.MinWidth = 110; b.Margin = new Thickness(0, 0, 10, 0); bar.Children.Add(b); }
        close.Background = Brushes.DarkRed; close.Foreground = Brushes.White; close.FontWeight = FontWeights.Bold;
        var topBar = new DockPanel { Background = Brushes.WhiteSmoke };
        topBar.Children.Add(new TextBlock { Text = "列印預覽：" + title, FontSize = 16, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) });
        DockPanel.SetDock(bar, Dock.Right); topBar.Children.Add(bar);
        DockPanel.SetDock(topBar, Dock.Top); root.Children.Add(topBar);
        root.Children.Add(viewer);
        preview.Content = root;
        preview.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) preview.Close(); };
        preview.ShowDialog();
    }

    static FixedDocument BuildDocument(FrameworkElement visual, string title, string size)
    {
        double pageW = size == "A5" ? 559 : 793;   // A5 / A4 at 96dpi
        double pageH = size == "A5" ? 793 : 1122;
        double vw = visual.ActualWidth > 10 ? visual.ActualWidth : 1000;
        double vh = visual.ActualHeight > 10 ? visual.ActualHeight : 700;
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(vw * 2), (int)Math.Ceiling(vh * 2), 192, 192, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) { dc.PushTransform(new ScaleTransform(2, 2)); dc.DrawRectangle(new VisualBrush(visual), null, new Rect(0, 0, vw, vh)); dc.Pop(); }
        bmp.Render(dv);
        double margin = 36, headH = 44;
        double imgW = pageW - margin * 2, imgH = pageH - margin * 2 - headH;
        double scale = imgW / vw;                    // fit width, paginate height
        int slicePx = Math.Max(1, (int)(imgH / scale * 2));
        var doc = new FixedDocument();
        doc.DocumentPaginator.PageSize = new Size(pageW, pageH);
        for (int y = 0, pageNo = 1; y < bmp.PixelHeight; y += slicePx, pageNo++)
        {
            int h = Math.Min(slicePx, bmp.PixelHeight - y);
            var page = new FixedPage { Width = pageW, Height = pageH, Background = Brushes.White };
            var head = new TextBlock { Text = title + "  " + size + "  " + DateTime.Now.ToString("yyyy/MM/dd HH:mm") + "  第" + pageNo + "頁", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Brushes.Black };
            FixedPage.SetLeft(head, margin); FixedPage.SetTop(head, margin); page.Children.Add(head);
            var img = new Image { Source = new CroppedBitmap(bmp, new Int32Rect(0, y, bmp.PixelWidth, h)), Width = imgW, Height = h / 2.0 * scale, Stretch = Stretch.Fill };
            FixedPage.SetLeft(img, margin); FixedPage.SetTop(img, margin + headH); page.Children.Add(img);
            var content = new PageContent(); ((IAddChild)content).AddChild(page); doc.Pages.Add(content);
        }
        return doc;
    }
}

/// <summary>舊系統資料移轉：Excel / CSV / TSV / TXT，自動辨識客戶・商品・處方・銷貨，先預覽再匯入。</summary>
public sealed class ImportWindow : Window
{
    readonly DirectoryDb.ISession session;
    readonly string warehouse;
    readonly Action? done;
    readonly ComboBox kind = new() { Width = 220, Margin = new Thickness(0, 0, 10, 0) };
    readonly TextBlock info = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 10), FontSize = 13 };
    readonly DataGrid grid = new() { AutoGenerateColumns = true, IsReadOnly = true, MinHeight = 320 };
    List<string[]> rows = [];
    string[] head = [];

    public ImportWindow(DirectoryDb.ISession api, string warehouseId, Action? onDone = null)
    {
        session = api; warehouse = warehouseId; done = onDone;
        Title = "舊資料移轉匯入"; Width = 980; Height = 680;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var root = new DockPanel { Margin = new Thickness(18) };
        var top = new StackPanel();
        top.Children.Add(new TextBlock { Text = "舊資料移轉匯入", FontSize = 21, FontWeight = FontWeights.Bold });
        top.Children.Add(new TextBlock { Text = "不管哪一套眼鏡系統，先匯出 Excel / CSV 就能轉進來。選檔後自動辨識欄位、先預覽，確認才匯入，不會覆蓋刪除現有資料。", TextWrapping = TextWrapping.Wrap, Opacity = .75, Margin = new Thickness(0, 6, 0, 14) });
        var bar = new StackPanel { Orientation = Orientation.Horizontal };
        kind.ItemsSource = new[] { "自動辨識", "客戶會員", "商品庫存", "驗光處方", "銷貨訂單" };
        kind.SelectedIndex = 0;
        bar.Children.Add(new TextBlock { Text = "資料種類", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        bar.Children.Add(kind);
        var pick = Ui.Btn("選擇檔案（Excel / CSV）", Pick, "Btn.Primary", "Inbox");
        pick.Margin = new Thickness(0, 0, 10, 0); bar.Children.Add(pick);
        var go = Ui.Btn("確認匯入預覽資料", Import, "Btn.Primary", "Check");
        bar.Children.Add(go);
        top.Children.Add(bar);
        top.Children.Add(info);
        DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        root.Children.Add(grid);
        Content = root;
    }

    void Pick()
    {
        var dlg = new OpenFileDialog { Filter = "Excel / CSV|*.xlsx;*.csv;*.tsv;*.txt|所有檔案|*.*", Title = "選擇舊系統匯出的檔案" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            rows = Read(dlg.FileName);
            if (rows.Count < 2) { info.Text = "檔案沒有資料列。"; return; }
            head = rows[0].Select(h => h.Trim()).ToArray();
            var dt = new DataTable();
            foreach (var h in head) dt.Columns.Add(dt.Columns.Contains(h) || h == "" ? h + dt.Columns.Count : h);
            foreach (var r in rows.Skip(1).Take(200))
            {
                var dr = dt.NewRow();
                for (int i = 0; i < dt.Columns.Count && i < r.Length; i++) dr[i] = r[i];
                dt.Rows.Add(dr);
            }
            grid.ItemsSource = dt.DefaultView;
            info.Text = $"已讀取 {Path.GetFileName(dlg.FileName)}：{rows.Count - 1} 筆，欄位：{string.Join("、", head.Where(h => h != ""))}\n辨識為「{Detect()}」，請確認預覽無誤再按確認匯入。";
        }
        catch (Exception ex) { info.Text = "讀檔失敗：" + ex.Message; }
    }

    string Detect()
    {
        if (kind.SelectedIndex > 0) return (string)kind.SelectedItem;
        string h = string.Join("|", head);
        if (Has(h, "處方", "右眼", "左眼", "SPH", "CYL", "度數", "驗光")) return "驗光處方";
        if (Has(h, "單號", "訂單", "銷貨", "金額", "總額", "訂金", "尾款")) return "銷貨訂單";
        if (Has(h, "條碼", "商品", "品名", "庫存", "售價", "鏡框", "鏡片")) return "商品庫存";
        return "客戶會員";
    }
    static bool Has(string s, params string[] keys) => keys.Any(k => s.Contains(k, StringComparison.OrdinalIgnoreCase));

    string Get(string[] r, params string[] names)
    {
        for (int i = 0; i < head.Length && i < r.Length; i++)
            if (names.Any(n => head[i].Contains(n, StringComparison.OrdinalIgnoreCase))) return r[i].Trim();
        return "";
    }
    static decimal Num(string s) => decimal.TryParse(new string(s.Where(c => char.IsDigit(c) || c == '.' || c == '-').ToArray()), NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : 0;
    static DateTime When(string s) => DateTime.TryParse(s, CultureInfo.CurrentCulture, DateTimeStyles.None, out var d) ? d : DateTime.Now;

    void Import()
    {
        if (rows.Count < 2) { info.Text = "請先選擇檔案並預覽。"; return; }
        string type = Detect();
        int ok = 0, skip = 0;
        try
        {
            session.ShopData(warehouse, session.ShopData(warehouse).Revision, (d, _) =>
            {
                foreach (var r in rows.Skip(1))
                {
                    try
                    {
                        if (type == "客戶會員")
                        {
                            string phone = Get(r, "電話", "手機", "Phone", "Mobile");
                            string name = Get(r, "姓名", "客戶", "會員", "Name");
                            if (phone == "" || name == "") { skip++; continue; }
                            if (!d.Members.ContainsKey(phone))
                                d.Members[phone] = new Member(phone, name, Get(r, "等級", "Level") is { Length: > 0 } lv ? lv : "一般會員", "", "", Get(r, "編號", "卡號", "Number"), Get(r, "生日", "Birthday"), true, Get(r, "備註", "地址", "Note"));
                            ok++;
                        }
                        else if (type == "商品庫存")
                        {
                            string code = Get(r, "條碼", "編號", "貨號", "Code", "SKU");
                            string name = Get(r, "品名", "商品", "名稱", "Name");
                            if (name == "") { skip++; continue; }
                            if (code == "") code = "IMP" + (d.Products.Count + 1).ToString("D5");
                            if (!d.Products.ContainsKey(code))
                            {
                                d.Products[code] = new Product(code, name, Get(r, "品牌", "Brand"), Get(r, "分類", "類別", "Category") is { Length: > 0 } c ? c : "商品", Num(Get(r, "售價", "價格", "Price")), (int)Num(Get(r, "安全量", "最低")));
                                int qty = (int)Num(Get(r, "庫存", "數量", "Stock", "Qty"));
                                if (qty > 0) d.Moves.Add(new Movement(code, qty, Num(Get(r, "成本", "進價", "Cost")), "舊資料移轉", "匯入", DateTime.Now));
                            }
                            ok++;
                        }
                        else if (type == "驗光處方")
                        {
                            string phone = Get(r, "電話", "手機", "Phone");
                            if (phone == "") { skip++; continue; }
                            string right = Get(r, "右眼", "OD", "Right"), left = Get(r, "左眼", "OS", "Left");
                            if (right == "" && left == "") { right = Get(r, "處方", "度數", "SPH"); }
                            d.Exams.Add(new Exam(phone, right, left, Get(r, "鏡框", "Frame"), Get(r, "鏡片", "Lens"), When(Get(r, "日期", "Date"))));
                            ok++;
                        }
                        else
                        {
                            string no = Get(r, "單號", "訂單", "編號", "Number");
                            decimal total = Num(Get(r, "總額", "金額", "合計", "Total"));
                            if (total <= 0) { skip++; continue; }
                            if (no == "") no = "OLD" + DateTime.Now.ToString("yyyyMMdd") + (d.Sales.Count + 1).ToString("D4");
                            if (d.Sales.Any(s => s.Number == no)) { skip++; continue; }
                            string code = "OLD-SALE";
                            if (!d.Products.ContainsKey(code)) d.Products[code] = new Product(code, "舊系統銷貨", "", "移轉", total, 0);
                            else d.Products[code] = d.Products[code] with { Price = total };
                            string phone = Get(r, "電話", "手機", "Phone");
                            if (phone != "" && !d.Members.ContainsKey(phone))
                                d.Members[phone] = new Member(phone, Get(r, "姓名", "客戶", "Name") is { Length: > 0 } n ? n : "舊客戶", "一般會員", "", "");
                            var sale = new Sale(no, phone, [new Line(code, 1, total)], 0, When(Get(r, "日期", "Date")), "匯入", false, false, Get(r, "處方", "備註"));
                            d.Sales.Add(sale);
                            decimal paid = Num(Get(r, "已收", "訂金", "收款", "Paid"));
                            if (paid > 0) d.Payments.Add(new Payment(no, Math.Min(paid, total), Get(r, "付款", "方式") is { Length: > 0 } m ? m : "現金", "匯入", sale.Date));
                            ok++;
                        }
                    }
                    catch { skip++; }
                }
            });
            info.Text = $"匯入完成：{type} 成功 {ok} 筆，略過 {skip} 筆（缺關鍵欄位或已存在）。";
            done?.Invoke();
        }
        catch (Exception ex) { info.Text = "匯入失敗：" + ex.Message; }
    }

    static List<string[]> Read(string path)
    {
        if (path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) return ReadXlsx(path);
        var bytes = File.ReadAllBytes(path);
        string text;
        try { text = new UTF8Encoding(false, true).GetString(bytes); }
        catch { try { text = Encoding.GetEncoding(950).GetString(bytes); } catch { text = Encoding.Default.GetString(bytes); } }
        char sep = path.EndsWith(".tsv", StringComparison.OrdinalIgnoreCase) || text.Contains('\t') ? '\t' : ',';
        return text.Replace("\r\n", "\n").Split('\n').Where(l => l.Trim() != "").Select(l => SplitCsv(l, sep)).ToList();
    }
    static string[] SplitCsv(string line, char sep)
    {
        var cells = new List<string>(); var sb = new StringBuilder(); bool q = false;
        foreach (char c in line)
        {
            if (c == '"') q = !q;
            else if (c == sep && !q) { cells.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        cells.Add(sb.ToString());
        return cells.ToArray();
    }
    static List<string[]> ReadXlsx(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var shared = new List<string>();
        var ss = zip.GetEntry("xl/sharedStrings.xml");
        if (ss != null)
        {
            using var s = ss.Open();
            var doc = XDocument.Load(s);
            XNamespace ns = doc.Root!.Name.Namespace;
            foreach (var si in doc.Descendants(ns + "si")) shared.Add(string.Concat(si.Descendants(ns + "t").Select(t => t.Value)));
        }
        var sheet = zip.Entries.First(e => e.FullName.StartsWith("xl/worksheets/sheet") && e.FullName.EndsWith(".xml"));
        using var stream = sheet.Open();
        var xdoc = XDocument.Load(stream);
        XNamespace x = xdoc.Root!.Name.Namespace;
        var result = new List<string[]>();
        foreach (var row in xdoc.Descendants(x + "row"))
        {
            var cells = new List<string>();
            foreach (var c in row.Elements(x + "c"))
            {
                string t = (string?)c.Attribute("t") ?? "";
                string v = c.Element(x + "v")?.Value ?? string.Concat(c.Descendants(x + "t").Select(e => e.Value));
                if (t == "s" && int.TryParse(v, out int i) && i < shared.Count) v = shared[i];
                cells.Add(v);
            }
            if (cells.Any(c => c.Trim() != "")) result.Add(cells.ToArray());
        }
        return result;
    }
}
