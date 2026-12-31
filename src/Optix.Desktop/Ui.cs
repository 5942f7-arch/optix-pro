using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Optix.Desktop;

/// <summary>OPTIX PRO 設計系統的程式端元件。所有視覺值皆取自 Themes/*.xaml。</summary>
static class Ui
{
    public static T Res<T>(string key) where T : class => (T)Application.Current.FindResource(key);
    public static Brush B(string key) => Res<Brush>(key);
    public static Style S(string key) => Res<Style>(key);

    /// <summary>套用 OPTIX 視窗外框並依螢幕工作區決定初始尺寸，支援 1366×768 至 2K。</summary>
    public static void Chrome(Window w, double width, double height, double minWidth = 1024, double minHeight = 640)
    {
        w.Style = S("OptixWindow");
        var area = SystemParameters.WorkArea;
        w.Width = Math.Min(width, area.Width - 16);
        w.Height = Math.Min(height, area.Height - 16);
        w.MinWidth = Math.Min(minWidth, area.Width - 16);
        w.MinHeight = Math.Min(minHeight, area.Height - 16);
        if (area.Width <= 1400 || area.Height <= 800) w.WindowState = WindowState.Maximized;
        w.CommandBindings.Add(new CommandBinding(SystemCommands.CloseWindowCommand, (_, _) => SystemCommands.CloseWindow(w)));
        w.CommandBindings.Add(new CommandBinding(SystemCommands.MinimizeWindowCommand, (_, _) => SystemCommands.MinimizeWindow(w)));
        w.CommandBindings.Add(new CommandBinding(SystemCommands.MaximizeWindowCommand, (_, _) => SystemCommands.MaximizeWindow(w)));
        w.CommandBindings.Add(new CommandBinding(SystemCommands.RestoreWindowCommand, (_, _) => SystemCommands.RestoreWindow(w)));
    }

    public static Path Icon(string key, string style = "Icon", Brush? stroke = null)
    {
        var p = new Path { Style = S(style), Data = Res<Geometry>("I." + key) };
        if (stroke != null) p.Stroke = stroke;
        return p;
    }

