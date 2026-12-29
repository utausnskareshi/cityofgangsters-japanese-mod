using System.Text;

namespace CityOfGangstersJP.Core;

/// <summary>
/// ゲームの設定ファイルの形式 (SION) を、必要な1か所だけ書き換えるための処理。
/// <code>{ game { height 1080 langid ja } enabledmods [] }   ; コメント</code>
/// 全体を読んで書き直すのではなく、位置を調べて該当する文字だけを差し替えるので、ほかの設定には影響しない。
/// </summary>
public static class SionText
{
    private const string GameKey = "game";
    private const string LanguageKey = "langid";
    private const char Bom = '\uFEFF';

    /// <summary>言語の設定。書かれていなければ null (ゲームは英語になる)。</summary>
    /// <exception cref="FormatException">設定ファイルの形として読めない。</exception>
    public static string? GetLanguage(string text) =>
        Parse(text)?.Find(GameKey)?.Value.Find(LanguageKey)?.Value.Text;

    /// <summary>言語を設定した内容を返す。先頭に BOM があれば取り除く (付いたままだと、ゲームは設定をまったく読めない)。</summary>
    /// <exception cref="FormatException">設定ファイルの形として読めない。</exception>
    public static string SetLanguage(string text, string language)
    {
        var word = Quote(language);
        text = text.TrimStart(Bom);
        if (Parse(text) is not { } root)
        {
            return $"{{ {GameKey} {{ {LanguageKey} {word} }} }}\n";
        }

        if (root.Find(GameKey) is not { } game)
        {
            return Insert(text, root, $"{GameKey} {{{LanguageKey} {word}}}");
        }

        if (game.Value.Items == null || !game.Value.IsDictionary)
        {
            throw new FormatException("game の項目が想定と違います");
        }

        return game.Value.Find(LanguageKey) is { } entry
            ? Join(Join(text[..entry.Value.Start], word), text[entry.Value.End..])
            : Insert(text, game.Value, $"{LanguageKey} {word}");
    }

    /// <summary>言語の設定を取り除いた内容を返す。</summary>
    /// <exception cref="FormatException">設定ファイルの形として読めない。</exception>
    public static string RemoveLanguage(string text)
    {
        if (Parse(text)?.Find(GameKey)?.Value.Find(LanguageKey) is not { } entry)
        {
            return text;
        }

        // 前の項目との間の空白も一緒に取る。"{" の直後なら後ろの空白を取る。
        var start = entry.Key.Start;
        while (start > 0 && IsSpace(text[start - 1]))
        {
            start--;
        }

        var end = entry.Value.End;
        if (start > 0 && text[start - 1] == '{')
        {
            start = entry.Key.Start;
            while (end < text.Length && IsSpace(text[end]))
            {
                end++;
            }
        }

        // 前の行がコメントで終わっているときは、後ろの項目がコメントの一部にならないように改行を残す
        var line = start == 0 ? 0 : text.LastIndexOfAny(['\n', '\r'], start - 1) + 1;
        var afterComment = start < entry.Key.Start && text.AsSpan(line, start - line).Contains(';');
        var separator = afterComment && end < text.Length && text[end] is not ('\n' or '\r') ? "\n" : "";
        return Join(text[..start] + separator, text[end..]);
    }

    /// <summary>つなぐと前後の名前や値が1つになってしまうときは、間に空白を入れる。</summary>
    private static string Join(string before, string after) =>
        before.Length > 0 && after.Length > 0 && IsWordBody(before[^1]) && IsWordBody(after[0]) ? $"{before} {after}" : before + after;

    private static string Insert(string text, Node dictionary, string addition)
    {
        var at = dictionary.End - 1; // "}" の位置
        while (at > dictionary.Start + 1 && IsSpace(text[at - 1]))
        {
            at--;
        }

        // コメントの行に続けて書くと、コメントの一部になってしまう
        var line = text.LastIndexOf('\n', at - 1) + 1;
        var separator = text.AsSpan(line, at - line).Contains(';') ? "\n" : text[at - 1] == '{' ? "" : " ";
        return text[..at] + separator + addition + text[at..];
    }

