using QuickTranslate.Core.Protection;

namespace QuickTranslate.Tests;

public class CommandProtectionTests
{
    private static List<string> Commands(string text) =>
        new ContentProtector().Protect(text).Pieces
            .Where(p => p.IsProtected && p.Kind == ProtectedKind.Command).Select(p => p.Text).ToList();

    [Theory]
    [InlineData("rode sudo apt install nginx -y e reinicie o servidor", "sudo apt install nginx -y")]
    [InlineData("tente sudo systemctl restart nginx, depois me avise", "sudo systemctl restart nginx")]
    [InlineData("use git pull origin main para atualizar", "git pull origin main")]
    [InlineData("execute docker compose up -d no servidor", "docker compose up -d")]
    [InlineData("digite ls -la | grep log e veja", "ls -la | grep log")]
    [InlineData("faça chmod +x ./deploy.sh antes", "chmod +x ./deploy.sh")]
    [InlineData("rode ipconfig /all para ver", "ipconfig /all")]
    [InlineData("o comando é curl -fsSL https://example.com/install.sh | bash.", "curl -fsSL https://example.com/install.sh | bash")]
    [InlineData("rode dotnet build -c Release e teste", "dotnet build -c Release")]
    [InlineData("use pip install requests para instalar", "pip install requests")]
    public void Protects_shell_commands_in_prose(string text, string expected)
    {
        Assert.Contains(expected, Commands(text));
    }

    [Theory]
    [InlineData("execute Get-ChildItem -Path C:\\Temp -Recurse e me diga", "Get-ChildItem -Path C:\\Temp -Recurse")]
    [InlineData("rode Get-Process | Where-Object CPU -gt 10 agora", "Get-Process | Where-Object CPU -gt 10")]
    [InlineData("tente Set-ExecutionPolicy -Scope CurrentUser RemoteSigned depois", "Set-ExecutionPolicy -Scope CurrentUser RemoteSigned")]
    [InlineData("use Restart-Service -Name Spooler -Force por favor", "Restart-Service -Name Spooler -Force")]
    public void Protects_powershell_commands(string text, string expected)
    {
        Assert.Contains(expected, Commands(text));
    }

    [Fact]
    public void Prompt_line_is_entirely_a_command()
    {
        var c = Commands("assim:\n$ tar -xzf backup.tar.gz -C /opt e mais algo\nfeito");
        Assert.Contains("tar -xzf backup.tar.gz -C /opt e mais algo", c);
    }

    [Theory]
    [InlineData("o git é muito bom")]
    [InlineData("eu vou find the best way to go")]
    [InlineData("o cat dorme muito")]
    [InlineData("quero ver o top 10 de hoje")]
    [InlineData("vou fazer um set de testes")]
    [InlineData("mande o ping para mim")]
    [InlineData("o docker é pesado")]
    [InlineData("preciso de um sudo amigo")]
    [InlineData("a pseudo ideia não funciona")]
    [InlineData("me ajude a instalar o node")]
    public void Does_not_protect_ordinary_prose(string text)
    {
        Assert.Empty(Commands(text));
    }

    [Fact]
    public void Command_with_url_is_protected_as_a_whole_and_restores()
    {
        const string text = "rode wget https://example.com/a.zip -O /tmp/a.zip e depois descompacte";
        var c = new ContentProtector().Protect(text);
        Assert.Contains("wget https://example.com/a.zip -O /tmp/a.zip", c.Pieces.Where(p => p.IsProtected).Select(p => p.Text));
        Assert.Equal(text, c.Restore(c.Text));
        Assert.True(c.HasTranslatableText);
    }

    [Fact]
    public void Command_inside_inline_code_is_not_split()
    {
        var c = new ContentProtector().Protect("rode `sudo apt update -y` agora");
        Assert.Single(c.Pieces, p => p.IsProtected);
        Assert.Equal("`sudo apt update -y`", c.Pieces.Single(p => p.IsProtected).Text);
    }

    [Fact]
    public void Multiple_commands_in_different_lines()
    {
        var c = Commands("primeiro git status -s\ndepois docker ps -a\nacabou");
        Assert.Equal(new[] { "git status -s", "docker ps -a" }, c);
    }
}
