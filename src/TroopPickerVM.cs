using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TaleWorlds.Library;

namespace YiGuFormations
{
    internal enum Divide { Role, Tier, Name, Culture }

    // UI navigation is deliberately separate from the current draft.
    public abstract class TroopPickerVM : ViewModel
    {
        private const int Size=9;
        private List<Soldier> pool;
        private List<Filter> options=new List<Filter>();
        private Filter scope;
        private Divide mode;
        private string query="",parentQuery="";
        private int page,last,parentPage;
        internal IEnumerable<Filter> Choices {get{return options.Skip(page*Size).Take(Size);}}
        internal abstract void DrawChoices();
        internal virtual bool Back()
        {
            if(!InGroup)return false;
            ExecuteScopeBack();return true;
        }
        internal static string Fold(string s)
        {
            return (s??"").Normalize(NormalizationForm.FormKC).Replace(" ","").Trim();
        }
        internal static bool ContainsWord(string text,string term)
        {
            return Fold(text).IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;
        }
        internal static string Rank(int n){return n<0?"阶数未详":n+" 阶";}
        [DataSourceProperty] public bool ByRole {get{return mode==Divide.Role;}}
        [DataSourceProperty] public bool ByTier {get{return mode==Divide.Tier;}}
        [DataSourceProperty] public bool ByName {get{return mode==Divide.Name;}}
        [DataSourceProperty] public bool ByCulture {get{return mode==Divide.Culture;}}
        [DataSourceProperty] public bool AtRoot {get{return scope==null;}}
        [DataSourceProperty] public bool InGroup {get{return scope!=null;}}
        [DataSourceProperty] public string TypePage {get{return (page+1)+" / "+(last+1);}}
        [DataSourceProperty] public bool TypePrev {get{return page>0;}}
        [DataSourceProperty] public bool TypeNext {get{return page<last;}}
        [DataSourceProperty] public bool TypePaged {get{return last>0;}}
        [DataSourceProperty] public bool SinglePage {get{return last==0;}}
        [DataSourceProperty] public bool HasTroopSearch {get{return query.Length>0;}}
        [DataSourceProperty] public bool NoTypes {get{return options.Count==0;}}
        [DataSourceProperty] public string ScopeTitle {get{return InGroup?"〈 "+scope.Label:"共 "+options.Count+(ByName?" 种":" 类");}}
        [DataSourceProperty] public string TypeHint {get{return InGroup||ByName?"查找兵种":ByRole?"查找类别":ByTier?"查找阶数":"查找文化";}}
        [DataSourceProperty] public string TypeEmpty {get{return HasTroopSearch?"没有匹配项，试试清空搜索":ByCulture?"没有标明文化的兵种":"暂无可调兵力";}}
        [DataSourceProperty] public string ListNote {get{return NoTypes?"":ByName||InGroup?"点击兵种后可调整人数":"点名称选整类，点「细选」查兵种";}}
        [DataSourceProperty] public string TroopSearch
        {
            get{return query;}
            set{if(query==(value??""))return;query=value??"";page=0;RefreshPicker();}
        }
        internal void SetPool(List<Soldier> troops, Divide initial)
        {
            pool=troops;mode=initial;scope=null;query="";page=0;RefreshPicker();
        }
        public void ExecuteRole(){Switch(Divide.Role);}
        public void ExecuteTier(){Switch(Divide.Tier);}
        public void ExecuteName(){Switch(Divide.Name);}
        public void ExecuteCulture(){Switch(Divide.Culture);}
        public void ExecuteClearTroopSearch(){TroopSearch="";}
        private void Switch(Divide next){if(pool!=null)SetPool(pool,next);}
        internal void Browse(Filter parent)
        {
            if(parent==null||parent.Available==0||parent.TroopId!=null||InGroup)return;
            parentQuery=query;parentPage=page;scope=parent;page=0;query="";RefreshPicker();
        }
        public void ExecuteScopeBack()
        {
            if(AtRoot)return;
            scope=null;query=parentQuery;page=parentPage;RefreshPicker();
        }
        public void ExecuteTypeBack(){if(TypePrev){page--;ShowPage();}}
        public void ExecuteTypeNext(){if(TypeNext){page++;ShowPage();}}
        private static string Kinds(IEnumerable<Soldier> troops){return troops.Select(x=>x.Id).Distinct().Count()+" 种兵";}
        private IEnumerable<Filter> BuildOptions()
        {
            if(pool==null)yield break;
            if(AtRoot&&ByRole)
            {
                foreach(var r in Filter.Roles(pool))
                    yield return new Filter(r.Label,r.RoleMask,null,r.Available,Kinds(pool.Where(r.Matches)));
                yield break;
            }
            if(AtRoot&&ByTier)
            {
                foreach(var g in pool.Where(t=>t.Tier>=0).GroupBy(t=>t.Tier).OrderByDescending(g=>g.Key))
                    yield return new Filter(Rank(g.Key),Role.None,null,g.Count(),Kinds(g),g.Key);
                yield break;
            }
            if(AtRoot&&ByCulture)
            {
                var cultures=pool.Where(t=>!String.IsNullOrWhiteSpace(t.CultureId)).GroupBy(t=>t.CultureId)
                    .OrderBy(g=>g.Key==YiGuTroops.Branches.Other?1:0).ThenBy(g=>g.First().CultureName).ThenBy(g=>g.Key,StringComparer.Ordinal);
                foreach(var batch in cultures.GroupBy(g=>g.First().CultureName))
                {
                    int n=0;
                    foreach(var g in batch)
                        yield return new Filter(batch.Key+(batch.Count()>1?" · "+(++n):""),Role.None,null,g.Count(),Kinds(g),-1,g.Key);
                }
                yield break;
            }
            var groups=(AtRoot?pool:pool.Where(scope.Matches)).GroupBy(t=>t.Id)
                .OrderBy(g=>g.First().Name).ThenBy(g=>g.Key,StringComparer.Ordinal);
            foreach(var batch in groups.GroupBy(g=>g.First().Name))
            {
                int n=0;
                foreach(var g in batch)
                {
                    var t=g.First();
                    yield return new Filter(t.Name+(batch.Count()>1?" · "+(++n):""),AtRoot?Role.None:scope.RoleMask,
                        g.Key,g.Count(),t.CultureName+"  ·  "+Rank(t.Tier),AtRoot?-1:scope.Tier,AtRoot?null:scope.CultureId);
                }
            }
        }
        private void RefreshPicker()
        {
            string word=Fold(query);
            if(ByTier&&AtRoot)
            {
                word=word.Replace("第","");
                for(int n=0;n<=9;n++)word=word.Replace("零一二三四五六七八九"[n],(char)('0'+n));
            }
            options=BuildOptions().Where(f=>word.Length==0||ContainsWord(f.Label,word)||ContainsWord(f.TroopId,word)||
                (ByCulture&&AtRoot&&ContainsWord(f.CultureId,word))).ToList();
            last=Math.Max(0,(options.Count-1)/Size);page=Math.Min(last,page);
            foreach(var k in new[]{"ByRole","ByTier","ByName","ByCulture","AtRoot","InGroup","ScopeTitle","TypeHint",
                "HasTroopSearch","TypeEmpty","NoTypes","ListNote","TroopSearch"})OnPropertyChanged(k);
            ShowPage();
        }
        private void ShowPage()
        {
            foreach(var k in new[]{"TypePage","TypePrev","TypeNext","TypePaged","SinglePage"})OnPropertyChanged(k);
            DrawChoices();
        }
    }
}
