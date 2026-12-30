using System;
using YiGuTroops;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
#if !SIMULATION
using TaleWorlds.CampaignSystem;
#endif

namespace YiGuFormations
{
    [Flags]
    internal enum Role
    {
        None = 0, Spear = 1, Pole = 2, Shield = 4, Bow = 8, Crossbow = 16,
        Cavalry = 32, HorseArcher = 64, Foot = 128,
        // Never reuse a 3.1.0 mask: existing plans still select by mission equipment.
        PolearmInfantry=256, OneHandedInfantry=512, TwoHandedInfantry=1024, Archer=2048,
        Crossbowman=4096, PolearmCavalry=8192, OneHandedCavalry=16384, MountedBow=32768, CrossbowCavalry=65536
    }

    internal sealed class Soldier
    {
        public readonly Agent Unit;
        public readonly Formation Source;
        public readonly string Id, Name;
        internal readonly int ServiceNo;
        internal readonly string ServiceName, ServiceTitle;
        public readonly Role Roles;
        public readonly int Tier;
        public readonly string CultureId, CultureName, OriginalCulture;

        public readonly int GroupNumber;
        public Soldier(Agent unit, int groupNumber)
        {
            Unit = unit;
            Source = unit.Formation;
            GroupNumber = groupNumber;
            Id = unit.Character.StringId;
            Name = unit.Character.Name.ToString();
            if (String.IsNullOrWhiteSpace(Name)) Name = Id;
            RosterIdentity.Read(unit,out ServiceNo,out ServiceName,out ServiceTitle);
            Roles = ReadRoles(unit, Name);
#if SIMULATION
            int branch=Branches.Training(Id);
            if(branch<0)
            {
                bool heavy=unit.Equipment!=null && unit.Equipment.Any(w=>!w.IsEmpty &&
                    (w.HasAnyUsageWithWeaponClass(WeaponClass.TwoHandedSword) || w.HasAnyUsageWithWeaponClass(WeaponClass.TwoHandedAxe)));
                bool bow=unit.Equipment!=null && unit.Equipment.Any(w=>!w.IsEmpty && w.HasAnyUsageWithWeaponClass(WeaponClass.Bow));
                bool bolt=unit.Equipment!=null && unit.Equipment.Any(w=>!w.IsEmpty && w.HasAnyUsageWithWeaponClass(WeaponClass.Crossbow));
                bool pole=unit.Equipment!=null && unit.Equipment.Any(w=>!w.IsEmpty && !w.HasAnyUsageWithWeaponClass(WeaponClass.Javelin) &&
                    (w.HasAnyUsageWithWeaponClass(WeaponClass.OneHandedPolearm)||w.HasAnyUsageWithWeaponClass(WeaponClass.TwoHandedPolearm)||w.HasAnyUsageWithWeaponClass(WeaponClass.LowGripPolearm)));
                branch=Branches.Decide(unit.HasMount,bow,bolt,pole,heavy);
            }
            Tier=unit.Character.Tier;
            CultureId=unit.Character.CultureId;
            CultureName=unit.Character.CultureName;
#else
            int branch=Branches.Of(unit.Character,Id);
            Tier=ReadTier(unit.Character);
            var culture=unit.Character.Culture;
            if(culture!=null)
            {
                CultureId=culture.StringId;
                if(culture.Name!=null)CultureName=culture.Name.ToString();
            }
#endif
            Roles|=(Role)(256<<branch);
            OriginalCulture=CultureId;
            if(Branches.Unknown(CultureId,CultureName)){CultureId=Branches.Other;CultureName="其他";}
            else CultureName=CultureName.Trim();
        }
#if !SIMULATION
        internal static int ReadTier(BasicCharacterObject troop)
        {
            var character=troop as CharacterObject;
            // The campaign model supports YiGu ranks above the native battle cap.
            if(character!=null && Campaign.Current!=null && Campaign.Current.Models!=null &&
               Campaign.Current.Models.CharacterStatsModel!=null)return character.Tier;
            return troop.GetBattleTier();
        }
#endif

        private static bool SpearName(string name)
        {
            return name != null && (name.Contains("枪") || name.Contains("槍") ||
                   name.Contains("矛") || name.Contains("槊") || name.Contains("矟"));
        }

