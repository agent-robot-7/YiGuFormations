using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using TaleWorlds.MountAndBlade;

namespace YiGuFormations
{
    // Only stable IDs and instructions survive the mission. Never serialize agents,
    // native indexes, world positions or references to campaign objects.
    internal sealed class HeroChoice
    {
        internal readonly string Id, Name;
        internal HeroChoice(string id,string name){Id=id;Name=name;}
        internal bool Same(HeroChoice other){return other!=null && Id==other.Id && Name==other.Name;}
    }

    internal sealed class Detail
    {
        internal int Number,Count;
        internal string Label,Id,CultureId;
        internal int Tier=-1;
        internal Role Mask;
        internal readonly List<Detail> Parts=new List<Detail>();
        // These identities expire with the mission. Presets only retain troop rules.
        internal readonly Dictionary<Agent,int> Pins=new Dictionary<Agent,int>();
        internal readonly HashSet<Agent> Excluded=new HashSet<Agent>();
        internal bool Mixed {get{return Parts.Count!=0;}}
        // On a live team the preset may have included a troop type with no survivors.
        // Keep its rule for matching the original preset, but never save it as a survivor.
        private List<Detail> originalParts;
        internal HeroChoice Captain;
        internal readonly List<HeroChoice> Escorts=new List<HeroChoice>();
        internal string Position="原地";
        internal static readonly string[] Positions={"原地","左翼","右翼","前列","后列"};
        internal bool Existing; // never deserialized
        internal string TypeLabel {get{return Label??"待选兵种";}}
        internal Filter Filter {get{return new Filter(Label,Mask,Id,Count,"",Tier,CultureId);}}
        internal int InitialCount;
        internal int PresetCount {get{return Existing && Count==0?InitialCount:Count;}}
        // A group can stand alone or be narrowed to a particular troop ID.
        // A plain ID or an equipment role alone is readable by 3.0.x.
        internal bool NeedsSchema2 {get{return Mixed || Tier>=0 || CultureId!=null || (Mask!=Role.None && Id!=null);}}
        private bool ValidPart()
        {
            return !Mixed && Count>0 && Id!=null && !String.IsNullOrWhiteSpace(Label) && ValidRule();
        }
        private bool ValidRule()
        {
            if(Mixed)
            {
                if(Parts.Count<2 || Id!=null || Mask!=Role.None || Tier!=-1 || CultureId!=null)return false;
                var ids=new HashSet<string>(StringComparer.Ordinal);
                long total=0;
                foreach(var part in Parts)
                {
                    if(part==null || !part.ValidPart() || !ids.Add(part.Id) ||
                       part.Captain!=null || part.Escorts.Count!=0 || part.Pins.Count!=0 ||
                       part.Excluded.Count!=0)return false;
                    total+=part.Count;
                }
                return total==PresetCount;
            }
            if(Tier< -1 || !Enum.IsDefined(typeof(Role),Mask) ||
               (Id!=null && String.IsNullOrWhiteSpace(Id)) ||
               (CultureId!=null && String.IsNullOrWhiteSpace(CultureId)))return false;
            int groups=(Mask==Role.None?0:1)+(Tier>=0?1:0)+(CultureId==null?0:1);
            return groups==1 || (groups==0 && Id!=null);
        }
        internal bool Ready {get{return Number>=9 && PresetCount>0 && !String.IsNullOrWhiteSpace(Label) &&
            ValidRule() && Positions.Contains(Position);}}
        private bool SameRule(string id,Role mask,int tier,string cultureId)
        {
            return !Mixed && Id==id && Mask==mask && Tier==tier && CultureId==cultureId;
        }
        // Order, labels and headcounts can change in battle. All exact IDs
        // and optional group restrictions must still be identical.
        private static bool SameParts(List<Detail> a,List<Detail> b)
        {
            if(a==null || b==null || a.Count<2 || a.Count!=b.Count)return false;
            return a.All(p=>b.Any(q=>p.SameRule(q.Id,q.Mask,q.Tier,q.CultureId)));
        }
        internal bool SameRule(Detail d)
        {
            if(d==null)return false;
            if(!Mixed && !d.Mixed)return SameRule(d.Id,d.Mask,d.Tier,d.CultureId);
            return SameParts(Parts,d.Parts) || SameParts(originalParts,d.Parts) || SameParts(Parts,d.originalParts);
        }
        internal bool SameRule(Filter f){return f!=null && SameRule(f.TroopId,f.RoleMask,f.Tier,f.CultureId);}
        internal bool SameRule(Squad s)
        {
            if(s==null)return false;
            if(s.Parts.Count==0)return originalParts==null && SameRule(s.TroopId,s.Mask,s.Tier,s.CultureId);
            if(!SameParts(originalParts??Parts,s.Parts))return false;
            if(!Mixed)return s.Parts.Any(p=>SameRule(p));
            return Parts.All(p=>s.Parts.Any(q=>p.SameRule(q)));
        }
        internal void Pick(Filter choice,int count)
        {
            Pins.Clear();Excluded.Clear();
            SetRule(choice,count);
        }
        private void SetRule(Filter choice,int count)
        {
            Parts.Clear();originalParts=null;
            Id=choice.TroopId;Mask=choice.RoleMask;Label=choice.Label;Count=count;
            Tier=choice.Tier;CultureId=choice.CultureId;
        }
        internal Detail PartCopy(int count)
        {
            return new Detail{Id=Id,Mask=Mask,Tier=Tier,CultureId=CultureId,Label=Label,Count=count};
        }
        internal void SetParts(IEnumerable<Detail> parts)
        {
            var next=new List<Detail>();
            var ids=new HashSet<string>(StringComparer.Ordinal);
            long total=0;
            foreach(var p in parts)
            {
                if(p!=null && p.Count==0 && !p.Mixed)continue;
                if(p==null || !p.ValidPart() || !ids.Add(p.Id))
                    throw new InvalidDataException("请为每个兵种填写一个有效人数");
                total+=p.Count;
                if(total>Int32.MaxValue)throw new InvalidDataException("混编人数超出范围");
                next.Add(p.PartCopy(p.Count));
            }
            // Finish reading first: callers may be editing a copy of this same list.
            if(next.Count==1){SetRule(next[0].Filter,next[0].Count);return;}
            Parts.Clear();Parts.AddRange(next);originalParts=null;
            Id=null;Mask=Role.None;Tier=-1;CultureId=null;Count=(int)total;
            Label=Mixed?"混编 · "+Parts.Count+" 种":null;
        }
        internal void SetLiveParts(List<Detail> original,IEnumerable<Detail> current)
        {
            SetParts(current);
            originalParts=original.Select(p=>p.PartCopy(p.Count)).ToList();
        }
        // Preserve the incoming captain and escorts while retaining actual troops.
        internal void UseLive(Detail live)
        {
            var copy=live.Copy();
            Pins.Clear();Excluded.Clear();
            Existing=true;Position=copy.Position;InitialCount=copy.InitialCount;
            Id=copy.Id;Label=copy.Label;Mask=copy.Mask;Tier=copy.Tier;CultureId=copy.CultureId;Count=copy.Count;
            Parts.Clear();Parts.AddRange(copy.Parts);originalParts=copy.originalParts;
        }
        internal IEnumerable<HeroChoice> Heroes
        {
            get{if(Captain!=null)yield return Captain;foreach(var h in Escorts)yield return h;}
        }
        internal Detail Copy()
        {
            var a=new Detail{Number=Number,Count=Count,Label=Label,Id=Id,Mask=Mask,Tier=Tier,CultureId=CultureId,
                              Captain=Captain,Position=Position,Existing=Existing,InitialCount=InitialCount};
            a.Parts.AddRange(Parts.Select(p=>p.PartCopy(p.Count)));
            foreach(var pin in Pins)a.Pins.Add(pin.Key,pin.Value);
            a.Excluded.UnionWith(Excluded);
            if(originalParts!=null)a.originalParts=originalParts.Select(p=>p.PartCopy(p.Count)).ToList();
            a.Escorts.AddRange(Escorts);return a;
        }
    }

