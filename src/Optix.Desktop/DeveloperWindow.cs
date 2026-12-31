using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Optix.Desktop;

/// <summary>開發者管理：開通買家公司/店家權限（本機登記，雲端部署後同步至 cloud /admin）。</summary>
internal sealed class DeveloperWindow : Window
{
    internal sealed class Tenant
    {
        public string Company { get; set; } = "";
        public string Store { get; set; } = "";
        public string Account { get; set; } = "";
        public string PasswordHash { get; set; } = "";
        public string Plan { get; set; } = "專業版";
        public string Expiry { get; set; } = DateTime.Today.AddYears(1).ToString("yyyy-MM-dd");
        public bool Active { get; set; } = true;
        public string 狀態 => !Active ? "停用" : DateTime.TryParse(Expiry, out var d) && d < DateTime.Today ? "已到期" : "啟用";
    }
    static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OptixPro", "developer-tenants.json");
    readonly List<Tenant> tenants = Load();
    readonly DataGrid grid = new() { AutoGenerateColumns = false, IsReadOnly = true };
    readonly Dictionary<string, TextBox> f = [];
    readonly ComboBox plan = new() { ItemsSource = new[] { "標準版", "專業版", "旗艦版" } };
    readonly CheckBox active = new() { Content = "啟用此買家", IsChecked = true };
    readonly TextBlock msg = new() { Foreground = Ui.B("B.Gold300"), Margin = new Thickness(12, 6, 12, 6) };

