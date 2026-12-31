namespace Optix.Core;

public record Member(string Phone,string Name,string Level,string Family,string Follow,string Number="",string Birthday="",bool Active=true,string Notes="");
public record Relative(string Phone,string Name,string Relation,string Contact,string Note);
public record Service(string Phone,string Item,string Kind,DateTime Date,DateTime Until,string Note,bool Done=false);
public record Reminder(string Phone,string Subject,DateTime Due,string Note,bool Done=false);
public record Product(string Code,string Name,string Brand,string Category,decimal Price,int Minimum);
public record Exam(string Phone,string Right,string Left,string Frame,string Lens,DateTime Date);
public record Line(string Code,int Qty,decimal Price);
public record Sale(string Number,string Phone,List<Line> Lines,decimal Discount,DateTime Date,string Clerk,bool Held=false,bool Returned=false,string Prescription="",DateTime? DueDate=null)
{
    public decimal Total=>Lines.Sum(x=>x.Price*x.Qty)-Discount;
}
public record Payment(string Number,decimal Amount,string Method,string Clerk,DateTime Date,string Note="");
public record Movement(string Code,int Qty,decimal Cost,string Source,string Clerk,DateTime Date);
public record Transfer(string Number,string FromId,string FromName,string ToId,string ToName,string Code,string Name,int Qty,decimal Cost,string Status,string Requester,DateTime Created,string Note="",string Updated="");
public record Branding(string Name,string Logo,string Background);
public record Shift(string Clerk,int Through,decimal Net,decimal Cash,decimal Actual,DateTime Closed);
public record PoLine(string Code,string Name,int Qty,decimal Cost,int Received=0)
{
    public int Remaining=>Qty-Received;
    public decimal Amount=>Qty*Cost;
    public decimal ReceivedAmount=>Received*Cost;
}
public record PurchaseOrder(string Number,string Supplier,List<PoLine> Lines,string Status,DateTime Created,DateTime Expected,int PayDays,string Clerk,string Note="",string ApprovedBy="",DateTime? ApprovedAt=null)
{
    public decimal Total=>Lines.Sum(x=>x.Amount);
    public decimal ReceivedTotal=>Lines.Sum(x=>x.ReceivedAmount);
}
public record Payable(string Number,string Supplier,string PoNumber,decimal Amount,DateTime Created,DateTime Due,string Clerk,string Note="");
public record PayablePayment(string Number,decimal Amount,string Method,string Clerk,DateTime Date,string Note="");
public sealed class Shop
{
    public List<Shift> Shifts {get;set;}=[];
    public List<Relative> Relatives {get;set;}=[];
    public List<Service> Services {get;set;}=[];
    public List<Reminder> Reminders {get;set;}=[];
    public Payment[] Pending(string clerk)=>Payments.Skip(Shifts.LastOrDefault(x=>x.Clerk==clerk)?.Through??0).Where(x=>x.Clerk==clerk).ToArray();
    public void CloseShift(string clerk,decimal actual){
        var rows=Pending(clerk);
        Need(rows.Length>0 && decimal.Round(actual,2)==actual,"本班無新收退款或金額格式錯誤");
        Shifts.Add(new(clerk,Payments.Count,rows.Sum(x=>x.Amount),rows.Where(x=>x.Method=="現金").Sum(x=>x.Amount),actual,DateTime.Now));
    }
    public int Revision {get;set;}
    public Dictionary<string,Member> Members {get;set;}=new();
    public Dictionary<string,string> Suppliers {get;set;}=new();
    public Dictionary<string,Product> Products {get;set;}=new();
    public List<Exam> Exams {get;set;}=[];
    public List<Sale> Sales {get;set;}=[];
    public List<Payment> Payments {get;set;}=[];
    public List<Movement> Moves {get;set;}=[];
    public List<Transfer> Transfers {get;set;}=[];
    public List<PurchaseOrder> PurchaseOrders {get;set;}=[]; // 舊資料無此欄位時預設空清單
    public List<Payable> Payables {get;set;}=[];
    public List<PayablePayment> PayablePayments {get;set;}=[];
    public Branding Brand {get;set;}=new("","","");
    public int Stock(string code)=>Moves.Where(m=>m.Code==code).Sum(m=>m.Qty);
    public decimal CostOf(string code){var c=Moves.LastOrDefault(m=>m.Code==code&&m.Cost>0)?.Cost??0; if(c>0)return c; return Products.TryGetValue(code,out var p)?decimal.Round(p.Price*0.55m,0):0;}
    public decimal Paid(string id)=>Payments.Where(p=>p.Number==id).Sum(p=>p.Amount);
    public decimal Due(Sale s)=>s.Returned||s.Held?0:s.Total-Paid(s.Number);
    public decimal Revenue=>Sales.Where(s=>!s.Returned&&!s.Held).Sum(s=>s.Total);
    static void Need(bool ok,string error){if(!ok)throw new ArgumentException(error);}
    static bool Money(decimal n)=>n>=0 && n<=999999999 && decimal.Round(n,2)==n;
    public void Receive(string code,int qty,decimal cost,string supplier,string clerk)
    {
        Need(Products.ContainsKey(code)&&Suppliers.ContainsKey(supplier),"請確認條碼及廠商");
        Need(qty is >0 and <=100000 && Money(cost),"數量或成本錯誤");
        Moves.Add(new(code,qty,cost,supplier,clerk,DateTime.Now));
    }
    public void Sell(Sale s,decimal amount,string method)
    {
        Need(!s.Returned && s.Lines.Count>0 && !Sales.Any(x=>x.Number==s.Number),"空白或重複單據");
        Need(s.Phone==""||Members.ContainsKey(s.Phone),"查無會員");
        Need(s.Lines.All(l=>Products.TryGetValue(l.Code,out var p)&&p.Price==l.Price&&Money(l.Price)&&l.Qty is >0 and <=100000),"商品或售價已變更");
        Need(Money(s.Discount)&&Money(s.Total)&&Money(amount)&&amount<=s.Total&&(!s.Held||amount==0),"折扣或收款金額錯誤");
        foreach(var g in s.Lines.GroupBy(l=>l.Code))
            Need(s.Held||Stock(g.Key)>=g.Sum(l=>l.Qty),g.Key+" 庫存不足");
        Sales.Add(s);
        if(s.Held)return;
        foreach(var l in s.Lines) Moves.Add(new(l.Code,-l.Qty,CostOf(l.Code),s.Number,s.Clerk,s.Date));
        if(amount>0)Pay(s.Number,amount,method,s.Clerk);
    }
    public void Pay(string id,decimal amount,string method,string clerk,string note="")
    {
        var s=Sales.SingleOrDefault(x=>x.Number==id)??throw new ArgumentException("查無單據");
        Need(!s.Held&&!s.Returned&&amount!=0&&Money(Math.Abs(amount))&&amount<=Due(s)&&Paid(id)+amount>=0,"不可超收、超退或重複收款");
        Payments.Add(new(id,amount,method,clerk,DateTime.Now,(note??"").Trim()));
    }
    public void Return(string id,string method,string clerk)
    {
        int i=Sales.FindIndex(x=>x.Number==id&&!x.Held&&!x.Returned);
        Need(i>=0,"無法退貨");
        var s=Sales[i];
        if(Paid(id)>0)Pay(id,-Paid(id),method,clerk);
        foreach(var l in s.Lines)Moves.Add(new(l.Code,l.Qty,CostOf(l.Code),id,clerk,DateTime.Now));
        Sales[i]=s with{Returned=true};
    }