    internal sealed class Lineup
    {
        internal readonly List<Detail> Rows=new List<Detail>();
        internal int NextNumber()
        {
            int i=9;while(Rows.Any(x=>x.Number==i))i++;return i;
        }
        internal Lineup Copy()
        {
            var box=new Lineup();box.Rows.AddRange(Rows.Select(x=>x.Copy()));return box;
        }
        internal bool IsValid()
        {
            var ids=new HashSet<string>(StringComparer.Ordinal);var nums=new HashSet<int>();
            foreach(var d in Rows)
            {
                if(!d.Ready || !nums.Add(d.Number))return false;
                foreach(var h in d.Heroes)
                    if(h==null||String.IsNullOrWhiteSpace(h.Name)||String.IsNullOrWhiteSpace(h.Id)||!ids.Add(h.Id))
                        return false;
            }
            return Rows.Count>0;
        }
        internal void Appoint(Detail d,HeroChoice h,bool lead)
        {
            if(!Rows.Contains(d) || h==null)return;
            bool off=lead?h.Same(d.Captain):d.Escorts.Any(x=>x.Id==h.Id);
            foreach(var other in Rows)
            {
                if(other.Captain!=null && other.Captain.Id==h.Id)other.Captain=null;
                other.Escorts.RemoveAll(x=>x.Id==h.Id);
            }
            if(off)return;
            if(lead)d.Captain=h;else d.Escorts.Add(h);
        }
    }

