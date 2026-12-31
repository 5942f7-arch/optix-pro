using Optix.Storage;
using Optix.Core;
using System.Diagnostics;

static class Scope
{
    static void Assert(bool result,string step){
        if(!result)throw new Exception(step);
        Console.WriteLine("PASS "+step);
    }
    static void Deny(Action act,string step){
        try{act();}catch(UnauthorizedAccessException){Assert(true,step);return;}
        throw new Exception(step);
    }
    public static void Run(string file,bool restart){
        var db=new DirectoryDb(file);db.Initialize();
        const string pw="test-only-password";
        if(!restart)db.Provision("驗收","boss",pw);
        var a=db.Login("驗收","boss",pw);
        if(!restart){
            db.Provision("單公司","店主",pw);
            var owner=db.Login("單公司","店主",pw);
            owner.AddUnit("company","既有公司",null);
            var original=owner.Read().Units.Single();
            Assert(owner.EnsureOutlet()!="" && owner.Read().Units.Length==3 && owner.Read().Units.Contains(original),"既有公司只補門市與倉庫");
            Assert(owner.EnsureOutlet()==""&&owner.Read().Units.Length==3,"重複登入不重建據點");
            db.Provision("缺倉","店主",pw);
            var partial=db.Login("缺倉","店主",pw);partial.AddUnit("company","甲",null);
            partial.AddUnit("store","已有分店",partial.Read().Units.Single().Id);
            partial.EnsureOutlet();
            Assert(partial.Read().Units.Length==3&&partial.Read().Units.Last().Kind=="warehouse","已有門市只補主倉");
        }
        if(!restart){
            foreach(var c in new[]{"甲","乙"})a.AddUnit("company",c,null);
            var companies=a.Read().Units;
            for(int i=0;i<3;i++){
                a.AddUnit("store","分店"+i,companies[i/2].Id);
                a.AddUnit("warehouse","主倉",a.Read().Units.Last().Id);
            }
            a.SaveUnit(companies[0].Id,"公司甲",new(Brand:"品牌甲"));
            a.SaveRole("稽核",["進貨.查詢"]);
        }
        var stores=a.Read().Units.Where(u=>u.Kind=="store").Select(x=>x.Id).ToArray();
        var wh=a.Read().Units.Where(u=>u.Kind=="warehouse").Select(x=>x.Id).ToArray();
        string[] roles=["門市店長","收銀員","驗光師","倉管人員","稽核"];
        if(restart){
            Assert(stores.Length==3&&a.Read().Units.Count(x=>x.Kind=="company")==2&&a.Admin().People.Count==5,"新程序重啟後兩公司三門市五員工");
            Assert(db.Login("驗收","e0",pw+"0").Read().Units.Count(x=>x.Kind=="store")==2,"重啟後門市指派");
            Assert(a.ShopData(wh[0]).Sales.Single().Clerk=="e1"&&a.History().Count>0,"停權後銷貨及操作記錄保留");
            return;
        }
        var users=new List<DirectoryDb.ISession>();
        for(int i=0;i<5;i++){
            var id="e"+i;
            string[] assigned=i==0?[stores[0],stores[1]]:[stores[i==2?2:0]];
            a.SaveEmployee(new(id,"員工"+i,"N"+i,"09",roles[i],"2026-01-01",roles[i],assigned),pw,true);
            var temp=db.Login("驗收",id,pw);
            Deny(()=>temp.Read(),id+" 初次登入強制換密碼");
            temp.ChangePassword(pw+i);
            var u=db.Login("驗收",id,pw+i);users.Add(u);
            Assert(u.Read().Units.Count(x=>x.Kind=="store")==assigned.Length,id+" 門市數");
            foreach(var j in Enumerable.Range(0,3))
                if(!assigned.Contains(stores[j]))Deny(()=>u.ShopData(wh[j]),id+" 拒絕跨店 "+j);
                else u.ShopData(wh[j]);
        }
        var w=wh[0];var cashier=users[1];
        Assert(users[0].Identity(w).Name=="品牌甲","公司品牌繼承");
        users[3].ShopData(w,0,(d,u)=>{
            d.Products["X"]=new("X","鏡片","","",200,1);
            d.Suppliers["S"]="09";d.Receive("X",8,50,"S",u);
        });
        Assert(users[4].ShopData(w).Moves.Single().Cost==0,"無成本權限遮蔽");
        a.SaveRole("稽核",["進貨.查詢","進貨.成本","進貨.匯出"]);
        Assert(users[4].ShopData(w).Moves.Single().Cost==50,"角色更新立即生效");
        users[4].Output(w,"進貨","匯出",1);
        Deny(()=>cashier.Output(w,"進貨","列印",1),"拒絕越權列印");
        Deny(()=>cashier.ShopData(w,1,(d,u)=>d.Products.Clear()),"收銀不得刪除商品");
        Deny(()=>cashier.ShopData(w,1,(d,u)=>d.Sell(new("X1","",[new("X",1,200)],10,DateTime.Now,u),50,"現金")),"未授權折扣拒絕");
        cashier.ShopData(w,1,(d,u)=>d.Sell(new("X1","",[new("X",1,200)],0,DateTime.Now,u),50,"現金"));
        Deny(()=>cashier.ShopData(w,2,(d,u)=>d.Pay("X1",-20,"現金",u)),"未授權退款拒絕");
        users[1].RecordTask(w,"X1","加工驗收","品檢",DateTime.Today);
        Assert(a.Tasks(w).Single().狀態=="品檢"&&a.Tasks(wh[1]).Count==0,"加工進度按倉庫隔離");
        Deny(()=>users[2].Tasks(w),"跨店不可讀取工作");
        var emp=a.Admin().People["e1"];
        a.SaveEmployee(emp with{Name="更名"},pw+"reset",false);
        Deny(()=>cashier.Read(),"重設密碼撤銷舊工作階段");
        Assert(db.Login("驗收","e1",pw+"reset").First,"重設後須再次更密");
        a.SaveEmployee(emp with{Active=false},"",false);
        Deny(()=>db.Login("驗收","e1",pw+"reset"),"離職禁止登入");
        a.SaveUnit(stores[1],"停用店",new(Active:false));
        Deny(()=>users[0].ShopData(wh[1]),"停用分店禁止交易");
        a.SaveUnit(stores[1],"復業店",new());
        var info=new ProcessStartInfo("dotnet"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        info.ArgumentList.Add(typeof(Scope).Assembly.Location);info.ArgumentList.Add("--restart");info.ArgumentList.Add(file);
        using var child=Process.Start(info)!;var stdout=child.StandardOutput.ReadToEndAsync();var stderr=child.StandardError.ReadToEndAsync();child.WaitForExit();Console.Write(stdout.Result);Console.Error.Write(stderr.Result);Assert(child.ExitCode==0,"獨立程序驗收");
    }
}