    // ---------- 客戶應收帳款（銷貨尾款）----------
    /// <summary>應收到期日：逐單設定優先，否則銷貨日+30天。</summary>
    public DateTime ReceivableDueDate(Sale s)=>(s.DueDate??s.Date.AddDays(30)).Date;
    public string ReceivableStatus(Sale s){
        if(s.Held)return "掛單"; if(s.Returned)return "已退";
        if(Due(s)<=0)return "已收清";
        if(ReceivableDueDate(s)<DateTime.Today)return "逾期";
        return Paid(s.Number)>0?"部分收款":"未收";
    }
    public List<Sale> OverdueReceivables()=>Sales.Where(s=>ReceivableStatus(s)=="逾期").OrderBy(s=>ReceivableDueDate(s)).ToList();
    public Sale SetReceivableDueDate(string id,DateTime due){
        int i=Sales.FindIndex(x=>x.Number==id&&!x.Held&&!x.Returned);
        Need(i>=0,"查無應收單："+id);
        Sales[i]=Sales[i] with{DueDate=due.Date};
        return Sales[i];
    }
    /// <summary>應收帳齡區間：未到期 / 逾期1-30 / 31-60 / 61-90 / 90天以上（依到期日）。</summary>
    public static string ReceivableAgingBucket(Sale s,Shop shop){
        int days=(DateTime.Today-shop.ReceivableDueDate(s)).Days;
        return days<=0?"未到期":days<=30?"逾期1-30天":days<=60?"逾期31-60天":days<=90?"逾期61-90天":"逾期90天以上";
    }

