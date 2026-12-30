using System;
using System.IO;
using System.Linq;
using YiGuFormations;

internal static partial class Simulation
{
    private static void RuleChecks()
    {
        int first=checks;
        string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"rule-test-"+Guid.NewGuid().ToString("N"));
        var store=new PlanStore(path);
        try
        {
            Reset();
            // Real-world legacy schema, also used by a 49-man shield formation.
            Directory.CreateDirectory(path);
            File.WriteAllText(store.PathOf(5),"<YiGuFormations schema=\"1\"><Squad number=\"9\" count=\"49\" troop=\"\" category=\"Shield\" label=\"持盾步兵\" position=\"原地\" /></YiGuFormations>");
            var previous=store.Load(5).Rows.Single();
            var shield=Add(1);shield.HasShieldCached=true;
            Expect(previous.Count==49 && previous.Filter.Matches(new Soldier(shield,1)) &&
                !previous.Filter.Matches(new Soldier(Add(1),1)),"preserve old shield plan");
            var nine=new Lineup();
            for(int k=0;k<9;k++)
            {
                string id="tk_new_army_"+k+"_101";
                var trainee=new Soldier(Add(1,id,"同名亲卫"),1);
                var roles=Filter.Roles(new System.Collections.Generic.List<Soldier>{trainee});
                Expect(roles.Count==9 && roles.Count(x=>x.Available==1)==1 && roles[k].Matches(trainee) &&
                    roles[k].Label==YiGuTroops.Branches.Names[k],"training ID overrides random gear "+k);
                var row=new Detail{Number=k+9};row.Pick(roles[k],1);nine.Rows.Add(row);
            }
            store.Save(5,nine,true);
            var recalled=store.Load(5);
            Expect(recalled.Rows.Count==9&&recalled.Rows.Select(r=>r.Mask).SequenceEqual(nine.Rows.Select(r=>r.Mask)),"all nine filters round trip");
            Reset();
            foreach(var id in new[]{"neutral_culture","custom",null}){
                var other=Add(1);other.Character.CultureId=id;
                other.Character.CultureName=id=="custom"?"卡拉德":id=="neutral_culture"?"Calradian":null;
            }
            var combined=new OrdersHarness().Open();combined.ExecuteCulture();
            Expect(combined.Troops.Count==1 && combined.Troops[0].Title=="其他","merge anonymous cultures");
            combined.Troops.Single().ExecuteChoose();
            Expect(combined.Amount=="3","other category includes absent culture");
            var exact=new Filter("西凉长枪卫",Role.None,"xiliang",3,"");
            var spears=new Filter("枪矛步兵",Role.Spear,null,4,"");
            var draft=new Lineup();
            var one=new Detail{Number=9};one.Pick(exact,1);draft.Rows.Add(one);
            var two=new Detail{Number=10};two.Pick(spears,2);draft.Rows.Add(two);
            store.Save(1,draft,false);
            var old=store.Load(1);
            Expect(File.ReadAllText(store.PathOf(1)).Contains("schema=\"1\"") &&
                old.Rows[0].SameRule(exact) && old.Rows[1].SameRule(spears),"plain ID and role retain 3.0 format");

            var tier=new Filter("六阶精锐",Role.None,"elite",1,"",6);
            var culture=new Filter("凉州",Role.None,null,2,"",-1,"liang");
            var groupTroop=new Filter("西凉长枪卫",Role.Spear,"xiliang",3,"");
            one.Pick(tier,1);two.Pick(culture,2);
            var three=new Detail{Number=11};three.Pick(groupTroop,1);draft.Rows.Add(three);
            Expect(!one.SameRule(exact) && !three.SameRule(exact),"group restriction affects identity");
            var plan=draft.Copy();
            one.Pick(culture,1);two.Pick(exact,1);
            Expect(one.Tier==-1 && two.CultureId==null,"changing selection clears previous criteria");
            store.Save(2,plan,false);
            var saved=store.Load(2);
            Expect(File.ReadAllText(store.PathOf(2)).Contains("schema=\"2\"") && saved.Rows[0].SameRule(tier) &&
                saved.Rows[1].SameRule(culture) && saved.Rows[2].SameRule(groupTroop),"group criteria survive copy, save and load");

            Reset();
            var a=Add(1,"elite","精锐");a.Character.Tier=6;a.Character.CultureId="han";a.Character.CultureName="中原";
            var b=Add(1,"levy","义勇");b.Character.Tier=5;b.Character.CultureId="liang";b.Character.CultureName="凉州";
            var c=Add(1,"other","长枪兵");c.Character.Tier=6;c.Character.CultureId="liang";c.Character.CultureName="凉州";
            var d=Add(1);d.Character.Tier=5;d.Character.CultureId="han";d.Character.CultureName="中原";
            var battle=CurrentBattle();
            bool ok;
            battle.ApplyPlan(saved,out ok);
            var squads=battle.Visible(1);
            Expect(ok && squads.Count==3 && a.Formation==squads[0].Form && b.Formation==squads[1].Form &&
                c.Formation==squads[1].Form && d.Formation==squads[2].Form,"tier, culture and role+ID assign the intended people");
            var live=battle.Snapshot();
            store.Save(3,live,false);
            var again=store.Load(3);
            Expect(again.Rows.Count==3 && again.Rows.Select((r,i)=>r.SameRule(plan.Rows[i])).All(x=>x),"live squad snapshot preserves grouping");
            live.Rows[0].Tier=5;
            Expect(!battle.Preview(live,battle.PlanPool(false),battle.Officers(false))[0].Available,"reject stale number with a different rule");

            var extra=new Lineup();
            extra.Rows.Add(new Detail{Number=9,Label="零阶",Count=1,Tier=0});
            extra.Rows.Add(new Detail{Number=10,Label="凉州枪兵",Count=1,CultureId="liang",Id="other"});
            store.Save(4,extra,false);
            var fourth=store.Load(4);
            Expect(fourth.Rows[0].Tier==0 && fourth.Rows[1].SameRule(extra.Rows[1]),"zero tier and culture+ID round trip");

            foreach(var attrs in new[]{"category='None'","category='None' tier='-1' troop='x'",
                "category='None' culture=' ' troop='x'","category='Spear' tier='6'",
                "category='None' tier='6' culture='han'","category='Spear, Shield'","category='999'"})
            {
                File.WriteAllText(store.PathOf(5),"<YiGuFormations schema='2'><Squad number='9' label='兵' position='原地' count='1' "+attrs+"/></YiGuFormations>");
                bool rejected=false;
                try{store.Load(5);}catch(InvalidDataException){rejected=true;}
                Expect(rejected,"invalid selector rejected: "+attrs);
            }
            MixedChecks(store);
            PinChecks(store);
        }
        finally
        {
            for(int slot=1;slot<=PlanStore.Slots;slot++)if(store.Exists(slot))File.Delete(store.PathOf(slot));
            if(Directory.Exists(path))Directory.Delete(path,false);
        }
        Console.WriteLine("PASS: "+(checks-first)+" grouping preset, assignment, snapshot and validation checks.");
    }

    private static void MixedChecks(PlanStore store)
    {
        var elite=new Detail{Count=3,Id="elite",Label="长枪卫",Tier=6};
        var levy=new Detail{Count=2,Id="levy",Label="义勇",CultureId="han"};
        var row=new Detail{Number=9,Captain=new HeroChoice("captain","张辽")};
        row.SetParts(new[]{elite,levy});
        var copy=row.Copy();copy.Parts.Reverse();
        Expect(row.Ready && row.Mixed && row.Count==5 && row.SameRule(copy) && row.Captain!=null,
            "mixed row retains command and is independent of species order");
        copy.Parts[0].CultureId="wei";
        Expect(!row.SameRule(copy) && row.Parts[1].CultureId=="han","mixed rules deep copy");
        copy.SetParts(new[]{elite,levy.PartCopy(0)});
        Expect(!copy.Mixed && copy.SameRule(elite) && copy.Count==3,"one remaining type folds to exact rule");
        copy.SetParts(new Detail[0]);
        Expect(!copy.Ready && copy.Count==0 && copy.Label==null && copy.Captain!=null,"empty draft preserves captain");
        foreach(var invalid in new[]{new[]{elite,elite},new[]{elite,row},new[]{levy,elite.PartCopy(-1)}})
        {
            bool rejected=false;
            try{copy.SetParts(invalid);}catch(InvalidDataException){rejected=true;}
            Expect(rejected && !copy.Ready,"reject malformed mixture atomically");
        }

        var draft=new Lineup();draft.Rows.Add(row);
        var next=levy.PartCopy(2);next.Number=10;draft.Rows.Add(next);
        store.Save(1,draft,true);
        var saved=store.Load(1);
        Expect(File.ReadAllText(store.PathOf(1)).Contains("schema=\"2\"") && saved.Rows[0].SameRule(row) &&
            saved.Rows[0].Captain.Id=="captain" && saved.Rows[0].Parts[0].Count==3,"mixed preset round trip");
        string part="<Part troop='a' count='1' label='甲' category='None'/>";
        string other=part.Replace("troop='a'","troop='b'");
        string xml="<YiGuFormations schema='2'><Squad number='9' label='混编' position='原地' count='2' category='None'>"+
            part+other+"</Squad></YiGuFormations>";
        foreach(var invalid in new[]{xml.Replace("schema='2'","schema='1'"),xml.Replace("count='2'","count='3'"),
            xml.Replace(other,part),xml.Replace(other,""),xml.Replace(part,part.Replace("/>",">"+other+"</Part>"))})
        {
            File.WriteAllText(store.PathOf(5),invalid);
            bool rejected=false;
            try{store.Load(5);}catch(InvalidDataException){rejected=true;}
            Expect(rejected,"invalid mixed preset rejected");
        }

        Reset();
        var low=Add(1,"elite","长枪卫");
        var guest=Add(1,"levy","义勇");guest.Character.CultureId="wei";
        var a=Add(1,"elite","长枪卫");a.Character.Tier=6;
        var b=Add(2,"elite","长枪卫");b.Character.Tier=6;
        var c=Add(1,"levy","义勇");c.Character.CultureId="han";
        var d=Add(1,"levy","义勇");d.Character.CultureId="han";
        var e=Add(1,"levy","义勇");e.Character.CultureId="han";
        var leader=OfficerAt(1,"captain","张辽");
        var battle=CurrentBattle();
        var preview=battle.Preview(saved,battle.PlanPool(true),battle.Officers(true));
        Expect(preview[0].Troops.Count==4 && preview[1].Troops.Single().Unit==e &&
            preview.SelectMany(x=>x.Troops).Select(s=>s.Unit).Distinct().Count()==5,
            "mixed shortage cannot borrow a different species or steal across rows");
        bool ok;
        string reply=battle.ApplyPlan(saved,out ok);
        var squads=battle.Visible(1);
        Expect(!ok && reply.Contains("9队缺1人") && reply.Contains("10队缺1人") &&
            leader.Formation==squads[0].Form && squads[0].Form.CountOfUnits==5 && e.Formation==squads[1].Form &&
            low.Formation==slots[0] && guest.Formation==slots[0],"enforce each group in actual battle");
        var live=battle.Snapshot().Rows[0];
        Expect(live.SameRule(row) && live.Count==4 && live.Parts[0].Count==2 && live.Parts[1].Count==2,
            "snapshot tracks deployed counts instead of desired counts");
        var stale=battle.Snapshot();
        stale.Rows[0].Parts[0].Tier=5;
        Expect(!battle.Preview(stale,battle.PlanPool(false),battle.Officers(false))[0].Available,
            "modified mixed row cannot reuse an existing number");
        a.Formation=null;b.Formation=null;
        live=battle.Snapshot().Rows[0];
        Expect(!live.Mixed && live.Count==2 && live.SameRule(levy) && row.SameRule(live),
            "surviving type folds to one rule with original preset identity");
        var reloaded=store.Load(1).Rows[0];reloaded.Captain=null;reloaded.UseLive(live);
        Expect(reloaded.Existing && reloaded.Captain==null && reloaded.SameRule(squads[0]) && reloaded.Count==2,
            "loading over live squad retains new officer assignments and actual surviving soldiers");
        c.Formation=null;d.Formation=null;
        var alone=battle.Snapshot();
        store.Save(2,alone,true);
        Expect(alone.Rows[0].Count==0 && store.Load(2).Rows[0].Count==4 &&
            store.Load(2).Rows[0].Parts.All(p=>p.Count==2),"officer alone restores only initially deployed troop counts");
    }

    private static void PinChecks(PlanStore store)
    {
        Reset();
        var named=Add(1);named.ServiceNo=12;
        var blocked=Add(1);
        var free=Add(1);
        var unnamed=Add(1,"levy","义勇");
        var draft=new Lineup();
        var first=TroopDetail(9,1);first.Excluded.Add(blocked);draft.Rows.Add(first);
        var second=TroopDetail(10,1);second.Pins.Add(named,12);second.Pins.Add(unnamed,0);
        second.SetParts(new[]{TroopDetail(10,1),new Detail{Count=1,Id="levy",Label="义勇"}});
        draft.Rows.Add(second);
        var copy=draft.Copy();
        copy.Rows[0].Excluded.Clear();copy.Rows[1].SetParts(new[]{TroopDetail(10,1)});
        Expect(first.Excluded.Count==1 && copy.Rows[1].Pins.Count==2,"copy excludes and preserve pins on collapse");
        copy.Rows[1].Pick(first.Filter,1);
        Expect(copy.Rows[1].Pins.Count==0 && second.Pins.Count==2,"new selection resets pins on copy only");
        store.Save(3,draft,true);
        Expect(store.Load(3).Rows.All(d=>d.Pins.Count==0 && d.Excluded.Count==0),"preset never persists agent identity");
        var battle=CurrentBattle();
        var preview=battle.Preview(draft,battle.PlanPool(true),battle.Officers(true));
        Expect(preview[0].Troops.Single().Unit==free && preview[1].Troops.Count==2,
            "later pinned row reserved before early automatic fill, with local exclusions");
        var third=TroopDetail(11,1);third.Pins.Add(named,12);draft.Rows.Add(third);
        Expect(battle.Preview(draft,battle.PlanPool(false),battle.Officers(false))[2].Troops.Count==0,
            "duplicate pinned soldier cannot join two rows");
        draft.Rows.Remove(third);
        named.ServiceNo=99;
        bool ok;
        string reply=battle.ApplyPlan(draft,out ok);
        Expect(!ok && reply.Contains("点名") && !battle.HasSquads,"stale service number blocks all transfers");
        named.ServiceNo=12;named.Formation=null;
        var replacement=Add(1);replacement.ServiceNo=12;replacement.Index=named.Index;
        battle.ApplyPlan(draft,out ok);
        Expect(!ok && !battle.HasSquads,"same troop, service number and index cannot replace another agent");
        replacement.Formation=null;named.Formation=slots[0];
        battle.ApplyPlan(draft,out ok);
        var squads=battle.Visible(1);
        Expect(ok && free.Formation==squads[0].Form && named.Formation==squads[1].Form &&
            unnamed.Formation==squads[1].Form && blocked.Formation==slots[0],"only selected individuals transfer");
    }
}
