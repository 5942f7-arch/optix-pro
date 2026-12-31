using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Optix.Core;
using Optix.Storage;

namespace Optix.Desktop;

/// <summary>分店管理：多分店總覽、跨店調撥（申請→核准→出貨→收貨）、分店庫存與報表。</summary>
public sealed class BranchDoc : UserControl, IDoc
{
    readonly DirectoryDb.ISession session;
    readonly Shell shell;
    readonly TextBlock message = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
    string fromId = "", toId = "", stockId = "";
    string? selectedTransfer;

    sealed record Branch(string Id, string Path, string Store) { public override string ToString() => Path; }
    sealed record ProdItem(string Code, string Text) { public override string ToString() => Text; }

    public string DocTitle => "分店調撥";
    public bool Dirty => false;
    public void Reload() => Render();

    public BranchDoc(DirectoryDb.ISession api, Shell host)
    {
        session = api; shell = host;
        Render();
    }

    void Try(Action act)
    {
        message.Text = ""; message.Foreground = Ui.B("B.Navy700");
        try { act(); }
        catch (UnauthorizedAccessException ex) { Ui.Alert(Window.GetWindow(this), ex.Message); }
        catch (Exception ex) { message.Text = ex.Message; message.Foreground = Ui.B("B.Danger"); }
    }

    (List<Branch> Branches, Dictionary<string, Shop> Shops, Unit[] Units) Load()
    {
        var units = session.Read().Units;
        var map = units.ToDictionary(u => u.Id);
        string PathOf(Unit u) => u.ParentId == null || !map.ContainsKey(u.ParentId) ? u.Name : PathOf(map[u.ParentId]) + " / " + u.Name;
        var branches = units.Where(u => u.Kind == "warehouse")
            .Select(u => new Branch(u.Id, PathOf(u), u.ParentId != null && map.TryGetValue(u.ParentId, out var s) ? s.Name : u.Name))
            .OrderBy(b => b.Path).ToList();
        var shops = new Dictionary<string, Shop>();
        foreach (var b in branches)
        {
            try { shops[b.Id] = session.ShopData(b.Id); } catch { shops[b.Id] = new Shop(); }
        }
        return (branches, shops, units);
    }

    void UpdateShop(string id, Action<Shop, string> act)
    {
        var cur = session.ShopData(id);
        session.ShopData(id, cur.Revision, (shop, clerk) => act(shop, clerk));
    }

    static DataGrid Grid(double height) => new()
    {
        AutoGenerateColumns = true, IsReadOnly = true, CanUserSortColumns = true,
        CanUserResizeColumns = true, Height = height, Margin = new Thickness(10, 8, 10, 10)
    };

    static TextBlock Label(string text) => new()
    {
        Text = text, FontSize = 13, FontWeight = FontWeights.SemiBold,
        Foreground = Ui.B("B.Navy900"), VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(10, 0, 6, 0)
    };