    private static string Quote(string word) =>
        word.Length > 0 && IsWordStart(word[0]) && word.All(IsWordBody)
            ? word
            : "\"" + word.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static bool IsSpace(char c) => c is ' ' or < ' ';

    private static bool IsWordStart(char c) => char.IsAsciiLetter(c) || c == '_';

    private static bool IsWordBody(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.';

    private static Node? Parse(string text)
    {
        var reader = new Reader(text);
        var root = reader.ReadRoot();
        if (root != null && !root.IsDictionary)
        {
            throw new FormatException("設定ファイルの先頭が { ではありません");
        }

        return root;
    }

    private sealed record Node(int Start, int End, string? Text, List<Node>? Items, bool IsDictionary)
    {
        /// <summary>同じキーが複数あれば、ゲームと同じく後ろのものを使う。</summary>
        public Entry? Find(string key)
        {
            if (!IsDictionary)
            {
                return null;
            }

            Entry? found = null;
            for (var i = 0; i + 1 < Items!.Count; i += 2)
            {
                if (Items[i].Text == key)
                {
                    found = new Entry(Items[i], Items[i + 1]);
                }
            }

            return found;
        }
    }

    private sealed record Entry(Node Key, Node Value);

    private sealed class Reader(string text)
    {
        private const int MaxDepth = 64;
        private int position;

        public Node? ReadRoot()
        {
            position = text.StartsWith(Bom) ? 1 : 0;
            SkipIgnored();
            if (position >= text.Length)
            {
                return null; // 空のファイル
            }

            var node = ReadValue(0);
            SkipIgnored();
            return position == text.Length ? node : throw new FormatException($"{position}文字目に余分な内容があります");
        }

        private Node ReadValue(int depth)
        {
            if (depth > MaxDepth)
            {
                throw new FormatException("入れ子が深すぎます");
            }

            var c = text[position];
            return c switch
            {
                '{' => ReadItems('}', depth),
                '[' => ReadItems(']', depth),
                '"' or '\'' => ReadQuoted(c),
                '#' => ReadWord(IsWordBody),
                '+' or '-' or (>= '0' and <= '9') => ReadWord(x => char.IsAsciiDigit(x) || x == '.'),
                _ when IsWordStart(c) => ReadWord(IsWordBody),
                _ => throw new FormatException($"{position}文字目に想定外の文字があります"),
            };
        }

        private Node ReadItems(char close, int depth)
        {
            var start = position++;
            var items = new List<Node>();
            while (true)
            {
                SkipIgnored();
                if (position >= text.Length)
                {
                    throw new FormatException($"{start}文字目の括弧が閉じていません");
                }

                if (text[position] == close)
                {
                    position++;
                    break;
                }

                items.Add(ReadValue(depth + 1));
            }

            if (close == '}' && items.Count % 2 != 0)
            {
                throw new FormatException($"{start}文字目からの項目が、名前と値の組になっていません");
            }

            return new Node(start, position, null, items, close == '}');
        }

        private Node ReadQuoted(char quote)
        {
            var start = position++;
            var value = new StringBuilder();
            while (true)
            {
                if (position >= text.Length)
                {
                    throw new FormatException($"{start}文字目の文字列が閉じていません");
                }

                var c = text[position++];
                if (c == quote)
                {
                    return new Node(start, position, value.ToString(), null, false);
                }

                if (c == '\\' && quote == '"' && position < text.Length)
                {
                    c = text[position++] switch { 'n' => '\n', 'r' => '\r', var other => other };
                }

                value.Append(c);
            }
        }

        private Node ReadWord(Func<char, bool> isBody)
        {
            var start = position++;
            while (position < text.Length && isBody(text[position]))
            {
                position++;
            }

            return new Node(start, position, text[start..position], null, false);
        }

        private void SkipIgnored()
        {
            while (position < text.Length)
            {
                if (IsSpace(text[position]))
                {
                    position++;
                }
                else if (text[position] == ';')
                {
                    while (position < text.Length && text[position] is not ('\n' or '\r'))
                    {
                        position++;
                    }
                }
                else
                {
                    return;
                }
            }
        }
    }
}
