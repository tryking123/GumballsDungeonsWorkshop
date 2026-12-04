using System.Text;
using System.Text.RegularExpressions;

namespace Workshop.Infrastructure;

/// <summary>仅转换技能描述的字符串内容。⟦prop⟧ 等标记留给游戏按效果计算。</summary>
internal static class SkillTextCodec
{
    // 文件中的 LF 表示英文逗号。玩家看到的换行在文件中是两个字符 \r。
    private const string Raw = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789\n,_ :{}()";
    private static readonly string Display = "vrpokeajlsuwxzytqnigfdcbmhQNIFCTSYRMHJBDAEGOKPLXWVZU"
        + TableDigits.Decode("0123456789") + ",_ :().⟦⟧";
    private static readonly Regex NativeToken = new(@"⟦[a-zA-Z0-9_]+⟧");

    public static string Decode(string raw)
    {
        var result = new StringBuilder(raw.Length);
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (c == '\\' && i + 1 < raw.Length && raw[i + 1] == 'r')
            {
                result.Append('\n');
                i++;
                continue;
            }
            if (c is '"' or '\\' or '.' or '⟦' or '⟧' || (char.IsControl(c) && c != '\n'))
                throw new InvalidDataException("技能描述包含不支持的字符或转义。");
            int index = Raw.IndexOf(c);
            result.Append(index < 0 ? c : Display[index]);
        }
        string text = result.ToString();
        ValidateTokens(text);
        return text;
    }

    public static string Encode(string display)
    {
        ValidateTokens(display);
        var result = new StringBuilder(display.Length);
        foreach (char c in display.Replace("\r\n", "\n").Replace('\r', '\n'))
        {
            if (c == '\n')
            {
                result.Append(@"\r");
                continue;
            }
            if (c is '"' or '\\' or '{' or '}' || char.IsControl(c))
                throw new InvalidDataException("技能描述不能含英文双引号、反斜杠、未填充的花括号或控制字符。请用中文引号。");
            int index = Display.IndexOf(c);
            result.Append(index < 0 ? c : Raw[index]);
        }
        return result.ToString();
    }

    private static void ValidateTokens(string text)
    {
        if (NativeToken.Replace(text, "").IndexOfAny(['⟦', '⟧']) >= 0)
            throw new InvalidDataException("游戏动态参数格式有误。请完整保留或删除 ⟦…⟧ 标记。");
    }
}
