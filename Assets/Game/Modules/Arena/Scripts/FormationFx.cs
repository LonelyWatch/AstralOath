// 由 Tools/CharacterAssets/IndexFormationFx.mjs 生成。无独立挂件时不发起额外读取。
namespace AstralOath.Client.Arena
{
    internal static class FormationFx
    {
        // string id 为英雄模板，返回 string 待机特效地址或 null。
        internal static string Address(string id) => id switch
        {
            "c1023" => "battle/formation/c1023",
            "c1024" => "battle/formation/c1024",
            "c1034" => "battle/formation/c1034",
            "c1038" => "battle/formation/c1038",
            "c1050" => "battle/formation/c1050",
            "c1076" => "battle/formation/c1076",
            "c1090" => "battle/formation/c1090",
            "c1096" => "battle/formation/c1096",
            "c1110" => "battle/formation/c1110",
            "c2024" => "battle/formation/c2024",
            "c2038" => "battle/formation/c2038",
            "c2050" => "battle/formation/c2050",
            "c5050" => "battle/formation/c5050",
            _ => null
        };
    }
}
