using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Workshop.Infrastructure;

/// <summary>可保存的非机密服务配置。官方配置固定地址，自定义地址使用独立的兼容配置。</summary>
public sealed record AiProfile(string Provider, string BaseUrl, string Model, string ImageModel)
{
    internal static AiProfile Default(string provider) => provider switch
    {
        "OpenAI" => new(provider, "https://api.openai.com/v1", "gpt-6-luna", "gpt-image-2.6-flare"),
        "DeepSeek" => new(provider, "https://api.deepseek.com", "deepseek-flash", ""),
        "Compatible" => new(provider, "http://127.0.0.1:11434/v1", "", ""),
        _ => throw new InvalidDataException("未知 AI 服务商。")
    };

    internal Uri Address()
    {
        var original = Default(Provider);
        if (string.IsNullOrWhiteSpace(BaseUrl) || BaseUrl.Length > 512 ||
            !Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) || !uri.IsWellFormedOriginalString() ||
            uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0 ||
            !Regex.IsMatch(uri.AbsolutePath, @"\A[a-zA-Z0-9/._-]*\z"))
            throw new InvalidDataException("请使用不含账号、查询参数或片段的服务根地址。");
        bool loopback = uri.Host == "localhost" || IPAddress.TryParse(uri.Host, out var ip) && IPAddress.IsLoopback(ip);
        if (uri.Scheme != "https" && !(loopback && uri.Scheme == "http"))
            throw new InvalidDataException("云端服务必须使用 HTTPS。只有本机回环地址允许 HTTP。");
        string address = uri.AbsoluteUri.TrimEnd('/');
        if (Provider != "Compatible" && address != original.BaseUrl)
            throw new InvalidDataException("如需自定义地址，请选择兼容服务。");
        return new Uri(address + "/");
    }

    public void Validate()
    {
        _ = Address();
        foreach (var name in new[] { Model, ImageModel })
            if (name == null || !Regex.IsMatch(name, @"\A(?:[a-zA-Z0-9][a-zA-Z0-9.:_/-]{0,127})?\z"))
                throw new InvalidDataException("模型名称格式错误或超过 128 字符。");
        if (Provider == "DeepSeek" && ImageModel.Length != 0)
            throw new InvalidDataException("DeepSeek 配置仅支持像素图标和特效。");
    }

    internal static void CheckKey(string key)
    {
        if (key.Length > 1024 || key.Any(c => c is <= ' ' or > '~'))
            throw new InvalidDataException("密钥包含空白、特殊字符或超过长度限制。");
    }
}

/// <summary>密钥仅存入当前 Windows 用户的通用凭据。取用前匹配服务商和完整根地址。</summary>
[SupportedOSPlatform("windows")]
public static class AiSettings
{
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GumballsWorkshop", "AI");
    private static string Last => Path.Combine(DirectoryPath, "provider.txt");
    public static string LastProvider
    {
        get
        {
            var name = File.Exists(Last) && new FileInfo(Last).Length < 32 ? File.ReadAllText(Last) : "";
            return name is "DeepSeek" or "Compatible" ? name : "OpenAI";
        }
    }

    public static AiProfile Load(string provider)
    {
        var initial = AiProfile.Default(provider);
        string path = Path.Combine(DirectoryPath, provider + ".json");
        if (!File.Exists(path)) return initial;
        if (new FileInfo(path).Length > 4096) throw new InvalidDataException("AI 服务配置过大。");
        var profile = JsonSerializer.Deserialize<AiProfile>(File.ReadAllText(path));
        if (profile?.Provider != provider) throw new InvalidDataException("AI 服务配置与服务商不匹配。");
        profile.Validate();
        return profile;
    }

    public static void Save(AiProfile profile, string? key)
    {
        profile.Validate();
        AiProfile.CheckKey(key ?? "");
        string target = Target(profile);
        string previous = Target(Load(profile.Provider));
        Directory.CreateDirectory(DirectoryPath);
        string path = Path.Combine(DirectoryPath, profile.Provider + ".json");
        string temporary = Path.Combine(DirectoryPath, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(profile));
            if (string.IsNullOrEmpty(key)) Delete(target);
            else WriteKey(target, key);
            File.Move(temporary, path, true);
            if (target != previous) Delete(previous);
            File.WriteAllText(Last, profile.Provider);
        }
        finally { File.Delete(temporary); }
    }

    private static string Target(AiProfile profile) => "GumballsWorkshop/AI/" + profile.Provider + "/" +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(profile.Address().AbsoluteUri)));

    public static string? ReadKey(AiProfile profile)
    {
        if (!CredReadW(Target(profile), 1, 0, out var memory))
        {
            if (Marshal.GetLastWin32Error() == 1168) return null;
            throw new IOException("无法读取 Windows 凭据。");
        }
        try
        {
            var data = Marshal.PtrToStructure<Credential>(memory);
            if (data.Size is < 2 or > 2048 || data.Size % 2 != 0)
                throw new InvalidDataException("Windows 凭据格式错误，请重新保存密钥。");
            return Marshal.PtrToStringUni(data.Blob, data.Size / 2);
        }
        finally { CredFree(memory); }
    }

    private static void Delete(string target)
    {
        if (!CredDeleteW(target, 1, 0) && Marshal.GetLastWin32Error() != 1168)
            throw new IOException("无法删除 Windows 凭据。");
    }

    private static void WriteKey(string target, string key)
    {
        var data = new Credential
        {
            Type = 1, Name = target, Size = key.Length * 2, Persist = 2,
            Blob = Marshal.StringToCoTaskMemUni(key)
        };
        try
        {
            if (!CredWriteW(ref data, 0)) throw new IOException("无法保存 Windows 凭据。");
        }
        finally { Marshal.ZeroFreeCoTaskMemUnicode(data.Blob); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public int Flags, Type;
        public string Name;
        public nint Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME Written;
        public int Size;
        public nint Blob;
        public int Persist, AttributeCount;
        public nint Attributes, Alias, User;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern bool CredWriteW(ref Credential credential, int flags);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern bool CredReadW(string target, int type, int flags, out nint memory);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern bool CredDeleteW(string target, int type, int flags);
    [DllImport("advapi32.dll")]
    private static extern void CredFree(nint memory);
}
