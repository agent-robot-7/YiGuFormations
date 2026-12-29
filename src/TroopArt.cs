using System;
using TaleWorlds.Core;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;

namespace YiGuFormations
{
    internal static class TroopArt
    {
        internal static string Get(string id)
        {
            try
            {
                var t=CharacterObject.Find(id);
                if(t==null || t.IsHero || t.FirstBattleEquipment==null)return "";
                var e=t.FirstBattleEquipment;
                var c=t.Culture;
                var code=CharacterCode.CreateFrom(e.CalculateEquipmentCode(),t.GetBodyProperties(e,-1),t.IsFemale,false,
                    c==null?0xffffffffu:c.Color,c==null?0xffffffffu:c.Color2,t.DefaultFormationClass,t.Race);
                return code==null?"":code.Code;
            }
            catch(Exception e){Debug.Print("[YiGuFormations] Portrait "+id+" "+e.Message);return "";}
        }
    }
}
