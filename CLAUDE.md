# CLAUDE.md — contexto do projeto QuickTranslate

Aplicativo Windows (C# / .NET 10 / WPF / MVVM) que traduz o que o usuário escreve no Discord (e, no futuro,
outros apps) por atalho global. **Toda a comunicação com o usuário e toda a interface em português do Brasil.**
Estado atual: **v0.4.0** (veja `ROADMAP.md` para o que vem a seguir e `CHANGELOG.md` para o que existe).

## Comandos
```powershell
dotnet build QuickTranslate.slnx          # compila tudo (TreatWarningsAsErrors = true)
dotnet test tests/QuickTranslate.Tests    # 270 testes xUnit (inclui integração com o Windows real)
dotnet run --project src/QuickTranslate.App
```
Para rodar o app sem tocar nas configurações reais: `$env:QUICKTRANSLATE_DATA_DIR = "<pasta>"` antes de iniciar.
A política de execução do PowerShell bloqueia arquivos `.ps1`: rode comandos inline (não altere a política).

## Estrutura
- `src/QuickTranslate.Core` (net10.0, **sem WPF**): motores de tradução, proteção de conteúdo, configurações,
  segredos (DPAPI), hotkeys (parse), **fluxo** `OutgoingTranslationWorkflow` e as interfaces de Windows
  (`IClipboardService`, `IKeyboardInput`, `IForegroundWindowService`, `IUserNotifier`, `IConsentPrompt`).
- `src/QuickTranslate.App` (net10.0-windows, WPF + WinForms só para `NotifyIcon`): implementações Windows
  (`Services/`), `Interop/NativeMethods.cs`, ViewModels, Views/Pages, `App.xaml.cs` (composition root manual).
- `src/QuickTranslate.Setup`: `Setup.exe` (instalador por usuário; lógica em `Core/Installation`).
- `tests/QuickTranslate.Tests`: testa o Core com fakes (`Helpers/Fakes.cs`) e a camada Windows em `Integration/` (hotkey, clipboard, atalhos reais). `SendInput` em apps reais é validado manualmente.
- CI/Release: `.github/workflows/` (tag `vX.Y.Z` publica `Setup.exe` + `update.json` no GitHub; ADR-021).
- Detalhes: `docs/ARCHITECTURE.md`; decisões: `docs/DECISIONS.md`; testes: `docs/TESTING.md`.

## Regras invioláveis (privacidade e segurança)
1. **Nunca registrar conteúdo de mensagens** em log, exceção, notificação de diagnóstico ou teste. Só metadados.
   Mensagens de `TranslationException` não podem conter o texto do usuário.
2. **Nunca ler/enviar texto sem ação explícita do usuário** (atalho). Nada de hooks de teclado contínuos.
3. **Nunca enviar texto a serviço externo sem consentimento por motor** (`ConsentedEngines`).
4. **Nunca enviar a mensagem automaticamente** salvo no atalho "traduzir e enviar" (desativado por padrão).
5. Verificar que a janela original continua ativa antes de colar/enviar. Respeitar a lista de aplicativos.
6. Não modificar o Discord, não injetar código, não usar tokens/APIs privadas.
7. **Não disfarçar o cliente** (User-Agent falso, rotação de IP etc.) para contornar limites de serviços:
   usar espera/retry educado e mensagens claras. O Google não oficial pode devolver 429 — é esperado.
8. Segredos só via `ISecretStore` (DPAPI), nunca em `settings.json`.
9. Nada que exija administrador ou desative proteções do Windows.

## Convenções
- Nullable habilitado, warnings são erros. Idioma dos comentários/strings de UI: português do Brasil.
- Novo motor = implementar `ITranslationEngine` (use `IsConfigured` se exigir chave/URL; chaves só via `ISecretStore`),
  registrar em `App.xaml.cs`, testar com `StubHandler`/`FakeEngine`. Texto do usuário nunca vai na URL nem nas mensagens de erro.
- Nova configuração: propriedade em `AppSettings` + `Normalize()` + VM (`SetSetting`) + teste em `SettingsStoreTests`.
- Em XAML/WPF: `System.Windows.Forms`/`System.Drawing` foram removidos dos usings implícitos (ambiguidade);
  `System.IO` também não é implícito no WPF — importe explicitamente.
- Antes de concluir um recurso: rodar build + testes; recursos da camada Windows dependem de validação manual
  (documente em `docs/TESTING.md`).

## Próximos passos (resumo do ROADMAP)
Sem versão planejada além da 0.4.0 (veja "Ideias futuras" no ROADMAP). Pendente de validação manual:
0.2.0 (Ctrl+Alt+R no Discord, DeepL/LibreTranslate reais), 0.3.0 (Ollama real, perfis e glossário no Discord) e
0.4.0 (Setup.exe com interface, Sobre → Atualizações com manifesto real).
A 0.1.0 foi validada no Discord real em 21/12/2026 (veja docs/TESTING.md).

## Problemas conhecidos
Ver `ROADMAP.md#problemas-conhecidos` (Google não oficial com 429 intermitente; UIPI com Discord elevado;
backup de clipboard "melhor esforço"; WPF Fluent ainda experimental).
