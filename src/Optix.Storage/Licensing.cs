using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Optix.Storage;

public enum LicenseState { Trial, TrialExpired, Licensed, LicenseExpired, Invalid }

public sealed record LicenseGrant(string Tenant, DateTime? Expires, string Note);

public sealed record LicenseStatus(LicenseState State, int DaysLeft, DateTime? Until, string Message)
{
    /// <summary>試用中或已授權才可新增、修改；其餘只能查詢、列印、匯出。</summary>
    public bool CanWrite => State is LicenseState.Trial or LicenseState.Licensed;
    public string Short => State switch
    {
        LicenseState.Trial => $"試用中，剩 {DaysLeft} 天",
        LicenseState.Licensed => Until == null ? "已授權（永久）" : $"已授權至 {Until:yyyy/MM/dd}",
        LicenseState.TrialExpired => "試用已到期（唯讀）",
        LicenseState.LicenseExpired => "授權已到期（唯讀）",
        _ => "授權異常（唯讀）"
    };
}

/// <summary>離線授權：ECDSA P-256 簽章，程式只內建公鑰。試用 30 天、不限筆數，期滿唯讀。</summary>
public static class Licensing
{
    public const int TrialDays = 30;
    public const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEoxVg+qAeYOm87uu4NhzngqYkQtOTOTm2OBL8go2vTnh4iwieWSgpcGIWjriVVbt6XlF/Fhmkem1QuCpWYf05Iw==";
    static readonly byte[] Seal = Encoding.UTF8.GetBytes("optix-pro/state/v1");

    public static string FilePath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OptixPro", "license.dat");

    static string B64(byte[] d) => Convert.ToBase64String(d).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    static byte[] Unb64(string t)
    {
        var s = t.Trim().Replace('-', '+').Replace('_', '/');
        s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
        return Convert.FromBase64String(s);
    }
    sealed record Payload(string t, string e, string n);

    public static string Issue(ECDsa privateKey, string tenant, DateTime? expires, string note = "")
    {
        if (string.IsNullOrWhiteSpace(tenant)) throw new ArgumentException("請填寫企業名稱");
        var payload = JsonSerializer.SerializeToUtf8Bytes(new Payload(Norm(tenant), expires?.ToString("yyyy-MM-dd") ?? "", note));
        return B64(payload) + "." + B64(privateKey.SignData(payload, HashAlgorithmName.SHA256));
    }

    public static LicenseGrant Verify(string code, string? publicKey = null)
    {
        try
        {
            var parts = code.Trim().Split('.');
            if (parts.Length != 2) throw new FormatException();
            var payload = Unb64(parts[0]); var sig = Unb64(parts[1]);
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey ?? PublicKey), out _);
            if (!key.VerifyData(payload, sig, HashAlgorithmName.SHA256)) throw new CryptographicException();
            var p = JsonSerializer.Deserialize<Payload>(payload)!;
            return new LicenseGrant(p.t, p.e == "" ? null : DateTime.Parse(p.e), p.n);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or JsonException or ArgumentException or InvalidOperationException)
        {
            throw new ArgumentException("授權碼無效，請確認完整複製且沒有多餘空白。");
        }
    }

    sealed record Stored(string first, string seen, string code, string mac);
    static string Mac(string a, string b, string c)
    {
        using var h = new HMACSHA256(Seal);
        return Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes(a + "|" + b + "|" + c)));
    }
    static Stored? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var s = JsonSerializer.Deserialize<Stored>(File.ReadAllText(FilePath));
            return s != null && s.mac == Mac(s.first, s.seen, s.code) ? s : new Stored("", "", "", "");
        }
        catch { return new Stored("", "", "", ""); }
    }
    static void Save(DateTime first, DateTime seen, string code)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var f = first.ToString("O"); var s = seen.ToString("O");
        File.WriteAllText(FilePath, JsonSerializer.Serialize(new Stored(f, s, code, Mac(f, s, code))));
    }
    static DateTime T(string s) => DateTime.Parse(s, null, System.Globalization.DateTimeStyles.RoundtripKind);
    static string Norm(string name) => name.Trim().Normalize(NormalizationForm.FormKC);

    /// <summary>tenant 為空字串（尚未登入）時，只要本機有有效授權碼就視為已授權。</summary>
    public static LicenseStatus Check(string tenant, DateTime? at = null)
    {
        var now = at ?? DateTime.Now;
        var st = Load();
        if (st == null) { Save(now, now, ""); st = Load()!; }
        if (st.first == "") return new(LicenseState.Invalid, 0, null, "授權狀態檔被修改，請重新取得授權碼。");
        var first = T(st.first); var seen = T(st.seen);
        if (now < seen.AddDays(-1)) return new(LicenseState.Invalid, 0, null, "系統日期早於上次使用日期，請校正電腦時間。");
        if (now > seen) Save(first, now, st.code);
        if (st.code != "")
        {
            try
            {
                var g = Verify(st.code);
                if (tenant == "" || Norm(g.Tenant) == Norm(tenant))
                    return g.Expires is { } e && now.Date > e.Date
                        ? new(LicenseState.LicenseExpired, 0, e, "授權已於 " + e.ToString("yyyy/MM/dd") + " 到期，請取得新的授權碼。")
                        : new(LicenseState.Licensed, 0, g.Expires, "已授權給「" + g.Tenant + "」");
            }
            catch (ArgumentException) { }
        }
        var left = TrialDays - (now.Date - first.Date).Days;
        return left > 0
            ? new(LicenseState.Trial, left, first.AddDays(TrialDays), $"試用期剩 {left} 天，期間功能完整、不限筆數。")
            : new(LicenseState.TrialExpired, 0, first.AddDays(TrialDays), "30 天試用已結束。目前只能查詢、列印與匯出，輸入授權碼即可繼續新增與修改。");
    }

    public static LicenseStatus Activate(string tenant, string code)
    {
        var g = Verify(code);
        if (Norm(g.Tenant) != Norm(tenant)) throw new ArgumentException("此授權碼屬於「" + g.Tenant + "」，與目前企業「" + tenant + "」不符。");
        if (g.Expires is { } e && DateTime.Now.Date > e.Date) throw new ArgumentException("此授權碼已於 " + e.ToString("yyyy/MM/dd") + " 到期。");
        var st = Load(); var now = DateTime.Now;
        if (st == null || st.first == "") Save(now, now, code.Trim());
        else { var seen = T(st.seen); Save(T(st.first), now > seen ? now : seen, code.Trim()); }
        return Check(tenant);
    }
}
