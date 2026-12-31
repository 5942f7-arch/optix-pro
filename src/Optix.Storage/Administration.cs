using Microsoft.Data.Sqlite;
using Optix.Core;
using System.Security.Cryptography;
using System.Text.Json;

namespace Optix.Storage;

public record Details(string Address="",string Phone="",string Tax="",string Contact="",string Logo="",bool Active=true,string Brand="",string Background="",string Accent="",string Footer="",string Warehouse="");
public record Employee(string Login,string Name,string Number,string Phone,string Title,string Joined,string Role,string[] Stores,bool Active=true,bool First=true);
public record Audit(DateTime 時間,string 操作者,string 作業);
public class DirectorySettings
{
    public Dictionary<string,Details> Details {get;set;}=[];
    public Dictionary<string,Employee> People {get;set;}=new();
    public Dictionary<string,string[]> Roles {get;set;}=Defaults();
    public static readonly string[] Modules=["首頁","收銀","會員","驗光","商品","廠商","進貨","銷貨","收款","品牌"];
    public static readonly string[] Actions=["查詢","新增","修改","刪除","列印","匯出","折扣","退款","成本"];
    static Dictionary<string,string[]> Defaults(){
        string[] Rules(string list)=>list.Split(' ').SelectMany(s=>s.Split('/').Skip(1).Select(a=>s.Split('/')[0]+"."+a)).ToArray();
        var all=Modules.SelectMany(m=>Actions.Select(a=>m+"."+a)).ToArray();
        return new(){
            ["企業老闆"]=all,["公司管理員"]=all,["門市店長"]=all.Where(a=>!a.EndsWith("成本")).ToArray(),
            ["驗光師"]=Rules("會員/查詢/新增/修改 驗光/查詢/新增 商品/查詢 收銀/查詢"),
            ["門市銷售員"]=Rules("會員/查詢/新增/修改 商品/查詢 收銀/查詢/新增 銷貨/查詢 收款/新增"),
            ["收銀員"]=Rules("收銀/查詢/新增 商品/查詢 銷貨/查詢 收款/查詢/新增/修改"),
            ["倉管人員"]=Rules("商品/查詢/新增/修改 廠商/查詢/新增/修改 進貨/查詢/新增/成本"),
            ["財務會計"]=Rules("銷貨/查詢/列印/匯出 收款/查詢/列印/匯出 進貨/查詢/成本/匯出")
        };
    }
    public Employee? Find(string login)=>People.Values.SingleOrDefault(x=>StringComparer.OrdinalIgnoreCase.Equals(x.Login,login));
}
public sealed partial class DirectoryDb
{
    static DirectorySettings Settings(SqliteTransaction tx,string tenant){
        using var q=Sql(tx,"SELECT body FROM directory_settings WHERE tenant=$p0",tenant);
        return q.ExecuteScalar() is string json?JsonSerializer.Deserialize<DirectorySettings>(json)!:new();
    }
    static void Check(bool allowed){if(!allowed)throw new UnauthorizedAccessException("不具此項操作或門市權限。");}
    sealed partial class Session
    {
        void Log(SqliteTransaction tx,string action){
            using var cmd=Sql(tx,"INSERT INTO audit VALUES($p0,$p1,$p2,$p3)",tenant,DateTime.Now.ToString("O"),login,action);cmd.ExecuteNonQuery();
        }
        void SaveSettings(SqliteTransaction tx,DirectorySettings settings,string action){
            using var cmd=Sql(tx,"INSERT OR REPLACE INTO directory_settings VALUES($p0,$p1)",tenant,JsonSerializer.Serialize(settings));
            cmd.ExecuteNonQuery();Log(tx,action);
        }
        public DirectorySettings Admin(){
            using var db=source.Open();using var tx=db.BeginTransaction(deferred:true);
            Require(tx,"staff.create");return Settings(tx,tenant);
        }
        public List<Audit> History(){
            using var db=source.Open();using var tx=db.BeginTransaction(deferred:true);
            Require(tx,"staff.create");
            using var cmd=Sql(tx,"SELECT stamp,actor,action FROM audit WHERE tenant=$p0 ORDER BY rowid DESC",tenant);
            using var r=cmd.ExecuteReader();var rows=new List<Audit>();
            while(r.Read())rows.Add(new(DateTime.Parse(r.GetString(0)),r.GetString(1),r.GetString(2)));
            return rows;
        }
        public void SaveUnit(string id,string name,Details details){
            using var db=source.Open();using var tx=db.BeginTransaction();Require(tx,"staff.create");
            using var cmd=Sql(tx,"UPDATE units SET name=$p0 WHERE tenant=$p1 AND id=$p2",Policy.Name(name),tenant,id);
            Check(cmd.ExecuteNonQuery()==1);
            var s=Settings(tx,tenant);s.Details[id]=details;SaveSettings(tx,s,"組織 "+name+(details.Active?" 儲存":" 停用"));tx.Commit();
        }
        public void SaveRole(string role,string[] grants){
            using var db=source.Open();using var tx=db.BeginTransaction();Require(tx,"staff.create");
            role=Policy.Name(role);
            var s=Settings(tx,tenant);
            Check(role!="企業老闆"&&grants.All(s.Roles["企業老闆"].Contains));
            s.Roles[role]=grants;SaveSettings(tx,s,"角色 "+role);tx.Commit();
        }
        void Password(SqliteTransaction tx,string account,string value){
            if(value.Length is <6 or >128||string.IsNullOrWhiteSpace(value))throw new ArgumentException("密碼須為 6 至 128 字元");
            var salt=RandomNumberGenerator.GetBytes(16);
            using var cmd=Sql(tx,"UPDATE staff SET salt=$p0,digest=$p1,iterations=$p2 WHERE tenant=$p3 AND login=$p4",salt,Hash(value,salt,Rounds),Rounds,tenant,account);
            Check(cmd.ExecuteNonQuery()==1);
        }
        public void SaveEmployee(Employee person,string password,bool create){
            using var db=source.Open();using var tx=db.BeginTransaction();Require(tx,"staff.create");
            var s=Settings(tx,tenant);
            var account=Policy.Name(person.Login);
            Policy.Name(person.Name);Policy.Name(person.Number);
            if(!DateOnly.TryParse(person.Joined,out _)||!s.Roles.ContainsKey(person.Role)||person.Role=="企業老闆"||person.Stores.Length==0)
                throw new ArgumentException("請確認到職日、角色及門市");
            foreach(var store in person.Stores){
                using var unit=Sql(tx,"SELECT id FROM units WHERE tenant=$p0 AND id=$p1 AND kind='store'",tenant,store);
                Check(unit.ExecuteScalar()!=null);
            }
            var old=s.Find(account);
            if(s.People.Values.Any(p=>p!=old&&p.Number==person.Number))throw new ArgumentException("員工編號重複");
            if(create)InsertStaff(tx,tenant,account,password,"viewer");
            using var q=Sql(tx,"SELECT login FROM staff WHERE tenant=$p0 AND login=$p1 AND role!='owner'",tenant,account);
            account=q.ExecuteScalar() as string??throw new ArgumentException("帳號不存在或為企業老闆");
            if(!create&&password!="")Password(tx,account,password);
            using var status=Sql(tx,"UPDATE staff SET active=$p0,role='viewer' WHERE tenant=$p1 AND login=$p2",person.Active,tenant,account);
            status.ExecuteNonQuery();
            s.People[account]=person with{Login=account,First=create||password!=""||old?.First==true};
            SaveSettings(tx,s,"員工 "+account+" "+person.Role+(person.Active?" 儲存":" 停權")+(password!=""?" 設定密碼":""));tx.Commit();
        }
        public bool First=>first;
        public void ChangePassword(string password){
            using var db=source.Open();using var tx=db.BeginTransaction();
            using var q=Sql(tx,"SELECT digest FROM staff WHERE tenant=$p0 AND login=$p1 AND salt=$p2 AND active=1",tenant,login,token);
            Check(q.ExecuteScalar() is byte[] digest&&!CryptographicOperations.FixedTimeEquals(digest,Hash(password,token,Rounds)));
            var s=Settings(tx,tenant);var p=s.Find(login)??throw new ArgumentException("未建立員工資料");
            Password(tx,login,password);s.People[p.Login]=p with{First=false};SaveSettings(tx,s,"變更登入密碼");tx.Commit();
        }
        bool Allowed(SqliteTransaction tx,string action){
            Require(tx,"organization.read");
            var s=Settings(tx,tenant);var p=s.Find(login);
            if(p==null){Require(tx,"shop.work");return true;}
            return s.Roles[p.Role].Contains(action);
        }
        public bool Can(string action){
            using var db=source.Open();using var tx=db.BeginTransaction(deferred:true);return Allowed(tx,action);
        }
        bool Visible(SqliteTransaction tx,string id){
            var s=Settings(tx,tenant);var p=s.Find(login);
            using var cmd=Sql(tx,"SELECT w.parent,t.parent FROM units w JOIN units t ON t.id=w.parent AND t.tenant=w.tenant WHERE w.tenant=$p0 AND w.id=$p1 AND w.kind='warehouse'",tenant,id);
            using var r=cmd.ExecuteReader();
            return r.Read()&&(p==null||p.Stores.Contains(r.GetString(0)))&&new[]{id,r.GetString(0),r.GetString(1)}.All(k=>s.Details.GetValueOrDefault(k)?.Active!=false);
        }
    }
}

