using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Settlement {
internal sealed partial class Session {
    readonly Dictionary<ItemInfo,int> roles=new Dictionary<ItemInfo,int>();
    // Keep saved IDs 1 and 3 stable. Legacy 2 is an ordinary home now.
    internal static readonly int[] HouseRoles={0,1,3};
    internal static string HouseTitle(int role)=>role==3?"Школа":role==1?"Склад":"Обычный";
    bool Assignable(ItemInfo h)=>h && h.houseID>0 && h.buildID>=0 && h.itemKey!="house_hatch_01" &&
        !opt.Excluded.Contains(h.buildID) && M.buildMN.houses.Contains(h) && M.buildMN.OwnCheck(h);
    internal int HouseUse(ItemInfo h)=>Assignable(h) && roles.TryGetValue(h,out var r)?r:0;
    internal List<ItemInfo> LocalHomes(Flag f){
        var flags=Points();
        return M.buildMN.houses.Where(h=>Assignable(h) && Closest(flags,h.transform.position)?.Id==f.Id)
            .OrderBy(h=>h.buildID).ToList();
    }
    internal string SetRole(Flag f,ItemInfo h,int role){
        if(f==null || !h || !HouseRoles.Contains(role) || !LocalHomes(f).Contains(h))return "Выберите дом возле флага.";
        if(SaveManager.nowSaving || BlockedReason()!="")return "Дождитесь окончания действия.";
        if(role==0)roles.Remove(h);else roles[h]=role;
        return role==1?"Работники отнесут сюда излишки. Поставьте внутри обычные сундуки. Верстаки увидят их содержимое.":
            role==3?"Школа готова. На базе нажмите «Провести занятие».":"Дом снова жилой. Обучение жителей сохраняется.";
    }
    bool HasSchool(Flag f)=>LocalHomes(f).Any(h=>HouseUse(h)==3);
}
}
