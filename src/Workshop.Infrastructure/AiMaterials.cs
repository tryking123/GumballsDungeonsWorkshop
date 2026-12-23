using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>向用户确认的地址发送一次素材或设计请求。只接受内联数据，不跟随链接、不执行脚本。</summary>
public static class AiMaterials
{
    private const string FxPrompt = """
        设计游戏特效。仅返回一个 JSON 对象，如 {"pattern":"ring","r":90,"g":170,"b":255,"duration":500,"count":4}。
        pattern 只能为 ring 扩散同心圆、slash 平行斩击、burst 向外放射线。RGB 各 0–255，duration 150–1200 毫秒，count 1–12。所有数值为整数。
        """;
    private const string PixelPrompt = """
        创作一个原创 16×16 游戏像素图标，主体清晰、居中，四角将被裁掉。仅返回 JSON 对象，字段为 palette 和 rows。
        palette 是 2–16 个 #RRGGBB 颜色组成的数组，第一个颜色是背景。
        rows 是恰好 16 个字符串，每串恰好 16 个字符，从左至右、从上至下。每个字符为 0–9 或 A–F，代表颜色在 palette 中从 0 开始的索引。
        例如 palette 为 ["#14253B","#FFFFFF","#FFAA77"] 时，一行可以是 "0000001221000000"。不要输出解释、代码或多余字段。
        """;
    private const string ImagePrompt = "设计一个原创的方形游戏技能图标，主体居中，缩到 64×64 并裁圆后仍清晰。不要加文字、水印或边框。\n";

    public static async Task<DesignReply> Design(AiProfile profile, string key, string prompt, Creation? current,
        CancellationToken token)
    {
        string request = SkillDesign.Request(prompt, current);
        CheckPrompt(request, key, 32768);
        string json = await Chat(profile, key, SkillDesign.Instructions, request, 4096, token);
        return SkillDesign.Read(json, current);
    }

    public static async Task<CardDesignReply> DesignCards(AiProfile profile, string key, string prompt,
        SkillPlan? current, CancellationToken token)
    {
        string request = CardDesign.Request(prompt, current);
        CheckPrompt(request, key, 131072);
        string json = await Chat(profile, key, CardDesign.Instructions, request, 8192, token);
        return CardDesign.Read(json, current);
    }

    public static async Task<SkillFx> GenerateFx(AiProfile profile, string key, string prompt, CancellationToken token)
    {
        CheckPrompt(prompt, key);
        return SkillFx.FromJson(await Chat(profile, key, FxPrompt, prompt, 512, token));
    }

    public static async Task<string> GeneratePixelIcon(AiProfile profile, string key, string prompt, CancellationToken token)
    {
        CheckPrompt(prompt, key);
        return PixelIcon(await Chat(profile, key, PixelPrompt, prompt, 1200, token));
    }

