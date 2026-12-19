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
            if (prefixes.Contains(prefix) || !Routing.Networks.Contains(prefix)) throw new Exception("Unexpected route");
            if (fail && prefixes.Count==2) throw new InvalidOperationException("Interrupted");
            prefixes.Add(prefix); writes++;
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
