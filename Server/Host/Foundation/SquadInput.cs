using System.Text;
using AstralOath.Server.Entry;

namespace AstralOath.Server.Foundation;

internal static class SquadInput
{
    internal static string Name(string? value,string problemCode="invalid_squad")
    {
        string name=value?.Trim()??"";
        int limit=name.All(c=>c<=127)?16:14;
        if(name.Length==0 || name.EnumerateRunes().Count()>limit || name.Any(c=>char.IsControl(c)||c is '<' or '>'))
            throw new EntryProblem(400,problemCode);
        return name;
    }
}