    internal sealed class PlanStore
    {
        internal const int Slots=5;
        private readonly string folder;
        internal PlanStore(string root){folder=root;}
        internal static PlanStore User()
        {
            string root=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if(String.IsNullOrWhiteSpace(root))throw new IOException("未找到文档目录");
            return new PlanStore(Path.Combine(root,"Mount and Blade II Bannerlord","Configs","YiGuFormations"));
        }
        internal string PathOf(int slot)
        {
            if(slot<1||slot>Slots)throw new ArgumentOutOfRangeException("slot");
            return Path.Combine(folder,"Formation"+slot.ToString(CultureInfo.InvariantCulture)+".xml");
        }
        internal bool Exists(int slot){return File.Exists(PathOf(slot));}
        private static void WriteHero(XmlWriter w,string tag,HeroChoice h)
        {
            w.WriteStartElement(tag);w.WriteAttributeString("id",h.Id);
            w.WriteAttributeString("name",h.Name);w.WriteEndElement();
        }
        private static void WriteRule(XmlWriter w,Detail d)
        {
            w.WriteAttributeString("count",XmlConvert.ToString(d.PresetCount));
            w.WriteAttributeString("troop",d.Id??"");
            w.WriteAttributeString("category",d.Mask.ToString());
            if(d.Tier>=0)w.WriteAttributeString("tier",XmlConvert.ToString(d.Tier));
            if(d.CultureId!=null)w.WriteAttributeString("culture",d.CultureId);
            w.WriteAttributeString("label",d.Label);
        }
        internal void Save(int slot,Lineup plan,bool overwrite)
        {
            if(!plan.IsValid())throw new InvalidDataException("请检查队号、人数和武将");
            var path=PathOf(slot);
            Directory.CreateDirectory(folder);
            var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var w=XmlWriter.Create(tmp,new XmlWriterSettings{Indent=true}))
                {
                    w.WriteStartElement("YiGuFormations");
                    w.WriteAttributeString("schema",plan.Rows.Any(d=>d.NeedsSchema2)?"2":"1");
                    foreach(var d in plan.Rows)
                    {
                        w.WriteStartElement("Squad");
                        w.WriteAttributeString("number",XmlConvert.ToString(d.Number));
                        WriteRule(w,d);
                        w.WriteAttributeString("position",d.Position);
                        foreach(var p in d.Parts)
                        {
                            w.WriteStartElement("Part");WriteRule(w,p);w.WriteEndElement();
                        }
                        if(d.Captain!=null)WriteHero(w,"Captain",d.Captain);
                        foreach(var h in d.Escorts)WriteHero(w,"Hero",h);
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                }
                ReadFile(tmp);
                if(overwrite && File.Exists(path))File.Replace(tmp,path,null);
                else File.Move(tmp,path);
            }
            finally {if(File.Exists(tmp)) File.Delete(tmp);}
        }
        internal Lineup Load(int slot){return ReadFile(PathOf(slot));}
        private static Detail ReadRule(XmlElement e)
        {
            Role role;
            if(!Enum.TryParse(e.GetAttribute("category"),out role) || role.ToString()!=e.GetAttribute("category"))
                throw new InvalidDataException("无效兵种");
            var d=new Detail{Count=XmlConvert.ToInt32(e.GetAttribute("count")),Label=e.GetAttribute("label"),
                             Mask=role,Id=e.GetAttribute("troop")};
            if(d.Id=="")d.Id=null;
            if(e.HasAttribute("tier"))
            {
                d.Tier=XmlConvert.ToInt32(e.GetAttribute("tier"));
                if(d.Tier<0)throw new InvalidDataException("无效阶数");
            }
            if(e.HasAttribute("culture"))d.CultureId=e.GetAttribute("culture");
            return d;
        }
        private static Lineup ReadFile(string path)
        {
            var doc=new XmlDocument{XmlResolver=null};
            using(var r=XmlReader.Create(path,new XmlReaderSettings{
                XmlResolver=null,DtdProcessing=DtdProcessing.Prohibit,MaxCharactersInDocument=2097152,
                IgnoreWhitespace=true,IgnoreComments=true}))doc.Load(r);
            var top=doc.DocumentElement;
            string schema=top==null?"":top.GetAttribute("schema");
            if(top==null||top.Name!="YiGuFormations"||(schema!="1"&&schema!="2"))
                throw new InvalidDataException("预设版本不匹配");
            var result=new Lineup();
            foreach(XmlNode raw in top.ChildNodes)
            {
                var e=raw as XmlElement;
                if(e==null || e.Name!="Squad")throw new InvalidDataException("无效编队");
                var d=ReadRule(e);
                d.Number=XmlConvert.ToInt32(e.GetAttribute("number"));
                d.Position=e.GetAttribute("position");
                foreach(XmlNode node in e.ChildNodes)
                {
                    var h=node as XmlElement;
                    if(h==null || h.HasChildNodes)throw new InvalidDataException("无效编队成员");
                    if(h.Name=="Part")
                    {
                        if(h.HasAttribute("number") || h.HasAttribute("position"))
                            throw new InvalidDataException("无效混编条目");
                        d.Parts.Add(ReadRule(h));continue;
                    }
                    var hero=new HeroChoice(h.GetAttribute("id"),h.GetAttribute("name"));
                    if(h.Name=="Captain" && d.Captain==null)d.Captain=hero;
                    else if(h.Name=="Hero")d.Escorts.Add(hero);
                    else throw new InvalidDataException("无效职位");
                }
                if(schema=="1" && d.NeedsSchema2)throw new InvalidDataException("预设版本与筛选条件不符");
                result.Rows.Add(d);
            }
            if(!result.IsValid())throw new InvalidDataException("预设无效或有重复队号、武将");
            return result;
        }
    }
}