    void Render()
    {
        var (branches, shops, units) = Load();
        if (branches.Count == 0)
        {
            Content = new TextBlock { Text = "尚無門市倉庫，請先到企業管理中心建立公司／門市／倉庫。", Margin = new Thickness(24), FontSize = 15 };
            return;
        }
        if (!branches.Any(b => b.Id == fromId)) fromId = branches[0].Id;
        if (!branches.Any(b => b.Id == toId) || toId == fromId) toId = branches.FirstOrDefault(b => b.Id != fromId)?.Id ?? fromId;
        if (!branches.Any(b => b.Id == stockId)) stockId = fromId;

        var root = new StackPanel { Margin = new Thickness(18, 14, 18, 18) };
        var head = new DockPanel();
        var title = new StackPanel();
        title.Children.Add(new TextBlock { Text = "分店管理・跨店調撥", FontSize = 21, FontWeight = FontWeights.SemiBold, Foreground = Ui.B("B.Navy900") });
        title.Children.Add(new TextBlock { Text = "調撥流程：申請 → 核准 → 出貨（扣來源店庫存）→ 收貨（入目的店庫存）", FontSize = 12.5, Foreground = Ui.B("B.InkMuted"), Margin = new Thickness(0, 3, 0, 0) });
        head.Children.Add(title);
        var print = Ui.Btn("列印預覽", () => Try(() => DocPrint.PrintSized(this, "分店調撥報表", Window.GetWindow(this))), "Btn.Base", "Print", "F10");
        print.HorizontalAlignment = HorizontalAlignment.Right; print.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(print);
        root.Children.Add(head);
        root.Children.Add(message);
        if (branches.Count < 2)
            root.Children.Add(new TextBlock
            {
                Text = "目前只有一家店：在下方「新增分店」建立第二家分店後，即可跨店調撥。",
                FontSize = 13, Foreground = Ui.B("B.Danger"), Margin = new Thickness(0, 8, 0, 0)
            });

        // ── 分店總覽 / 報表 ──
        var summary = Grid(branches.Count <= 3 ? 150 : 220);
        summary.ItemsSource = branches.Select(b =>
        {
            var s = shops[b.Id];
            return new
            {
                分店 = b.Path,
                商品品項 = s.Products.Count,
                總庫存 = s.Products.Keys.Sum(c => s.Stock(c)),
                庫存金額 = s.Products.Keys.Sum(c => s.Stock(c) * s.CostOf(c)).ToString("#,##0"),
                累計銷售 = s.Revenue.ToString("#,##0"),
                未收尾款 = s.Sales.Sum(x => s.Due(x)).ToString("#,##0"),
                低庫存 = s.Products.Values.Count(p => s.Stock(p.Code) <= p.Minimum),
                待處理調撥 = s.Transfers.Count(t => t.Status is "待核准" or "已核准" or "已出貨")
            };
        }).ToList();
        root.Children.Add(Section("分店總覽・營業報表", "Building", summary));

        // ── 調撥申請 ──
        var fromBox = BranchBox(branches, fromId, id => { fromId = id; Render(); });
        var toBox = BranchBox(branches, toId, id => { toId = id; });
        var fromShop = shops[fromId];
        var prodBox = new ComboBox { MinWidth = 300, Margin = new Thickness(0, 0, 8, 0) };
        prodBox.ItemsSource = fromShop.Products.Values.OrderBy(p => p.Code)
            .Select(p => new ProdItem(p.Code, $"{p.Code}　{p.Name}（庫存 {fromShop.Stock(p.Code)}）")).ToList();
        if (prodBox.Items.Count > 0) prodBox.SelectedIndex = 0;
        var qtyBox = new TextBox { Text = "1", Width = 70, Margin = new Thickness(0, 0, 8, 0) };
        var noteBox = new TextBox { Width = 180, Margin = new Thickness(0, 0, 8, 0) };
        var form = new WrapPanel { Margin = new Thickness(4, 8, 4, 0) };
        form.Children.Add(Label("來源店")); form.Children.Add(fromBox);
        form.Children.Add(Label("目的店")); form.Children.Add(toBox);
        form.Children.Add(Label("商品")); form.Children.Add(prodBox);
        form.Children.Add(Label("數量")); form.Children.Add(qtyBox);
        form.Children.Add(Label("備註")); form.Children.Add(noteBox);
        form.Children.Add(Ui.Btn("提出調撥申請", () => Try(() =>
        {
            if (fromId == toId) throw new ArgumentException("來源店與目的店不能相同，請先新增分店或改選目的店");
            if (prodBox.SelectedItem is not ProdItem item) throw new ArgumentException("請選擇商品");
            if (!int.TryParse(qtyBox.Text.Trim(), out var qty) || qty <= 0) throw new ArgumentException("數量請填正整數");
            var src = session.ShopData(fromId);
            if (!src.Products.TryGetValue(item.Code, out var prod)) throw new ArgumentException("來源店查無此商品");
            if (src.Stock(item.Code) < qty) throw new ArgumentException($"來源店庫存不足（現有 {src.Stock(item.Code)}）");
            var from = branches.First(b => b.Id == fromId); var to = branches.First(b => b.Id == toId);
            var t = new Transfer("T" + DateTime.Now.ToString("yyyyMMddHHmmss"), fromId, from.Path, toId, to.Path,
                item.Code, prod.Name, qty, src.CostOf(item.Code), "待核准", "", DateTime.Now, noteBox.Text.Trim(), "");
            UpdateShop(fromId, (s, clerk) => s.Transfers.Add(t with { Requester = clerk }));
            UpdateShop(toId, (s, clerk) => s.Transfers.Add(t with { Requester = clerk }));
            selectedTransfer = t.Number;
            message.Text = $"調撥單 {t.Number} 已提出，等待核准。";
            Render(); shell.Changed(this);
        }), "Btn.Primary", "Truck"));

        // 調撥單清單（合併各店鏡像，去重）
        var all = branches.SelectMany(b => shops[b.Id].Transfers)
            .GroupBy(t => t.Number).Select(g => g.First())
            .OrderByDescending(t => t.Created).ToList();
        var tGrid = Grid(210);
        tGrid.ItemsSource = all.Select(t => new
        {
            調撥單號 = t.Number, 狀態 = t.Status, 來源店 = t.FromName, 目的店 = t.ToName,
            條碼 = t.Code, 品名 = t.Name, 數量 = t.Qty, 申請人 = t.Requester,
            建立時間 = t.Created.ToString("yyyy/MM/dd HH:mm"), 備註 = t.Note
        }).ToList();
        tGrid.SelectionChanged += (_, _) =>
        {
            var row = tGrid.SelectedItem;
            selectedTransfer = row?.GetType().GetProperty("調撥單號")?.GetValue(row)?.ToString();
        };

        var ops = new WrapPanel { Margin = new Thickness(4, 0, 4, 6) };
        ops.Children.Add(Label("選取調撥單後："));
        ops.Children.Add(Ui.Btn("核准", () => Try(() => Transition(all, "待核准", "已核准", null, null)), "Btn.Base", "Check"));
        ops.Children.Add(Ui.Btn("出貨", () => Try(() => Transition(all, "已核准", "已出貨",
            (s, t, clerk) =>
            {
                if (s.Stock(t.Code) < t.Qty) throw new ArgumentException($"來源店庫存不足（現有 {s.Stock(t.Code)}）");
                s.Moves.Add(new Movement(t.Code, -t.Qty, t.Cost, "調撥出 " + t.Number, clerk, DateTime.Now));
            }, null)), "Btn.Base", "Truck"));
        ops.Children.Add(Ui.Btn("收貨入庫", () => Try(() => Transition(all, "已出貨", "已收貨", null,
            (s, t, clerk) =>
            {
                if (!s.Products.ContainsKey(t.Code))
                {
                    var src = session.ShopData(t.FromId);
                    if (src.Products.TryGetValue(t.Code, out var p)) s.Products[t.Code] = p;
                    else s.Products[t.Code] = new Product(t.Code, t.Name, "", "調撥", 0, 0);
                }
                s.Moves.Add(new Movement(t.Code, t.Qty, t.Cost, "調撥入 " + t.Number, clerk, DateTime.Now));
            })), "Btn.Primary", "Inbox"));
        ops.Children.Add(Ui.Btn("取消調撥", () => Try(() =>
        {
            var t = Pick(all);
            if (t.Status is not ("待核准" or "已核准")) throw new ArgumentException("已出貨的調撥不能取消");
            SetStatus(t, "已取消");
        }), "Btn.Base", "History"));

        var transferBody = new StackPanel();
        transferBody.Children.Add(form); transferBody.Children.Add(tGrid); transferBody.Children.Add(ops);
        root.Children.Add(Section("跨店調撥", "Truck", transferBody));

        // ── 分店庫存 ──
        var stockBox = BranchBox(branches, stockId, id => { stockId = id; Render(); });
        var stockShop = shops[stockId];
        var stockGrid = Grid(230);
        stockGrid.ItemsSource = stockShop.Products.Values.OrderBy(p => p.Category).ThenBy(p => p.Code).Select(p => new
        {
            條碼 = p.Code, 品名 = p.Name, 品牌 = p.Brand, 分類 = p.Category,
            庫存 = stockShop.Stock(p.Code), 安全庫存 = p.Minimum,
            狀態 = stockShop.Stock(p.Code) <= p.Minimum ? "低庫存" : "正常",
            售價 = p.Price.ToString("#,##0"),
            庫存金額 = (stockShop.Stock(p.Code) * stockShop.CostOf(p.Code)).ToString("#,##0")
        }).ToList();
        var stockBody = new StackPanel();
        var stockBar = new WrapPanel { Margin = new Thickness(4, 8, 4, 0) };
        stockBar.Children.Add(Label("查詢分店")); stockBar.Children.Add(stockBox);
        stockBody.Children.Add(stockBar); stockBody.Children.Add(stockGrid);
        root.Children.Add(Section("分店庫存查詢", "Box", stockBody));

        // ── 新增分店 ──
        var nameBox = new TextBox { Width = 220, Margin = new Thickness(0, 0, 8, 0) };
        var addBar = new WrapPanel { Margin = new Thickness(4, 8, 4, 10) };
        addBar.Children.Add(Label("新分店名稱")); addBar.Children.Add(nameBox);
        addBar.Children.Add(Ui.Btn("新增分店", () => Try(() =>
        {
            var name = nameBox.Text.Trim();
            if (name.Length == 0) throw new ArgumentException("請填新分店名稱（例如：屏東店）");
            if (units.Any(u => u.Kind == "store" && u.Name == name)) throw new ArgumentException("已有同名分店");
            var company = units.FirstOrDefault(u => u.Kind == "company") ?? throw new ArgumentException("查無公司組織");
            if (!Ui.Confirm(Window.GetWindow(this),
                $"建立分店「{name}」與其倉庫，並複製目前商品目錄、放入少量示範庫存供調撥測試？", "新增分店", "建立")) return;
            session.AddUnit("store", name, company.Id);
            var store = session.Read().Units.Last(u => u.Kind == "store" && u.Name == name);
            session.AddUnit("warehouse", name + "倉", store.Id);
            var wh = session.Read().Units.Last(u => u.Kind == "warehouse" && u.ParentId == store.Id);
            var src = session.ShopData(fromId);
            UpdateShop(wh.Id, (s, clerk) =>
            {
                foreach (var p in src.Products.Values) s.Products[p.Code] = p;
                foreach (var kv in src.Suppliers) s.Suppliers[kv.Key] = kv.Value;
                foreach (var p in src.Products.Values.OrderBy(x => x.Code).Take(5))
                    s.Moves.Add(new Movement(p.Code, 2, src.CostOf(p.Code), "調撥示範入庫", clerk, DateTime.Now));
            });
            toId = wh.Id; stockId = wh.Id;
            message.Text = $"分店「{name}」已建立，可開始跨店調撥測試。";
            Render(); shell.Changed(this);
        }), "Btn.Primary", "Building"));
        addBar.Children.Add(new TextBlock
        {
            Text = "（限企業老闆；新分店自動複製商品目錄＋少量示範庫存，正式營業前請盤點調整）",
            FontSize = 12, Foreground = Ui.B("B.InkMuted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0)
        });
        root.Children.Add(Section("新增分店", "Building", addBar));

        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    Border Section(string title, string icon, UIElement body)
    {
        var card = Ui.Card(title, body, icon);
        card.Margin = new Thickness(0, 14, 0, 0);
        return card;
    }

    ComboBox BranchBox(List<Branch> branches, string selected, Action<string> changed)
    {
        var box = new ComboBox { MinWidth = 260, Margin = new Thickness(0, 0, 8, 0), ItemsSource = branches };
        box.SelectedItem = branches.FirstOrDefault(b => b.Id == selected);
        box.SelectionChanged += (_, _) => { if (box.SelectedItem is Branch b && b.Id != selected) Try(() => changed(b.Id)); };
        return box;
    }

    Transfer Pick(List<Transfer> all)
    {
        if (selectedTransfer == null) throw new ArgumentException("請先在調撥單清單點選一筆");
        return all.FirstOrDefault(t => t.Number == selectedTransfer) ?? throw new ArgumentException("查無此調撥單，請重新載入");
    }

    void SetStatus(Transfer t, string status, Action<Shop, Transfer, string>? fromAct = null, Action<Shop, Transfer, string>? toAct = null)
    {
        var stamp = DateTime.Now.ToString("yyyy/MM/dd HH:mm");
        UpdateShop(t.FromId, (s, clerk) =>
        {
            fromAct?.Invoke(s, t, clerk);
            var i = s.Transfers.FindIndex(x => x.Number == t.Number);
            if (i >= 0) s.Transfers[i] = s.Transfers[i] with { Status = status, Updated = stamp };
            else s.Transfers.Add(t with { Status = status, Updated = stamp });
        });
        UpdateShop(t.ToId, (s, clerk) =>
        {
            toAct?.Invoke(s, t, clerk);
            var i = s.Transfers.FindIndex(x => x.Number == t.Number);
            if (i >= 0) s.Transfers[i] = s.Transfers[i] with { Status = status, Updated = stamp };
            else s.Transfers.Add(t with { Status = status, Updated = stamp });
        });
        message.Text = $"調撥單 {t.Number} 已更新為「{status}」。";
        Render(); shell.Changed(this);
    }

    void Transition(List<Transfer> all, string expect, string next,
        Action<Shop, Transfer, string>? fromAct, Action<Shop, Transfer, string>? toAct)
    {
        var t = Pick(all);
        if (t.Status != expect) throw new ArgumentException($"此調撥單目前是「{t.Status}」，需先完成前一步（{expect}）");
        if (next == "已核准" && session.ShopData(t.FromId).Stock(t.Code) < t.Qty)
            throw new ArgumentException("來源店庫存不足，無法核准");
        SetStatus(t, next, fromAct, toAct);
    }
}
