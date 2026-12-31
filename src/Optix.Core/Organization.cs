using System.Text.Json;

namespace Optix.Core;

public sealed record Unit(string Id, string Kind, string Name, string? ParentId);
public sealed record Staff(string Login, string Role);
public sealed record Workspace(string Tenant, Staff User, Unit[] Units, Staff[] Staff);

public static class Policy
{
    private static readonly Dictionary<string,string[]> Grants = Load();

    static Dictionary<string,string[]> Load()
    {
        using var stream = typeof(Policy).Assembly.GetManifestResourceStream("access.json")!;
        return JsonSerializer.Deserialize<Dictionary<string,string[]>>(stream)!;
    }

    public static bool Allows(string role, string action) =>
        Grants.TryGetValue(role, out var actions) && actions.Contains(action);

    public static string RequiredParent(string kind) => kind switch
    {
        "company" => "root", "store" => "company", "warehouse" => "store",
        _ => throw new ArgumentException("組織類型無效。")
    };

    public static string Name(string input)
    {
        var value = input.Trim();
        if (value.Length is < 1 or > 80 || value.Any(char.IsControl))
            throw new ArgumentException("名稱或帳號請填入 1 至 80 個有效字元。");
        return value;
    }
}
