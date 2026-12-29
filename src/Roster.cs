using System;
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
        Cavalry = 32, HorseArcher = 64, Foot = 128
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
        public readonly string CultureId, CultureName;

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
            Tier=unit.Character.Tier;
            CultureId=unit.Character.CultureId;
            CultureName=unit.Character.CultureName;
#else
            Tier=ReadTier(unit.Character);
            var culture=unit.Character.Culture;
            if(culture!=null)
            {
                CultureId=culture.StringId;
                if(culture.Name!=null)CultureName=culture.Name.ToString();
            }
#endif
            if(String.IsNullOrWhiteSpace(CultureName))CultureName="未详";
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
                (Tier<0 || Tier==s.Tier) && (CultureId==null || CultureId==s.CultureId);
        }

        internal static List<Filter> Roles(List<Soldier> soldiers)
        {
            var result = new List<Filter>();
            Action<string, Role, string> addRole = (name, mask, hint) =>
            {
                int n = soldiers.Count(s => (s.Roles & mask) != 0);
                if (n > 0) result.Add(new Filter(name, mask, null, n, hint));
            };
            addRole("枪矛步兵", Role.Spear, "携带枪、矛或槊的步兵，排除骑兵和弓弩手");
            addRole("长杆步兵", Role.Pole, "含长枪、矛、戟等长杆近战武器");
            addRole("持盾步兵", Role.Shield, "带盾的近战步兵，可与枪矛步兵重叠");
            addRole("步弓手", Role.Bow, "徒步持弓");
            addRole("步弩手", Role.Crossbow, "徒步持弩");
            addRole("近战骑兵", Role.Cavalry, "骑乘且不带弓弩");
            addRole("骑射兵", Role.HorseArcher, "骑乘且带弓或弩");
            addRole("近战步兵", Role.Foot, "未骑乘且不带弓弩");
            return result;
        }
        public static List<Filter> Build(List<Soldier> soldiers)
        {
            var result=Roles(soldiers);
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
