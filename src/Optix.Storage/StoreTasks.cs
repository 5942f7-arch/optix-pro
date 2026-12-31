using Microsoft.Data.Sqlite;
namespace Optix.Storage;

public record StoreTask(string 編號,string 事項,string 狀態,DateTime 預定時間,string 經辦);
public sealed partial class DirectoryDb
{
    sealed partial class Session
    {
        void TasksAccess(SqliteTransaction tx,string wh){
            Check(Visible(tx,wh)&&Allowed(tx,"銷貨.查詢"));
        }
        public List<StoreTask> Tasks(string warehouse){
            using var db=source.Open();using var tx=db.BeginTransaction(deferred:true);
            TasksAccess(tx,warehouse);
            using var q=Sql(tx,"SELECT item,title,state,due,clerk FROM optix_tasks WHERE tenant=$p0 AND wh=$p1 ORDER BY due",tenant,warehouse);
            using var r=q.ExecuteReader();var items=new List<StoreTask>();
            while(r.Read())items.Add(new(r.GetString(0),r.GetString(1),r.GetString(2),DateTime.Parse(r.GetString(3)),r.GetString(4)));
            return items;
        }
        public void RecordTask(string warehouse,string id,string text,string state,DateTime due){
            using var db=source.Open();using var tx=db.BeginTransaction();
            TasksAccess(tx,warehouse);Check(Allowed(tx,"收銀.新增"));var lic=Licensing.Check(tenant);if(!lic.CanWrite)throw new InvalidOperationException(lic.Message);
            if(string.IsNullOrWhiteSpace(text)||string.IsNullOrWhiteSpace(id))throw new ArgumentException("請填寫事項及編號");
            using var cmd=Sql(tx,"INSERT INTO optix_tasks VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6) ON CONFLICT(tenant,wh,item) DO UPDATE SET title=excluded.title,state=excluded.state,due=excluded.due,clerk=excluded.clerk",tenant,warehouse,id,text,state,due.ToString("O"),login);
            cmd.ExecuteNonQuery();Log(tx,warehouse+" "+id+" "+state);tx.Commit();
        }
    }
}
