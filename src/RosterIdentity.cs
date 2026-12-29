using System;
using TaleWorlds.MountAndBlade;
#if !SIMULATION
using System.Collections;
using System.Reflection;
#endif

namespace YiGuFormations
{
    // Optional YiGuMuster integration. Only read identities already assigned
    // during OnAgentBuild. Calling Bind here would change the battle ledger.
    internal static class RosterIdentity
    {
        internal static void Read(Agent unit, out int no, out string name, out string title)
        {
            no=0;
            name=title="";
            if(unit==null)return;
#if SIMULATION
            no=unit.ServiceNo;
            name=unit.ServiceName??"";
            title=unit.ServiceTitle??"";
#else
            if(reader==null)return;
            try
            {
                var person=reader.Find(unit);
                if(person==null)return;
                int number=(int)reader.Number.GetValue(person);
                var label=reader.Name.GetValue(person) as string;
                if(number<=0 || String.IsNullOrWhiteSpace(label))return;
                no=number;
                name=label;
                if(reader.Title!=null)title=reader.Title.GetValue(person,null) as string??"";
            }
            catch(Exception)
            {
                // A missing optional title must not discard an otherwise valid
                // match. Missing identity fields leave the anonymous defaults.
            }
#endif
        }

#if !SIMULATION
        // The modules have loaded by the first mission. Cache only metadata,
        // never the current campaign, a battle dictionary or an Agent.
        private static readonly Reader reader=Reader.Discover();

        private sealed class Reader
        {
            private const BindingFlags Instance=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
            private PropertyInfo live;
            private FieldInfo ledger,binding;
            internal FieldInfo Number,Name;
            internal PropertyInfo Title;

            internal static Reader Discover()
            {
                try
                {
                    foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        if(!String.Equals(assembly.GetName().Name,"YiGuMuster",StringComparison.OrdinalIgnoreCase))continue;
                        var behavior=assembly.GetType("YiGuMuster.MusterBehavior");
                        var person=assembly.GetType("YiGuMuster.Person");
                        if(behavior==null || person==null)return null;
                        var r=new Reader();
                        r.live=behavior.GetProperty("Live",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic);
                        r.ledger=behavior.GetField("ledger",Instance);
                        if(r.live==null || !r.live.CanRead || r.ledger==null)return null;
                        r.binding=r.ledger.FieldType.GetField("binding",Instance);
                        r.Number=person.GetField("No",Instance);
                        r.Name=person.GetField("Name",Instance);
                        r.Title=person.GetProperty("DisplayTitle",Instance);
                        if(r.binding==null || !typeof(IDictionary).IsAssignableFrom(r.binding.FieldType) ||
                           r.Number==null || r.Number.FieldType!=typeof(int) ||
                           r.Name==null || r.Name.FieldType!=typeof(string))return null;
                        return r;
                    }
                }
                catch(Exception){ /* An incompatible optional module cannot block deployment. */ }
                return null;
            }

            internal object Find(Agent unit)
            {
                var owner=live.GetValue(null,null);
                if(owner==null)return null;
                var battle=ledger.GetValue(owner);
                if(battle==null)return null;
                var assigned=binding.GetValue(battle) as IDictionary;
                return assigned==null?null:assigned[unit];
            }
        }
#endif
    }
}