    static List<Tenant> Load()
    {
        try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<List<Tenant>>(File.ReadAllText(FilePath)) ?? [] : []; }
        catch { return []; }
    }
    void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(tenants, new JsonSerializerOptions { WriteIndented = true }));
        grid.ItemsSource = null; grid.ItemsSource = tenants;
    }
    static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("OPTIX|" + s)));
    static string AuthPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OptixPro", "developer-auth.txt");

    /// <summary>登入畫面與主畫面共用入口：不需店家登入，先驗開發者密碼（首次使用先設定）。</summary>
    public static void TryOpen(Window? owner)
    {
        if (Authenticate(owner)) new DeveloperWindow { Owner = owner }.ShowDialog();
    }
    static bool Authenticate(Window? owner)
    {
        string? saved = null;
        try { if (File.Exists(AuthPath)) saved = File.ReadAllText(AuthPath).Trim(); } catch { }
        bool first = string.IsNullOrEmpty(saved);
        var w = new Window { Title = "開發者管理 ｜ 身分驗證", Width = 420, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, WindowStartupLocation = owner != null && owner.IsLoaded ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen };
        if (owner != null && owner.IsLoaded) w.Owner = owner;
        try { w.Style = Ui.S("OptixWindow"); } catch { }
        var panel = new StackPanel { Margin = new Thickness(26, 22, 26, 22) };
        panel.Children.Add(new TextBlock { Text = "開發者管理", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Ui.B("B.Navy900") });
        panel.Children.Add(new TextBlock { Text = first ? "首次使用，請設定開發者密碼（至少 6 字元）。之後開通買家權限都要輸入此密碼。" : "請輸入開發者密碼，驗證後開通買家權限。", TextWrapping = TextWrapping.Wrap, Foreground = Ui.B("B.InkMuted"), Margin = new Thickness(0, 6, 0, 16) });
        panel.Children.Add(new TextBlock { Text = first ? "設定開發者密碼" : "開發者密碼", FontWeight = FontWeights.SemiBold });
        var pw = new PasswordBox { MaxLength = 128, MinHeight = 38, Margin = new Thickness(0, 5, 0, 12) }; panel.Children.Add(pw);
        PasswordBox? pw2 = null;
        if (first)
        {
            panel.Children.Add(new TextBlock { Text = "再次輸入", FontWeight = FontWeights.SemiBold });
            pw2 = new PasswordBox { MaxLength = 128, MinHeight = 38, Margin = new Thickness(0, 5, 0, 12) }; panel.Children.Add(pw2);
        }
        var err = new TextBlock { Foreground = Ui.B("B.Danger"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap }; panel.Children.Add(err);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var cancel = new Button { Content = "取消", IsCancel = true, MinWidth = 88, MinHeight = 36 }; row.Children.Add(cancel);
        var ok = new Button { Style = Ui.S("Btn.Primary"), Content = first ? "設定並進入" : "驗證並進入", MinWidth = 120, MinHeight = 36, Margin = new Thickness(8, 0, 0, 0) }; row.Children.Add(ok);
        panel.Children.Add(row);
        ok.Click += (_, _) =>
        {
            if (pw.Password.Length < 6) { err.Text = "密碼至少 6 字元。"; return; }
            if (first)
            {
                if (pw.Password != pw2!.Password) { err.Text = "兩次輸入不同，請重新確認。"; return; }
                try { Directory.CreateDirectory(Path.GetDirectoryName(AuthPath)!); File.WriteAllText(AuthPath, Hash("DEV|" + pw.Password)); }
                catch (Exception ex) { err.Text = "無法儲存開發者密碼：" + ex.Message; return; }
                w.DialogResult = true;
            }
            else if (Hash("DEV|" + pw.Password) == saved) w.DialogResult = true;
            else { err.Text = "開發者密碼錯誤。"; pw.Clear(); pw.Focus(); }
        };
        w.Content = panel;
        w.Loaded += (_, _) => pw.Focus();
        return w.ShowDialog() == true;
    }

    public DeveloperWindow()
    {
        Title = "開發者管理 ｜ 開通買家權限";
        Ui.Chrome(this, 1180, 720, 900, 560);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var root = new DockPanel { Background = Ui.B("G.TopBar") };
        Content = root;
        var head = new DockPanel { Margin = new Thickness(18, 14, 18, 10) };
        var titles = new StackPanel();
        titles.Children.Add(new TextBlock { Text = "開發者管理", FontSize = 24, FontWeight = FontWeights.Bold, Foreground = Ui.B("B.Gold300") });
        titles.Children.Add(new TextBlock { Text = "開通買家：公司／店名／帳號密碼／方案／到期日／啟用停用　（雲端部署後同步至 Cloudflare 後台）", Foreground = Brushes.White, Margin = new Thickness(0, 4, 0, 0) });
        head.Children.Add(titles);
        DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);
        DockPanel.SetDock(msg, Dock.Bottom); root.Children.Add(msg);

        var body = new Grid { Margin = new Thickness(18, 0, 18, 18) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });
        foreach (var (h, p, w) in new[] { ("公司", "Company", 150), ("店名", "Store", 140), ("帳號", "Account", 120), ("方案", "Plan", 90), ("到期日", "Expiry", 110), ("狀態", "狀態", 80) })
            grid.Columns.Add(new DataGridTextColumn { Header = h, Binding = new System.Windows.Data.Binding(p), Width = w });
        grid.ItemsSource = tenants;
        grid.SelectionChanged += (_, _) => { if (grid.SelectedItem is Tenant t) Fill(t); };
        body.Children.Add(new Border { Style = Ui.S("Panel"), Child = grid });

        var form = new StackPanel { Margin = new Thickness(16) };
        void Field(string label, string key)
        {
            form.Children.Add(new TextBlock { Text = label, Foreground = Ui.B("B.Navy900"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 4) });
            var box = new TextBox { Height = 34 }; f[key] = box; form.Children.Add(box);
        }
        Field("公司名稱", "Company"); Field("店名（可改）", "Store"); Field("登入帳號", "Account"); Field("初始／重設密碼（留空不改）", "Password");
        form.Children.Add(new TextBlock { Text = "方案", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 4) });
        plan.SelectedIndex = 1; plan.Height = 34; form.Children.Add(plan);
        Field("到期日 yyyy-MM-dd", "Expiry"); f["Expiry"].Text = DateTime.Today.AddYears(1).ToString("yyyy-MM-dd");
        active.Margin = new Thickness(0, 12, 0, 12); form.Children.Add(active);
        void Btn(string text, Action act, string style = "Btn.Primary")
        {
            var b = Ui.Btn(text, () => { try { act(); } catch (Exception ex) { msg.Text = ex.Message; } }, style);
            b.Height = 40; b.Margin = new Thickness(0, 0, 0, 8); b.HorizontalAlignment = HorizontalAlignment.Stretch; form.Children.Add(b);
        }
        Btn("＋ 開通／儲存買家", SaveTenant);
        Btn("續期一年", () => { if (grid.SelectedItem is Tenant t) { t.Expiry = (DateTime.TryParse(t.Expiry, out var d) && d > DateTime.Today ? d : DateTime.Today).AddYears(1).ToString("yyyy-MM-dd"); Save(); Fill(t); msg.Text = "已續期：" + t.Store + " 至 " + t.Expiry; } });
        Btn("啟用／停用切換", () => { if (grid.SelectedItem is Tenant t) { t.Active = !t.Active; Save(); Fill(t); msg.Text = t.Store + " 已" + (t.Active ? "啟用" : "停用，買家將無法登入"); } }, "Btn.Base");
        Btn("清空表單（新增下一家）", () => { foreach (var b in f.Values) b.Text = ""; f["Expiry"].Text = DateTime.Today.AddYears(1).ToString("yyyy-MM-dd"); active.IsChecked = true; grid.SelectedItem = null; }, "Btn.Base");
        var card = new Border { Style = Ui.S("Panel"), Child = new ScrollViewer { Content = form } };
        Grid.SetColumn(card, 2); body.Children.Add(card);
        root.Children.Add(body);
    }
    void Fill(Tenant t)
    {
        f["Company"].Text = t.Company; f["Store"].Text = t.Store; f["Account"].Text = t.Account; f["Password"].Text = "";
        f["Expiry"].Text = t.Expiry; plan.SelectedItem = t.Plan; active.IsChecked = t.Active;
    }
    void SaveTenant()
    {
        string V(string k) => f[k].Text.Trim();
        if (V("Company") == "" || V("Store") == "" || V("Account") == "") throw new ArgumentException("公司、店名、帳號必填");
        if (!DateTime.TryParse(V("Expiry"), out _)) throw new ArgumentException("到期日格式 yyyy-MM-dd");
        var t = tenants.FirstOrDefault(x => x.Account.Equals(V("Account"), StringComparison.OrdinalIgnoreCase));
        if (t == null)
        {
            if (V("Password").Length < 6) throw new ArgumentException("新買家密碼至少 6 字元");
            t = new Tenant(); tenants.Add(t);
        }
        t.Company = V("Company"); t.Store = V("Store"); t.Account = V("Account");
        if (V("Password") != "") t.PasswordHash = Hash(V("Password"));
        t.Plan = plan.SelectedItem?.ToString() ?? "專業版"; t.Expiry = V("Expiry"); t.Active = active.IsChecked == true;
        Save(); grid.SelectedItem = t;
        msg.Text = "已開通：" + t.Company + "／" + t.Store + "（" + t.Account + "，" + t.Plan + "，到期 " + t.Expiry + "）";
    }
}
