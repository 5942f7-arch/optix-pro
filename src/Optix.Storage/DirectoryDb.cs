using Microsoft.Data.Sqlite;
using Optix.Core;
using System.Text.Json;
using System.Security.Cryptography;

namespace Optix.Storage;

public sealed partial class DirectoryDb(string file)
{
    const int Rounds = 600000;
    static string Id() => Guid.NewGuid().ToString("N");
    static byte[] Hash(string password, byte[] salt, int rounds) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, rounds, HashAlgorithmName.SHA256, 32);

    SqliteConnection Open()
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder {
            DataSource = file, ForeignKeys = true, Pooling = false
        }.ToString());
        db.Open();
        return db;
    }

    static SqliteCommand Sql(SqliteTransaction tx, string sql, params object?[] values)
    {
        var cmd = tx.Connection!.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        for (int i=0; i<values.Length; i++)
            cmd.Parameters.AddWithValue("$p"+i, values[i] ?? DBNull.Value);
        return cmd;
    }

    public bool Initialize()
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var version = Sql(tx,"PRAGMA user_version");
        switch ((long)version.ExecuteScalar()!)
        {
            case 0:
                using (var script = new StreamReader(typeof(DirectoryDb).Assembly.GetManifestResourceStream("schema.sql")!))
                using (var install = Sql(tx,script.ReadToEnd())) install.ExecuteNonQuery();
                break;
            case 1: break;
            default: throw new InvalidDataException("資料庫版本不相容。");
        }
        using(var schema=Sql(tx,"CREATE TABLE IF NOT EXISTS shops(tenant TEXT NOT NULL, warehouse TEXT NOT NULL, body TEXT NOT NULL, PRIMARY KEY(tenant,warehouse), FOREIGN KEY(tenant,warehouse) REFERENCES units(tenant,id)) STRICT")) schema.ExecuteNonQuery();
        using(var meta=Sql(tx,"CREATE TABLE IF NOT EXISTS directory_settings(tenant TEXT PRIMARY KEY REFERENCES tenants(id),body TEXT NOT NULL) STRICT; CREATE TABLE IF NOT EXISTS audit(tenant TEXT REFERENCES tenants(id),stamp TEXT,actor TEXT,action TEXT) STRICT"))meta.ExecuteNonQuery();
        using(var tasks=Sql(tx,"CREATE TABLE IF NOT EXISTS optix_tasks(tenant TEXT,wh TEXT,item TEXT,title TEXT,state TEXT,due TEXT,clerk TEXT,PRIMARY KEY(tenant,wh,item),FOREIGN KEY(tenant,wh) REFERENCES units(tenant,id)) STRICT"))tasks.ExecuteNonQuery();
        using var check = Sql(tx,"SELECT EXISTS(SELECT 1 FROM tenants)");
        var configured = (long)check.ExecuteScalar()! == 1;
        tx.Commit();
        return configured;
    }

    static void InsertStaff(SqliteTransaction tx,string tenant,string login,string password,string role)
    {
        if(password.Length is < 6 or > 128 || string.IsNullOrWhiteSpace(password))
            throw new ArgumentException("密碼長度須為 6 至 128 個字元，且不可全為空白。");
        var salt = RandomNumberGenerator.GetBytes(16);
        using var cmd = Sql(tx,"INSERT INTO staff(tenant,login,role,salt,digest,iterations) VALUES($p0,$p1,$p2,$p3,$p4,$p5)",
            tenant,Policy.Name(login),role,salt,Hash(password,salt,Rounds),Rounds);
        cmd.ExecuteNonQuery();
    }

    public void Provision(string name,string login,string password,bool firstOnly=false)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        if(firstOnly)
        {
            using var exists = Sql(tx,"SELECT EXISTS(SELECT 1 FROM tenants)");
            if((long)exists.ExecuteScalar()! != 0)
                throw new ArgumentException("此電腦已完成設定，請重新開啟程式並登入。");
        }
        var tenant = Id();
        using var cmd = Sql(tx,"INSERT INTO tenants VALUES($p0,$p1)",tenant,Policy.Name(name));
        cmd.ExecuteNonQuery();
        InsertStaff(tx,tenant,login,password,"owner");
        tx.Commit();
    }

    public interface ISession
    {
        Workspace Read();
        DirectorySettings Admin();
        List<Audit> History();
        void SaveUnit(string id,string name,Details details);
        void SaveRole(string role,string[] grants);
        void SaveEmployee(Employee person,string password,bool create);
        bool First {get;}
        void ChangePassword(string password);
        bool Can(string action);
        Branding Identity(string warehouse);
        void Output(string warehouse,string module,string action,int revision);
        Shop ShopData(string warehouse,int revision=-1,Action<Shop,string>? update=null);
        void SetRole(string account,string role);
        string EnsureOutlet();
        List<StoreTask> Tasks(string warehouse);
        void RecordTask(string warehouse,string id,string text,string state,DateTime due);
        void AddUnit(string kind,string name,string? parent);
        void AddStaff(string login,string password,string role);
    }

    public ISession Login(string name,string login,string password)
    {
        using var db = Open();
        using var tx = db.BeginTransaction(deferred:true);
        using var cmd = Sql(tx,"""
            SELECT tenant,salt,digest,iterations FROM staff JOIN tenants ON tenants.id=staff.tenant
            WHERE tenants.name=$p0 AND login=$p1 AND active=1
            """,Policy.Name(name),Policy.Name(login));
        using var r = cmd.ExecuteReader();
        if(!r.Read() || !CryptographicOperations.FixedTimeEquals(Hash(password,(byte[])r[1],r.GetInt32(3)),(byte[])r[2]))
            throw new UnauthorizedAccessException("企業、帳號或密碼錯誤，或帳號已停用。");
        var tenant=r.GetString(0);var token=(byte[])r[1];r.Close();
        return new Session(this,tenant,login.Trim(),token,Settings(tx,tenant).Find(login)?.First==true);
    }

    sealed partial class Session(DirectoryDb source,string tenant,string login,byte[] token,bool first) : ISession
    {
        Staff Require(SqliteTransaction tx,string action)
        {
            using var cmd = Sql(tx,"SELECT login,role FROM staff WHERE tenant=$p0 AND login=$p1 AND active=1 AND salt=$p2",tenant,login,token);
            using var r = cmd.ExecuteReader();
            if(first || !r.Read() || !Policy.Allows(r.GetString(1),action))
                throw new UnauthorizedAccessException("帳號已停用或沒有此操作權限。");
            var current=new Staff(r.GetString(0),r.GetString(1));r.Close();
            var person=Settings(tx,tenant).Find(login);
            if(person!=null)Check(person.Active && action=="organization.read");
            return current;
        }

        public Branding Identity(string warehouse){
            using var db=source.Open();using var tx=db.BeginTransaction(deferred:true);
            Require(tx,"organization.read");Check(Visible(tx,warehouse));
            var config=Settings(tx,tenant);
            using var cmd=Sql(tx,"SELECT s.id,s.parent FROM units w JOIN units s ON s.tenant=w.tenant AND s.id=w.parent WHERE w.tenant=$p0 AND w.id=$p1",tenant,warehouse);
            using var r=cmd.ExecuteReader();Check(r.Read());
            var store=config.Details.GetValueOrDefault(r.GetString(0))??new();
            var company=config.Details.GetValueOrDefault(r.GetString(1))??new();
            return new(store.Brand!=""?store.Brand:company.Brand,store.Logo!=""?store.Logo:company.Logo,"");
        }
        public void Output(string warehouse,string module,string action,int revision){
            using var db=source.Open();using var tx=db.BeginTransaction();
            Check(Visible(tx,warehouse)&&Allowed(tx,module+".查詢")&&Allowed(tx,module+"."+action));
            using var read=Sql(tx,"SELECT body FROM shops WHERE tenant=$p0 AND warehouse=$p1",tenant,warehouse);
            var shop=read.ExecuteScalar() is string json?JsonSerializer.Deserialize<Shop>(json)!:new Shop();
            Check(revision==shop.Revision);
            Log(tx,module+action+" 授權 "+warehouse);tx.Commit();
        }
        public void SetRole(string account,string role)
        {
            using var db=source.Open();
            using var tx=db.BeginTransaction();
            Require(tx,"staff.create");
            Check(Settings(tx,tenant).Find(account)==null);
            if(role is not ("viewer" or "manager")) throw new ArgumentException("無效角色");
            using var cmd=Sql(tx,"UPDATE staff SET role=$p0 WHERE tenant=$p1 AND login=$p2 AND role<>'owner'",role,tenant,account);
            if(cmd.ExecuteNonQuery()!=1)throw new ArgumentException("請選擇一般員工");
            tx.Commit();
        }
        public Shop ShopData(string warehouse,int revision=-1,Action<Shop,string>? update=null)
        {
            using var db=source.Open();
            using var tx=db.BeginTransaction(deferred:update==null);
            var user=Require(tx,"organization.read");
            if(update!=null){var lic=Licensing.Check(tenant);if(!lic.CanWrite)throw new InvalidOperationException(lic.Message);}
            var settings=Settings(tx,tenant);var person=settings.Find(login);
            if(person==null)Require(tx,"shop.work");
            Check(Visible(tx,warehouse));
            using var find=Sql(tx,"SELECT id FROM units WHERE tenant=$p0 AND id=$p1 AND kind='warehouse'",tenant,warehouse);
            if(find.ExecuteScalar()==null) throw new UnauthorizedAccessException("倉庫不屬於本企業");
            using var read=Sql(tx,"SELECT body FROM shops WHERE tenant=$p0 AND warehouse=$p1",tenant,warehouse);
            var shop=read.ExecuteScalar() is string json?JsonSerializer.Deserialize<Shop>(json)!:new Shop();
            var original=shop;
            var grants=person==null?settings.Roles["企業老闆"]:settings.Roles[person.Role];
            shop=Filter(original,grants);
            if(update!=null)
            {
                if(shop.Revision!=revision)throw new ArgumentException("資料已更新，請重新載入後核對");
                update(shop,user.Login);
                shop=Merge(original,shop,grants,user.Login);
                shop.Revision++;
                Log(tx,"門市異動 "+warehouse+" #"+shop.Revision);
                using var save=Sql(tx,"INSERT INTO shops VALUES($p0,$p1,$p2) ON CONFLICT(tenant,warehouse) DO UPDATE SET body=excluded.body",tenant,warehouse,JsonSerializer.Serialize(shop));
                save.ExecuteNonQuery();
            }
            tx.Commit();
            return Filter(shop,grants);
        }
        public Workspace Read()
        {
            using var db = source.Open();
            using var tx = db.BeginTransaction(deferred:true);
            var user = Require(tx,"organization.read");
            using var title = Sql(tx,"SELECT name FROM tenants WHERE id=$p0",tenant);
            var name = (string)title.ExecuteScalar()!;
            var units = new List<Unit>();
            using var query = Sql(tx,"SELECT id,kind,name,parent FROM units WHERE tenant=$p0 ORDER BY rowid",tenant);
            using(var r = query.ExecuteReader())
                while(r.Read()) units.Add(new(r.GetString(0),r.GetString(1),r.GetString(2),r.IsDBNull(3)?null:r.GetString(3)));
            var config=Settings(tx,tenant);
            if(config.Find(login) is {} profile){
                var allowed=units.Where(x=>x.Kind=="store"&&profile.Stores.Contains(x.Id)&&config.Details.GetValueOrDefault(x.Id)?.Active!=false&&config.Details.GetValueOrDefault(x.ParentId!)?.Active!=false).ToArray();
                var ids=allowed.Select(x=>x.Id).ToHashSet();
                units=units.Where(x=>ids.Contains(x.Id)||allowed.Any(y=>y.ParentId==x.Id)||x.Kind=="warehouse"&&ids.Contains(x.ParentId!)&&config.Details.GetValueOrDefault(x.Id)?.Active!=false).ToList();
                user=user with{Role="scoped"};
            }
            var staff = new List<Staff>();
            if(Policy.Allows(user.Role,"staff.read"))
            {
                using var list = Sql(tx,"SELECT login,role FROM staff WHERE tenant=$p0 AND active=1 ORDER BY login",tenant);
                using var r = list.ExecuteReader();
                while(r.Read()) staff.Add(new(r.GetString(0),r.GetString(1)));
            }
            return new(name,user,units.ToArray(),staff.ToArray());
        }

        public string EnsureOutlet()
        {
            using var db=source.Open();
            using var tx=db.BeginTransaction();
            Require(tx,"staff.create");
            var cfg=Settings(tx,tenant);
            var rows=new List<Unit>();
            using(var query=Sql(tx,"SELECT id,kind,name,parent FROM units WHERE tenant=$p0",tenant))
            using(var reader=query.ExecuteReader())
                while(reader.Read())rows.Add(new(reader.GetString(0),reader.GetString(1),reader.GetString(2),reader.IsDBNull(3)?null:reader.GetString(3)));
            if(rows.Any(u=>u.Kind=="warehouse" && Visible(tx,u.Id)))return "";
            Unit Add(string kind,string name,string? parent){
                var item=new Unit(Id(),kind,name,parent);
                using var insert=Sql(tx,"INSERT INTO units(tenant,id,kind,name,parent) VALUES($p0,$p1,$p2,$p3,$p4)",tenant,item.Id,kind,name,parent);
                insert.ExecuteNonQuery();Log(tx,"初始營業設定 "+name);return item;
            }
            if(rows.Count==0){
                using var title=Sql(tx,"SELECT name FROM tenants WHERE id=$p0",tenant);
                rows.Add(Add("company",(string)title.ExecuteScalar()!,null));
            }
            var companies=rows.Where(x=>x.Kind=="company"&&cfg.Details.GetValueOrDefault(x.Id)?.Active!=false).ToArray();
            if(companies.Length!=1)return "";
            var co=companies[0];
            var stores=rows.Where(x=>x.ParentId==co.Id).ToArray();
            if(stores.Length>1||stores.Any(x=>cfg.Details.GetValueOrDefault(x.Id)?.Active==false||rows.Any(w=>w.ParentId==x.Id)))return "";
            var store=stores.SingleOrDefault()??Add("store","總店",co.Id);
            Add("warehouse","主倉",store.Id);
            tx.Commit();
            return $"已補建營業據點　{co.Name} / {store.Name} / 主倉。可在系統設定修改名稱。";
        }

        public void AddUnit(string kind,string name,string? parent)
        {
            using var db = source.Open();
            using var tx = db.BeginTransaction();
            Require(tx,"organization.write");
            var required = Policy.RequiredParent(kind);
            using var find = Sql(tx,"SELECT kind FROM units WHERE tenant=$p0 AND id=$p1",tenant,parent);
            if(parent is null ? required!="root" : (string?)find.ExecuteScalar()!=required)
                throw new ArgumentException("請選擇正確的所屬公司或門市。");
            using var cmd = Sql(tx,"INSERT INTO units(tenant,id,kind,name,parent) VALUES($p0,$p1,$p2,$p3,$p4)",
                tenant,Id(),kind,Policy.Name(name),parent);
            cmd.ExecuteNonQuery();
            Log(tx,"新增組織 "+name);
            tx.Commit();
        }

        public void AddStaff(string login,string password,string role)
        {
            using var db = source.Open();
            using var tx = db.BeginTransaction();
            Require(tx,"staff.create");
            if(role is not ("manager" or "viewer")) throw new ArgumentException("角色無效。");
            InsertStaff(tx,tenant,login,password,role);
            Log(tx,"建立舊版帳號 "+login);
            tx.Commit();
        }
    }
}