    public static async Task<byte[]> GenerateImage(AiProfile profile, string key, string prompt, CancellationToken token)
    {
        CheckPrompt(prompt, key);
        if (profile.Provider == "DeepSeek" || string.IsNullOrEmpty(profile.ImageModel))
            throw new InvalidDataException("请配置支持图像生成的服务和图片模型，或改用像素图标。");
        var payload = new Dictionary<string, object>
        {
            ["model"] = profile.ImageModel, ["n"] = 1, ["prompt"] = ImagePrompt + prompt, ["size"] = "1024x1024"
        };
        if (profile.Provider == "OpenAI" || profile.ImageModel.StartsWith("gpt-image-", StringComparison.Ordinal))
            payload["quality"] = "low";
        else payload["response_format"] = "b64_json";
        using var result = await Post(profile, key, "images/generations", payload, 12 * 1024 * 1024, token);
        var image = First(result, "data");
        if (!image.TryGetProperty("b64_json", out var data) || data.ValueKind != JsonValueKind.String ||
            !data.TryGetBytesFromBase64(out var bytes) || bytes.Length > 8 * 1024 * 1024)
            throw new InvalidDataException("图片服务需直接返回 8 MiB 以内的 Base64 图片。工坊不会下载结果中的链接。");
        if (!bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[137, 80, 78, 71, 13, 10, 26, 10]) &&
            !bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[255, 216, 255]))
            throw new InvalidDataException("图片格式必须为 PNG 或 JPEG。");
        return bytes;
    }

    private static void CheckPrompt(string prompt, string key, int limit = 2000)
    {
        if (string.IsNullOrWhiteSpace(prompt) || prompt.Length > limit)
            throw new InvalidDataException($"请填写创作需求，最多 {limit} 字。");
        if (key.Length > 0 && prompt.Contains(key, StringComparison.Ordinal) ||
            Regex.IsMatch(prompt, @"(?i)(?:(?<![A-Z])[A-Z]:[/\\]|\\\\[^\\\s]+\\|file://|/(?:Users|home)/|sk-[a-z0-9_-]{12,})"))
            throw new InvalidDataException("需求中可能含有密钥或本地路径，请移除后重试。");
    }

    private static async Task<string> Chat(AiProfile profile, string key, string instructions, string prompt,
        int maxTokens, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(profile.Model)) throw new InvalidDataException("请填写文本模型名称。");
        var payload = new Dictionary<string, object>
        {
            ["model"] = profile.Model, ["response_format"] = new { type = "json_object" },
            ["messages"] = new[] { new { role = "system", content = instructions }, new { role = "user", content = prompt } },
            [profile.Provider == "OpenAI" ? "max_completion_tokens" : "max_tokens"] = maxTokens
        };
        if (profile.Provider == "DeepSeek") payload["thinking"] = new { type = "disabled" };
        if (profile.Provider == "OpenAI") payload["store"] = false;
        if (profile.Provider == "OpenAI" && profile.Model == "gpt-6-luna") payload["reasoning_effort"] = "none";
        using var response = await Post(profile, key, "chat/completions", payload, 256 * 1024, token);
        var choice = First(response, "choices");
        if (choice.TryGetProperty("finish_reason", out var reason) && !reason.ValueEquals("stop") ||
            !choice.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object ||
            !message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("模型拒绝请求、未返回文本或输出被截断。");
        return content.GetString()!;
    }

    private static JsonElement First(JsonDocument document, string name)
    {
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty(name, out var items) || items.ValueKind != JsonValueKind.Array ||
            items.GetArrayLength() != 1 || items[0].ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("AI 服务没有返回单个结果。");
        return items[0];
    }

    private static async Task<JsonDocument> Post(AiProfile profile, string key, string route, object payload,
        int maxBytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        profile.Validate();
        AiProfile.CheckKey(key);
        var uri = new Uri(profile.Address(), route);
        if (!uri.IsLoopback && key.Length == 0) throw new InvalidDataException("请填写密钥。");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        using var client = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = !uri.IsLoopback
        }) { Timeout = Timeout.InfiniteTimeSpan };
        using var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = JsonContent.Create(payload) };
        if (key.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
                throw new InvalidDataException($"AI 服务返回 HTTP {(int)response.StatusCode}。请检查地址、密钥、模型权限和额度。");
            await response.Content.LoadIntoBufferAsync(maxBytes, timeout.Token);
            var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            return await JsonDocument.ParseAsync(stream, new() { MaxDepth = 16, AllowDuplicateProperties = false }, timeout.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException("AI 请求超过 3 分钟。服务可能已计费，工坊不会自动重试。");
        }
        catch (HttpRequestException) { throw new IOException("连接失败、响应过大或传输中断。未自动重试。"); }
        catch (JsonException) { throw new InvalidDataException("服务响应格式不是受支持的 JSON。"); }
    }

    private sealed record Pixels(string[] Palette, string[] Rows);

    internal static string PixelIcon(string json)
    {
        Pixels? pixels;
        try
        {
            pixels = JsonSerializer.Deserialize<Pixels>(json, new JsonSerializerOptions
            {
                MaxDepth = 3, AllowDuplicateProperties = false, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
            });
        }
        catch (JsonException) { throw new InvalidDataException("像素图标格式错误。"); }
        if (pixels?.Palette is not { Length: >= 2 and <= 16 } palette ||
            palette.Any(c => c == null || !Regex.IsMatch(c, @"\A#[0-9a-fA-F]{6}\z")) ||
            pixels.Rows is not { Length: 16 } rows || rows.Any(r => r is not { Length: 16 }))
            throw new InvalidDataException("像素图标需要 2–16 个 RGB 颜色和 16 行，每行 16 个像素。");
        var colors = palette.Select(c => Convert.FromHexString(c.AsSpan(1))).ToArray();
        var rgba = new byte[64 * 64 * 4];
        for (int y = 0; y < 64; y++)
        for (int x = 0; x < 64; x++)
        {
            int color = "0123456789ABCDEF".IndexOf(char.ToUpperInvariant(rows[y / 4][x / 4]));
            if (color < 0 || color >= palette.Length) throw new InvalidDataException("图标引用了调色板之外的颜色。");
            if ((x - 31.5) * (x - 31.5) + (y - 31.5) * (y - 31.5) > 32 * 32) continue;
            int offset = (64 * y + x) * 4;
            colors[color].CopyTo(rgba, offset);
            rgba[offset + 3] = 255;
        }
        return Convert.ToBase64String(rgba);
    }
}
