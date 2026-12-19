using System;
using System.Linq;
using System.Collections.Generic;

namespace Campus {
    internal sealed class SetupTests:IProfileSetup {
        readonly List<string> prefixes=new List<string>();
        Guid id;
        int creates,reads,writes;
        bool active,fail,replace;
        public Profile ReadProfile() {
            if (id==Guid.Empty) return null;
            if (replace && ++reads==3) id=Guid.NewGuid();
            return new Profile { Id=id, Disconnected=!active, Networks=prefixes.ToArray() };
        }
        public Guid CreateProfile() {
            if (id!=Guid.Empty) throw new Exception("Duplicate creation");
            creates++;
            return id=Guid.NewGuid();
        }
        public void AddNetwork(string prefix) {
            if (prefixes.Contains(prefix)) throw new Exception("Unexpected route");
            if (fail && prefixes.Count==2) throw new InvalidOperationException("Interrupted");
            prefixes.Add(prefix); writes++;
        }
        public void RemoveNetwork(string prefix) {
            if (!prefixes.Remove(prefix)) throw new Exception("Unexpected removal");
            writes++;
        }
        static void Check(bool ok,string message) {
            if (!ok) throw new Exception(message);
            Console.WriteLine("PASS "+message);
        }
        void Blocked() {
            try { Setup.Ensure(this); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Unsafe profile change");
        }
        internal static void Run() {
            var test=new SetupTests();
            Setup.Ensure(test);
            Setup.Ensure(test);
            Check(test.creates==1 && test.writes==5 && test.prefixes.SequenceEqual(Routing.Networks),"create once, exactly five routes");
            var plan=Preferences.Defaults().Change(Routing.Networks.Skip(1).Concat(new[]{"192.0.2.11","203.0.113.0/25"}),test.ReadProfile());
            var path=System.IO.Path.GetTempFileName();
            try {
                plan.Write(path);
                plan=Preferences.Read(path);
                Check(plan.Selected.Length==6 && plan.Selected.Contains("192.0.2.11/32") && plan.Retired.Length==1,"save and reload pending settings");
            } finally { System.IO.File.Delete(path); }
            Setup.Ensure(test,plan);
            Setup.Ensure(test,plan);
            Check(test.writes==8 && test.prefixes.Count==6 && !test.prefixes.Contains(Routing.Networks[0]),"opt out, custom and repeat");
            var reset=plan.Change(Routing.Networks,test.ReadProfile());
            var replacement=new SetupTests { id=Guid.NewGuid() };
            replacement.prefixes.AddRange(test.prefixes);
            bool stopped=false;
            try { Setup.Ensure(replacement,reset); } catch (InvalidOperationException) { stopped=true; }
            Check(stopped && replacement.writes==0,"never retire routes from a replacement profile");
            Setup.Ensure(test,reset);
            Check(test.writes==11 && test.prefixes.Count==5 && !test.prefixes.Except(Routing.Networks).Any(),"restore defaults");
            foreach(var bad in new[]{"","0.0.0.0/0","128.0.0.0/1","127.0.0.1","169.254.5.1","198.18.0.0/15","240.0.0.1",
                "111.186.51.1","10.1.1.7/24","10.02.3.4","192.0.2.300","::1","192.0.2.1/33","test","10.0.0.1/0"}) {
                bool rejected=false;
                try { new Preferences(new[]{bad}); } catch(InvalidOperationException) { rejected=true; }
                if(!rejected) throw new Exception("Unexpectedly accepted invalid prefix "+bad);
            }
            Check(true,"reject reserved, misaligned, malformed or catch-all routes");
            stopped=false;
            try { new Preferences(new[]{"192.0.2.0/24","192.0.2.1"}); } catch (InvalidOperationException) { stopped=true; }
            Check(stopped,"reject overlapping routes");
            stopped=false;
            try { new Preferences(new[]{"192.0.2.0/24"}).CheckGateway("192.0.2.1"); } catch (InvalidOperationException) { stopped=true; }
            Check(stopped,"protect local gateway");
            test=new SetupTests { fail=true };
            test.Blocked();
            Check(test.writes==2,"stop at failed route");
            test.fail=false;
            Setup.Ensure(test);
            Check(test.creates==1 && test.writes==5,"resume without losing existing routes");
            test=new SetupTests { id=Guid.NewGuid(), active=true };
            test.Blocked();
            Check(test.writes==0 && test.creates==0,"protect active profile");
            test.active=false;
            test.prefixes.Add("0.0.0.0/0");
            test.Blocked();
            Check(test.writes==0 && test.creates==0,"protect unrelated routes");
            test=new SetupTests { id=Guid.NewGuid(), replace=true };
            test.Blocked();
            Check(test.writes==1,"abort on replacement of the profile");
            using (var db=new Provider()) {
                var eap=db.NewPeap();
                Check(Setup.VerifiedPeap(eap),"Windows PEAP configuration with server validation");
                Check(!Setup.VerifiedPeap(eap.Replace(">true</PerformServerValidation>",">false</PerformServerValidation>")) &&
                      !Setup.VerifiedPeap(eap.Replace(">false</UseWinLogonCredentials>",">true</UseWinLogonCredentials>")) &&
                      !Setup.VerifiedPeap("") && !Setup.VerifiedPeap("<invalid"),"reject unsafe or malformed EAP");
            }
        }
    }
}