        private static Role ReadRoles(Agent unit, string name)
        {
            bool bow = false, crossbow = false, pole = false, spear = false;
            var gear = unit.Equipment;
            if (gear == null) return Role.None;
            for (int i = 0; i < 4; ++i)
            {
                MissionWeapon weapon = gear[i];
                if (weapon.IsEmpty || weapon.Item == null) continue;
                bow |= weapon.HasAnyUsageWithWeaponClass(WeaponClass.Bow);
                crossbow |= weapon.HasAnyUsageWithWeaponClass(WeaponClass.Crossbow);
                // A javelin may have an alternate melee mode. That alone is not a spear.
                if (weapon.HasAnyUsageWithWeaponClass(WeaponClass.Javelin)) continue;
                if (weapon.HasAnyUsageWithWeaponClass(WeaponClass.OneHandedPolearm) ||
                    weapon.HasAnyUsageWithWeaponClass(WeaponClass.TwoHandedPolearm) ||
                    weapon.HasAnyUsageWithWeaponClass(WeaponClass.LowGripPolearm))
                {
                    pole = true;
                    string item = weapon.Item.StringId ?? "";
                    // YiGu uses both *_spear_* and *_ji_* for some named spear troops.
                    spear |= item.IndexOf("spear", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             item.IndexOf("pike", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             SpearName(name) ||
                             (weapon.Item.Name != null && SpearName(weapon.Item.Name.ToString()));
                }
            }
            if (unit.HasMount) return bow || crossbow ? Role.HorseArcher : Role.Cavalry;
            if (bow || crossbow)
                return (bow ? Role.Bow : Role.None) | (crossbow ? Role.Crossbow : Role.None);
            Role role = Role.Foot;
            if (pole) role |= Role.Pole;
            if (spear) role |= Role.Spear;
            if (unit.HasShieldCached) role |= Role.Shield;
            return role;
        }
    }

    internal sealed class Filter
    {
        public readonly string Label, TroopId;
        public readonly Role RoleMask;
        public readonly int Available;
        public readonly string Hint;
        public readonly int Tier;
        public readonly string CultureId;

        public Filter(string label, Role role, string troopId, int available, string hint, int tier=-1,string cultureId=null)
        {
            Label = label;
            RoleMask = role;
            TroopId = troopId;
            Available = available;
            Hint = hint;
            Tier=tier;
            CultureId=cultureId;
        }

        public bool Matches(Soldier s)
        {
            return (TroopId!=null || RoleMask!=Role.None || Tier>=0 || CultureId!=null) &&
                (TroopId==null || s.Id==TroopId) &&
                (RoleMask==Role.None || (s.Roles & RoleMask)!=0) &&
                (Tier<0 || Tier==s.Tier) && (CultureId==null || CultureId==s.CultureId || CultureId==s.OriginalCulture);
        }

        internal static List<Filter> Roles(List<Soldier> soldiers)
        {
            var result = new List<Filter>();
            for(int i=0;i<Branches.Names.Length;i++)
            {
                var mask=(Role)(256<<i);
                var n=soldiers.Count(s=>(s.Roles & mask)!=0);
                result.Add(new Filter(Branches.Names[i],mask,null,n,"按新军类别筛选"));
            }
            return result;
        }
        public static List<Filter> Build(List<Soldier> soldiers)
        {
            var result=Roles(soldiers).Where(r=>r.Available>0).ToList();
            // IDs distinguish troops with identical localized names.
            var groups = soldiers.GroupBy(s => s.Id).OrderBy(g => g.First().Name)
                                 .ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
            foreach (var names in groups.GroupBy(g => g.First().Name))
            {
                int sequence = 0;
                bool duplicate = names.Count() > 1;
                foreach (var group in names)
                {
                    string label = names.Key + (duplicate ? " · " + (++sequence) : "");
                    string sources = String.Join("  ", group.GroupBy(s => s.GroupNumber)
                        .Select(g => "第" + g.Key + "队 " + g.Count() + "人"));
                    result.Add(new Filter(label, Role.None, group.Key, group.Count(),
                        sources + (duplicate ? "\n" + group.Key : "")));
                }
            }
            return result;
        }

        public static bool ParseCount(string text, int maximum, out int number)
        {
            string input = (text ?? "").Trim().Normalize(NormalizationForm.FormKC);
            if (input == "全部" || input == "*")
            {
                number = maximum;
                return maximum > 0;
            }
            return Int32.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out number)
                   && number > 0 && number <= maximum;
        }
    }
}
