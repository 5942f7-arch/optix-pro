using Microsoft.Data.Sqlite;
using Optix.Storage;
using Optix.Core;
using System.Text.Json;

if(args.Length==2&&args[0]=="--restart"){Console.OutputEncoding=System.Text.Encoding.UTF8;Scope.Run(args[1],true);return;}
var path = Path.Combine(Path.GetTempPath(), $"optix-{Guid.NewGuid():N}.db");
int count = 0;
void Check(bool ok,string title)
{
    if(!ok) throw new Exception(title);
    Console.WriteLine($"PASS {++count} {title}");
}
void Reject<T>(Action action,string title) where T:Exception
{
    try { action(); }
    catch(T) { Check(true,title); return; }
    throw new Exception(title);
}
try
{
    Scope.Run(path+".scope",false);
    File.Delete(path+".scope");
    var db = new DirectoryDb(path);
    var password = Guid.NewGuid().ToString();
    Check(!db.Initialize(),"新資料庫");
    Reject<ArgumentException>(()=>db.Provision("甲","admin","12345"),"拒絕短密碼");
    Check(!db.Initialize(),"企業與帳號同步回滾");
    db.Provision("甲","admin",password);
    Reject<ArgumentException>(()=>db.Provision("丙","admin",password,firstOnly:true),"阻止雙視窗重複首次建立");
    db.Provision("乙","admin",password+"2");
    Check(db.Initialize(),"重複初始化不清空");
    Reject<UnauthorizedAccessException>(()=>db.Login("乙","admin",password),"跨企業密碼拒絕");
    var a = db.Login("甲","admin",password);
    var b = db.Login("乙","admin",password+"2");
    a.AddUnit("company","晨光",null);
    var company = a.Read().Units.Single().Id;
    Reject<ArgumentException>(()=>b.AddUnit("store","跨界",company),"拒絕跨企業掛接");
    Reject<ArgumentException>(()=>a.AddUnit("warehouse","倉",company),"倉庫不能直屬公司");
    Reject<SqliteException>(()=>a.AddUnit("company","晨光",null),"同層名稱唯一");
    b.AddUnit("company","晨光",null);
    a.AddUnit("company","日光",null);
    foreach(var c in a.Read().Units) a.AddUnit("store","一店",c.Id);
    foreach(var s in a.Read().Units.Where(u=>u.Kind=="store")) a.AddUnit("warehouse","主倉",s.Id);
    Check(b.Read().Units.Length==1 && a.Read().Units.Length==6,"多公司、門市與倉庫隔離");
    a.AddStaff("reader","123456","viewer");
    a.AddStaff("manager",password,"manager");
    var reader = db.Login("甲","reader","123456");
    var manager = db.Login("甲","manager",password);
    Check(reader.Read().Staff.Length==0 && manager.Read().Staff.Length==3 && b.Read().Staff.Length==1,"員工查詢範圍");
    Reject<UnauthorizedAccessException>(()=>reader.AddUnit("company","越權",null),"唯讀不可寫");
    Reject<UnauthorizedAccessException>(()=>manager.AddStaff("abc",password,"viewer"),"主管不可建帳");
    Reject<ArgumentException>(()=>a.AddStaff("abc",password,"owner"),"禁止新增第二位擁有者");
    manager.AddUnit("store","二店",company);
    Check(new DirectoryDb(path).Login("甲","admin",password).Read().Units.Length==7,"重新開啟後保留資料");
    Check(!Policy.Allows("unknown","organization.read"),"未定義角色預設拒絕");
    var wh=a.Read().Units.First(u=>u.Kind=="warehouse").Id;
    Reject<UnauthorizedAccessException>(()=>b.ShopData(wh),"跨租戶庫存拒絕");
    Reject<UnauthorizedAccessException>(()=>reader.ShopData(wh),"唯讀不得存取交易");
    var store=a.ShopData(wh,0,(d,u)=>{
        d.Products.Add("A",new("A","框","品牌","鏡框",500,1));
        d.Suppliers.Add("供應","電話");
        d.Receive("A",5,200,"供應",u);
        d.Members.Add("09",new("09","客戶","一般","",""));
        d.Exams.Add(new("09","R","L","A","",DateTime.Now));
    });
    void Change(Action<Shop,string> edit)=>store=a.ShopData(wh,store.Revision,edit);
    Sale Order(string id,int qty,bool held=false)=>new(id,"09",[new("A",qty,500)],100,DateTime.Now,"admin",held);
    Reject<ArgumentException>(()=>a.ShopData(wh,0,(d,u)=>d.Receive("A",1,1,"供應",u)),"舊版本不可覆蓋");
    Change((d,u)=>d.Sell(Order("H",1,true),0,"現金"));
    Check(store.Stock("A")==5&&store.Revenue==0,"掛單不動庫存與營收");
    Change((d,u)=>d.Sell(Order("S",2),200,"現金"));
    Change((d,u)=>d.Pay("S",300,"刷卡",u));
    Check(store.Due(store.Sales.Last())==400&&store.Stock("A")==3&&store.Revenue==900,"訂金和分次收款只認列一次");
    Change((d,u)=>d.Pay("S",400,"轉帳",u));
    Reject<ArgumentException>(()=>Change((d,u)=>d.Pay("S",1,"現金",u)),"禁止超收");
    Reject<ArgumentException>(()=>Change((d,u)=>d.Sell(Order("X",4),100,"現金")),"缺貨阻擋");
    Check(a.ShopData(wh).Stock("A")==3&&store.Paid("S")==900,"交易失敗不改庫存及收款");
    Change((d,u)=>d.CloseShift(u,199));
    Check(store.Shifts.Single().Cash==200 && store.Shifts.Single().Net==900,"分付款方式交班");
    Reject<ArgumentException>(()=>Change((d,u)=>d.CloseShift(u,0)),"禁止重複交班");
    Change((d,u)=>d.Pay("S",-100,"現金",u));
    Check(store.Due(store.Sales.Last())==100,"部分退款恢復應收");
    Change((d,u)=>d.Return("S","現金",u));
    Check(store.Revenue==0&&store.Stock("A")==5&&store.Paid("S")==0,"退貨沖銷與回補");
    Reject<ArgumentException>(()=>Change((d,u)=>d.Return("S","現金",u)),"重複退貨拒絕");
    Check(a.ShopData(wh).Exams.Single().Phone=="09","驗光資料重讀");
    using var raw = new SqliteConnection($"Data Source={path};Foreign Keys=True;Pooling=False");
    raw.Open();
    using var cmd = raw.CreateCommand();
    cmd.CommandText = "INSERT INTO units(tenant,id,kind,name,parent) SELECT id,'bad','store','跨界',$p FROM tenants WHERE name='乙'";
    cmd.Parameters.AddWithValue("$p",company);
    Reject<SqliteException>(()=>cmd.ExecuteNonQuery(),"SQLite 複合外鍵拒絕跨租戶");
    cmd.CommandText = "UPDATE staff SET active=0 WHERE login='manager'";
    cmd.ExecuteNonQuery();
    Reject<UnauthorizedAccessException>(()=>manager.Read(),"既有工作階段重新查核權限");
    cmd.CommandText = "PRAGMA integrity_check";
    Check((string?)cmd.ExecuteScalar()=="ok","資料庫完整性");
    if(args.Length==1) File.WriteAllText(args[0],JsonSerializer.Serialize(a.Read(),JsonSerializerOptions.Web));
}
finally { File.Delete(path); }




