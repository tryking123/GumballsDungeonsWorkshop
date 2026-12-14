using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Workshop.Infrastructure;

internal sealed record ReleaseArchive(string Url, long Size, string Sha256);

/// <summary>从固定项目的稳定发布页读取并验证的便携包信息。</summary>
public sealed class UpdateRelease
{
    internal UpdateRelease(string tag, string version, ReleaseArchive portable, ReleaseArchive? dlc, string? dlcError)
    {
        Version = version;
        Portable = portable;
        Dlc = dlc;
        DlcError = dlcError;
        ReleaseUrl = $"{OnlineUpdates.Releases}/tag/{tag}";
    }

    public string Version { get; }
    public long Size => Portable.Size;
    public string Sha256 => Portable.Sha256;
    public long? DlcSize => Dlc?.Size;
    public string? DlcError { get; }
    public bool DlcFromPortable => Dlc == Portable;
    public string ReleaseUrl { get; }
    public bool IsNewer => OnlineUpdates.IsNewer(OnlineUpdates.CurrentVersion, Version);
    internal ReleaseArchive Portable { get; }
    internal ReleaseArchive? Dlc { get; }
}

/// <summary>按需下载到独立版本目录，不启动程序，不覆盖正在使用的便携版、配置或备份。</summary>
public static class OnlineUpdates
{
    private const string Project = "tryking123/GumballsDungeonsWorkshop";
    internal const string Releases = "https://github.com/" + Project + "/releases";
    private const string Latest = "https://api.github.com/repos/" + Project + "/releases/latest";
    private const int MiB = 1024 * 1024;
    private const string Executable = "GumballsWorkshop.exe";
    private static readonly string[] Files =
    [
        Executable, "使用说明.txt", "LICENSE.txt", "DotNet-LICENSE.txt",
        "THIRD-PARTY-NOTICES.txt", "WindowsDesktop-LICENSE.txt"
    ];
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    }) { DefaultRequestHeaders = { { "User-Agent", "GumballsWorkshop" } } };

    public static string CurrentVersion { get; } = typeof(OnlineUpdates).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "未知";

    // 每个工坊版本只使用与自身发布清单相符的下载副本。
    internal static string DlcDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GumballsWorkshop", "Dlc", CurrentVersion);

    private static Version Stable(string value)
    {
        if (!Version.TryParse(value, out var number) || number.Build < 0 || number.Revision >= 0 ||
            number.ToString(3) != value)
            throw new InvalidDataException("无法识别三段式版本号。");
        return number;
    }

    internal static bool IsNewer(string current, string latest)
    {
        string[] parts = current.Split('-', 2);
        var local = Stable(parts[0]);
        var next = Stable(latest);
        return next > local || next == local && parts.Length == 2 && parts[1].Length > 0;
    }

    public static async Task<UpdateRelease> CheckAsync(CancellationToken token = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var response = await Client.GetAsync(Latest, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
            .ConfigureAwait(false);
        RequireOk(response);
        await response.Content.LoadIntoBufferAsync(MiB, timeout.Token).ConfigureAwait(false);
        var data = await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
        using var document = JsonDocument.Parse(data);
        return Parse(document.RootElement);
    }

    private static UpdateRelease Parse(JsonElement release)
    {
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean())
            throw new InvalidDataException("仅接受已正式发布的稳定版。");
        string tag = release.GetProperty("tag_name").GetString() ?? "";
        string version = tag.StartsWith('v') ? tag[1..] : tag;
        var number = Stable(version);
        var assets = release.GetProperty("assets");
        string prefix = $"GumballsWorkshop-{version}";
        var portable = ParseArchive(assets, tag, prefix + "-win-x64.zip")
            ?? throw new InvalidDataException("发布页缺少 Windows x64 便携包。");
        ReleaseArchive? dlc = null;
        string? dlcError = null;
        try
        {
            dlc = ParseArchive(assets, tag, prefix + "-dlc.zip");
            // 仅在独立包缺席时回退。单独包异常不应阻止程序更新。
            if (dlc == null && number >= new Version(1, 2, 4)) dlc = portable;
        }
        catch (Exception ex) when (ex is InvalidDataException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            dlcError = "独立 DLC 包的发布信息异常，已暂停获取。请稍后重新检查。";
        }
        var result = new UpdateRelease(tag, version, portable, dlc, dlcError);
        if (release.GetProperty("html_url").GetString() != result.ReleaseUrl)
            throw new InvalidDataException("发布页与项目不匹配。");
        return result;
    }

    private static ReleaseArchive? ParseArchive(JsonElement assets, string tag, string name)
    {
        var packages = assets.EnumerateArray().Where(a => a.GetProperty("name").GetString() == name).ToArray();
        if (packages.Length == 0) return null;
        if (packages.Length != 1 || packages[0].GetProperty("state").GetString() != "uploaded")
            throw new InvalidDataException($"发布包重复或上传未完成。{name}");
        var asset = packages[0];
        long size = asset.GetProperty("size").GetInt64();
        if (size is < MiB or > 150 * MiB) throw new InvalidDataException("发布包大小超出支持范围。");
        string? digest = asset.TryGetProperty("digest", out var hash) ? hash.GetString() : null;
        if (digest == null || !Regex.IsMatch(digest, @"\Asha256:[a-fA-F0-9]{64}\z"))
            throw new InvalidDataException("GitHub 未提供有效的 SHA-256 摘要。");
        string url = $"{Releases}/download/{tag}/{name}";
        if (asset.GetProperty("browser_download_url").GetString() != url)
            throw new InvalidDataException("下载链接与项目不匹配。");
        return new ReleaseArchive(url, size, digest[7..].ToLowerInvariant());
    }

    private static void RequireOk(HttpResponseMessage response)
    {
        if (response.StatusCode != HttpStatusCode.OK)
            throw new HttpRequestException($"GitHub 请求失败（HTTP {(int)response.StatusCode}）。");
    }

    private static async Task<HttpResponseMessage> DownloadResponse(string url, CancellationToken token)
    {
        var response = await Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.OK) return response;
        using (response)
        {
            if (response.StatusCode is not (HttpStatusCode.Found or HttpStatusCode.TemporaryRedirect))
                RequireOk(response);
            var location = response.Headers.Location;
            if (location is not { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true,
                Host: "release-assets.githubusercontent.com", UserInfo: "", Fragment: "" } ||
                !location.AbsolutePath.StartsWith("/github-production-release-asset/", StringComparison.Ordinal))
                throw new InvalidDataException("已拒绝非预期的下载重定向。");
            return await Client.GetAsync(location, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        }
    }

    public static Task<string> DownloadAsync(UpdateRelease release, IProgress<int>? progress = null,
        CancellationToken token = default) => DownloadPackageAsync(release, false, progress, token);

    /// <summary>只获取最新正式版的兼容 DLC，不安装程序，也不写入游戏目录。</summary>
    public static Task<string> DownloadDlcAsync(UpdateRelease release, IProgress<int>? progress = null,
        CancellationToken token = default) => DownloadPackageAsync(release, true, progress, token);

    private static async Task<string> DownloadPackageAsync(UpdateRelease release, bool dlcOnly,
        IProgress<int>? progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!dlcOnly && !release.IsNewer) throw new InvalidOperationException("稳定版不高于当前版本，已停止下载。");
        var package = dlcOnly ? release.Dlc : release.Portable;
        if (package == null) throw new InvalidOperationException(release.DlcError ?? "最新正式版暂未附带 DLC。");
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!OperatingSystem.IsWindows() || !Path.IsPathFullyQualified(local) || !char.IsAsciiLetter(local[0])
            || new DriveInfo(Path.GetPathRoot(local)!).DriveType != DriveType.Fixed)
            throw new IOException("需要 Windows 本地磁盘上的用户数据目录。");
        string target = dlcOnly ? DlcDirectory : Path.Combine(local, "GumballsWorkshop", "Updates", release.Version);
        string root = Path.GetDirectoryName(target)!;
        CheckPath(root);
        Directory.CreateDirectory(root);
        CheckPath(root);
        if (!dlcOnly && Path.Exists(target)) throw new IOException($"版本目录已存在，未覆盖。请先核对目录内容。\n{target}");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        token = timeout.Token;
        // 文件保持独占直至校验与解压结束。取消、网络中断或校验失败都会释放并删除临时 ZIP。
        string temp = Path.Combine(root, Guid.NewGuid().ToString("N"));
        using var zip = new FileStream(temp + ".zip", FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
            65536, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        using (var response = await DownloadResponse(package.Url, token).ConfigureAwait(false))
        {
            RequireOk(response);
            if (response.Content.Headers.ContentLength is long length && length != package.Size)
                throw new InvalidDataException("下载大小与发布页不一致。");
            using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            await Copy(source, zip, package.Size, token, progress).ConfigureAwait(false);
        }
        return await InstallAsync(zip, release, dlcOnly, target, progress, token).ConfigureAwait(false);
    }

    private static async Task<string> InstallAsync(Stream zip, UpdateRelease release, bool dlcOnly,
        string target, IProgress<int>? progress, CancellationToken token)
    {
        var package = dlcOnly ? release.Dlc! : release.Portable;
        zip.Position = 0;
        byte[] hash = await SHA256.HashDataAsync(zip, token).ConfigureAwait(false);
        if (Convert.ToHexStringLower(hash) != package.Sha256)
            throw new InvalidDataException("下载包的 SHA-256 校验失败。");
        progress?.Report(91);
        zip.Position = 0;
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true);
        try
        {
            if (dlcOnly && !release.DlcFromPortable) CheckDlcArchive(archive);
            else CheckArchive(archive);
        }
        catch (InvalidDataException ex) when (release.IsNewer)
        {
            throw new InvalidDataException("新版文件列表与当前工坊不兼容。请从“发布说明”核对并手动下载新版便携包。", ex);
        }
        CheckPath(target);
        string temp = Path.Combine(Path.GetDirectoryName(target)!, Guid.NewGuid().ToString("N"));
        if (Path.Exists(temp)) throw new IOException("临时更新目录已被占用。");
        Directory.CreateDirectory(temp);
        var created = new List<string>();
        try
        {
            foreach (var entry in archive.Entries)
            {
                if (dlcOnly && !ReleaseDlc.Files.ContainsKey(entry.FullName)) continue;
                CheckPath(temp);
                string path = Path.Combine(temp, entry.FullName);
                using var source = entry.Open();
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
                created.Add(path);
                await Copy(source, file, entry.Length, token).ConfigureAwait(false);
                progress?.Report(91 + 7 * created.Count / (dlcOnly ? ReleaseDlc.Files.Count : archive.Entries.Count));
            }
            if (dlcOnly)
            {
                foreach (var (name, digest) in ReleaseDlc.Files)
                    if (!ReleaseDlc.Matches(Path.Combine(temp, name), digest))
                        throw new InvalidDataException($"最新 {name} 与当前工坊不匹配，请先更新工坊。");
                token.ThrowIfCancellationRequested();
                if (Directory.Exists(target))
                {
                    // 已获取过同一份 DLC 时复用，补回缺失文件，不覆盖用户保留的文件。
                    foreach (var (name, digest) in ReleaseDlc.Files)
                    {
                        string path = Path.Combine(target, name);
                        if (File.Exists(path) && !ReleaseDlc.Matches(path, digest))
                            throw new IOException($"已有同名文件与下载内容不同，未覆盖。请先移走该文件再重试。\n{path}");
                    }
                    token.ThrowIfCancellationRequested();
                    CheckPath(target);
                    foreach (string file in created)
                    {
                        string path = Path.Combine(target, Path.GetFileName(file));
                        if (!File.Exists(path)) File.Move(file, path);
                    }
                    progress?.Report(100);
                    return target;
                }
            }
            else VerifyProgram(Path.Combine(temp, Executable), release.Version);
            // 写入来源标记后系统可能短暂占用程序。仅对拒绝访问或共享冲突重试。
            for (int i = 0; ; i++)
            {
                token.ThrowIfCancellationRequested();
                CheckPath(temp);
                try { Directory.Move(temp, target); break; }
                catch (IOException ex) when (i < 20 && (ex.HResult & 0xffff) is 5 or 32)
                {
                    await Task.Delay(250, token).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            if (Directory.Exists(temp))
            {
                CheckPath(temp);
                foreach (string path in created) File.Delete(path);
                Directory.Delete(temp);
            }
        }
        progress?.Report(100);
        return dlcOnly ? target : Path.Combine(target, Executable);
    }

    private static void VerifyProgram(string exe, string version)
    {
        CheckPath(exe);
        using (var pe = new PEReader(File.OpenRead(exe)))
        {
            var info = FileVersionInfo.GetVersionInfo(exe);
            if (pe.PEHeaders.CoffHeader.Machine != Machine.Amd64 || info.ProductName != "GumballsWorkshop"
                || info.ProductVersion?.Split('+')[0] != version)
                throw new InvalidDataException("程序架构、产品名称或版本号不符。");
        }
        // 保留互联网来源标记，用户手动运行时仍由 Windows 执行系统配置的下载安全检查。
        using var zone = new FileStream(exe + ":Zone.Identifier", FileMode.CreateNew, FileAccess.Write);
        zone.Write("[ZoneTransfer]\r\nZoneId=3\r\n"u8);
    }

    private static void CheckPath(string path)
    {
        for (string? current = path; current != null; current = Path.GetDirectoryName(current))
            if (Path.Exists(current) && File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("更新目录中不能包含链接或重解析点。");
    }

    private static void CheckArchive(ZipArchive archive) =>
        CheckEntries(archive, Files.Concat(ReleaseDlc.Files.Keys));

    private static void CheckDlcArchive(ZipArchive archive) =>
        CheckEntries(archive, ReleaseDlc.Files.Keys);

    private static void CheckEntries(ZipArchive archive, IEnumerable<string> files)
    {
        var expected = files.ToHashSet(StringComparer.Ordinal);
        foreach (var entry in archive.Entries)
        {
            int type = (entry.ExternalAttributes >> 16) & 0xf000;
            int limit = entry.FullName == Executable ? 300 * MiB :
                ReleaseDlc.Files.ContainsKey(entry.FullName) ? 64 * MiB : MiB;
            if (!expected.Remove(entry.FullName) || type is not (0 or 0x8000)
                || (entry.ExternalAttributes & (int)(FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0
                || entry.Length <= 0 || entry.Length > limit)
                throw new InvalidDataException("发布包包含异常文件名、类型或大小。");
        }
        if (expected.Count != 0) throw new InvalidDataException($"发布包缺少文件。{string.Join("、", expected)}");
    }

    private static async Task Copy(Stream source, Stream dest, long size, CancellationToken token, IProgress<int>? progress = null)
    {
        byte[] buffer = new byte[65536];
        long written = 0;
        int previous = -1;
        while (true)
        {
            int n = await source.ReadAsync(buffer, token).ConfigureAwait(false);
            if (n == 0) break;
            written += n;
            if (written > size) throw new InvalidDataException("更新文件超过声明大小。");
            await dest.WriteAsync(buffer.AsMemory(0, n), token).ConfigureAwait(false);
            int percent = (int)(90 * written / size);
            if (percent != previous) progress?.Report(percent);
            previous = percent;
        }
        if (written != size) throw new InvalidDataException("更新文件长度不足。");
    }
}
