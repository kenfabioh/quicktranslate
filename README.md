# QuickTranslate

Traduza o que você escreve **sem sair do Discord**: escreva em português, aperte um atalho global e o texto do
campo de mensagem é substituído pela tradução em inglês. Você revisa e envia.

- Funciona **ao lado** do aplicativo oficial: não modifica arquivos, não injeta código, não usa tokens nem APIs
  privadas, não é self-bot.
- Só lê o texto **quando você aciona o atalho** (não monitora o teclado).
- Preserva links, menções, emojis, código, caminhos, IPs e nomes de arquivo.
- Gratuito: nenhum motor exige assinatura, cartão ou API paga.
- Interface e mensagens em português do Brasil.

> Status: **v0.4.0**. Veja o [ROADMAP](ROADMAP.md) e o [CHANGELOG](CHANGELOG.md).

## Requisitos
- Windows 10/11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download) para compilar (ou o Runtime Desktop 10 para executar)

## Compilar, testar e executar
```powershell
dotnet build QuickTranslate.slnx
dotnet test tests/QuickTranslate.Tests
dotnet run --project src/QuickTranslate.App
```
O executável fica em `src/QuickTranslate.App/bin/<Configuração>/net10.0-windows/QuickTranslate.exe`.

## Como usar
1. Abra o QuickTranslate (ele fica na bandeja do sistema; clique no ícone para abrir as configurações).
2. No Discord, escreva a mensagem em português no campo de texto.
3. Pressione **`Ctrl+Alt+T`**. Na primeira vez, autorize o envio do texto ao Google Tradutor.
4. O campo passa a conter a tradução. Revise e pressione Enter.

Opcional: ative **Traduzir e enviar** (`Ctrl+Alt+Enter`) em *Atalhos*. Ele envia a mensagem sem revisão.

**Mensagens recebidas:** selecione o texto de outra pessoa (ou copie-o) e pressione **`Ctrl+Alt+R`**. A tradução
aparece numa janela flutuante, com botão para copiar; nada é escrito no aplicativo.

**Outros motores:** em *Motores de tradução* você pode configurar DeepL API Free (chave gratuita) e LibreTranslate
(instância própria). Eles entram no fallback automático, na ordem escolhida.

**Offline:** configure o motor **Ollama** (ex.: modelo `gemma3:4b`) para traduzir sem enviar nada à internet.
**Glossário:** em *Glossário* você define traduções fixas ("servidor" → "server"). **Perfis:** em *Aplicativos* cada
aplicativo pode ter idiomas e motor preferido próprios.

Por padrão os atalhos só funcionam no Discord (`Discord`, `DiscordPTB`, `DiscordCanary`); adicione outros em *Aplicativos*.

## Configurações
Tudo é salvo automaticamente em `%APPDATA%\QuickTranslate\`:

| Arquivo | Conteúdo |
|---|---|
| `settings.json` | Preferências (sem segredos) |
| `secrets.dat` | Chaves de API protegidas com Windows DPAPI (futuro) |
| `quicktranslate.log` | Log local **somente com metadados** (nunca o texto das mensagens) |

Defina `QUICKTRANSLATE_DATA_DIR` para usar outra pasta (modo portátil/testes).

## Privacidade (resumo)
- O texto só sai do computador por **ação sua** (atalho) e **depois da sua autorização** para aquele motor.
- Nada é armazenado: nem mensagens, nem histórico. A área de transferência é restaurada após cada tradução e o
  texto temporário é marcado para não entrar no histórico do Windows (Win+V).
- O Google Tradutor usado aqui é um **endpoint público não oficial**: o Google pode registrar o conteúdo e não
  há garantia de disponibilidade. Veja [docs/DECISIONS.md](docs/DECISIONS.md) (ADR-004).

## Documentação
- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) — camadas, fluxos e modelo de threads
- [docs/DECISIONS.md](docs/DECISIONS.md) — decisões técnicas e avaliação de motores
- [docs/TESTING.md](docs/TESTING.md) — estratégia de testes e validação manual
- [CLAUDE.md](CLAUDE.md) — contexto para sessões de desenvolvimento assistidas por IA

## Licença
[MIT](LICENSE). O QuickTranslate não é afiliado ao Discord Inc., Google LLC ou outros serviços citados.

## Instalação
Gere o instalador com `dotnet publish src/QuickTranslate.Setup -c Release -r win-x64 --self-contained false -p:BuildPayload=true -p:PublishSingleFile=true`
e execute `Setup.exe` (instala só para o seu usuário, sem administrador; requer o .NET 10 Desktop Runtime).
Em *Sobre → Atualizações* você pode, opcionalmente, informar a URL de um manifesto para verificar novas versões (só ao clicar; o download é conferido por SHA-256).

## Releases e atualizações
Crie uma tag para publicar uma versão (o GitHub Actions gera o `Setup.exe`, o `update.json` e as notas a partir do CHANGELOG):
```powershell
git tag v0.5.0
git push origin v0.5.0
```
Em *Sobre → Atualizações* o endereço do manifesto já vem preenchido (`https://github.com/kenfabioh/quicktranslate/releases/latest/download/update.json`); apague o campo para desativar. O app só consulta quando você clica em "Verificar atualizações".
