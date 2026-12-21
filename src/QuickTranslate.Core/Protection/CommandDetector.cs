using System.Text.RegularExpressions;

namespace QuickTranslate.Core.Protection;

/// <summary>
/// Localiza comandos de shell (Linux/macOS e PowerShell/cmd) escritos em texto corrido, por exemplo
/// "rode sudo apt install nginx -y e reinicie" ou "$ ls -la | grep log". É uma heurística conservadora:
/// só considera comando quando a palavra inicial é conhecida E o que vem depois tem cara de argumento
/// (opção, caminho, variável, subcomando conhecido ou, para PowerShell, par Verbo-Substantivo).
/// Palavras comuns de prosa ("find", "cat", "top"...) exigem opção/caminho logo em seguida.
/// </summary>
internal static class CommandDetector
{
    /// <summary>Comandos que dificilmente aparecem como palavra comum em prosa.</summary>
    private static readonly HashSet<string> Tools = new(StringComparer.OrdinalIgnoreCase)
    {
        "sudo", "su", "apt", "apt-get", "aptitude", "dpkg", "snap", "flatpak", "yum", "dnf", "rpm", "pacman", "zypper", "brew",
        "pip", "pip3", "pipx", "python", "python3", "node", "npm", "npx", "yarn", "pnpm", "dotnet", "nuget", "rustup",
        "go", "gradle", "mvn", "gcc", "g++", "clang", "cmake", "git", "gh", "svn", "docker", "docker-compose", "podman",
        "kubectl", "helm", "terraform", "ansible", "vagrant", "systemctl", "journalctl", "service", "crontab", "chmod", "chown",
        "chgrp", "ls", "cd", "pwd", "mkdir", "rmdir", "rm", "cp", "mv", "ln", "grep", "egrep", "sed", "awk", "xargs", "tee",
        "curl", "wget", "ssh", "scp", "rsync", "sftp", "tar", "zip", "unzip", "gzip", "gunzip", "ifconfig", "ip", "iptables",
        "ufw", "netstat", "ss", "nslookup", "traceroute", "df", "du", "ps", "pkill", "killall", "htop", "nano", "vim", "vi",
        "reboot", "shutdown", "mount", "umount", "lsblk", "fdisk", "mkfs", "fsck", "useradd", "usermod", "userdel", "passwd",
        "export", "chmod", "nohup", "screen", "tmux", "wsl", "winget", "choco", "scoop", "ipconfig", "taskkill", "tasklist",
        "sfc", "dism", "chkdsk", "netsh", "reg", "schtasks", "robocopy", "xcopy", "icacls", "gpupdate", "msiexec", "powershell",
        "pwsh", "cmd", "adb", "fastboot", "ffmpeg", "yt-dlp", "openssl", "gpg", "nmap", "tcpdump", "hostnamectl", "timedatectl",
        "update-grub", "ldconfig", "modprobe", "lsmod", "dmesg", "lsusb", "lspci", "uname", "whoami", "chroot",
    };

    /// <summary>Palavras que também são comuns em prosa: exigem opção, caminho, variável ou aspas logo depois.</summary>
    private static readonly HashSet<string> AmbiguousTools = new(StringComparer.OrdinalIgnoreCase)
    {
        "cat", "man", "which", "find", "head", "tail", "more", "less", "touch", "sort", "time", "kill", "top", "set", "echo",
        "cut", "date", "env", "file", "free", "ping", "wait", "host", "id", "last", "make", "open", "test", "tree", "type",
        "watch", "who", "read", "source", "dig", "diff", "split", "join", "link", "alias", "history", "clear", "exit", "start",
        "stop", "sleep", "write", "wc", "tr", "uniq", "less", "dd", "cargo",
    };