    static object Label(string? icon, string text, string? hint, string iconStyle = "Icon")
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (icon != null) row.Children.Add(Icon(icon, iconStyle));
        row.Children.Add(new TextBlock { Text = text, Margin = new Thickness(icon == null ? 0 : 7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        if (hint != null) row.Children.Add(new TextBlock { Text = hint, Margin = new Thickness(6, 1, 0, 0), FontSize = 11, Opacity = .6, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    public static Button Btn(string text, Action click, string style = "Btn.Base", string? icon = null, string? hint = null)
    {
        var b = new Button { Style = S(style), Content = Label(icon, text, hint), Tag = text };
        b.Click += (_, _) => click();
        return b;
    }
    public static Button Tool(string icon, string text, Action click, string? hint = null) => Btn(text, click, "Btn.Tool", icon, hint);

    public static Border Divider(bool vertical = true) => new()
    {
        Width = vertical ? 1 : double.NaN, Height = vertical ? 20 : 1, Background = B("B.Ti300"),
        Margin = vertical ? new Thickness(6, 0, 6, 0) : new Thickness(0, 6, 0, 6)
    };

    /// <summary>白底卡片，深色標題列可放右側動作。</summary>
    public static Border Card(string title, UIElement body, string? icon = null, params UIElement[] actions)
    {
        var head = new DockPanel { Margin = new Thickness(14, 0, 10, 0), Height = 42, LastChildFill = true };
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var a in actions) right.Children.Add(a);
        DockPanel.SetDock(right, Dock.Right); head.Children.Add(right);
        var t = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (icon != null) t.Children.Add(new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = B("B.Navy050"), BorderBrush = B("B.Navy100"), BorderThickness = new Thickness(1), Child = Icon(icon, "IconSm", B("B.Navy700")) });
        var label = new TextBlock { Text = title, Style = S("Text.Title"), Margin = new Thickness(icon == null ? 0 : 10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        t.Children.Add(label); head.Children.Add(t);
        var dock = new DockPanel();
        var headBorder = new Border { Child = head, BorderBrush = B("B.BorderSoft"), BorderThickness = new Thickness(0, 0, 0, 1), Background = B("G.Header"), CornerRadius = new CornerRadius(10, 10, 0, 0) };
        DockPanel.SetDock(headBorder, Dock.Top); dock.Children.Add(headBorder);
        dock.Children.Add(body);
        var card = new Border { Style = S("Panel"), Child = dock, Tag = label };
        return card;
    }
    public static void Retitle(Border card, string title) { if (card.Tag is TextBlock t) t.Text = title; }

    public static TextBlock Text(string text, string style = "Text.Label") => new() { Text = text, Style = S(style) };

    public static Border Pill(string text, bool good)
    {
        return new Border
        {
            Style = S("Pill"), Background = B(good ? "B.SuccessBg" : "B.DangerBg"),
            Child = new TextBlock { Text = text, FontSize = 11.5, Foreground = B(good ? "B.Success" : "B.Danger") }
        };
    }

    /// <summary>KPI 方塊。</summary>
    public static Border Stat(string label, string value, string icon, out TextBlock valueBlock)
    {
        valueBlock = new TextBlock { Text = value, Style = S("Text.Number"), FontSize = 20 };
        var col = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        col.Children.Add(new TextBlock { Text = label, Style = S("Text.Caption") });
        col.Children.Add(valueBlock);
        var badge = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Background = B("B.Navy050"), BorderBrush = B("B.Navy100"), BorderThickness = new Thickness(1), Child = Icon(icon, "Icon", B("B.Navy700")) };
        var row = new DockPanel(); row.Children.Add(badge); row.Children.Add(col);
        return new Border { Style = S("Panel"), Padding = new Thickness(14, 11, 14, 11), Child = row, Margin = new Thickness(0, 0, 12, 0) };
    }

    // ───────── 對話框 ─────────
    static Window Dialog(Window? owner, string title, double width)
    {
        var w = new Window
        {
            Style = S("OptixWindow"), Title = title, Width = width, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            WindowStartupLocation = owner != null && owner.IsLoaded ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen
        };
        if (owner != null && owner.IsLoaded) w.Owner = owner;
        w.CommandBindings.Add(new CommandBinding(SystemCommands.CloseWindowCommand, (_, _) => w.Close()));
        return w;
    }
    static FrameworkElement DialogBody(string icon, Brush tint, string message, UIElement? extra, params Button[] buttons)
    {
        var root = new DockPanel();
        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var b in buttons) { b.MinWidth = 88; b.Margin = new Thickness(8, 0, 0, 0); bar.Children.Add(b); }
        var foot = new Border { Background = B("B.Navy050"), BorderBrush = B("B.BorderSoft"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 10, 16, 10), Child = bar };
        DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);
        var body = new DockPanel { Margin = new Thickness(20, 18, 20, 18) };
        var badge = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), Background = B("B.Navy050"), VerticalAlignment = VerticalAlignment.Top, Child = Icon(icon, "Icon", tint) };
        body.Children.Add(badge);
        var col = new StackPanel { Margin = new Thickness(14, 2, 0, 0) };
        col.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 22, Foreground = B("B.Ink") });
        if (extra != null) col.Children.Add(extra);
        body.Children.Add(col); root.Children.Add(body);
        return root;
    }
    /// <summary>授權碼輸入視窗：顯示目前狀態，貼上授權碼後啟用。成功回傳 true。</summary>
    public static bool LicenseDialog(Window? owner, string tenant)
    {
        var w = Dialog(owner, "授權與試用", 520);
        var st = Optix.Storage.Licensing.Check(tenant);
        var info = new TextBlock { Text = "企業：" + tenant + "\n狀態：" + st.Short + "\n" + st.Message, TextWrapping = TextWrapping.Wrap, FontSize = 13, LineHeight = 21, Foreground = B("B.Ink"), Margin = new Thickness(0, 0, 0, 8) };
        var code = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 76, MaxHeight = 120, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var err = new TextBlock { Foreground = B("B.Danger"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = "貼上授權碼（向系統商取得，須與企業名稱相符）", FontSize = 12, Foreground = B("B.Ti600"), Margin = new Thickness(0, 0, 0, 4) });
        panel.Children.Add(code); panel.Children.Add(err);
        var ok = new Button { Style = S("Btn.Primary"), Content = "啟用授權" };
        var close = new Button { Content = "關閉", IsCancel = true };
        bool done = false;
        ok.Click += (_, _) =>
        {
            try { var r = Optix.Storage.Licensing.Activate(tenant, code.Text); done = true; w.Close(); Alert(owner, "授權成功：" + r.Short, "授權與試用", false); }
            catch (Exception ex) { err.Text = ex.Message; }
        };
        w.Content = DialogBody("Shield", B("B.Navy700"), info.Text, panel, close, ok);
        w.Loaded += (_, _) => code.Focus();
        w.ShowDialog();
        return done;
    }
    public static bool Confirm(Window? owner, string message, string title = "請確認", string ok = "確認")
    {
        var w = Dialog(owner, title, 440);
        var yes = new Button { Style = S("Btn.Primary"), Content = ok, IsDefault = false };
        var no = new Button { Content = "取消", IsCancel = true };
        yes.Click += (_, _) => w.DialogResult = true;
        w.Content = DialogBody("Shield", B("B.Navy700"), message, null, no, yes);
        w.Loaded += (_, _) => no.Focus();
        return w.ShowDialog() == true;
    }
    public static void Alert(Window? owner, string message, string title = "OPTIX PRO", bool error = true)
    {
        var w = Dialog(owner, title, 420);
        var ok = new Button { Style = S("Btn.Primary"), Content = "確定", IsDefault = true, IsCancel = true };
        ok.Click += (_, _) => w.Close();
        w.Content = DialogBody(error ? "Ban" : "Check", B(error ? "B.Danger" : "B.Success"), message, null, ok);
        w.ShowDialog();
    }
    /// <summary>首次登入變更密碼。</summary>
    public static string? NewPassword(Window? owner)
    {
        var w = Dialog(owner, "首次登入 ｜ 變更密碼", 440);
        var first = new PasswordBox { MaxLength = 128, Margin = new Thickness(0, 4, 0, 10) };
        var again = new PasswordBox { MaxLength = 128, Margin = new Thickness(0, 4, 0, 4) };
        var error = new TextBlock { Foreground = B("B.Danger"), FontSize = 12 };
        var panel = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        panel.Children.Add(Text("新密碼（6 至 128 字元）")); panel.Children.Add(first);
        panel.Children.Add(Text("再次輸入新密碼")); panel.Children.Add(again); panel.Children.Add(error);
        var ok = new Button { Style = S("Btn.Primary"), Content = "確認變更", IsDefault = false };
        var no = new Button { Content = "取消", IsCancel = true };
        ok.Click += (_, _) => { if (first.Password == again.Password && first.Password.Length > 0) w.DialogResult = true; else error.Text = "兩次輸入不同，請重新確認。"; };
        w.PreviewKeyDown += (_, k) =>
        {
            if (k.Key != Key.Enter) return;
            k.Handled = true;
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) { first.Focus(); return; }
            if (first.IsKeyboardFocused) again.Focus(); else if (again.IsKeyboardFocused) ok.Focus(); else ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        w.Content = DialogBody("Lock", B("B.Navy700"), "此帳號為首次登入，請設定新的登入密碼。", panel, no, ok);
        w.Loaded += (_, _) => first.Focus();
        return w.ShowDialog() == true ? first.Password : null;
    }
}

