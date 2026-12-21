using QuickTranslate.Core.Protection;

namespace QuickTranslate.Tests;

public class ContentProtectorTests
{
    private static ProtectedContent Protect(string text, params string[] glossary) =>
        new ContentProtector(glossary).Protect(text);

    private static List<string> ProtectedTexts(ProtectedContent c, ProtectedKind? kind = null) =>
        c.Pieces.Where(p => p.IsProtected && (kind == null || p.Kind == kind)).Select(p => p.Text).ToList();

    [Fact]
    public void Restore_of_marked_text_returns_original()
    {
        const string text = "Veja https://example.com/a?b=1, fale com <@123456789012345678> no C:\\Temp\\log.txt via 10.0.0.1 😀 e `ls -la`.";
        var c = Protect(text);
        Assert.NotEqual(text, c.Text);
        Assert.Equal(text, c.Restore(c.Text));
    }

    [Theory]
    [InlineData("acesse https://example.com/path?x=1 agora", "https://example.com/path?x=1")]
    [InlineData("acesse https://example.com/path. Depois", "https://example.com/path")]
    [InlineData("(veja https://example.com/a_(b))", "https://example.com/a_(b)")]
    [InlineData("sem preview <https://example.com/x> ok", "<https://example.com/x>")]
    [InlineData("visite www.exemplo.com.br hoje", "www.exemplo.com.br")]
    public void Protects_urls(string text, string expected)
    {
        var c = Protect(text);
        Assert.Contains(expected, ProtectedTexts(c, ProtectedKind.Url));
        Assert.DoesNotContain("example", c.Text);
    }

    [Theory]
    [InlineData("oi <@123456789012345678>")]
    [InlineData("oi <@!123456789012345678>")]
    [InlineData("cargo <@&123456789012345678>")]
    [InlineData("canal <#123456789012345678>")]
    [InlineData("emoji <:pepe:123456789012345678>")]
    [InlineData("gif <a:dance:123456789012345678>")]
    [InlineData("hora <t:1700000000:R>")]
    [InlineData("aviso @everyone")]
    [InlineData("aviso @here")]
    public void Protects_discord_entities(string text)
    {
        var c = Protect(text);
        Assert.Single(ProtectedTexts(c, ProtectedKind.DiscordEntity));
        Assert.Equal(text, c.Restore(c.Text));
    }

    [Fact]
    public void Protects_discord_shortcode_but_not_clock_times()
    {
        Assert.Single(ProtectedTexts(Protect("muito bom :smile: valeu"), ProtectedKind.DiscordEntity));
        Assert.Empty(ProtectedTexts(Protect("às 10:30:45 hoje"), ProtectedKind.DiscordEntity));
    }

    [Fact]
    public void Protects_code_blocks_and_inline_code()
    {
        const string text = "rode isso:\n```bash\nsudo apt update && ls -la\n```\ne também `git status` aí";
        var c = Protect(text);
        Assert.Single(ProtectedTexts(c, ProtectedKind.CodeBlock));
        Assert.Single(ProtectedTexts(c, ProtectedKind.InlineCode));
        Assert.DoesNotContain("sudo", c.Text);
        Assert.DoesNotContain("git", c.Text);
    }

    [Fact]
    public void Unterminated_code_block_is_protected_until_the_end()
    {
        var c = Protect("veja\n```\nrm -rf /tmp/x");
        Assert.Single(ProtectedTexts(c, ProtectedKind.CodeBlock));
        Assert.DoesNotContain("rm -rf", c.Text);
    }

    [Fact]
    public void Content_inside_code_is_not_double_protected()
    {
        var c = Protect("`curl https://example.com/file.zip`");
        Assert.Single(c.Pieces);
        Assert.Equal(ProtectedKind.InlineCode, c.Pieces[0].Kind);
    }

    [Theory]
    [InlineData("o servidor 192.168.0.10 caiu", "192.168.0.10")]
    [InlineData("rede 10.0.0.0/24 liberada", "10.0.0.0/24")]
    [InlineData("acesse 127.0.0.1:8080 agora", "127.0.0.1:8080")]
    [InlineData("endereço fe80::1ff:fe23:4567:890a ok", "fe80::1ff:fe23:4567:890a")]
    public void Protects_ip_addresses(string text, string expected) =>
        Assert.Contains(expected, ProtectedTexts(Protect(text), ProtectedKind.IpAddress));

    [Theory]
    [InlineData(@"abra C:\Users\Usuario\Documents\relatorio.docx agora", @"C:\Users\Usuario\Documents\relatorio.docx")]
    [InlineData(@"veja ""C:\Program Files\App\app.exe"" lá", @"""C:\Program Files\App\app.exe""")]
    [InlineData(@"copie \\servidor\share\pasta", @"\\servidor\share\pasta")]
    [InlineData(@"use %APPDATA%\QuickTranslate hoje", @"%APPDATA%\QuickTranslate")]
    public void Protects_windows_paths(string text, string expected) =>
        Assert.Contains(expected, ProtectedTexts(Protect(text), ProtectedKind.WindowsPath));

    [Theory]
    [InlineData("edite /etc/nginx/nginx.conf e reinicie", "/etc/nginx/nginx.conf")]
    [InlineData("rode ./run.sh por favor", "./run.sh")]
    [InlineData("vá para ~/projetos/app depois", "~/projetos/app")]
    public void Protects_unix_paths(string text, string expected) =>
        Assert.Contains(expected, ProtectedTexts(Protect(text), ProtectedKind.UnixPath));