    /// <summary>Subcomandos comuns que aceitam palavras simples como argumento ("apt install nginx").</summary>
    private static readonly HashSet<string> SubCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "install", "remove", "uninstall", "update", "upgrade", "full-upgrade", "dist-upgrade", "autoremove", "purge", "search",
        "list", "show", "add", "init", "clone", "pull", "push", "fetch", "checkout", "commit", "merge", "rebase", "stash",
        "status", "log", "diff", "branch", "tag", "reset", "restore", "run", "build", "compose", "up", "down", "ps", "exec",
        "images", "start", "stop", "restart", "reload", "enable", "disable", "daemon-reload", "is-active", "logs", "apply",
        "get", "describe", "delete", "create", "test", "publish", "new", "restore", "tool", "config", "cache", "clean",
        "login", "logout", "version", "help", "info", "view", "edit", "set", "unset", "mask", "unmask", "kill", "attach",
    };

    /// <summary>Palavras que encerram o comando quando aparecem no lugar de um argumento (português e inglês).</summary>
    private static readonly HashSet<string> Stops = new(StringComparer.OrdinalIgnoreCase)
    {
        "e", "ou", "and", "or", "then", "depois", "para", "to", "no", "na", "com", "with", "que", "se", "if", "but", "mas",
        "e", "agora", "now", "assim", "so", "pois", "porque", "because", "antes", "before", "em", "in", "on", "de", "do",
        "da", "the", "a", "o", "um", "uma", "is", "é", "está", "foi", "vai", "will", "should", "deve", "pode", "can",
        "funciona", "resolve", "resolveu", "worked", "works", "fixes", "fixed", "por", "favor", "please", "pra", "hoje", "novamente",
        "again", "também", "tambem", "primeiro", "first", "quando", "when", "enquanto", "while", "aqui", "here", "isso", "this", "me", "te",
        "pelo", "pela", "até", "ate", "until", "mesmo", "same", "tudo", "all", "sempre", "always", "nunca", "never",
    };

    private static readonly Regex PowerShellCmdlet = new(
        @"^(?:Get|Set|New|Remove|Add|Clear|Copy|Move|Rename|Start|Stop|Restart|Invoke|Test|Import|Export|Install|Uninstall|Update|Enable|Disable|Select|Where|Sort|Out|Write|Read|Format|Measure|Compare|Register|Unregister|Resolve|Expand|Compress|Wait|Show|Find|Grant|Revoke|Unblock|Push|Pop|Use|Enter|Exit|Send|Receive|Save|Connect|Disconnect|Repair|Reset|Resume|Suspend|Switch|Trace|Limit|Group|ConvertTo|ConvertFrom|ForEach|Tee)-[A-Za-z][A-Za-z0-9]*$",
        RegexOptions.Compiled);

    private static readonly Regex Token = new(@"\S+", RegexOptions.Compiled);

    private static readonly Regex Operator = new(@"^(?:\||\|\||&&|&|;|>|>>|<|2>&1|2>|1>|\\|`)$", RegexOptions.Compiled);

    private static readonly Regex PromptPrefix = new(@"^[ \t]*(?:\$|#|PS [^>\r\n]*>|PS>|>|C:\\[^>\r\n]*>)[ \t]+(?=\S)", RegexOptions.Compiled | RegexOptions.Multiline);

    public static IEnumerable<(int Start, int Length)> Find(string text)
    {
        var lineStart = 0;
        while (lineStart <= text.Length)
        {
            var lineEnd = text.IndexOf('\n', lineStart);
            if (lineEnd < 0) lineEnd = text.Length;
            foreach (var span in FindInLine(text, lineStart, lineEnd))
                yield return span;
            lineStart = lineEnd + 1;
        }
    }

    private static IEnumerable<(int Start, int Length)> FindInLine(string text, int start, int end)
    {
        var line = text.AsSpan(start, end - start);
        if (line.IsWhiteSpace()) yield break;

        // Linha com prompt de shell ("$ comando", "PS C:\> comando"): a linha inteira é comando.
        var prompt = PromptPrefix.Match(text, start, end - start);
        if (prompt.Success && prompt.Index == start)
        {
            var cmdStart = start + prompt.Length;
            var cmdEnd = TrimEnd(text, cmdStart, end);
            if (cmdEnd > cmdStart && !text.AsSpan(cmdStart, cmdEnd - cmdStart).Contains('`'))
            {
                yield return (cmdStart, cmdEnd - cmdStart);
                yield break;
            }
        }

        var tokens = new List<(int Start, int End)>();
        foreach (Match m in Token.Matches(text.Substring(start, end - start)))
            tokens.Add((start + m.Index, start + m.Index + m.Length));

        var i = 0;
        while (i < tokens.Count)
        {
            if (!IsCommandStart(text, tokens, i))
            {
                i++;
                continue;
            }

            var last = ConsumeArguments(text, tokens, i);
            var spanStart = tokens[i].Start;
            var spanEnd = TrimEnd(text, spanStart, tokens[last].End);
            if (spanEnd > spanStart)
                yield return (spanStart, spanEnd - spanStart);
            i = last + 1;
        }
    }

    private static string Word(string text, (int Start, int End) t) => text.Substring(t.Start, t.End - t.Start);

    private static bool IsCommandStart(string text, List<(int Start, int End)> tokens, int i)
    {
        var raw = Word(text, tokens[i]);
        if (raw.Contains('`')) return false;

        // Só começa em fronteira de palavra: "o sudo" é comando, "pseudo" nem chega aqui (token inteiro).
        var word = raw.TrimEnd(',', ';', ':', '!', '?', '.');
        if (word.Length == 0) return false;

        var hasNext = i + 1 < tokens.Count;
        var next = hasNext ? Word(text, tokens[i + 1]) : string.Empty;

        if (PowerShellCmdlet.IsMatch(word))
            return true; // cmdlet Verbo-Substantivo é inequívoco.

        if (word != raw && !Tools.Contains(word)) return false;

        if (Tools.Contains(word))
        {
            if (!hasNext) return false;
            var nextClean = next.TrimEnd(',', ';', ':', '!', '?', '.');
            if (Wrappers.Contains(word))
                return LooksLikeArgument(next) || Tools.Contains(nextClean) || AmbiguousTools.Contains(nextClean) || PowerShellCmdlet.IsMatch(nextClean);
            return LooksLikeArgument(next) || SubCommands.Contains(nextClean);
        }

        if (AmbiguousTools.Contains(word))
            return hasNext && LooksLikeArgument(next);

        return false;
    }

    /// <summary>Opção (-x, --xyz, /?), caminho, variável, redirecionamento ou texto entre aspas.</summary>
    private static bool LooksLikeArgument(string token)
    {
        if (token.Length == 0) return false;
        var c = token[0];
        if (c is '-' or '+' && token.Length > 1 && (char.IsLetter(token[1]) || token[1] == '-' || char.IsDigit(token[1]))) return true;
        if (token.Contains("://", StringComparison.Ordinal)) return true;
        if (c is '/' or '~' or '$' or '"' or '\'' or '%' or '\\') return token.Length > 1;
        if (c is '|' or '>') return true;
        if (c == '.' && token.Length > 1 && (token[1] is '/' or '\\' or '.')) return true;
        if (token.Length > 2 && char.IsLetter(token[0]) && token[1] == ':' && token[2] == '\\') return true;
        if (token.Contains('=') && !token.StartsWith('=')) return true;
        return false;
    }

    private static readonly HashSet<string> Wrappers = new(StringComparer.OrdinalIgnoreCase)
    {
        "sudo", "su", "nohup", "time", "xargs", "watch", "env", "exec", "nice", "doas", "runas",
    };

    private static string Clean(string raw) => raw.TrimEnd(',', ';', ':', '!', '?', '.');

    /// <summary>Retorna o índice do último token que ainda faz parte do comando iniciado em <paramref name="first"/>.</summary>
    private static int ConsumeArguments(string text, List<(int Start, int End)> tokens, int first)
    {
        var last = first;
        var head = first;                       // token que define o "comando atual" (muda após | && ; e sudo)
        var prevWasFlag = false;
        var prevWasOperator = false;
        var inQuote = '\0';

        bool HeadIsCmdlet() => PowerShellCmdlet.IsMatch(Clean(Word(text, tokens[head])));
        bool HeadIsTool() => Tools.Contains(Clean(Word(text, tokens[head])));
        bool HeadIsWrapper() => Wrappers.Contains(Clean(Word(text, tokens[head])));

        for (var j = first + 1; j < tokens.Count; j++)
        {
            var raw = Word(text, tokens[j]);
            if (raw.Contains('`')) break;
            var clean = Clean(raw);

            if (inQuote != '\0')
            {
                last = j;
                if (raw.Contains(inQuote)) inQuote = '\0';
                continue;
            }

            bool accept;
            var startsNewHead = false;
            if (Operator.IsMatch(raw))
            {
                accept = true;
                prevWasOperator = true;
                prevWasFlag = false;
            }
            else if (prevWasOperator || (head == j - 1 && HeadIsWrapper() && !LooksLikeArgument(raw)))
            {
                // Depois de | && ; ou de "sudo" começa outro comando.
                accept = !Stops.Contains(clean) && (PowerShellCmdlet.IsMatch(clean) || Tools.Contains(clean)
                                                    || AmbiguousTools.Contains(clean) || prevWasOperator);
                startsNewHead = accept;
                prevWasOperator = false;
                prevWasFlag = false;
            }
            else if (LooksLikeArgument(raw))
            {
                accept = true;
                prevWasFlag = raw.StartsWith('-') || raw.StartsWith('+');
            }
            else if (j == head + 1 && HeadIsTool() && SubCommands.Contains(clean))
            {
                accept = true;
                prevWasFlag = false;
            }
            else if (prevWasFlag && !Stops.Contains(clean) && IsPlainArgument(clean))
            {
                accept = true;                  // valor de uma opção ("-Path algo")
                prevWasFlag = false;
            }
            else if (!Stops.Contains(clean) && IsPlainArgument(clean) && IsPositionalArgument(text, tokens, head, j, HeadIsCmdlet(), HeadIsTool()))
            {
                accept = true;
                prevWasFlag = false;
            }
            else
            {
                accept = false;
            }

            if (!accept) break;
            last = j;
            if (startsNewHead) head = j;

            if (raw.Length > 0 && (raw[0] is '"' or '\'') && (raw.Length == 1 || raw[^1] != raw[0]))
                inQuote = raw[0];

            // Pontuação final de frase encerra o comando ("... -y." ou "... -y, e depois").
            if (raw.Length > 1 && (raw[^1] is '.' or ',' or ';' or '!' or '?')) break;
        }

        return last;
    }

    /// <summary>
    /// Argumento posicional sem prefixo: alvo de subcomando ("apt install nginx") ou, em cmdlets,
    /// valor em PascalCase/maiúsculas/número ("-Scope CurrentUser RemoteSigned").
    /// </summary>
    private static bool IsPositionalArgument(string text, List<(int Start, int End)> tokens, int head, int index, bool headIsCmdlet, bool headIsTool)
    {
        if (headIsCmdlet)
        {
            var w = Word(text, tokens[index]);
            return w.Length > 0 && (char.IsUpper(w[0]) || char.IsDigit(w[0]));
        }

        if (!headIsTool) return false;
        for (var k = head + 1; k < index; k++)
            if (SubCommands.Contains(Clean(Word(text, tokens[k])))) return true;
        return false;
    }

    private static bool IsPlainArgument(string token) =>
        token.Length > 0 && token.All(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.' or '/' or '@' or ':' or '=' or '+' or '*');

    private static int TrimEnd(string text, int start, int end)
    {
        while (end > start && (text[end - 1] is '.' or ',' or ';' or ':' or '!' or '?' or ')') && !CountsBalanced(text, start, end))
            end--;
        while (end > start && char.IsWhiteSpace(text[end - 1])) end--;
        return end;
    }

    private static bool CountsBalanced(string text, int start, int end)
    {
        if (text[end - 1] != ')') return false;
        var span = text.AsSpan(start, end - start);
        return span.Count('(') >= span.Count(')');
    }
}