/// <summary>標籤＋欄位的表單版面。columns 為每列欄位組數；控制項依加入順序構成 Enter 跳欄位順序。</summary>
sealed class FormGrid
{
    public readonly Grid Grid = new();
    public readonly List<Control> Order = [];
    public readonly Dictionary<string, Control> Fields = [];
    readonly int columns;
    int col, row = -1;
    readonly double labelWidth;

    public FormGrid(int columns = 1, double labelWidth = 76)
    {
        this.columns = columns; this.labelWidth = labelWidth;
        for (int i = 0; i < columns; i++)
        {
            Grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
            Grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 90 });
            if (i < columns - 1) Grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        }
        col = columns;
    }
    void NextRow() { row++; col = 0; Grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); }

    public T Add<T>(string label, T control, int span = 1, bool required = false) where T : Control
    {
        span = Math.Min(span, columns);
        if (col + span > columns) NextRow();
        var gridCol = col * 3;
        var text = new TextBlock { Text = label, Style = Ui.S("Text.Label"), Margin = new Thickness(0, 0, 10, 9), VerticalAlignment = control is ListBox or Panel ? VerticalAlignment.Top : VerticalAlignment.Center };
        if (required) text.Inlines.Add(new System.Windows.Documents.Run(" *") { Foreground = Ui.B("B.Danger") });
        if (control is ListBox || (control is TextBox { AcceptsReturn: true })) text.Margin = new Thickness(0, 7, 8, 8);
        Grid.SetRow(text, row); Grid.SetColumn(text, gridCol); Grid.Children.Add(text);
        control.Margin = new Thickness(0, 0, 0, 9);
        Grid.SetRow(control, row); Grid.SetColumn(control, gridCol + 1); Grid.SetColumnSpan(control, span * 3 - 2);
        Grid.Children.Add(control);
        Fields[label] = control;
        if (control is not CheckBox { IsEnabled: false }) Order.Add(control);
        col += span;
        return control;
    }
    public TextBox Box(string label, string text = "", int span = 1, bool required = false, int max = 120) =>
        Add(label, new TextBox { Text = text, MaxLength = max }, span, required);
    /// <summary>整列的自訂元素（例如預覽、說明）。</summary>
    public void Wide(UIElement element)
    {
        NextRow();
        if (element is FrameworkElement fe && fe.Margin == default) fe.Margin = new Thickness(0, 2, 0, 8);
        Grid.SetRow(element, row); Grid.SetColumn(element, 0); Grid.SetColumnSpan(element, columns * 3 - 1);
        Grid.Children.Add(element);
        col = columns;
    }
    public void Section(string title)
    {
        NextRow();
        var head = new DockPanel { Margin = new Thickness(0, row == 0 ? 0 : 10, 0, 10) };
        head.Children.Add(new Rectangle { Width = 4, Height = 15, Fill = Ui.B("B.Gold500"), RadiusX = 2, RadiusY = 2, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.B("B.Navy900"), VerticalAlignment = VerticalAlignment.Center });
        Grid.SetRow(head, row); Grid.SetColumnSpan(head, columns * 3 - 1); Grid.Children.Add(head);
        col = columns;
    }
    public string V(string label) => Fields[label] switch { TextBox t => t.Text.Trim(), ComboBox c => c.Text, PasswordBox p => p.Password, _ => "" };
    public void Set(string label, string value) { if (Fields[label] is TextBox t) t.Text = value; }
}

static class KeyFlow
{
    /// <summary>Enter 跳下一欄、Shift+Enter 返回。欄位清單由呼叫端依畫面提供。</summary>
    public static bool Move(IEnumerable<Control> fields, bool reverse)
    {
        var list = fields.Where(x => x.IsVisible && x.IsEnabled && x is not TextBox { IsReadOnly: true }).ToList();
        if (list.Count == 0) return false;
        var i = list.FindIndex(x => x.IsKeyboardFocusWithin);
        var next = list[(i < 0 ? (reverse ? 0 : -1) : i) + (reverse ? -1 : 1) is var n && n < 0 ? list.Count - 1 : n % list.Count];
        next.Focus();
        if (next is TextBox t) t.SelectAll();
        return true;
    }
}
