using Optix.Storage;
using Optix.Core;
using System.ComponentModel;

namespace Optix.Desktop;

public sealed class WorkspaceViewModel(DirectoryDb db) : INotifyPropertyChanged
{
    DirectoryDb.ISession? session;
    Workspace? data;
    public event PropertyChangedEventHandler? PropertyChanged;
    public bool Setup { get; private set; } = !db.Initialize();
    public DirectoryDb.ISession Active => session!;
    public bool SignedIn => data != null;
    public bool SignedOut => !SignedIn;
    public string Title => Setup ? "建立企業管理員" : "登入工作區";
    public string Action => Setup ? "建立並登入" : "登入";
    public string Hint => Setup ? "首次設定會在此電腦建立本機企業。密碼至少 6 字元。" : "請輸入企業名稱與個人帳號。";
    public string Identity => data == null ? "本機工作區" : $"{data.Tenant}  /  {data.User.Login}  ·  {Role(data.User.Role)}";
    public bool CanShop => CanWrite || data?.User.Role=="scoped";
    public bool CanWrite => Policy.Allows(data?.User.Role ?? "","organization.write");
    public bool CanList => Policy.Allows(data?.User.Role ?? "","staff.read");
    public bool CanCreate => Policy.Allows(data?.User.Role ?? "","staff.create");
    static string Role(string role) => role switch { "owner"=>"企業老闆","scoped"=>"門市員工","manager"=>"門市主管",_=>"唯讀人員" };
    public object Employees => data?.Staff.Select(s=>new { s.Login, Title=Role(s.Role) }).ToArray() ?? [];
    public record Row(string Id,string Kind,string Name,string Path,string Type){public override string ToString()=>Path;}
    public Row[] Rows { get; private set; } = [];
    public int KindIndex { get; set; }
    public bool NeedsParent => KindIndex>0;
    public Row[] Parents => Rows.Where(r=>r.Kind==Policy.RequiredParent(Kind)).ToArray();
    string Kind => KindIndex switch { 1=>"store",2=>"warehouse",_=>"company" };

    public void Login(string tenant,string login,string password,Func<string>? prompt=null)
    {
        if(Setup) { db.Provision(tenant,login,password,firstOnly:true); Setup=false; Notify(); }
        session=db.Login(tenant,login,password);
        if(session.First){
            var next=prompt?.Invoke()??throw new ArgumentException("請變更初始密碼");
            session.ChangePassword(next);
            session=db.Login(tenant,login,next);
        }
        Refresh();
    }

    public void Logout()
    {
        session=null;
        data=null;
        Rows=[];
        KindIndex=0;
        Notify();
    }

    public void Refresh()
    {
        data=session!.Read();
        var map=data.Units.ToDictionary(u=>u.Id);
        string PathOf(Unit u) => u.ParentId==null ? u.Name : PathOf(map[u.ParentId])+"  /  "+u.Name;
        Rows=data.Units.Select(u=>new Row(u.Id,u.Kind,u.Name,PathOf(u),
            u.Kind switch {"company"=>"公司","store"=>"門市",_=>"倉庫"})).OrderBy(u=>u.Path).ToArray();
        Notify();
    }

    public void Notify() => PropertyChanged?.Invoke(this,new(null));
    public void Add(string name,Row? parent)
    {
        session!.AddUnit(Kind,name,NeedsParent?parent?.Id:null);
        Refresh();
    }
    public void Create(string user,string password,int role)
    {
        session!.AddStaff(user,password,role==1?"manager":"viewer");
        Refresh();
    }
}


