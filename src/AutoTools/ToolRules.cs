namespace Expedition.Tools {
internal enum Job { Skip, Chop, Mine, HardOre }
internal static class ToolRules {
    internal static Job Classify(string resource) => resource switch {
        "res_tree" or "res_tree_02" or "res_tree_03" or "res_cactus" => Job.Chop,
        "res_stone" or "res_junk" or "explosionbag_01" => Job.Mine,
        "ore_blood_01" or "ore_chaos_01" or "diamond_01" => Job.HardOre,
        _ => Job.Skip
    };
    internal static bool Combat(string kind) => kind is "Weapon" or "Knife" or "Bow" or "Stun";
    internal static bool CanMine(Job job,string kind) =>
        (job==Job.Mine && kind=="Pickax") ||
        ((job==Job.Mine || job==Job.HardOre) && (kind=="Pickax2" || kind=="Picknaxe"));
}
}
