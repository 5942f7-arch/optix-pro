using System.Text.Json;
using Optix.Core;
namespace Optix.Storage;
public sealed partial class DirectoryDb
{
    static T Copy<T>(T obj)=>JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(obj))!;
    static bool Equal<T>(T a,T b)=>JsonSerializer.Serialize(a)==JsonSerializer.Serialize(b);
    static Shop Filter(Shop source,string[] rules)
    {
        bool Can(string rule)=>rules.Contains(rule);
        var d=Copy(source);
        if(!Can("收款.查詢"))d.Shifts.Clear();
        if(!Can("會員.查詢"))d.Members.Clear();
        if(!Can("會員.查詢")){d.Relatives.Clear();d.Services.Clear();d.Reminders.Clear();}
        if(!Can("驗光.查詢"))d.Exams.Clear();
        if(!Can("商品.查詢"))d.Products.Clear();
        if(!Can("廠商.查詢"))d.Suppliers.Clear();
        if(!Can("銷貨.查詢"))d.Sales.Clear();
        if(!Can("收款.查詢")&&!Can("銷貨.查詢"))d.Payments.Clear();
        else if(!Can("收款.查詢"))d.Payments=d.Payments.GroupBy(p=>p.Number).Select(g=>new Payment(g.Key,g.Sum(x=>x.Amount),"","",default)).ToList();
        if(!Can("進貨.查詢"))d.Moves=d.Products.Keys.Select(c=>new Movement(c,source.Stock(c),0,"","",default)).ToList();
        else if(!Can("進貨.成本"))d.Moves=d.Moves.Select(m=>m with{Cost=0}).ToList();
        if(!Can("進貨.查詢"))d.Transfers.Clear();
        if(!Can("品牌.查詢"))d.Brand=new("","","");
        return d;
    }
    static Shop Merge(Shop db,Shop edit,string[] rules,string actor)
    {
        var before=Filter(db,rules);
        void Allow(string key)=>Check(rules.Contains(key));
        void Map<T>(string module,Dictionary<string,T> old,Dictionary<string,T> next,Dictionary<string,T> target)
        {
            if(Equal(old,next))return;
            Allow(module+".查詢");
            foreach(var key in old.Keys.Except(next.Keys)){Allow(module+".刪除");target.Remove(key);}
            foreach(var (key,value) in next)
                if(!old.ContainsKey(key)||!Equal(old[key],value)){
                    Allow(module+(old.ContainsKey(key)?".修改":".新增"));target[key]=value;
                }
        }
        Map("會員",before.Members,edit.Members,db.Members);
        Map("商品",before.Products,edit.Products,db.Products);
        Map("廠商",before.Suppliers,edit.Suppliers,db.Suppliers);
        if(!Equal(before.Relatives,edit.Relatives)){Allow("會員.查詢");Allow("會員.修改");db.Relatives=Copy(edit.Relatives);}
        if(!Equal(before.Services,edit.Services)){Allow("會員.查詢");Allow("會員.修改");db.Services=Copy(edit.Services);}
        if(!Equal(before.Reminders,edit.Reminders)){Allow("會員.查詢");Allow("會員.修改");db.Reminders=Copy(edit.Reminders);}
        if(!Equal(before.Brand,edit.Brand)){Allow("品牌.修改");db.Brand=edit.Brand;}
        if(!Equal(before.Exams,edit.Exams)){
            Allow("驗光.新增");Check(edit.Exams.Take(before.Exams.Count).SequenceEqual(before.Exams));
            db.Exams.AddRange(edit.Exams.Skip(before.Exams.Count));
        }
        var payments=edit.Payments.Skip(before.Payments.Count).ToList();
        Check(edit.Payments.Take(before.Payments.Count).SequenceEqual(before.Payments));
        var moves=edit.Moves.Skip(before.Moves.Count).ToList();
        Check(edit.Moves.Take(before.Moves.Count).SequenceEqual(before.Moves));
        var count=db.Moves.Count;
        if(!Equal(before.Sales,edit.Sales)){
            foreach(var old in before.Sales){
                var next=edit.Sales.SingleOrDefault(x=>x.Number==old.Number);
                if(Equal(old,next))continue;
                if(old.Held){
                    Allow("收銀.新增");Check(next!=null);db.Sales.RemoveAll(x=>x.Number==old.Number);
                }else{
                    Allow("銷貨.退款");Allow("收款.退款");
                    Check(Equal(old with{Returned=true},next));
                    var refund=payments.SingleOrDefault(p=>p.Number==old.Number);
                    if(db.Paid(old.Number)>0){Check(refund?.Amount == -db.Paid(old.Number));payments.Remove(refund!);}
                    db.Return(old.Number,refund?.Method??"現金",actor);
                }
            }
            foreach(var s in edit.Sales.Where(x=>!db.Sales.Any(y=>y.Number==x.Number))){
                Allow("收銀.新增");if(s.Discount!=0)Allow("收銀.折扣");
                Check(s.Clerk==actor);
                db.Sell(s,0,"");
            }
        }
        foreach(var p in payments){
            Allow(p.Amount<0?"收款.退款":"收款.新增");db.Pay(p.Number,p.Amount,p.Method,actor);
        }
        if(!Equal(before.Transfers,edit.Transfers)){
            Allow("進貨.查詢");
            Check(edit.Transfers.Count>=before.Transfers.Count);
            foreach(var old in before.Transfers){
                var next=edit.Transfers.SingleOrDefault(x=>x.Number==old.Number);
                Check(next!=null);
                if(Equal(old,next))continue;
                Allow("進貨.修改");
                Check(Equal(old with{Status=next!.Status,Updated=next.Updated},next));
                Check(next.Status is "待核准" or "已核准" or "已出貨" or "已收貨" or "已取消");
                var i=db.Transfers.FindIndex(x=>x.Number==old.Number);
                if(i>=0)db.Transfers[i]=next;else db.Transfers.Add(next);
            }
            foreach(var t in edit.Transfers.Where(x=>!before.Transfers.Any(y=>y.Number==x.Number))){
                Allow("進貨.新增");
                if(!db.Transfers.Any(x=>x.Number==t.Number))db.Transfers.Add(t);
            }
        }
        if(db.Moves.Count==count){
            foreach(var m in moves){
                Allow("進貨.新增");
                if(m.Source.StartsWith("調撥")){Check(db.Products.ContainsKey(m.Code)&&m.Qty!=0);db.Moves.Add(m with{Clerk=actor});}
                else db.Receive(m.Code,m.Qty,m.Cost,m.Source,actor);
            }
        }else Check(moves.Select(m=>(m.Code,m.Qty)).SequenceEqual(db.Moves.Skip(count).Select(m=>(m.Code,m.Qty))));
        if(!Equal(before.Shifts,edit.Shifts)){
            Allow("收款.查詢");Allow("收款.修改");
            Check(edit.Shifts.Count==before.Shifts.Count+1 && edit.Shifts.Take(before.Shifts.Count).SequenceEqual(before.Shifts));
            db.CloseShift(actor,edit.Shifts.Last().Actual);
        }
        return db;
    }
}

