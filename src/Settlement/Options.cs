using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace Settlement {
internal sealed class Options {
    internal int Armament,ArmWood,ArmStone,Ingots;
    internal bool PartnerWeapons,Enabled,Log,Haul,Craft,Fields,Livestock,Repair,Auto,Supply,Idle;
    internal int Period,Radius,Small,Large,CraftRadius,Seeds,WoodMin,WoodMax,StoneMin,StoneMax,IronMin,IronMax,FoodMin,FoodMax;
    internal HashSet<int> Locked,Excluded;
    internal Options(ConfigFile file){
        int N(string section,string key,int v,int low,int high,string desc)=>Mathf.Clamp(file.Bind(section,key,v,desc).Value,low,high);
        bool B(string section,string key,string desc,bool initial=true)=>file.Bind(section,key,initial,desc).Value;
        HashSet<int> Ids(string key,string desc){
            var ids=new HashSet<int>();
            foreach(string t in file.Bind("Rules",key,"",desc).Value.Split(',',';',' ')){
                if(string.IsNullOrWhiteSpace(t))continue;
                if(!int.TryParse(t,out int id) || id<0)throw new FormatException("Invalid ID in "+key);
                ids.Add(id);
            }
            return ids;
        }
        Enabled=B("Main","Enabled","Включить управление поселением. Изменения применяются после перезапуска.");
        Log=B("Main","Verbose","Записывать отчёты о работе, номера складов и жителей в BepInEx/LogOutput.log.",false);
        Period=N("Main","Minutes",30,20,180,"Интервал работ в игровых минутах, от 20 до 180. При пропуске времени выполняется один цикл.");
        Radius=N("Range","Work",30,10,45,"Радиус поиска работы и перевозки на поверхности. Не меняет радиус боя.");
        Small=N("Range","Supply",25,10,45,"Радиус обычного колодца и хранилища еды.");
        Large=N("Range","SupplyLarge",50,20,70,"Радиус улучшенного колодца и хранилища еды.");
        CraftRadius=N("Range","Craft",25,5,40,"Радиус источников у верстака вне зоны флага. На базе действует радиус Work от флага.");
        Auto=B("Rules","AutoAssign","Временно поручать другие задачи при дефиците или простое. Основная профессия сохраняется.");
        Idle=B("Rules","UseUnassigned","Привлекать свободных жителей без профессии. Избранные без работы остаются свободными.",false);
        Excluded=Ids("PrivateBuildings","Исключить постройки, в том числе личные сундуки. Номера buildID через запятую.");
        Locked=Ids("LockedWorkers","Не давать жителям с этими friendID другие профессии. Номера через запятую.");
        Supply=B("Jobs","Supply","Расширить снабжение из имеющихся резервов еды и воды.");
        Haul=B("Jobs","Sorting","Переносить продукцию в обычные и материальные сундуки с образцом или в пустой склад.");
        Craft=B("Jobs","Craft","Подключить продукцию и сундуки своего поселения к верстакам.");
        Fields=B("Jobs","Fields","Засевать грядки из запасов и ухаживать за посадками.");
        Seeds=N("Jobs","SeedReserve",5,0,999,"Сколько семян каждого вида оставлять на складе при посеве.");
        Livestock=B("Jobs","Farms","Собирать продукцию фермы, птицефермы, ульев и рыбных ловушек, обслуживать животных.");
        Repair=B("Jobs","Repair","Чинить повреждённые защитные объекты за древесину вне штурма.");
        PartnerWeapons=B("Armory","PartnerWeapons","Выдавать оружие оставшемуся на базе второму герою в пределах ранга флага.");
        Armament=N("Armory","DefaultTier",1,0,4,"Новые базы. 0 отключить, 1 дерево и камень, 2 железо, 3 алмаз, 4 хаос. Меняется у флага.");
        ArmWood=N("Armory","KeepWood",20,0,100000,"Неприкосновенная древесина для оружейной.");
        ArmStone=N("Armory","KeepStone",10,0,100000,"Неприкосновенный камень для оружейной.");
        Ingots=N("Armory","IngotTarget",6,1,999,"Цель запаса слитков при включении плавки на складе. Сохраняется минимум IronLow руды.");
        WoodMin=N("Stock","WoodLow",200,0,100000,"Возобновлять приоритетную заготовку дерева ниже этого количества.");
        WoodMax=N("Stock","WoodTarget",500,WoodMin,100000,"Целевой запас дерева.");
        StoneMin=N("Stock","StoneLow",150,0,100000,"Нижний порог камня.");
        StoneMax=N("Stock","StoneTarget",400,StoneMin,100000,"Целевой запас камня.");
        IronMin=N("Stock","IronLow",50,0,100000,"Нижний порог железа. Его добывают в каменоломне.");
        IronMax=N("Stock","IronTarget",150,IronMin,100000,"Целевой запас железа.");
        FoodMin=N("Stock","FoodLowPercent",30,0,100,"Пополнять еду в хранилище при падении ниже этого процента.");
        FoodMax=N("Stock","FoodTargetPercent",80,FoodMin,100,"Целевое заполнение едой, проценты.");
    }
}
}
