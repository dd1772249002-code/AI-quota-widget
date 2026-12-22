using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace QuotaWidget {
    sealed class DailyUsage {
        sealed class Snapshot {
            public Snapshot() {}
            public DateTime Day { get; set; }
            public string Account { get; set; }
            public Dictionary<string,decimal> Last = new Dictionary<string,decimal>();
            public Dictionary<string,decimal> Peak = new Dictionary<string,decimal>();
            public Dictionary<string,decimal> Totals = new Dictionary<string,decimal>();
        }

        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        readonly string path;
        Snapshot state = new Snapshot();
        public bool SaveFailed { get; private set; }

        public DailyUsage() : this(Path.Combine(LocalState.Root,"daily-usage.json")) {}
        internal static DailyUsage Demo() {
            var sample=new DailyUsage(null);
            sample.SampleOn("demo",new Dictionary<string,decimal>{{"CNY",50m}},DateTime.Today);
            sample.SampleOn("demo",new Dictionary<string,decimal>{{"CNY",42.5m}},DateTime.Today);
            return sample;
        }
        DailyUsage(string file) {
            path=file;
            if(file!=null && File.Exists(file)) {
                try { Restore(File.ReadAllText(file)); }
                catch(Exception) { state=new Snapshot(); }
            }
        }
        void Restore(string data) {
            var saved=json.Deserialize<Snapshot>(data);
            if(saved!=null && saved.Last!=null && saved.Totals!=null) {
                saved.Day=saved.Day.ToLocalTime().Date;
                // 旧快照仅有上次余额，以此作为当天可确认的初始峰值。
                if(saved.Peak==null)saved.Peak=new Dictionary<string,decimal>();
                foreach(var item in saved.Last) {
                    decimal peak;
                    saved.Peak.TryGetValue(item.Key,out peak);
                    saved.Peak[item.Key]=Math.Max(peak,item.Value);
                }
                state=saved;
            }
        }
        public decimal Spent(string currency) { return SpentOn(currency,DateTime.Today); }
        public double? Remaining(string currency) {
            decimal last,peak;
            if(state.Day!=DateTime.Today || String.IsNullOrEmpty(currency) ||
               !state.Last.TryGetValue(currency,out last) || !state.Peak.TryGetValue(currency,out peak))return null;
            if(last<=0 || peak<=0)return 0;
            return (double)(Math.Min(last,peak)/peak*100m);
        }
        decimal SpentOn(string currency,DateTime day) {
            decimal total;
            return state.Day==day && state.Totals.TryGetValue(currency,out total) ? total : 0m;
        }
        public void Sample(string key, Dictionary<string,decimal> balances) {
            SampleOn(key,balances,DateTime.Today);
            try {
                LocalState.AtomicWrite(path,Encoding.UTF8.GetBytes(json.Serialize(state)));
                SaveFailed=false;
            } catch(Exception) { SaveFailed=true; }
        }
        void SampleOn(string key, Dictionary<string,decimal> balances, DateTime day) {
            string account;
            using(var hash=SHA256.Create())
                account=Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(key)));
            if(state.Day!=day || state.Account!=account)
                state=new Snapshot { Day=day, Account=account };
            // 每个币种单独累计。充值后仅更新基线，不抵扣之前的消费。
            foreach(var entry in balances) {
                decimal last,peak;
                state.Peak.TryGetValue(entry.Key,out peak);
                state.Peak[entry.Key]=Math.Max(peak,entry.Value);
                if(state.Last.TryGetValue(entry.Key,out last) && last>entry.Value)
                    state.Totals[entry.Key]=SpentOn(entry.Key,day)+(last-entry.Value);
                state.Last[entry.Key]=entry.Value;
            }
        }
        public static void Test() {
            var sample=new DailyUsage(null);
            if(sample.Remaining("CNY")!=null)throw new Exception("empty peak");
            DateTime day=DateTime.Today;
            var money=new Dictionary<string,decimal> { {"CNY",10m}, {"USD",5m} };
            sample.SampleOn("a",money,day);
            money["CNY"]=9.89m;
            sample.SampleOn("a",money,day);
            money["CNY"]=20m;
            sample.SampleOn("a",money,day);
            var restart=new DailyUsage(null);
            restart.Restore(sample.json.Serialize(sample.state));
            money["CNY"]=19.7m;
            money["USD"]=4m;
            restart.SampleOn("a",money,day);
            if(restart.Remaining("CNY")!=98.5 || restart.Remaining("USD")!=80)
                throw new Exception("currency peaks after top-up");
            var restored=new DailyUsage(null);
            restored.Restore(restart.json.Serialize(restart.state));
            if(restored.Remaining("CNY")!=98.5)throw new Exception("persisted peak");
            restored.Restore(restart.json.Serialize(new {Day=day, Last=money, Account=restart.state.Account}));
            restored.SampleOn("a",new Dictionary<string,decimal>{{"USD",2m},{"CNY",25m},{"EUR",0m}},day);
            if(restored.Remaining("USD")!=50 || restored.Remaining("CNY")!=100 || restored.Remaining("EUR")!=0)
                throw new Exception("legacy balance baseline");
            if(restart.SpentOn("CNY",day)!=0.41m || restart.SpentOn("USD",day)!=1m)
                throw new Exception("daily usage restart or top-up");
            day=day.AddDays(1);
            money["USD"]=3m;
            restart.SampleOn("a",money,day);
            if(restart.Remaining("USD")!=null || restart.state.Peak["USD"]!=3m)
                throw new Exception("daily peak rollover");
            if(restart.SpentOn("USD",day)!=0m)throw new Exception("daily rollover");
            money["USD"]=2m;
            restart.SampleOn("b",money,day);
            if(restart.SpentOn("USD",day)!=0m)throw new Exception("account changed");
        }
    }
}