    [Theory]
    [InlineData("e/ou")]
    [InlineData("hoje é 10/12/2026")]
    [InlineData("metade é 1/2 do total")]
    public void Does_not_treat_ordinary_slashes_as_paths(string text) =>
        Assert.Empty(ProtectedTexts(Protect(text), ProtectedKind.UnixPath));

    [Theory]
    [InlineData("abra o arquivo config.json agora", "config.json")]
    [InlineData("o erro está no Program.cs ontem", "Program.cs")]
    [InlineData("baixe setup-v2.1.msi hoje", "setup-v2.1.msi")]
    public void Protects_file_names(string text, string expected) =>
        Assert.Contains(expected, ProtectedTexts(Protect(text), ProtectedKind.FileName));

    [Fact]
    public void Protects_unicode_emojis_including_zwj_and_flags()
    {
        var c = Protect("legal 😀 👍🏽 👨‍👩‍👧 🇧🇷 ❤️ 1️⃣ fim");
        var emojis = ProtectedTexts(c, ProtectedKind.Emoji);
        Assert.NotEmpty(emojis);
        Assert.DoesNotContain("😀", c.Text);
        Assert.DoesNotContain("🇧🇷", c.Text);
        Assert.DoesNotContain("❤", c.Text);
        Assert.Equal("legal 😀 👍🏽 👨‍👩‍👧 🇧🇷 ❤️ 1️⃣ fim", c.Restore(c.Text));
    }

    [Fact]
    public void Protects_glossary_terms_as_whole_words_ignoring_case()
    {
        var c = Protect("o Kubernetes e o kubernetes-cli e meu KUBERNETES", "kubernetes");
        var terms = ProtectedTexts(c, ProtectedKind.GlossaryTerm);
        Assert.Equal(new[] { "Kubernetes", "kubernetes", "KUBERNETES" }, terms);
    }

    [Fact]
    public void Protects_markdown_markers_but_not_inner_text()
    {
        var c = Protect("isto é **muito importante** e *ênfase* e ~~riscado~~ e ||spoiler||");
        Assert.Contains("muito importante", c.Text);
        Assert.DoesNotContain("**", c.Text);
        Assert.DoesNotContain("~~", c.Text);
        Assert.DoesNotContain("||", c.Text);
        Assert.Contains("ênfase", c.Text);
    }

    [Fact]
    public void Protects_markdown_line_prefixes()
    {
        var c = Protect("# Título\n> citação\n- item\n1. primeiro");
        var markers = ProtectedTexts(c, ProtectedKind.MarkdownMarker);
        Assert.Equal(new[] { "# ", "> ", "- ", "1. " }, markers);
    }

    [Fact]
    public void Does_not_treat_math_or_snake_case_as_markdown()
    {
        var c = Protect("2 * 3 = 6 e a variável snake_case_name");
        Assert.Empty(ProtectedTexts(c, ProtectedKind.MarkdownMarker));
    }

    [Fact]
    public void Restore_removes_spaces_an_engine_added_inside_markdown_markers()
    {
        var c = Protect("isto é **muito importante** mesmo");
        Assert.Equal("isto é [[QT0]]muito importante[[QT1]] mesmo", c.Text);

        // Simula um motor que inseriu espaços ao redor dos marcadores.
        Assert.Equal("this is **very important** indeed",
            c.Restore("this is [[QT0]] very important [[QT1]] indeed"));
    }

    [Fact]
    public void Restore_returns_null_when_a_marker_is_lost_duplicated_or_invented()
    {
        var c = Protect("veja https://a.com e https://b.com ok");
        Assert.Null(c.Restore("see [[QT0]] and ok"));                    // perdido
        Assert.Null(c.Restore("see [[QT0]] and [[QT0]] ok"));            // duplicado
        Assert.Null(c.Restore("see [[QT0]] and [[QT5]] ok"));            // inventado
        Assert.Null(c.Restore("see [[QT0]] and [[QT1]] and [[QT2]] ok")); // sobra
        Assert.Equal("see https://a.com and https://b.com ok", c.Restore("see [[QT0]] and [[QT1]] ok"));
    }

    [Fact]
    public void Restore_tolerates_extra_spaces_and_case_inside_the_marker()
    {
        var c = Protect("veja https://a.com ok");
        Assert.Equal("see https://a.com ok", c.Restore("see [[ qt0 ]] ok"));
    }

    [Fact]
    public void Marker_prefix_avoids_collision_with_user_text()
    {
        var c = Protect("o texto já tem [[QT0]] e https://a.com");
        Assert.DoesNotContain("[[QT0]]]", c.Text);
        Assert.Equal("o texto já tem [[QT0]] e https://a.com", c.Restore(c.Text));
    }

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("😀😀 🎉")]
    [InlineData("`code` <@123456789012345678>")]
    [InlineData("1234 !!!")]
    [InlineData("")]
    public void Reports_when_there_is_nothing_to_translate(string text) =>
        Assert.False(Protect(text).HasTranslatableText);

    [Fact]
    public void Plain_text_is_untouched_and_translatable()
    {
        var c = Protect("Oi, tudo bem com você?");
        Assert.True(c.HasTranslatableText);
        Assert.Equal(0, c.ProtectedCount);
        Assert.Equal("Oi, tudo bem com você?", c.Text);
    }

    [Fact]
    public void Adjacent_protected_spans_of_same_kind_are_merged()
    {
        var c = Protect("😀😀😀 oi");
        Assert.Equal(1, c.ProtectedCount);
    }
}
