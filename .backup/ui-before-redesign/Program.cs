using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Optix.Desktop;
using Optix.Storage;

class Program
{
    [STAThread]
    static void Main()
    {
        var folder=Directory.CreateTempSubdirectory("optix-").FullName;
        var file=Path.Combine(folder,"directory.db");
        try
        {
            var app=new App();
            app.InitializeComponent();
            var vm=new WorkspaceViewModel(new DirectoryDb(file));
            var w=new MainWindow(vm);
            w.Show();
            w.UpdateLayout();
            Smoke(w,vm);
            w.Close();
            Console.WriteLine("PASS WPF navigation, setup, hierarchy, employee, logout, viewer");
        }
        finally { File.Delete(file); Directory.Delete(folder); }
    }

    static void PressEnter(Control field)
    {
        var key=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(field),0,Key.Enter)
            { RoutedEvent=Keyboard.PreviewKeyDownEvent };
        field.RaiseEvent(key);
        if(!key.Handled) throw new Exception("Enter was not handled");
    }

    static void Capture(Window w,string name)
    {
        var root=(FrameworkElement)w.Content;
        var bitmap=new RenderTargetBitmap((int)root.ActualWidth,(int)root.ActualHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream=File.Create($"logs/{name}.png");
        encoder.Save(stream);
    }
    static void Smoke(MainWindow w,WorkspaceViewModel vm)
    {
        static void Click(Button button)
        {
            if(!button.IsVisible) throw new Exception(button.Name+" hidden");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        void Verify(bool ok,string step)
        {
            if(!ok) throw new Exception(step+" "+w.Status.Text);
        }
        Capture(w,"setup");
        var password=Guid.NewGuid().ToString();
        w.Tenant.Text="測試";
        w.LoginName.Text="admin";
        w.Secret.Password=password;
        w.Tenant.Focus();
        PressEnter(w.Tenant);
        Verify(w.LoginName.IsFocused,"next input");
        w.MoveInput(true);
        Verify(w.Tenant.IsFocused && !vm.SignedIn,"previous input");
        Click(w.SignIn);
        w.UpdateLayout();
        Verify(vm.CanCreate && w.Secret.Password=="","provision");
        for(int i=0;i<3;i++)
        {
            w.Kind.SelectedIndex=i;
            w.UpdateLayout();
            if(i>0) w.ParentUnit.SelectedIndex=0;
            w.UnitName.Text="測試"+i;
            Click(w.SaveUnit);
            Verify(vm.Rows.Length==i+1,"unit "+i);
        }
        w.UpdateLayout(); Capture(w,"organization");
        var shop=new ShopWindow(vm.Active,vm.Rows.Where(x=>x.Kind=="warehouse").ToArray());
        shop.Show();
        for(int i=0;i<10;i++){
            shop.ShowPage(i);
            shop.UpdateLayout();
            if(i==1)Capture(shop,"pos");
        }
        var root=(DockPanel)shop.Content;
        var form=(WrapPanel)root.Children.OfType<ScrollViewer>().Single().Content;
        var buttons=root.Children.OfType<Border>().Select(x=>x.Child).OfType<WrapPanel>().Single();
        void Fill(params string[] values){
            for(int i=0;i<values.Length;i++) ((TextBox)((StackPanel)form.Children[i]).Children[1]).Text=values[i];
        }
        void Hit(string label){
            shop.UpdateLayout();
            Click(buttons.Children.OfType<Button>().Single(b=>b.Content.ToString()!.StartsWith(label)));
        }
        shop.ShowPage(4);Fill("A","鏡框","品牌","框","500","1");Hit("儲存");
        shop.ShowPage(5);Fill("眼鏡廠","聯絡電話");Hit("儲存");
        shop.ShowPage(6);Fill("眼鏡廠","A","3","200");Hit("儲存");
        shop.ShowPage(1);Fill("A","2");Hit("加入");Hit("掛單");
        var wh=vm.Rows.Single(x=>x.Kind=="warehouse").Id;
        var order=vm.Active.ShopData(wh).Sales.Single();
        Verify(order.Held && order.Total==1000,"hold");
        shop.ShowPage(7);Fill(order.Number);Hit("取回掛單");
        Verify(root.Children.OfType<DataGrid>().Single().Items.Count==1,"recall");
        shop.UpdateLayout();Capture(shop,"pos");Hit("清空");
        Console.WriteLine("PASS WPF product, supplier, purchase, hold and recall");
        shop.Close();
        Console.WriteLine("PASS 10 WPF store views");
        var admin=new AdminWindow(vm);admin.Show();
        for(int i=0;i<6;i++){admin.Page(i);admin.UpdateLayout();if(i==2)Capture(admin,"employees");}
        admin.Page(2);admin.UpdateLayout();
        var ar=(DockPanel)admin.Content;
        var af=(WrapPanel)ar.Children.OfType<ScrollViewer>().Single().Content;
        var ac=af.Children.OfType<StackPanel>().Select(x=>x.Children[1]).ToArray();
        ((TextBox)ac[0]).Text="optician";((TextBox)ac[1]).Text="測試員工";((TextBox)ac[2]).Text="E01";
        ((ComboBox)ac[6]).SelectedItem="驗光師";((PasswordBox)ac[7]).Password=password;
        ((ListBox)ac[9]).SelectedIndex=0;
        Click(ar.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>()).Single(b=>b.Content.ToString()!.StartsWith("儲存")));
        Verify(vm.Active.Admin().People["optician"].Role=="驗光師","WPF 員工建立");
        admin.UpdateLayout();Capture(admin,"employees");
        Console.WriteLine("PASS WPF employee assignment and 6 admin pages");
        admin.Close();
        vm.Active.AddStaff("viewer",password,"viewer");
        Click(w.SignOutButton);
        Verify(!vm.SignedIn && w.Tenant.Text=="" && vm.Rows.Length==0,"logout");
        w.Tenant.Text="測試";
        w.LoginName.Text="viewer";
        w.Secret.Password=password;
        Click(w.SignIn);
        w.UpdateLayout();
        Verify(vm.Rows.Length==3 && !w.SaveUnit.IsVisible && !vm.CanList,"viewer");
    }
}