    // ---------- 採購單 PO + 應付帳款 ----------
    string NextNumber(string prefix,IEnumerable<string> existing){
        int i=existing.Count()+1; string no;
        var set=new HashSet<string>(existing);
        do{no=prefix+DateTime.Now.ToString("yyyyMMdd")+"-"+i.ToString("D3");i++;}while(set.Contains(no));
        return no;
    }
    public PurchaseOrder CreatePurchaseOrder(string supplier,IEnumerable<PoLine> lines,DateTime expected,int payDays,string clerk,string note=""){
        supplier=(supplier??"").Trim();
        Need(supplier!="","請填寫廠商");
        var list=lines.ToList();
        Need(list.Count>0,"請至少加入一項採購明細");
        Need(payDays is >=0 and <=365,"付款天數請填 0–365");
        foreach(var l in list){
            Need(Products.ContainsKey(l.Code),"查無商品條碼："+l.Code);
            Need(l.Qty is >0 and <=100000 && Money(l.Cost),"採購數量或單位成本錯誤："+l.Code);
        }
        if(!Suppliers.ContainsKey(supplier))Suppliers[supplier]="";
        var merged=list.GroupBy(l=>l.Code+"|"+l.Cost).Select(g=>new PoLine(g.First().Code,Products[g.First().Code].Name,g.Sum(x=>x.Qty),g.First().Cost)).ToList();
        var po=new PurchaseOrder(NextNumber("PO",PurchaseOrders.Select(x=>x.Number)),supplier,merged,"草稿",DateTime.Now,expected.Date,payDays,clerk,(note??"").Trim());
        PurchaseOrders.Add(po);
        return po;
    }
    int PoIndex(string number){
        int i=PurchaseOrders.FindIndex(x=>x.Number==number);
        Need(i>=0,"查無採購單："+number);
        return i;
    }
    public PurchaseOrder ApprovePurchaseOrder(string number,string clerk){
        int i=PoIndex(number); var po=PurchaseOrders[i];
        Need(po.Status=="草稿","只有草稿採購單可以核准（目前："+po.Status+"）");
        PurchaseOrders[i]=po with{Status="已核准",ApprovedBy=clerk,ApprovedAt=DateTime.Now};
        return PurchaseOrders[i];
    }
    public PurchaseOrder CancelPurchaseOrder(string number){
        int i=PoIndex(number); var po=PurchaseOrders[i];
        Need(po.Lines.All(x=>x.Received==0)&&po.Status is "草稿" or "已核准","已收貨的採購單不能取消");
        PurchaseOrders[i]=po with{Status="已取消"};
        return PurchaseOrders[i];
    }
    /// <summary>收貨入庫：加庫存異動，並依本次收貨金額產生一筆應付帳款（到期日＝收貨日＋付款天數）。回傳該應付單。</summary>
    public Payable ReceivePurchaseOrder(string number,IEnumerable<(string Code,int Qty)> receipt,string clerk){
        int i=PoIndex(number); var po=PurchaseOrders[i];
        Need(po.Status is "已核准" or "部分收貨","採購單須先核准才能收貨（目前："+po.Status+"）");
        var want=receipt.GroupBy(x=>x.Code).ToDictionary(g=>g.Key,g=>g.Sum(x=>x.Qty));
        Need(want.Values.Any(q=>q>0),"請填寫本次收貨數量");
        var lines=po.Lines.ToList(); decimal amount=0;
        foreach(var (code,qty) in want){
            if(qty==0)continue;
            Need(qty>0,"收貨數量錯誤："+code);
            int remaining=lines.Where(x=>x.Code==code).Sum(x=>x.Remaining);
            Need(remaining>0,"此商品不在採購單或已收完："+code);
            Need(qty<=remaining,code+" 收貨數量超過未收數量 "+remaining);
            int left=qty;
            for(int j=0;j<lines.Count&&left>0;j++){
                if(lines[j].Code!=code||lines[j].Remaining<=0)continue;
                int take=Math.Min(left,lines[j].Remaining);
                lines[j]=lines[j] with{Received=lines[j].Received+take};
                Moves.Add(new Movement(code,take,lines[j].Cost,po.Number+" "+po.Supplier,clerk,DateTime.Now));
                amount+=take*lines[j].Cost; left-=take;
            }
        }
        Need(amount>=0,"收貨金額錯誤");
        string status=lines.All(x=>x.Remaining==0)?"已收貨":"部分收貨";
        PurchaseOrders[i]=po with{Lines=lines,Status=status};
        var ap=new Payable(NextNumber("AP",Payables.Select(x=>x.Number)),po.Supplier,po.Number,amount,DateTime.Now,DateTime.Today.AddDays(po.PayDays),clerk,"採購收貨 "+po.Number);
        Payables.Add(ap);
        return ap;
    }
    public decimal PayablePaid(string number)=>PayablePayments.Where(x=>x.Number==number).Sum(x=>x.Amount);
    public decimal PayableDue(Payable ap)=>ap.Amount-PayablePaid(ap.Number);
    public string PayableStatus(Payable ap){
        decimal due=PayableDue(ap);
        if(due<=0)return "已付清";
        if(ap.Due.Date<DateTime.Today)return "逾期";
        return PayablePaid(ap.Number)>0?"部分付款":"未付";
    }
    public PayablePayment PayPayable(string number,decimal amount,string method,string clerk,string note=""){
        var ap=Payables.SingleOrDefault(x=>x.Number==number)??throw new ArgumentException("查無應付單："+number);
        Need(amount>0&&Money(amount),"付款金額錯誤");
        Need(amount<=PayableDue(ap),"付款金額超過未付餘額 "+PayableDue(ap).ToString("N2"));
        var pay=new PayablePayment(number,amount,(method??"").Trim()==""?"轉帳":method.Trim(),clerk,DateTime.Now,(note??"").Trim());
        PayablePayments.Add(pay);
        return pay;
    }
    /// <summary>帳齡區間：未到期 / 逾期1-30 / 31-60 / 61-90 / 90天以上（依到期日）。</summary>
    public static string AgingBucket(Payable ap){
        int days=(DateTime.Today-ap.Due.Date).Days;
        return days<=0?"未到期":days<=30?"逾期1-30天":days<=60?"逾期31-60天":days<=90?"逾期61-90天":"逾期90天以上";
    }
}

